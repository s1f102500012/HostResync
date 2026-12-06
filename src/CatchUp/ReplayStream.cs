using MegaCrit.Sts2.Core.Multiplayer.Replay;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace HostResync.CatchUp;

internal readonly record struct ReplayEntry(CombatReplayEvent? Event, INetMessage? Message, ulong SenderId);

internal sealed class ReplayStream
{
	private readonly Queue<ReplayEntry> _pending = new();
	private readonly HashSet<(ulong PlayerId, uint ChoiceId)> _choices = [];

	public ReplayStream(IEnumerable<CombatReplayEvent> recording)
	{
		foreach (CombatReplayEvent recorded in recording)
		{
			Append(new ReplayEntry(recorded, null, 0));
		}
	}

	public bool IsEmpty => _pending.Count == 0;

	public void Append(ReplayEntry entry)
	{
		_pending.Enqueue(entry);
		if (entry.Event is { eventType: CombatReplayEventType.PlayerChoice, playerId: { } playerId, choiceId: { } choiceId })
		{
			_choices.Add((playerId, choiceId));
		}
	}

	public bool TryPeek(out ReplayEntry entry) => _pending.TryPeek(out entry);

	public void Advance() => _pending.Dequeue();

	public bool Contains(ulong playerId, uint choiceId) => _choices.Contains((playerId, choiceId));
}
