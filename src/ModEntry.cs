using HarmonyLib;
using HostResync.CatchUp;
using HostResync.Infrastructure;
using HostResync.Session;
using HostResync.Vanilla;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Runs;

namespace HostResync;

[ModInitializer(nameof(Initialize))]
public static class ModEntry
{
	private static bool _initialized;

	public static void Initialize()
	{
		if (_initialized)
		{
			return;
		}

		_initialized = true;
		ResyncRuntime.LocalSettings = ResyncSettings.LoadLocal();
		VanillaAccess.Initialize();
		VanillaCopyGuard.Check();
		PatchCatalog.ApplyAll(new Harmony(ModInfo.HarmonyId));
		RunManager.Instance.RoomEntered += ReplayTap.OnRoomEntered;
		Features.Report();
		ModLog.Info($"Loaded {ModInfo.Version} for Slay the Spire 2 {ModInfo.TargetGameVersion}.");
	}
}
