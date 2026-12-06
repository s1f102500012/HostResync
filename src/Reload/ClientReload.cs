using HostResync.Compat;
using HostResync.Gate;
using HostResync.Net;
using HostResync.Rebuild;
using HostResync.Session;
using HostResync.Ui;

namespace HostResync.Reload;

internal sealed class ClientReload
{
	private readonly ResyncSession _session;
	private readonly Fence _fence = new();
	private uint? _epoch;

	public ClientReload(ResyncSession session)
	{
		_session = session;
		_session.Channel.On<ReloadStart>(OnReloadStart);
		_session.Channel.On<FenceLifted>(OnFenceLifted);
	}

	private void OnReloadStart(ReloadStart start, ulong hostId)
	{
		FreezeOverlay? inherited = _session.Client!.CatchUp.YieldToReload();
		_epoch = start.Epoch;
		_fence.Clear();
		_fence.Raise(start.Players.Where(id => id != _session.Net.NetId && id != hostId));
		_session.Gate.Install(_fence);
		_session.Net.SetBufferMessages(true);
		_session.EnterMode(SessionMode.Reloading);
		FreezeOverlay overlay = inherited?.Retitle(Texts.Reloading, centered: true) ?? FreezeOverlay.Capture(Texts.Reloading, centered: true);
		_session.Operations.Enqueue(() => Run(start, overlay), $"Reload {start.Epoch}");
	}

	private async Task Run(ReloadStart start, FreezeOverlay overlay)
	{
		Contributors.BeforeReload();
		NetPump? pump = null;
		try
		{
			pump = await RunTeardown.Run(_session.Net);
			_session.Channel.Send(new EpochAck(start.Epoch));
			await RunRebuilder.Load(_session.Net, start.Save, start.Players, start.Contributions);
			Contributors.AfterReload();
			Notice.Show(Texts.Reloaded, _session.Settings.Notices);
			ModLog.Info($"Reload {start.Epoch} complete.");
		}
		catch (Exception ex)
		{
			ModLog.Error($"Reload {start.Epoch} failed: {ex}");
			await RunRecovery.Abandon(_session, $"reload failed: {ex.Message}");
		}
		finally
		{
			pump?.Dispose();
			overlay.Release();
			_session.LeaveMode(SessionMode.Reloading);
		}
	}

	private void OnFenceLifted(FenceLifted lifted, ulong _)
	{
		if (lifted.Epoch != _epoch)
		{
			return;
		}

		_fence.Lift(lifted.PeerId);
		if (_fence.IsEmpty)
		{
			_session.Gate.Remove(_fence);
		}
	}
}
