using HostResync.CatchUp;
using HostResync.Rebuild;
using HostResync.Reload;
using HostResync.Vanilla;
using MegaCrit.Sts2.Core.Multiplayer.Game;

namespace HostResync.Session;

internal static class ResyncRuntime
{
	public static ResyncSettings LocalSettings { get; set; } = ResyncSettings.Default;

	public static ResyncSession? Session { get; private set; }

	public static void OnRunInitializing(INetGameService net)
	{
		if (net.Type.IsMultiplayer() && MessageBusAccess.BusOf(net) is { } bus)
		{
			HandlerSweeper.TakeBaseline(bus);
		}
	}

	public static void OnRunInitialized(INetGameService net)
	{
		if (!net.Type.IsMultiplayer() || MessageBusAccess.BusOf(net) is not { } bus)
		{
			End(Session);
			return;
		}

		if (Session?.Net != net)
		{
			End(Session);
			Session = new ResyncSession(net, bus, LocalSettings);
			ModLog.Info($"Session started as {net.Type}.");
		}

		Session.OnRunInitialized();
	}

	public static void OnRunCleaningUp()
	{
		if (RunTeardown.IsInProgress)
		{
			return;
		}

		End(Session);
		HostSaveCache.Forget();
		ReplayTap.Forget();
	}

	public static void End(ResyncSession? session)
	{
		if (session == null || !ReferenceEquals(session, Session))
		{
			return;
		}

		Session = null;
		session.Dispose();
		ModLog.Info("Session ended.");
	}
}
