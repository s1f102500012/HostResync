using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;

namespace HostResync.Rebuild;

internal sealed class HeadlessLoadLobbyListener : ILoadRunLobbyListener
{
	public static HeadlessLoadLobbyListener Instance { get; } = new();

	public void PlayerConnected(LoadRunLobbyPlayer player)
	{
	}

	public void RemotePlayerDisconnected(ulong playerId)
	{
	}

	public Task<bool> ShouldAllowRunToBegin() => Task.FromResult(true);

	public void BeginRun()
	{
	}

	public void PlayerReadyChanged(ulong playerId)
	{
	}

	public void LocalPlayerDisconnected(NetErrorInfo info)
	{
	}
}
