using Godot;
using MegaCrit.Sts2.Core.Nodes;

namespace HostResync.Infrastructure;

internal static class Frames
{
	private static SceneTree Tree => NGame.Instance?.GetTree() ?? (SceneTree)Engine.GetMainLoop();

	public static async Task Next() => await Tree.ToSignal(Tree, SceneTree.SignalName.ProcessFrame);

	public static async Task Next(int count)
	{
		for (int i = 0; i < count; i++)
		{
			await Next();
		}
	}

	public static async Task Until(Func<bool> condition)
	{
		while (!condition())
		{
			await Next();
		}
	}

	public static async Task Until(Func<bool> condition, CancellationToken cancellation)
	{
		while (!condition())
		{
			cancellation.ThrowIfCancellationRequested();
			await Next();
		}
	}

	public static async Task<bool> Until(Func<bool> condition, TimeSpan timeout)
	{
		DateTime deadline = DateTime.UtcNow + timeout;
		while (!condition())
		{
			if (DateTime.UtcNow >= deadline)
			{
				return false;
			}

			await Next();
		}

		return true;
	}
}
