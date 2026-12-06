using HostResync.Infrastructure;
using HostResync.Net;
using HostResync.Session;
using HostResync.Vanilla;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace HostResync.RoomSync;

internal sealed class ClientRoomSync : IRoomSync
{
	private static readonly TimeSpan VerdictTimeout = TimeSpan.FromSeconds(10);

	private readonly ResyncSession _session;
	private TaskCompletionSource<IResyncPayload> _verdict = NewVerdict();
	private SyncRound _round;

	public ClientRoomSync(ResyncSession session)
	{
		_session = session;
		_session.Channel.On<RoomSnapshot>((snapshot, _) => Deliver(snapshot, snapshot.Round));
		_session.Channel.On<RoomSyncSkipped>((skipped, _) => Deliver(skipped, skipped.Round));
	}

	public bool TakesOver => _session.IsWelcomed && Features.IsAvailable(Feature.RoomSync) && _session.Settings.RoomSync;

	public void OnStartSync()
	{
		_verdict = NewVerdict();
		_round = SyncRound.Current;
	}

	public async Task Run(CombatStateSynchronizer sync)
	{
		Task<IResyncPayload> verdict = _verdict.Task;

		await RoomSettling.Settle();
		await RoomSyncAccess.CompletionTask(sync)!;

		switch (await Task.WhenAny(verdict, Task.Delay(VerdictTimeout)) == verdict ? verdict.Result : null)
		{
			case RoomSnapshot snapshot:
				Apply(snapshot, RoomSyncAccess.RunStateOf(sync));
				break;
			case RoomSyncSkipped:
				VanillaRoomSync.ApplyOwnReports(sync, isHost: false);
				break;
			default:
				ModLog.Warn($"No room sync verdict from the host within {VerdictTimeout.TotalSeconds:0}s; applying vanilla rules.");
				VanillaRoomSync.ApplyOwnReports(sync, isHost: false);
				break;
		}

		RoomSyncAccess.EndRound(sync);
	}

	private void Apply(RoomSnapshot snapshot, RunState state)
	{
		foreach (SerializablePlayer view in snapshot.Players)
		{
			if (state.GetPlayer(view.NetId) is { } player && !LocalContext.IsMe(player))
			{
				VanillaRoomSync.Adopt(player, view);
			}
		}

		state.Rng.LoadFromSerializable(snapshot.Rng);
		state.SharedRelicGrabBag.LoadFromSerializable(snapshot.SharedRelics);
		if (LocalContext.GetMe(state) is { } me)
		{
			_session.Channel.Send(new RoomReport(me.ToSerializable()));
		}
	}

	private void Deliver(IResyncPayload verdict, SyncRound round)
	{
		if (round != _round)
		{
			ModLog.Warn($"Ignored a room sync verdict ({verdict.Kind}) for {round}; this client is at {_round}.");
			return;
		}

		if (!_verdict.TrySetResult(verdict))
		{
			ModLog.Warn($"Ignored a second room sync verdict ({verdict.Kind}) in one round.");
		}
	}

	private static TaskCompletionSource<IResyncPayload> NewVerdict() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
