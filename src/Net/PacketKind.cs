namespace HostResync.Net;

internal enum PacketKind : byte
{
	Hello = 1,
	Welcome = 2,
	RoomSnapshot = 3,
	RoomReport = 4,
	CatchUpStart = 5,
	EpochAck = 6,
	EchoChoice = 7,
	CatchUpAbort = 8,
	CaughtUp = 9,
	ReloadStart = 10,
	FenceLifted = 11,
	Degraded = 12,
	RoomSyncSkipped = 13,
}
