using System.Reflection;
using HarmonyLib;
using HostResync.Infrastructure;
using HostResync.Rebuild;
using HostResync.Reload;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Managers;

namespace HostResync.Patches;

[ResyncPatch("Rebuild.KeepConnection", Feature.Rebuild, CanSkipOriginal = true)]
[HarmonyPatch]
[HarmonyPriority(Priority.Low)]
internal static class KeepConnectionPatch
{
	private static IEnumerable<MethodBase> TargetMethods() =>
	[
		AccessTools.Method(typeof(NetHostGameService), nameof(NetHostGameService.Disconnect)),
		AccessTools.Method(typeof(NetClientGameService), nameof(NetClientGameService.Disconnect)),
	];

	private static bool Prefix() => !NoDisconnectScope.IsOpen;
}

[ResyncPatch("Reload.SaveCache", Feature.Reload)]
[HarmonyPatch(typeof(RunSaveManager), nameof(RunSaveManager.SaveRun), typeof(SerializableRun), typeof(bool))]
internal static class SaveCachePatch
{
	private static void Prefix(SerializableRun save, bool isMultiplayer) => Guard.Run(() =>
	{
		if (isMultiplayer)
		{
			HostSaveCache.Remember(save);
		}
	});
}

[ResyncPatch("Reload.SaveCacheOnLoad", Feature.Reload, Optional = true)]
[HarmonyPatch(typeof(RunManager), nameof(RunManager.SetUpSavedMultiplayer))]
internal static class SaveCacheOnLoadPatch
{
	private static void Prefix(LoadRunLobby lobby) => Guard.Run(() => HostSaveCache.Remember(lobby.Run));
}

[ResyncPatch("Reload.SaveCacheOnNewRun", Feature.Reload, Optional = true)]
[HarmonyPatch(typeof(RunManager), nameof(RunManager.SetUpNewMultiplayer))]
internal static class SaveCacheOnNewRunPatch
{
	private static void Prefix() => HostSaveCache.Forget();
}
