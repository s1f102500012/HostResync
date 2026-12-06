using System.Reflection;
using HarmonyLib;
using HostResync.Infrastructure;
using HostResync.RoomSync;
using HostResync.Session;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;

namespace HostResync.Patches;

[ResyncPatch("RoomSync.StartSync", Feature.RoomSync)]
[HarmonyPatch(typeof(CombatStateSynchronizer), nameof(CombatStateSynchronizer.StartSync))]
internal static class StartSyncPatch
{
	private static void Prefix(CombatStateSynchronizer __instance) => Guard.Run(() =>
	{
		if (!__instance.IsDisabled && ResyncRuntime.Session?.RoomSync is { TakesOver: true } roomSync)
		{
			roomSync.OnStartSync();
		}
	});
}

[ResyncPatch("RoomSync.WaitForSync", Feature.RoomSync, CanSkipOriginal = true)]
[HarmonyPatch(typeof(CombatStateSynchronizer), nameof(CombatStateSynchronizer.WaitForSync))]
[HarmonyPriority(Priority.Low)]
internal static class WaitForSyncPatch
{
	private static bool Prefix(CombatStateSynchronizer __instance, ref Task __result)
	{
		IRoomSync? roomSync = Guard.Run(() => __instance.IsDisabled ? null : ResyncRuntime.Session?.RoomSync, null);
		if (roomSync is not { TakesOver: true })
		{
			return true;
		}

		__result = roomSync.Run(__instance);
		return false;
	}
}

[ResyncPatch("RoomSync.PendingEffectHandlers", Feature.RoomSync, Optional = true)]
[HarmonyPatch]
internal static class PendingEffectHandlersPatch
{
	private static IEnumerable<MethodBase> TargetMethods() =>
	[
		AccessTools.Method(typeof(RewardSynchronizer), "HandleRewardObtainedMessage"),
		AccessTools.Method(typeof(RewardSynchronizer), "HandleGoldLostMessage"),
		AccessTools.Method(typeof(RewardSynchronizer), "HandleCardRemovedMessage"),
		AccessTools.Method(typeof(MerchantSynchronizer), "HandleMerchantOptionPurchasedMessage"),
		AccessTools.Method(typeof(RewardsSetSynchronizer), nameof(RewardsSetSynchronizer.HandleRewardSelectedMessage)),
		AccessTools.Method(typeof(OneOffSynchronizer), "HandleTreasureChestOpenedMessage"),
		AccessTools.Method(typeof(OneOffSynchronizer), "HandleCrystalSphereRewardsMessage"),
	];

	private static void Prefix(out bool __state) => __state = PendingEffects.BeginCapture();

	private static void Finalizer(bool __state) => PendingEffects.EndCapture(__state);
}

[ResyncPatch("RoomSync.RunSafely", Feature.RoomSync, Optional = true)]
[HarmonyPatch(typeof(TaskHelper), nameof(TaskHelper.RunSafely), typeof(Task))]
internal static class RunSafelyPatch
{
	private static void Postfix(Task task) => PendingEffects.Observe(task);
}
