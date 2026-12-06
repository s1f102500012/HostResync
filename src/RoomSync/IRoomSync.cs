using MegaCrit.Sts2.Core.Multiplayer;

namespace HostResync.RoomSync;

internal interface IRoomSync
{
	bool TakesOver { get; }

	void OnStartSync();

	Task Run(CombatStateSynchronizer sync);
}
