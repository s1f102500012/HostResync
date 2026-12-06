using Godot;
using HostResync.Infrastructure;
using HostResync.Ui;
using HostResync.Vanilla;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace HostResync.Rebuild;

internal static class RunTeardown
{
	public static bool IsInProgress { get; private set; }

	public static async Task<NetPump> Run(INetGameService net)
	{
		NetPump pump = new(net);
		await AwaitPendingSave();

		RunManager run = RunManager.Instance;
		IDisposable?[] leftBehind = [run.EventSynchronizer, run.MerchantSynchronizer, run.OneOffSynchronizer, run.CombatStateSynchronizer];

		IsInProgress = true;
		try
		{
			using (NoDisconnectScope.Open())
			{
				run.CleanUp(graceful: true);
			}

			foreach (IDisposable? synchronizer in leftBehind)
			{
				Guard.Run(() => synchronizer?.Dispose(), $"Dispose {synchronizer?.GetType().Name}");
			}
		}
		finally
		{
			IsInProgress = false;
		}

		GameNode.Instance.RootSceneContainer.SetCurrentScene(new Control { Name = "HostResyncTransition" });
		await Frames.Next();

		if (MessageBusAccess.BusOf(net) is { } bus)
		{
			HandlerSweeper.Sweep(bus);
		}

		net.SetBufferMessages(true);
		return pump;
	}

	private static async Task AwaitPendingSave()
	{
		if (SaveManager.Instance.CurrentRunSaveTask is { } save)
		{
			try
			{
				await save;
			}
			catch (Exception ex)
			{
				ModLog.Warn($"The pending save failed before the teardown: {ex.Message}");
			}
		}
	}
}
