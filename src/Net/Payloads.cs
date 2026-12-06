using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Replay;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;
using HostResync.Compat;
using HostResync.Session;

namespace HostResync.Net;

internal interface IResyncPayload
{
	PacketKind Kind { get; }

	void Write(PacketWriter writer);
}

internal sealed record Hello(string ModVersion) : IResyncPayload
{
	public PacketKind Kind => PacketKind.Hello;

	public void Write(PacketWriter writer) => writer.WriteString(ModVersion);

	public static Hello Read(PacketReader reader) => new(reader.ReadString());
}

internal sealed record Welcome(ResyncSettings Settings) : IResyncPayload
{
	public PacketKind Kind => PacketKind.Welcome;

	public void Write(PacketWriter writer) => Settings.Write(writer);

	public static Welcome Read(PacketReader reader) => new(ResyncSettings.Read(reader));
}

internal sealed record RoomSnapshot(SyncRound Round, List<SerializablePlayer> Players, SerializableRunRngSet Rng, SerializableRelicGrabBag SharedRelics) : IResyncPayload
{
	public PacketKind Kind => PacketKind.RoomSnapshot;

	public void Write(PacketWriter writer)
	{
		Round.Write(writer);
		writer.WriteList(Players);
		writer.Write(Rng);
		writer.Write(SharedRelics);
	}

	public static RoomSnapshot Read(PacketReader reader) =>
		new(SyncRound.Read(reader), reader.ReadList<SerializablePlayer>(), reader.Read<SerializableRunRngSet>(), reader.Read<SerializableRelicGrabBag>());
}

internal sealed record RoomSyncSkipped(SyncRound Round) : IResyncPayload
{
	public PacketKind Kind => PacketKind.RoomSyncSkipped;

	public void Write(PacketWriter writer) => Round.Write(writer);

	public static RoomSyncSkipped Read(PacketReader reader) => new(SyncRound.Read(reader));
}

internal sealed record RoomReport(SerializablePlayer Self) : IResyncPayload
{
	public PacketKind Kind => PacketKind.RoomReport;

	public void Write(PacketWriter writer) => writer.Write(Self);

	public static RoomReport Read(PacketReader reader) => new(reader.Read<SerializablePlayer>());
}

internal sealed record CatchUpStart(uint Epoch, CombatReplay Replay, IReadOnlyList<Contribution> Contributions) : IResyncPayload
{
	public PacketKind Kind => PacketKind.CatchUpStart;

	public void Write(PacketWriter writer)
	{
		writer.WriteUInt(Epoch);
		writer.Write(Replay);
		Contribution.WriteAll(writer, Contributions);
	}

	public static CatchUpStart Read(PacketReader reader) => new(reader.ReadUInt(), reader.Read<CombatReplay>(), Contribution.ReadAll(reader));
}

internal sealed record EpochAck(uint Epoch) : IResyncPayload
{
	public PacketKind Kind => PacketKind.EpochAck;

	public void Write(PacketWriter writer) => writer.WriteUInt(Epoch);

	public static EpochAck Read(PacketReader reader) => new(reader.ReadUInt());
}

internal sealed record EchoChoice(uint Epoch, uint ChoiceId, NetPlayerChoiceResult Result) : IResyncPayload
{
	public PacketKind Kind => PacketKind.EchoChoice;

	public void Write(PacketWriter writer)
	{
		writer.WriteUInt(Epoch);
		writer.WriteUInt(ChoiceId);
		writer.Write(Result);
	}

	public static EchoChoice Read(PacketReader reader) => new(reader.ReadUInt(), reader.ReadUInt(), reader.Read<NetPlayerChoiceResult>());
}

internal sealed record CatchUpAbort(uint Epoch) : IResyncPayload
{
	public PacketKind Kind => PacketKind.CatchUpAbort;

	public void Write(PacketWriter writer) => writer.WriteUInt(Epoch);

	public static CatchUpAbort Read(PacketReader reader) => new(reader.ReadUInt());
}

internal sealed record CaughtUp(uint Epoch, uint NextChecksumId) : IResyncPayload
{
	public PacketKind Kind => PacketKind.CaughtUp;

	public void Write(PacketWriter writer)
	{
		writer.WriteUInt(Epoch);
		writer.WriteUInt(NextChecksumId);
	}

	public static CaughtUp Read(PacketReader reader) => new(reader.ReadUInt(), reader.ReadUInt());
}

internal sealed record ReloadStart(uint Epoch, SerializableRun Save, List<ulong> Players, IReadOnlyList<Contribution> Contributions) : IResyncPayload
{
	public PacketKind Kind => PacketKind.ReloadStart;

	public void Write(PacketWriter writer)
	{
		writer.WriteUInt(Epoch);
		writer.Write(Save);
		writer.WriteInt(Players.Count);
		foreach (ulong player in Players)
		{
			writer.WriteULong(player);
		}

		Contribution.WriteAll(writer, Contributions);
	}

	public static ReloadStart Read(PacketReader reader)
	{
		uint epoch = reader.ReadUInt();
		SerializableRun save = reader.Read<SerializableRun>();
		int count = reader.ReadInt();
		List<ulong> players = new(count);
		for (int i = 0; i < count; i++)
		{
			players.Add(reader.ReadULong());
		}

		return new ReloadStart(epoch, save, players, Contribution.ReadAll(reader));
	}
}

internal sealed record FenceLifted(uint Epoch, ulong PeerId) : IResyncPayload
{
	public PacketKind Kind => PacketKind.FenceLifted;

	public void Write(PacketWriter writer)
	{
		writer.WriteUInt(Epoch);
		writer.WriteULong(PeerId);
	}

	public static FenceLifted Read(PacketReader reader) => new(reader.ReadUInt(), reader.ReadULong());
}

internal sealed record Degraded(string Reason) : IResyncPayload
{
	public PacketKind Kind => PacketKind.Degraded;

	public void Write(PacketWriter writer) => writer.WriteString(Reason);

	public static Degraded Read(PacketReader reader) => new(reader.ReadString());
}
