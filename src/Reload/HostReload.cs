using HostResync.CatchUp;
using HostResync.Compat;
using HostResync.Gate;
using HostResync.Infrastructure;
using HostResync.Net;
using HostResync.Rebuild;
using HostResync.Session;
using HostResync.Ui;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace HostResync.Reload;

internal sealed class HostReload
{
	private static readonly TimeSpan RoomChangeTimeout = TimeSpan.FromSeconds(10);
	private static readonly TimeSpan AcknowledgeTimeout = TimeSpan.FromSeconds(15);

	private readonly ResyncSession _session;
	private readonly Fence _fence = new();
	private uint? _epoch;

	public HostReload(ResyncSession session)
	{
		_session = session;
		_session.Channel.On<EpochAck>(OnAcknowledged);
	}

	public bool IsBusy { get; private set; }

	public void Request(string reason)
	{
		if (IsBusy)
		{
			return;
		}

		if (!_session.Allows(Feature.Reload) || !_session.Breaker.AllowsReload())
		{
			_session.Degrade($"{reason}; no reload left (or reload is off)");
			return;
		}

		IsBusy = true;
		ModLog.Warn($"Reloading every player: {reason}.");
		_session.Operations.Enqueue(async () =>
		{
			try
			{
				await Run();
			}
			finally
			{
				IsBusy = false;
			}
		}, "Reload");
	}

	private async Task Run()
	{
		if (!await Frames.Until(() => !RunManager.Instance.IsChangingRooms, RoomChangeTimeout))
		{
			_session.Degrade("the room change before a reload never finished");
			return;
		}

		SerializableRun? save = ReplayTap.Usable?.serializableRun ?? await HostSaveCache.Latest();
		if (save == null)
		{
			_session.Degrade("no save to reload from yet");
			return;
		}

		List<ulong> players = RunManager.Instance.RunLobby?.PlayerIds.ToList() ?? [];
		uint epoch = _session.NewEpoch();
		_epoch = epoch;
		_session.Breaker.RecordReload();
		_session.EnterMode(SessionMode.Reloading);
		IReadOnlyList<Contribution> contributions = Contributors.CaptureAll();
		Contributors.BeforeReload();

		_fence.Raise(players.Where(id => id != _session.Net.NetId));
		_session.Gate.Install(_fence);
		FreezeOverlay overlay = FreezeOverlay.Capture(Texts.Reloading, centered: true);
		NetPump? pump = null;
		try
		{
			pump = await RunTeardown.Run(_session.Net);

			_session.Channel.Send(new ReloadStart(epoch, save, players, contributions));
			Guard.Forget(DropSilentPeers(epoch), "Reload acknowledgements");

			await RunRebuilder.Load(_session.Net, save, players, contributions);
			Contributors.AfterReload();
			Notice.Show(Texts.Reloaded, _session.Settings.Notices);
			ModLog.Info($"Reload {epoch} complete.");
		}
		catch (Exception ex)
		{
			ModLog.Error($"Reload {epoch} failed: {ex}");
			await RunRecovery.Abandon(_session, $"reload failed: {ex.Message}");
		}
		finally
		{
			pump?.Dispose();
			overlay.Release();
			_session.LeaveMode(SessionMode.Reloading);
		}
	}

	private void OnAcknowledged(EpochAck ack, ulong senderId)
	{
		if (ack.Epoch != _epoch || _fence.IsEmpty)
		{
			return;
		}

		_fence.Lift(senderId);
		_session.Channel.Send(new FenceLifted(ack.Epoch, senderId));
		if (_fence.IsEmpty)
		{
			_session.Gate.Remove(_fence);
		}
	}

	private async Task DropSilentPeers(uint epoch)
	{
		await Task.Delay(AcknowledgeTimeout);
		if (_epoch != epoch || _fence.IsEmpty || _session.Net is not NetHostGameService host)
		{
			return;
		}

		foreach (ulong peerId in _fence.Members.ToList())
		{
			if (host.ConnectedPeers.Any(peer => peer.peerId == peerId))
			{
				ModLog.Warn($"Player {peerId} did not acknowledge reload {epoch}; disconnecting them.");
				host.DisconnectClient(peerId, NetError.Timeout);
			}

			_fence.Lift(peerId);
			_session.Channel.Send(new FenceLifted(epoch, peerId));
		}

		_session.Gate.Remove(_fence);
	}
}
