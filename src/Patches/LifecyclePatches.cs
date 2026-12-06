using HarmonyLib;
using HostResync.Infrastructure;
using HostResync.Session;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace HostResync.Patches;

[ResyncPatch("Lifecycle.InitializeShared", Feature.Core)]
[HarmonyPatch(typeof(RunManager), "InitializeShared")]
internal static class InitializeSharedPatch
{
	private static void Prefix(INetGameService netService) => Guard.Run(() => ResyncRuntime.OnRunInitializing(netService));

	private static void Postfix(INetGameService netService) => Guard.Run(() => ResyncRuntime.OnRunInitialized(netService));
}

[ResyncPatch("Lifecycle.CleanUp", Feature.Core)]
[HarmonyPatch(typeof(RunManager), nameof(RunManager.CleanUp))]
internal static class CleanUpPatch
{
	private static void Prefix() => Guard.Run(ResyncRuntime.OnRunCleaningUp);
}
