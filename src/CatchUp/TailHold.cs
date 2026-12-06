using HostResync.Gate;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game;
using MegaCrit.Sts2.Core.Multiplayer.Replay;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace HostResync.CatchUp;

internal sealed class TailHold(ReplayStream stream) : IInboundFilter
{
	private bool _discarding;

	public void Discard() => _discarding = true;

	public Verdict Inspect(INetMessage message, ulong senderId)
	{
		if (!message.ShouldBuffer)
		{
			return Verdict.Pass;
		}

		if (_discarding)
		{
			return Verdict.Consume;
		}

		stream.Append(new ReplayEntry(ToEvent(message, senderId), message, senderId));
		return Verdict.Consume;
	}

	private static CombatReplayEvent? ToEvent(INetMessage message, ulong senderId) => message switch
	{
		ActionEnqueuedMessage action => new CombatReplayEvent
		{
			eventType = CombatReplayEventType.GameAction,
			playerId = action.playerId,
			action = action.action,
		},
		HookActionEnqueuedMessage hook => new CombatReplayEvent
		{
			eventType = CombatReplayEventType.HookAction,
			playerId = hook.ownerId,
			hookId = hook.hookActionId,
			gameActionType = hook.gameActionType,
		},
		ResumeActionAfterPlayerChoiceMessage resume => new CombatReplayEvent
		{
			eventType = CombatReplayEventType.ResumeAction,
			actionId = resume.actionId,
		},
		PlayerChoiceMessage choice => new CombatReplayEvent
		{
			eventType = CombatReplayEventType.PlayerChoice,
			playerId = senderId,
			choiceId = choice.choiceId,
			playerChoiceResult = choice.result,
		},
		_ => null,
	};
}
