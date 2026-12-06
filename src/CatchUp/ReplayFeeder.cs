using HostResync.Gate;
using HostResync.Infrastructure;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Multiplayer.Replay;
using MegaCrit.Sts2.Core.Runs;

namespace HostResync.CatchUp;

internal sealed class ReplayFeeder(ReplayStream stream, InboundGate gate)
{
	private const int IdleFramesToSettle = 2;

	public async Task Run(CancellationToken cancellation)
	{
		int idleFrames = 0;
		while (idleFrames < IdleFramesToSettle)
		{
			cancellation.ThrowIfCancellationRequested();
			if (stream.TryPeek(out ReplayEntry entry))
			{
				idleFrames = 0;
				await Feed(entry, cancellation);
				stream.Advance();
				continue;
			}

			idleFrames = IsIdle ? idleFrames + 1 : 0;
			await Frames.Next();
		}
	}

	private static bool IsIdle =>
		!RunManager.Instance.ActionExecutor.IsRunning
		&& !CombatManager.Instance.EndingPlayerTurnPhaseOne
		&& !CombatManager.Instance.EndingPlayerTurnPhaseTwo
		&& CombatManager.Instance.DebugOnlyGetState()?.CurrentSide != CombatSide.Enemy;

	private async Task Feed(ReplayEntry entry, CancellationToken cancellation)
	{
		if (entry.Event is { } replayEvent && CombatManager.Instance.IsInProgress)
		{
			await FeedEvent(replayEvent, cancellation);
		}
		else if (entry.Message is { } message)
		{
			gate.Redispatch(message, entry.SenderId);
		}
		else
		{
			ModLog.Warn($"Skipped recorded {entry.Event?.eventType} after combat ended.");
		}
	}

	private static async Task FeedEvent(CombatReplayEvent replayEvent, CancellationToken cancellation)
	{
		RunManager run = RunManager.Instance;
		RunState state = run.DebugOnlyGetState()!;
		switch (replayEvent.eventType)
		{
			case CombatReplayEventType.GameAction:
				await WaitWhile(() => CombatManager.Instance.EndingPlayerTurnPhaseOne || CombatManager.Instance.EndingPlayerTurnPhaseTwo, cancellation);
				Player owner = state.GetPlayer(replayEvent.playerId!.Value)!;
				GameAction action = replayEvent.action!.ToGameAction(owner);
				if (action.ActionType == GameActionType.CombatPlayPhaseOnly)
				{
					await WaitWhile(() => CombatManager.Instance.DebugOnlyGetState()?.CurrentSide == CombatSide.Enemy, cancellation);
				}

				run.ActionQueueSet.EnqueueWithoutSynchronizing(action);
				if (action is EndPlayerTurnAction or ReadyToBeginEnemyTurnAction)
				{
					await run.ActionExecutor.FinishedExecutingActions().WaitAsync(cancellation);
				}

				break;
			case CombatReplayEventType.HookAction:
				run.ActionQueueSet.EnqueueWithoutSynchronizing(
					run.ActionQueueSynchronizer.GetHookActionForId(replayEvent.hookId!.Value, replayEvent.playerId!.Value, replayEvent.gameActionType!.Value));
				break;
			case CombatReplayEventType.ResumeAction:
				run.ActionQueueSet.ResumeActionWithoutSynchronizing(replayEvent.actionId!.Value);
				break;
			case CombatReplayEventType.PlayerChoice:
				run.PlayerChoiceSynchronizer.ReceiveReplayChoice(
					state.GetPlayer(replayEvent.playerId!.Value)!, replayEvent.choiceId!.Value, replayEvent.playerChoiceResult!.Value);
				break;
			default:
				throw new InvalidOperationException($"Unknown replay event type {replayEvent.eventType}.");
		}
	}

	private static async Task WaitWhile(Func<bool> condition, CancellationToken cancellation)
	{
		while (condition() && CombatManager.Instance.IsInProgress)
		{
			cancellation.ThrowIfCancellationRequested();
			await Frames.Next();
		}
	}
}
