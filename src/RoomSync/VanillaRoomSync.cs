using HostResync.Vanilla;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace HostResync.RoomSync;

internal static class VanillaRoomSync
{
	public static void ApplyOwnReports(CombatStateSynchronizer sync, bool isHost)
	{
		RunState state = RoomSyncAccess.RunStateOf(sync);
		RunLobby? lobby = RoomSyncAccess.LobbyOf(sync);
		foreach ((ulong playerId, SerializablePlayer report) in RoomSyncAccess.Reports(sync))
		{
			if (lobby != null && !lobby.PlayerIds.Contains(playerId))
			{
				continue;
			}

			if (state.GetPlayer(playerId) is { } player && !LocalContext.IsMe(player))
			{
				player.SyncWithSerializedPlayer(report);
			}
		}

		if (isHost)
		{
			return;
		}

		if (RoomSyncAccess.HostRng(sync) is { } rng)
		{
			state.Rng.LoadFromSerializable(rng);
		}

		if (RoomSyncAccess.HostSharedRelics(sync) is { } sharedRelics)
		{
			state.SharedRelicGrabBag.LoadFromSerializable(sharedRelics);
		}
	}

	public static void Adopt(Player player, SerializablePlayer view)
	{
		player.SyncWithSerializedPlayer(view);
		player.BaseOrbSlotCount = view.BaseOrbSlotCount;
	}
}
