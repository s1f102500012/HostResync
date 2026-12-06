using HarmonyLib;
using HostResync.Divergence;
using HostResync.Infrastructure;
using HostResync.Vanilla;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;

namespace HostResync.Patches;

[ResyncPatch("Divergence.CompareChecksums", Feature.Core, CanSkipOriginal = true)]
[HarmonyPatch(typeof(ChecksumTracker), "CompareChecksums")]
[HarmonyPriority(Priority.Low)]
internal static class CompareChecksumsPatch
{
	private static bool Prefix(object localChecksum, NetChecksumData remoteChecksum, ulong remoteId) => Guard.Run(() =>
	{
		(NetChecksumData local, string context) = ChecksumAccess.Describe(localChecksum);
		return DivergenceRouter.Route(local, context, remoteChecksum, remoteId);
	}, true);
}
