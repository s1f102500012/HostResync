using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace HostResync.Gate;

internal enum Verdict
{
	Pass,
	Consume,
}

internal interface IInboundFilter
{
	Verdict Inspect(INetMessage message, ulong senderId);
}

internal sealed class InboundGate(NetMessageBus bus)
{
	private readonly List<IInboundFilter> _filters = [];
	private bool _redispatching;

	public void Install(IInboundFilter filter)
	{
		if (!_filters.Contains(filter))
		{
			_filters.Add(filter);
		}
	}

	public void Remove(IInboundFilter filter) => _filters.Remove(filter);

	public bool Admit(NetMessageBus target, INetMessage message, ulong senderId)
	{
		if (_filters.Count == 0 || _redispatching || !ReferenceEquals(target, bus))
		{
			return true;
		}

		foreach (IInboundFilter filter in _filters.ToArray())
		{
			if (filter.Inspect(message, senderId) == Verdict.Consume)
			{
				return false;
			}
		}

		return true;
	}

	public void Redispatch(INetMessage message, ulong senderId)
	{
		_redispatching = true;
		try
		{
			bus.SendMessageToAllHandlers(message, senderId);
		}
		finally
		{
			_redispatching = false;
		}
	}
}
