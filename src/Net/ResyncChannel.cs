using HostResync.Infrastructure;
using MegaCrit.Sts2.Core.Multiplayer.Game;

namespace HostResync.Net;

internal sealed class ResyncChannel : IDisposable
{
	private readonly INetGameService _net;
	private readonly Dictionary<Type, List<Action<IResyncPayload, ulong>>> _routes = new();

	public ResyncChannel(INetGameService net)
	{
		_net = net;
		_net.RegisterMessageHandler<ResyncPacket>(OnPacket);
	}

	public event Action<ulong, byte>? IncompatiblePeer;

	public void On<T>(Action<T, ulong> handler) where T : IResyncPayload
	{
		if (!_routes.TryGetValue(typeof(T), out var handlers))
		{
			_routes[typeof(T)] = handlers = [];
		}

		handlers.Add((payload, sender) => handler((T)payload, sender));
	}

	public void Send(IResyncPayload payload) => Guard.Run(() => _net.SendMessage(new ResyncPacket(payload)), $"Send {payload.Kind}");

	public void SendTo(ulong peerId, IResyncPayload payload) => Guard.Run(() => _net.SendMessage(new ResyncPacket(payload), peerId), $"Send {payload.Kind} to {peerId}");

	public void Dispose() => Guard.Run(() => _net.UnregisterMessageHandler<ResyncPacket>(OnPacket));

	private void OnPacket(ResyncPacket packet, ulong senderId)
	{
		if (packet.Payload is not { } payload)
		{
			ModLog.Warn($"Peer {senderId} speaks resync protocol {packet.SenderProtocol}; ours is {ResyncPacket.ProtocolVersion}.");
			IncompatiblePeer?.Invoke(senderId, packet.SenderProtocol);
			return;
		}

		if (_routes.TryGetValue(payload.GetType(), out var handlers))
		{
			foreach (Action<IResyncPayload, ulong> handler in handlers)
			{
				Guard.Run(() => handler(payload, senderId), $"Handle {payload.Kind} from {senderId}");
			}
		}
		else
		{
			ModLog.Debug($"No route for {payload.Kind} from {senderId} in this role.");
		}
	}
}
