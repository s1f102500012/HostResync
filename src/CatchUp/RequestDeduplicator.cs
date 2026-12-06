using HostResync.Gate;
using HostResync.Vanilla;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game;
using MegaCrit.Sts2.Core.Multiplayer.Replay;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Runs;

namespace HostResync.CatchUp;

internal sealed class RequestDeduplicator(ulong peerId) : IInboundFilter
{
	private readonly Dictionary<(CombatReplayEventType Kind, uint Key), int> _resent = new();

	public Verdict Inspect(INetMessage message, ulong senderId)
	{
		if (senderId != peerId || Identify(message) is not { } request)
		{
			return Verdict.Pass;
		}

		int copy = _resent[request] = _resent.GetValueOrDefault(request) + 1;
		if (copy > Recorded(request))
		{
			return Verdict.Pass;
		}

		ModLog.Debug($"Dropped replayed {message.GetType().Name} #{copy} (key {request.Key}) from {peerId}; the host already executed it.");
		return Verdict.Consume;
	}

	private static (CombatReplayEventType Kind, uint Key)? Identify(INetMessage message) => message switch
	{
		RequestEnqueueActionMessage { action: NetReadyToBeginEnemyTurnAction } => (CombatReplayEventType.GameAction, 0u),
		RequestEnqueueHookActionMessage hook => (CombatReplayEventType.HookAction, hook.hookActionId),
		RequestResumeActionAfterPlayerChoiceMessage resume => (CombatReplayEventType.ResumeAction, resume.actionId),
		_ => null,
	};

	private int Recorded((CombatReplayEventType Kind, uint Key) request)
	{
		if (ReplayWriterAccess.CurrentReplay(RunManager.Instance.CombatReplayWriter) is not { } replay)
		{
			return 0;
		}

		return replay.events.Count(e => e.eventType == request.Kind && request.Kind switch
		{
			CombatReplayEventType.GameAction => e.playerId == peerId && e.action is NetReadyToBeginEnemyTurnAction,
			CombatReplayEventType.HookAction => e.playerId == peerId && e.hookId == request.Key,
			CombatReplayEventType.ResumeAction => e.actionId == request.Key,
			_ => false,
		});
	}
}
