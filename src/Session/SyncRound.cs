using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Runs;

namespace HostResync.Session;

internal readonly record struct SyncRound(int Act, int Floor, int Visited, int RoomsInPoint)
{
	public static SyncRound Current => RunManager.Instance.DebugOnlyGetState() is { } state
		? new SyncRound(state.CurrentActIndex, state.ActFloor, state.VisitedMapCoords.Count, state.CurrentMapPointHistoryEntry?.Rooms.Count ?? 0)
		: default;

	public void Write(PacketWriter writer)
	{
		writer.WriteInt(Act);
		writer.WriteInt(Floor);
		writer.WriteInt(Visited);
		writer.WriteInt(RoomsInPoint);
	}

	public static SyncRound Read(PacketReader reader) => new(reader.ReadInt(), reader.ReadInt(), reader.ReadInt(), reader.ReadInt());
}
