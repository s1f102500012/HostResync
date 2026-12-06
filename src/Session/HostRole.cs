using HostResync.CatchUp;
using HostResync.Reload;
using HostResync.RoomSync;

namespace HostResync.Session;

internal sealed class HostRole : IDisposable
{
	public HostRole(ResyncSession session)
	{
		RoomSync = new HostRoomSync(session);
		CatchUp = new HostCatchUp(session);
		Reload = new HostReload(session);
	}

	public HostRoomSync RoomSync { get; }

	public HostCatchUp CatchUp { get; }

	public HostReload Reload { get; }

	public void OnRunInitialized() => CatchUp.OnRunInitialized();

	public void Dispose() => CatchUp.Dispose();
}
