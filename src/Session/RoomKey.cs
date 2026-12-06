using MegaCrit.Sts2.Core.Runs;

namespace HostResync.Session;

internal readonly record struct RoomKey(int Act, int Floor, int Visited)
{
	public static RoomKey Current => RunManager.Instance.DebugOnlyGetState() is { } state
		? new RoomKey(state.CurrentActIndex, state.ActFloor, state.VisitedMapCoords.Count)
		: default;
}
