using System.Reflection;
using HarmonyLib;
using HostResync.CatchUp;
using HostResync.Infrastructure;
using HostResync.Session;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Replay;
using MegaCrit.Sts2.Core.Saves.Managers;
using MegaCrit.Sts2.Core.Settings;
using MegaCrit.Sts2.Core.Saves;

namespace HostResync.Patches;

[ResyncPatch("CatchUp.RecordInitialState", Feature.CatchUp)]
[HarmonyPatch(typeof(CombatReplayWriter), nameof(CombatReplayWriter.RecordInitialState))]
internal static class RecordInitialStatePatch
{
	private static void Postfix(CombatReplayWriter __instance) => Guard.Run(() => ReplayTap.OnRecordingStarted(__instance));
}

[ResyncPatch("CatchUp.RecordGameAction", Feature.CatchUp)]
[HarmonyPatch(typeof(CombatReplayWriter), "RecordGameAction")]
internal static class RecordGameActionPatch
{
	private static Exception? Finalizer(Exception? __exception)
	{
		if (__exception != null)
		{
			ReplayTap.OnRecordingFaulted(__exception);
		}

		return __exception;
	}
}

[ResyncPatch("CatchUp.ReplayLocalChoices", Feature.CatchUp, CanSkipOriginal = true)]
[HarmonyPatch]
[HarmonyPriority(Priority.Low)]
internal static class ReplayLocalChoicesPatch
{
	private static IEnumerable<MethodBase> TargetMethods() =>
	[
		AccessTools.Method(typeof(CardSelectCmd), "ShouldSelectLocalCard"),
		AccessTools.Method(typeof(RelicSelectCmd), "ShouldSelectLocalRelic"),
	];

	private static bool Prefix(Player player, ref bool __result)
	{
		bool replay = Guard.Run(() => ResyncRuntime.Session?.Client?.CatchUp.Current?.ShouldReplayLocalChoice(player) == true, false);
		if (!replay)
		{
			return true;
		}

		__result = false;
		return false;
	}
}

[ResyncPatch("CatchUp.LocalRequests", Feature.CatchUp, CanSkipOriginal = true)]
[HarmonyPatch(typeof(ActionQueueSynchronizer), nameof(ActionQueueSynchronizer.RequestEnqueue))]
[HarmonyPriority(Priority.Low)]
internal static class LocalRequestsPatch
{
	private static bool Prefix(GameAction action) =>
		action is ReadyToBeginEnemyTurnAction || ResyncRuntime.Session?.Client?.CatchUp.Current is not { IsFrozen: true };
}

[ResyncPatch("CatchUp.MuteSfx", Feature.CatchUp, Optional = true, CanSkipOriginal = true)]
[HarmonyPatch]
[HarmonyPriority(Priority.Low)]
internal static class MuteSfxPatch
{
	private static IEnumerable<MethodBase> TargetMethods() =>
		typeof(SfxCmd).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(method => method.Name is nameof(SfxCmd.Play) or nameof(SfxCmd.PlayLoop));

	private static bool Prefix() => Acceleration.Active == null;
}

[ResyncPatch("CatchUp.SavePrefs", Feature.CatchUp)]
[HarmonyPatch(typeof(PrefsSaveManager), nameof(PrefsSaveManager.SavePrefs))]
internal static class SavePrefsPatch
{
	private static void Prefix(out FastModeType? __state)
	{
		Acceleration? acceleration = Acceleration.Active;
		__state = acceleration != null ? SaveManager.Instance.PrefsSave.FastMode : null;
		if (acceleration != null)
		{
			SaveManager.Instance.PrefsSave.FastMode = acceleration.RealFastMode;
		}
	}

	private static void Finalizer(FastModeType? __state)
	{
		if (__state is { } inMemory)
		{
			SaveManager.Instance.PrefsSave.FastMode = inMemory;
		}
	}
}
