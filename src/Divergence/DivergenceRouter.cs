using HostResync.CatchUp;
using HostResync.Infrastructure;
using HostResync.Session;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;

namespace HostResync.Divergence;

internal static class DivergenceRouter
{
	private static readonly string[] ReconciledByRoomSync = ["Exiting rest site room", "Exiting event room"];

	public static bool Route(NetChecksumData local, string context, NetChecksumData remote, ulong peerId)
	{
		if (local.checksum == remote.checksum || ResyncRuntime.Session is not { IsHost: true } session)
		{
			return true;
		}

		if (ReconciledByRoomSync.Any(context.StartsWith))
		{
			ModLog.Debug($"Checksum {local.id} of {peerId} differs at \"{context}\"; left to the next room sync.");
			return false;
		}

		if (IsBeingRepaired(session, peerId))
		{
			return false;
		}

		string divergence = $"player {peerId} diverged at checksum {local.id} ({context})";
		if (!session.IsActive)
		{
			ModLog.Info($"{divergence}; automatic resync is not active, vanilla handles it.");
			return true;
		}

		ModLog.Warn(divergence);
		return !Repair(session, peerId, local.id, divergence);
	}

	public static bool Repair(ResyncSession session, ulong peerId, uint mismatchId, string divergence)
	{
		if (IsBeingRepaired(session, peerId))
		{
			return true;
		}

		HostRole host = session.Host!;
		if (CombatManager.Instance.IsInProgress
			&& !host.CatchUp.IsBusy
			&& session.Allows(Feature.CatchUp)
			&& ReplayTap.Usable != null
			&& session.Breaker.AllowsCatchUp(peerId, mismatchId))
		{
			host.CatchUp.Begin(peerId, mismatchId);
			return true;
		}

		if (session.Allows(Feature.Reload) && session.Breaker.AllowsReload())
		{
			host.Reload.Request(divergence);
			return true;
		}

		session.Degrade($"{divergence}, and no resync is left for it");
		return false;
	}

	private static bool IsBeingRepaired(ResyncSession session, ulong peerId) =>
		session.Host!.CatchUp.Owns(peerId) || session.Host.Reload.IsBusy;
}
