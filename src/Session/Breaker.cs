using MegaCrit.Sts2.Core.Combat;

namespace HostResync.Session;

internal sealed class Breaker(Func<ResyncSettings> settings)
{
	private const int ReloadsPerRoom = 1;

	private readonly Dictionary<ulong, (CombatId Combat, int Count, uint FirstMismatch)> _catchUps = new();
	private (RoomKey Room, int Count) _roomReloads;
	private int _runReloads;

	public bool AllowsCatchUp(ulong peerId, uint mismatchId)
	{
		if (CombatManager.Instance.CurrentCombatId is not { } combat)
		{
			return false;
		}

		if (!_catchUps.TryGetValue(peerId, out var record) || !record.Combat.Equals(combat))
		{
			return settings().CatchUpsPerCombat > 0;
		}

		return record.Count < settings().CatchUpsPerCombat && record.FirstMismatch != mismatchId;
	}

	public void RecordCatchUp(ulong peerId, uint mismatchId)
	{
		CombatId combat = CombatManager.Instance.CurrentCombatId!.Value;
		_catchUps[peerId] = _catchUps.TryGetValue(peerId, out var record) && record.Combat.Equals(combat)
			? record with { Count = record.Count + 1 }
			: (combat, 1, mismatchId);
	}

	public bool AllowsReload() =>
		_runReloads < settings().ReloadsPerRun && (!_roomReloads.Room.Equals(RoomKey.Current) || _roomReloads.Count < ReloadsPerRoom);

	public void RecordReload()
	{
		RoomKey room = RoomKey.Current;
		_roomReloads = _roomReloads.Room.Equals(room) ? (room, _roomReloads.Count + 1) : (room, 1);
		_runReloads++;
	}
}
