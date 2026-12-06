using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;

namespace HostResync.Net;

public sealed class ResyncPacket : INetMessage, IPacketSerializable
{
	public const byte ProtocolVersion = 1;

	public ResyncPacket()
	{
	}

	internal ResyncPacket(IResyncPayload payload) => Payload = payload;

	public bool ShouldBroadcast => false;

	public bool ShouldBuffer => false;

	public NetTransferMode Mode => NetTransferMode.Reliable;

	public LogLevel LogLevel => LogLevel.Debug;

	internal IResyncPayload? Payload { get; private set; }

	internal byte SenderProtocol { get; private set; } = ProtocolVersion;

	public void Serialize(PacketWriter writer)
	{
		IResyncPayload payload = Payload ?? throw new InvalidOperationException("A ResyncPacket was sent without a payload.");
		writer.WriteByte(ProtocolVersion);
		writer.WriteByte((byte)payload.Kind);
		payload.Write(writer);
	}

	public void Deserialize(PacketReader reader)
	{
		SenderProtocol = reader.ReadByte();
		if (SenderProtocol != ProtocolVersion)
		{
			return;
		}

		PacketKind kind = (PacketKind)reader.ReadByte();
		Payload = kind switch
		{
			PacketKind.Hello => Hello.Read(reader),
			PacketKind.Welcome => Welcome.Read(reader),
			PacketKind.RoomSnapshot => RoomSnapshot.Read(reader),
			PacketKind.RoomReport => RoomReport.Read(reader),
			PacketKind.CatchUpStart => CatchUpStart.Read(reader),
			PacketKind.EpochAck => EpochAck.Read(reader),
			PacketKind.EchoChoice => EchoChoice.Read(reader),
			PacketKind.CatchUpAbort => CatchUpAbort.Read(reader),
			PacketKind.CaughtUp => CaughtUp.Read(reader),
			PacketKind.ReloadStart => ReloadStart.Read(reader),
			PacketKind.FenceLifted => FenceLifted.Read(reader),
			PacketKind.Degraded => Degraded.Read(reader),
			PacketKind.RoomSyncSkipped => RoomSyncSkipped.Read(reader),
			_ => null,
		};
	}

	public override string ToString() => $"ResyncPacket({Payload?.Kind.ToString() ?? $"protocol {SenderProtocol}"})";
}
