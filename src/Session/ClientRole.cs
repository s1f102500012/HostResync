using HostResync.CatchUp;
using HostResync.Reload;
using HostResync.RoomSync;

namespace HostResync.Session;

internal sealed class ClientRole : IDisposable
{
	public ClientRole(ResyncSession session)
	{
		RoomSync = new ClientRoomSync(session);
		CatchUp = new ClientCatchUp(session);
		Reload = new ClientReload(session);
	}

	public ClientRoomSync RoomSync { get; }

	public ClientCatchUp CatchUp { get; }

	public ClientReload Reload { get; }

	public void OnRunInitialized() => CatchUp.OnRunInitialized();

	public void Dispose() => CatchUp.Dispose();
}
