using HostResync.Compat;
using HostResync.Infrastructure;
using HostResync.Vanilla;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Multiplayer.Replay;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace HostResync.Rebuild;

internal static class RunRebuilder
{
	public static async Task Load(INetGameService net, SerializableRun save, IReadOnlyList<ulong> players, IReadOnlyList<Contribution> contributions)
	{
		(RunState state, LoadRunLobby lobby) = await SetUp(net, save, players, contributions);
		try
		{
			await GameNode.Instance.LoadRun(state, save.PreFinishedRoom);
		}
		finally
		{
			lobby.CleanUp(disconnectSession: false);
		}
	}

	public static async Task EnterRecordedCombat(
		INetGameService net, CombatReplay replay, IReadOnlyList<ulong> players, IReadOnlyList<Contribution> contributions, CancellationToken cancellation)
	{
		(RunState state, LoadRunLobby lobby) = await SetUp(net, replay.serializableRun, players, contributions);
		RunManager run = RunManager.Instance;
		try
		{
			run.CombatStateSynchronizer.IsDisabled = true;
			await PreloadManager.LoadRunAssets(state.Players.Select(player => player.Character));
			await PreloadManager.LoadActAssets(state.Act);
			cancellation.ThrowIfCancellationRequested();
			run.Launch();
			GameNode.Instance.RootSceneContainer.SetCurrentScene(NRun.Create(state));
			await run.GenerateMap();

			run.ActionQueueSet.FastForwardNextActionId(replay.nextActionId);
			run.ActionQueueSynchronizer.FastForwardHookId(replay.nextHookId);
			run.ChecksumTracker.LoadReplayChecksums(null!, replay.nextChecksumId);
			run.PlayerChoiceSynchronizer.FastForwardChoiceIds(replay.choiceIds);
			run.RewardsSetSynchronizer.FastForwardRewardIds(replay.rewardIds);

			await run.LoadIntoLatestMapCoord(AbstractRoom.FromSerializable(replay.serializableRun.PreFinishedRoom, state));
		}
		finally
		{
			run.CombatStateSynchronizer.IsDisabled = false;
			lobby.CleanUp(disconnectSession: false);
		}

		if (run.MapDrawingsToLoad != null)
		{
			NRun.Instance?.GlobalUi.MapScreen.Drawings.LoadDrawings(run.MapDrawingsToLoad);
			run.MapDrawingsToLoad = null;
		}
	}

	private static async Task<(RunState, LoadRunLobby)> SetUp(INetGameService net, SerializableRun save, IReadOnlyList<ulong> players, IReadOnlyList<Contribution> contributions)
	{
		LoadRunLobby lobby = new(net, HeadlessLoadLobbyListener.Instance, save);
		lobby.Players.AddRange(players.Select(id => new LoadRunLobbyPlayer { id = id, isModded = true, isReady = true }));

		Contributors.ApplyAll(contributions);
		RunState state = RunState.FromSerializable(save);
		await RunManager.Instance.SetUpSavedMultiplayer(state, lobby);
		if (net is NetHostGameService host && RunManager.Instance.RunLobby is { } runLobby)
		{
			ReportDeparturesDuringRebuild(host, runLobby);
		}

		GameNode.Instance.RemoteCursorContainer.Initialize(lobby.InputSynchronizer, lobby.PlayerIds);
		return (state, lobby);
	}

	private static void ReportDeparturesDuringRebuild(NetHostGameService host, RunLobby lobby)
	{
		HashSet<ulong> connected = host.ConnectedPeers.Select(peer => peer.peerId).ToHashSet();
		foreach (ulong playerId in lobby.PlayerIds.Where(id => id != host.NetId && !connected.Contains(id)).ToList())
		{
			ModLog.Warn($"Player {playerId} disconnected while the run was being rebuilt; removing them from the lobby.");
			LobbyAccess.ReportDeparture(lobby, playerId);
		}
	}
}
