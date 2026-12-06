namespace HostResync.RoomSync;

internal static class PendingEffects
{
	private static readonly AsyncLocal<bool> Capturing = new();
	private static readonly HashSet<Task> Pending = [];
	private static readonly Lock Gate = new();

	public static bool BeginCapture()
	{
		bool previous = Capturing.Value;
		Capturing.Value = true;
		return previous;
	}

	public static void EndCapture(bool previous) => Capturing.Value = previous;

	public static void Observe(Task task)
	{
		if (!Capturing.Value || task.IsCompleted)
		{
			return;
		}

		lock (Gate)
		{
			Pending.Add(task);
		}

		task.ContinueWith(Forget, TaskContinuationOptions.ExecuteSynchronously);
	}

	public static async Task<bool> Settle(TimeSpan timeout)
	{
		DateTime deadline = DateTime.UtcNow + timeout;
		while (Snapshot() is { Length: > 0 } pending)
		{
			TimeSpan remaining = deadline - DateTime.UtcNow;
			if (remaining <= TimeSpan.Zero)
			{
				ModLog.Warn($"{pending.Length} out-of-combat effect(s) still pending after {timeout.TotalSeconds:0}s; syncing without them.");
				return false;
			}

			await Task.WhenAny(Task.WhenAll(pending), Task.Delay(remaining));
		}

		return true;
	}

	private static Task[] Snapshot()
	{
		lock (Gate)
		{
			return Pending.ToArray();
		}
	}

	private static void Forget(Task task)
	{
		lock (Gate)
		{
			Pending.Remove(task);
		}
	}
}
