using HostResync.Gate;
using HostResync.Infrastructure;
using HostResync.Net;
using HostResync.RoomSync;
using HostResync.Ui;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace HostResync.Session;

internal sealed class ResyncSession : IDisposable
{
	private readonly HashSet<ulong> _welcomedPeers = [];
	private uint _epoch;

	public ResyncSession(INetGameService net, NetMessageBus bus, ResyncSettings localSettings)
	{
		Net = net;
		Settings = IsHost ? localSettings.LimitedToAvailableFeatures() : localSettings;
		Gate = new InboundGate(bus);
		Channel = new ResyncChannel(net);
		Breaker = new Breaker(() => Settings);

		Channel.On<Hello>(OnHello);
		Channel.On<Welcome>(OnWelcome);
		Channel.On<Degraded>((degraded, _) => Degrade(degraded.Reason));
		Channel.IncompatiblePeer += (peerId, _) => _welcomedPeers.Remove(peerId);
		Net.Disconnected += OnDisconnected;

		if (IsHost)
		{
			Host = new HostRole(this);
		}
		else
		{
			Client = new ClientRole(this);
		}
	}

	public INetGameService Net { get; }

	public bool IsHost => Net.Type == NetGameType.Host;

	public ResyncSettings Settings { get; private set; }

	public SessionMode Mode { get; private set; } = SessionMode.Live;

	public InboundGate Gate { get; }

	public ResyncChannel Channel { get; }

	public Breaker Breaker { get; }

	public OperationQueue Operations { get; } = new();

	public HostRole? Host { get; }

	public ClientRole? Client { get; }

	public IRoomSync RoomSync => Host?.RoomSync ?? (IRoomSync)Client!.RoomSync;

	public IReadOnlyCollection<ulong> WelcomedPeers => _welcomedPeers;

	public bool IsWelcomed { get; private set; }

	public bool IsActive => Mode != SessionMode.Degraded && (IsHost ? EveryPeerWelcomed : IsWelcomed);

	private bool EveryPeerWelcomed =>
		RunManager.Instance.RunLobby is { } lobby && lobby.PlayerIds.Where(id => id != Net.NetId).All(_welcomedPeers.Contains);

	public bool Allows(Feature feature) => IsActive && Features.IsAvailable(feature) && feature switch
	{
		Feature.RoomSync => Settings.RoomSync,
		Feature.CatchUp => Settings.CatchUp,
		Feature.Reload => Settings.Reload,
		_ => true,
	};

	public uint NewEpoch() => ++_epoch;

	public void EnterMode(SessionMode mode)
	{
		if (Mode == SessionMode.Degraded || Mode == mode)
		{
			return;
		}

		ModLog.Info($"Session mode {Mode} -> {mode}.");
		Mode = mode;
	}

	public void LeaveMode(SessionMode mode)
	{
		if (Mode == mode)
		{
			EnterMode(SessionMode.Live);
		}
	}

	public void OnRunInitialized()
	{
		Host?.OnRunInitialized();
		Client?.OnRunInitialized();
		if (IsHost || !IsWelcomed)
		{
			Channel.Send(new Hello(ModInfo.Version));
		}
	}

	public void Degrade(string reason)
	{
		if (Mode == SessionMode.Degraded)
		{
			return;
		}

		ModLog.Warn($"Automatic resync is off for the rest of this run: {reason}");
		Mode = SessionMode.Degraded;
		Notice.Show(IsHost ? Texts.DegradedHost : Texts.DegradedClient, Settings.Notices);
		if (IsHost)
		{
			Channel.Send(new Degraded(reason));
		}
	}

	public void Dispose()
	{
		Net.Disconnected -= OnDisconnected;
		Host?.Dispose();
		Client?.Dispose();
		Channel.Dispose();
	}

	private void OnHello(Hello hello, ulong senderId)
	{
		if (!IsHost)
		{
			if (!IsWelcomed)
			{
				Channel.Send(new Hello(ModInfo.Version));
			}

			return;
		}

		if (hello.ModVersion != ModInfo.Version)
		{
			ModLog.Warn($"Peer {senderId} runs {ModInfo.Id} {hello.ModVersion}, the host runs {ModInfo.Version}; automatic resync stays off.");
			_welcomedPeers.Remove(senderId);
			return;
		}

		_welcomedPeers.Add(senderId);
		Channel.SendTo(senderId, new Welcome(Settings));
	}

	private void OnWelcome(Welcome welcome, ulong _)
	{
		Settings = welcome.Settings;
		IsWelcomed = true;
		ModLog.Info($"Joined the host's resync session: {Settings}.");
	}

	private void OnDisconnected(NetErrorInfo _) => ResyncRuntime.End(this);
}
