using System.Collections;
using System.Runtime.CompilerServices;
using HostResync.Infrastructure;
using MegaCrit.Sts2.Core.Entities.Actions;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Multiplayer.Replay;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace HostResync.Vanilla;

internal static class VanillaAccess
{
	public static void Initialize()
	{
		foreach (Type facade in new[] { typeof(ReplayWriterAccess), typeof(RoomSyncAccess), typeof(ChecksumAccess), typeof(MessageBusAccess), typeof(CombatAccess), typeof(LobbyAccess) })
		{
			RuntimeHelpers.RunClassConstructor(facade.TypeHandle);
		}

		VanillaMembers.Report();
	}
}

internal static class ReplayWriterAccess
{
	private static readonly VanillaField<CombatReplay?> Replay = VanillaField<CombatReplay?>.Of(typeof(CombatReplayWriter), "_replay", Feature.CatchUp);

	public static CombatReplay? CurrentReplay(CombatReplayWriter writer) => Replay.Get(writer);
}

internal static class RoomSyncAccess
{
	private static readonly VanillaField<Dictionary<ulong, SerializablePlayer>> SyncData = Field<Dictionary<ulong, SerializablePlayer>>("_syncData");
	private static readonly VanillaField<SerializableRunRngSet?> RngSet = Field<SerializableRunRngSet?>("_rngSet");
	private static readonly VanillaField<SerializableRelicGrabBag?> SharedRelicGrabBag = Field<SerializableRelicGrabBag?>("_sharedRelicGrabBag");
	private static readonly VanillaField<TaskCompletionSource?> Completion = Field<TaskCompletionSource?>("_syncCompletionSource");
	private static readonly VanillaField<bool> HasSentRngSet = Field<bool>("_hasSentRngSet");
	private static readonly VanillaField<RunState> RunStateField = Field<RunState>("_runState");
	private static readonly VanillaField<RunLobby?> Lobby = Field<RunLobby?>("_runLobby");

	public static Task? CompletionTask(CombatStateSynchronizer sync) => Completion.Get(sync)?.Task;

	public static IReadOnlyDictionary<ulong, SerializablePlayer> Reports(CombatStateSynchronizer sync) => SyncData.Get(sync);

	public static SerializableRunRngSet? HostRng(CombatStateSynchronizer sync) => RngSet.Get(sync);

	public static SerializableRelicGrabBag? HostSharedRelics(CombatStateSynchronizer sync) => SharedRelicGrabBag.Get(sync);

	public static RunState RunStateOf(CombatStateSynchronizer sync) => RunStateField.Get(sync);

	public static RunLobby? LobbyOf(CombatStateSynchronizer sync) => Lobby.Get(sync);

	public static void EndRound(CombatStateSynchronizer sync)
	{
		SyncData.Get(sync).Clear();
		RngSet.Set(sync, null);
		SharedRelicGrabBag.Set(sync, null);
		Completion.Set(sync, null);
		HasSentRngSet.Set(sync, false);
	}

	private static VanillaField<T> Field<T>(string name) => VanillaField<T>.Of(typeof(CombatStateSynchronizer), name, Feature.RoomSync);
}

internal static class ChecksumAccess
{
	private static readonly VanillaField<NetChecksumData> TrackedData = VanillaField<NetChecksumData>.OfNested(typeof(ChecksumTracker), "TrackedChecksum", "data", Feature.Core);
	private static readonly VanillaField<string> TrackedContext = VanillaField<string>.OfNested(typeof(ChecksumTracker), "TrackedChecksum", "context", Feature.Core);

	private static readonly VanillaField<IList> QueuedRemote = VanillaField<IList>.Of(typeof(ChecksumTracker), "_queuedRemoteChecksums", Feature.CatchUp);
	private static readonly VanillaField<ulong> QueuedSender = VanillaField<ulong>.OfNested(typeof(ChecksumTracker), "QueuedRemoteChecksum", "senderId", Feature.CatchUp);

	public static (NetChecksumData Data, string Context) Describe(object trackedChecksum) =>
		(TrackedData.Get(trackedChecksum), TrackedContext.Get(trackedChecksum));

	public static int ForgetQueuedFrom(ChecksumTracker tracker, ulong peerId)
	{
		IList queue = QueuedRemote.Get(tracker);
		int removed = 0;
		for (int i = queue.Count - 1; i >= 0; i--)
		{
			if (QueuedSender.Get(queue[i]!) == peerId)
			{
				queue.RemoveAt(i);
				removed++;
			}
		}

		return removed;
	}
}

