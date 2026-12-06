using System.Reflection;
using System.Security.Cryptography;
using HarmonyLib;
using HostResync.Infrastructure;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Debug.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Runs;

namespace HostResync.Vanilla;

internal static class VanillaCopyGuard
{
	private sealed record Copy(string Original, string CopiedTo, Func<MethodBase?> Locate, string ExpectedHash);

	private static readonly Copy[] Copies =
	[
		new("CombatStateSynchronizer.WaitForSync", "RoomSync/VanillaRoomSync, RoomSyncAccess.EndRound",
			() => AsyncBody(typeof(CombatStateSynchronizer), nameof(CombatStateSynchronizer.WaitForSync)), "0F6AE998CC32FA8A"),
		new("NMultiplayerTest.RunReplay", "CatchUp/ReplayFeeder, Rebuild/RunRebuilder.EnterRecordedCombat",
			() => AsyncBody(typeof(NMultiplayerTest), "RunReplay"), "8230FD8FB18DD3C1"),
		new("NMultiplayerLoadGameScreen.StartRun", "Rebuild/RunRebuilder",
			() => AsyncBody(typeof(NMultiplayerLoadGameScreen), "StartRun"), "1F57808CE4C24D40"),
		new("RunManager.CleanUp", "Rebuild/RunTeardown",
			() => AccessTools.Method(typeof(RunManager), nameof(RunManager.CleanUp)), "EF6047CD79BEA492"),
	];

	public static void Check()
	{
		int unchanged = 0;
		foreach (Copy copy in Copies)
		{
			string? hash = Guard.Run(() => copy.Locate() is { } method ? Fingerprint(method) : null, null);
			if (hash == copy.ExpectedHash)
			{
				unchanged++;
				continue;
			}

			ModLog.Warn($"[VanillaCopyGuard] DRIFT {copy.Original} (copied in {copy.CopiedTo}): IL {hash ?? "not found"}, expected {copy.ExpectedHash}. Review the copy against the new version.");
		}

		ModLog.Info($"[VanillaCopyGuard] {unchanged}/{Copies.Length} copied vanilla methods unchanged.");
	}

	private static MethodBase? AsyncBody(Type owner, string name) =>
		AccessTools.Method(owner, name) is { } method ? AccessTools.AsyncMoveNext(method) ?? method : null;

	private static string? Fingerprint(MethodBase method) =>
		method.GetMethodBody()?.GetILAsByteArray() is { } il ? Convert.ToHexString(SHA256.HashData(il))[..16] : null;
}
