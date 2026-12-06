using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace HostResync.Gate;

internal sealed class Fence : IInboundFilter
{
	private readonly HashSet<ulong> _fenced = [];

	public bool IsEmpty => _fenced.Count == 0;

	public IReadOnlyCollection<ulong> Members => _fenced;

	public void Raise(IEnumerable<ulong> peers) => _fenced.UnionWith(peers);

	public void Lift(ulong peerId) => _fenced.Remove(peerId);

	public void Clear() => _fenced.Clear();

	public Verdict Inspect(INetMessage message, ulong senderId)
	{
		if (!message.ShouldBuffer || !_fenced.Contains(senderId))
		{
			return Verdict.Pass;
		}

		ModLog.Debug($"Dropped {message.GetType().Name} from {senderId}: sent before the reload.");
		return Verdict.Consume;
	}
}