internal static class MessageBusAccess
{
	private static readonly VanillaField<NetMessageBus> HostBus = VanillaField<NetMessageBus>.Of(typeof(NetHostGameService), "_messageBus", Feature.Core);
	private static readonly VanillaField<NetMessageBus> ClientBus = VanillaField<NetMessageBus>.Of(typeof(NetClientGameService), "_messageBus", Feature.Core);

	private static readonly VanillaField<IDictionary> Handlers = VanillaField<IDictionary>.Of(typeof(NetMessageBus), "_messageHandlers", Feature.Rebuild);
	private static readonly VanillaField<object> OriginalHandler = VanillaField<object>.OfNested(typeof(NetMessageBus), "CallbackPair", "originalHandler", Feature.Rebuild);

	public static NetMessageBus? BusOf(INetGameService service) => service switch
	{
		NetHostGameService host => HostBus.Get(host),
		NetClientGameService client => ClientBus.Get(client),
		_ => null,
	};

	public static bool CanEnumerate => Handlers.IsResolved && OriginalHandler.IsResolved;

	public static IEnumerable<(Type Message, Delegate Handler)> Registered(NetMessageBus bus)
	{
		foreach (DictionaryEntry entry in Handlers.Get(bus))
		{
			foreach (object pair in (IList)entry.Value!)
			{
				yield return ((Type)entry.Key, (Delegate)OriginalHandler.Get(pair));
			}
		}
	}

	public static bool Unregister(NetMessageBus bus, Type message, Delegate handler)
	{
		if (Handlers.Get(bus)[message] is not IList pairs)
		{
			return false;
		}

		for (int i = pairs.Count - 1; i >= 0; i--)
		{
			if (Equals(OriginalHandler.Get(pairs[i]!), handler))
			{
				pairs.RemoveAt(i);
				return true;
			}
		}

		return false;
	}
}

internal static class CombatAccess
{
	private static readonly VanillaField<IList> Queues = VanillaField<IList>.Of(typeof(ActionQueueSet), "_actionQueues", Feature.CatchUp);
	private static readonly VanillaField<ulong> QueueOwner = VanillaField<ulong>.OfNested(typeof(ActionQueueSet), "ActionQueue", "ownerId", Feature.CatchUp);
	private static readonly VanillaField<List<GameAction>> QueueActions = VanillaField<List<GameAction>>.OfNested(typeof(ActionQueueSet), "ActionQueue", "actions", Feature.CatchUp);

	private static readonly VanillaField<IList> ReceivedChoices = VanillaField<IList>.Of(typeof(PlayerChoiceSynchronizer), "_receivedChoices", Feature.CatchUp);
	private static readonly VanillaField<ulong> ChoiceSender = VanillaField<ulong>.OfNested(typeof(PlayerChoiceSynchronizer), "ReceivedChoice", "senderId", Feature.CatchUp);
	private static readonly VanillaField<TaskCompletionSource<NetPlayerChoiceResult>> ChoiceCompletion =
		VanillaField<TaskCompletionSource<NetPlayerChoiceResult>>.OfNested(typeof(PlayerChoiceSynchronizer), "ReceivedChoice", "completionSource", Feature.CatchUp);

	public static bool IsGatheringChoice(ActionQueueSet queues, ulong playerId)
	{
		foreach (object queue in Queues.Get(queues))
		{
			if (QueueOwner.Get(queue) == playerId && QueueActions.Get(queue).Any(action => action.State == GameActionState.GatheringPlayerChoice))
			{
				return true;
			}
		}

		return false;
	}

	public static bool IsAwaitingChoiceFrom(PlayerChoiceSynchronizer choices, ulong playerId)
	{
		foreach (object choice in ReceivedChoices.Get(choices))
		{
			if (ChoiceSender.Get(choice) == playerId && !ChoiceCompletion.Get(choice).Task.IsCompleted)
			{
				return true;
			}
		}

		return false;
	}
}

internal static class LobbyAccess
{
	private static readonly VanillaMethod<Action<RunLobby, ulong, NetErrorInfo>> HostOnClientDisconnected =
		VanillaMethod<Action<RunLobby, ulong, NetErrorInfo>>.Of(typeof(RunLobby), "OnDisconnectedFromClientAsHost", [typeof(ulong), typeof(NetErrorInfo)], Feature.Rebuild);

	public static void ReportDeparture(RunLobby lobby, ulong peerId) =>
		HostOnClientDisconnected.Invoke(lobby, peerId, new NetErrorInfo(NetError.Timeout, selfInitiated: false));
}
