using MegaCrit.Sts2.Core.Nodes;

namespace HostResync.Infrastructure;

internal static class GameNode
{
	public static NGame Instance => NGame.Instance ?? throw new InvalidOperationException("NGame is not ready.");
}
