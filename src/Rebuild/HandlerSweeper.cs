using System.Reflection;
using HostResync.Vanilla;
using MegaCrit.Sts2.Core.Multiplayer;

namespace HostResync.Rebuild;

internal static class HandlerSweeper
{
	private static HashSet<(Type Message, Delegate Handler)> _baseline = [];

	public static void TakeBaseline(NetMessageBus bus)
	{
		if (MessageBusAccess.CanEnumerate)
		{
			_baseline = MessageBusAccess.Registered(bus).ToHashSet();
		}
	}

	public static void Sweep(NetMessageBus bus)
	{
		if (!MessageBusAccess.CanEnumerate)
		{
			return;
		}

		Assembly own = typeof(HandlerSweeper).Assembly;
		var leaked = MessageBusAccess.Registered(bus)
			.Where(entry => !_baseline.Contains(entry) && entry.Handler.Method.DeclaringType?.Assembly != own)
			.ToList();

		foreach ((Type message, Delegate handler) in leaked)
		{
			MessageBusAccess.Unregister(bus, message, handler);
			ModLog.Info($"Unregistered leaked {message.Name} handler {handler.Method.DeclaringType?.FullName}.{handler.Method.Name} ({handler.Method.DeclaringType?.Assembly.GetName().Name}).");
		}
	}
}
