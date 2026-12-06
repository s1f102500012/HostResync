using HostResync.Compat;
using HostResync.Infrastructure;
using HostResync.Net;
using HostResync.Session;
using HostResync.Vanilla;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Replay;
using MegaCrit.Sts2.Core.Runs;

namespace HostResync.CatchUp;

internal sealed class HostCatchUp : IDisposable
{
	private static readonly TimeSpan SafeMomentTimeout = TimeSpan.FromSeconds(5);
	private static readonly TimeSpan CatchUpTimeout = TimeSpan.FromSeconds(15);

	private readonly ResyncSession _session;
	private readonly ChecksumHistory _history = new();
	private PlayerChoiceSynchronizer? _choices;
	private Operation? _current;

	public HostCatchUp(ResyncSession session)
	{
		_session = session;
		_session.Channel.On<EpochAck>((ack, sender) => _current?.OnAcknowledged(ack.Epoch, sender));
		_session.Channel.On<CaughtUp>((caughtUp, sender) => _current?.OnCaughtUp(caughtUp, sender));
	}

	public bool IsBusy => _current != null;

	public bool Owns(ulong peerId) => _current?.PeerId == peerId;

	public void OnRunInitialized()
	{
		_history.Attach(RunManager.Instance.ChecksumTracker);
		if (_choices != null)
		{
			_choices.PlayerChoiceReceived -= OnPlayerChoice;
		}

		_choices = RunManager.Instance.PlayerChoiceSynchronizer;
		_choices.PlayerChoiceReceived += OnPlayerChoice;
	}

	public void Begin(ulong peerId, uint mismatchId)
	{
		_session.Breaker.RecordCatchUp(peerId, mismatchId);
		_current = new Operation(this, peerId);
		Guard.Forget(Run(_current), $"Catch-up of {peerId}");
	}

	public void Dispose()
	{
		_current?.Close();
		_history.Dispose();
		if (_choices != null)
		{
			_choices.PlayerChoiceReceived -= OnPlayerChoice;
		}
	}

	private async Task Run(Operation operation)
	{
		string? failure;
		try
		{
			failure = await operation.Execute();
		}
		catch (Exception ex)
		{
			failure = $"catch-up threw {ex.GetType().Name}: {ex.Message}";
			ModLog.Error(ex.ToString());
		}
		finally
		{
			operation.Close();
			_current = null;
		}

		if (failure == null)
		{
			ModLog.Info($"Player {operation.PeerId} caught up and verified.");
			return;
		}

		ModLog.Warn($"Catch-up of player {operation.PeerId} failed: {failure}.");
		if (RunManager.Instance.RunLobby?.PlayerIds.Contains(operation.PeerId) != true)
		{
			return;
		}

		if (operation.Epoch is { } epoch)
		{
			_session.Channel.SendTo(operation.PeerId, new CatchUpAbort(epoch));
		}

		_session.Host!.Reload.Request($"catch-up of player {operation.PeerId} failed: {failure}");
	}

	private void OnPlayerChoice(Player player, uint choiceId, NetPlayerChoiceResult result)
	{
		if (_current is { Epoch: { } epoch, IsAcknowledged: false } operation && operation.PeerId == player.NetId)
		{
			_session.Channel.SendTo(player.NetId, new EchoChoice(epoch, choiceId, result));
		}
	}

	private static bool IsSafeMoment(ulong peerId)
	{
		RunManager run = RunManager.Instance;
		return CombatManager.Instance.IsInProgress
			&& run.ActionQueueSynchronizer.CombatState == ActionSynchronizerCombatState.PlayPhase
			&& !CombatManager.Instance.AllPlayersReadyToEndTurn()
			&& !CombatAccess.IsGatheringChoice(run.ActionQueueSet, peerId)
			&& !CombatAccess.IsAwaitingChoiceFrom(run.PlayerChoiceSynchronizer, peerId);
	}

	private sealed class Operation
	{
		private readonly HostCatchUp _owner;
		private readonly HostVerifier _verifier;
		private readonly RequestDeduplicator _deduplicator;
		private readonly TaskCompletionSource<CaughtUp> _caughtUp = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private uint _firstChecksumId;

		public Operation(HostCatchUp owner, ulong peerId)
		{
			_owner = owner;
			PeerId = peerId;
			_verifier = new HostVerifier(peerId, owner._history);
			_deduplicator = new RequestDeduplicator(peerId);

			owner._session.Gate.Install(_verifier);
			int forgotten = ChecksumAccess.ForgetQueuedFrom(RunManager.Instance.ChecksumTracker, peerId);
			ModLog.Debug($"Forgot {forgotten} queued checksum(s) from {peerId}.");
		}

		public ulong PeerId { get; }

		public uint? Epoch { get; private set; }

		public bool IsAcknowledged { get; private set; }

		private ResyncSession Session => _owner._session;

		public async Task<string?> Execute()
		{
			if (!await Frames.Until(() => IsSafeMoment(PeerId), SafeMomentTimeout))
			{
				return $"no safe moment within {SafeMomentTimeout.TotalSeconds:0}s";
			}

			if (ReplayTap.Usable is not { } live)
			{
				return "the combat replay is not usable";
			}

			CombatReplay replay = ReplayTap.Copy(live);
			_firstChecksumId = replay.nextChecksumId;
			Epoch = Session.NewEpoch();
			Session.Channel.SendTo(PeerId, new CatchUpStart(Epoch.Value, replay, Contributors.CaptureAll()));
			ModLog.Info($"Catch-up {Epoch} sent to {PeerId}: {replay.events.Count} events.");

			Task<CaughtUp> caughtUp = _caughtUp.Task;
			Task finished = await Task.WhenAny(caughtUp, _verifier.Outcome, Task.Delay(CatchUpTimeout));
			if (finished == _verifier.Outcome)
			{
				return _verifier.Outcome.Result ?? "verification ended before the client caught up";
			}

			if (finished != caughtUp)
			{
				return $"not caught up within {CatchUpTimeout.TotalSeconds:0}s";
			}

			_verifier.OnCaughtUp(caughtUp.Result.NextChecksumId, RunManager.Instance.ChecksumTracker.NextId);
			Guard.Forget(ConcludeWhenCombatEnds(), "Catch-up verification");
			return await _verifier.Outcome;
		}

		public void OnAcknowledged(uint epoch, ulong senderId)
		{
			if (senderId != PeerId || epoch != Epoch || IsAcknowledged)
			{
				return;
			}

			IsAcknowledged = true;
			_verifier.Acknowledge(_firstChecksumId);
			Session.Gate.Install(_deduplicator);
		}

		public void OnCaughtUp(CaughtUp caughtUp, ulong senderId)
		{
			if (senderId == PeerId && caughtUp.Epoch == Epoch)
			{
				_caughtUp.TrySetResult(caughtUp);
			}
		}

		public void Close()
		{
			Session.Gate.Remove(_verifier);
			Session.Gate.Remove(_deduplicator);
			_verifier.Conclude();
			_verifier.Dispose();
		}

		private async Task ConcludeWhenCombatEnds()
		{
			await Frames.Until(() => !CombatManager.Instance.IsInProgress || _verifier.Outcome.IsCompleted);
			_verifier.Conclude();
		}
	}
}
