using HarmonyLib;
using HostResync.Infrastructure;
using HostResync.Session;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace HostResync.Patches;

[ResyncPatch("Gate.SendMessageToAllHandlers", Feature.Core, CanSkipOriginal = true)]
[HarmonyPatch(typeof(NetMessageBus), nameof(NetMessageBus.SendMessageToAllHandlers))]
[HarmonyPriority(Priority.Low)]
internal static class InboundGatePatch
{
	private static bool Prefix(NetMessageBus __instance, INetMessage message, ulong senderId) =>
		Guard.Run(() => ResyncRuntime.Session?.Gate.Admit(__instance, message, senderId) ?? true, true);
}
