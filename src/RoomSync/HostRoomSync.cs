using HostResync.Divergence;
using HostResync.Infrastructure;
using HostResync.Net;
using HostResync.Session;
using HostResync.Vanilla;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace HostResync.RoomSync;

internal sealed class HostRoomSync : IRoomSync
{
	private static readonly TimeSpan RoomChangeTimeout = TimeSpan.FromSeconds(10);

	private readonly ResyncSession _session;
	private readonly Dictionary<ulong, PlayerFingerprint> _awaitingReport = new();

	public HostRoomSync(ResyncSession session)
	{
		_session = session;
		_session.Channel.On<RoomReport>(OnReport);
	}

	public bool TakesOver => Features.IsAvailable(Feature.RoomSync) && _session.Settings.RoomSync;

	public void OnStartSync()
	{
	}

	public async Task Run(CombatStateSynchronizer sync)
	{
		await RoomSyncAccess.CompletionTask(sync)!;
		if (_session.IsActive)
		{
			await Snapshot(sync);
		}
		else
		{
			VanillaRoomSync.ApplyOwnReports(sync, isHost: true);
			SyncRound round = SyncRound.Current;
			foreach (ulong peer in _session.WelcomedPeers)
			{
				_session.Channel.SendTo(peer, new RoomSyncSkipped(round));
			}
		}

		RoomSyncAccess.EndRound(sync);
	}

	private async Task Snapshot(CombatStateSynchronizer sync)
	{
		await RoomSettling.Settle();

		RunState state = RoomSyncAccess.RunStateOf(sync);
		AdoptDiscoveries(state, RoomSyncAccess.Reports(sync));

		List<SerializablePlayer> views = state.Players.Select(player => player.ToSerializable()).ToList();
		_awaitingReport.Clear();
		foreach (SerializablePlayer view in views.Where(view => view.NetId != _session.Net.NetId))
		{
			_awaitingReport[view.NetId] = PlayerFingerprint.Of(view);
		}

		_session.Channel.Send(new RoomSnapshot(SyncRound.Current, views, state.Rng.ToSerializable(), state.SharedRelicGrabBag.ToSerializable()));
	}

	private void AdoptDiscoveries(RunState state, IReadOnlyDictionary<ulong, SerializablePlayer> reports)
	{
		foreach ((ulong playerId, SerializablePlayer report) in reports)
		{
			if (playerId == _session.Net.NetId || state.GetPlayer(playerId) is not Player player)
			{
				continue;
			}

			player.DiscoveredCards = report.DiscoveredCards.ToList();
			player.DiscoveredEnemies = report.DiscoveredEnemies.ToList();
			player.DiscoveredEpochs = report.DiscoveredEpochs.ToList();
			player.DiscoveredPotions = report.DiscoveredPotions.ToList();
			player.DiscoveredRelics = report.DiscoveredRelics.ToList();
		}
	}

	private void OnReport(RoomReport report, ulong senderId)
	{
		if (!_awaitingReport.Remove(senderId, out PlayerFingerprint? expected))
		{
			return;
		}

		string? difference = expected.DescribeDifference(PlayerFingerprint.Of(report.Self));
		if (difference != null)
		{
			ModLog.Warn($"Room sync: player {senderId} disagrees with the host about {difference}. Host / client values shown; the host's view stands.");
			Guard.Forget(RepairAfterRoomChange(senderId, difference), "Room sync repair");
		}
	}

	private async Task RepairAfterRoomChange(ulong peerId, string difference)
	{
		await Frames.Until(() => !RunManager.Instance.IsChangingRooms, RoomChangeTimeout);
		if (_session.IsActive && RunManager.Instance.RunLobby?.PlayerIds.Contains(peerId) == true)
		{
			DivergenceRouter.Repair(_session, peerId, RunManager.Instance.ChecksumTracker.NextId, $"player {peerId} kept a different {difference} through a room sync");
		}
	}
}
