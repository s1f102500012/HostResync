using HostResync.Infrastructure;
using HostResync.Session;
using MegaCrit.Sts2.Core.Entities.Multiplayer;

namespace HostResync.Rebuild;

internal static class RunRecovery
{
	public static async Task Abandon(ResyncSession session, string reason)
	{
		session.Degrade(reason);
		Guard.Run(() => session.Net.Disconnect(NetError.Quit), "Disconnect after a failed rebuild");
		await GameNode.Instance.ReturnToMainMenu();
	}
}
