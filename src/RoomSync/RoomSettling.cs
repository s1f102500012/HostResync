using HostResync.Infrastructure;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace HostResync.RoomSync;

internal static class RoomSettling
{
	private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

	public static async Task Settle()
	{
		await PendingEffects.Settle(Timeout);
		await Frames.Next(2);
		if (RunManager.Instance.DebugOnlyGetState()?.CurrentRoom is EventRoom)
		{
			Task options = RunManager.Instance.EventSynchronizer.AwaitPendingOptionTasks();
			if (await Task.WhenAny(options, Task.Delay(Timeout)) != options)
			{
				ModLog.Warn("Event option tasks still pending; syncing without them.");
			}
		}
	}
}
