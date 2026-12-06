using HostResync.Infrastructure;

namespace HostResync.Session;

internal sealed class OperationQueue
{
	private Task _tail = Task.CompletedTask;

	public bool IsBusy => !_tail.IsCompleted;

	public void Enqueue(Func<Task> operation, string name)
	{
		Task previous = _tail;
		_tail = Chain(previous, operation, name);
		Guard.Forget(_tail, name);
	}

	private static async Task Chain(Task previous, Func<Task> operation, string name)
	{
		try
		{
			await previous;
		}
		catch (Exception)
		{
		}

		ModLog.Debug($"Operation {name} starts.");
		await operation();
	}
}
