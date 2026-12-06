using HostResync.Vanilla;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Multiplayer.Replay;
using MegaCrit.Sts2.Core.Runs;

namespace HostResync.CatchUp;

internal static class ReplayTap
{
	private static CombatReplay? _recording;
	private static int _roomsEntered;
	private static bool _faulted;

	public static event Action? RecordingStarted;

	public static void OnRecordingStarted(CombatReplayWriter writer)
	{
		_recording = ReplayWriterAccess.CurrentReplay(writer);
		_roomsEntered = 0;
		_faulted = false;
		RecordingStarted?.Invoke();
	}

	public static void OnRoomEntered() => _roomsEntered++;

	public static void Forget()
	{
		_recording = null;
		_faulted = false;
	}

	public static void OnRecordingFaulted(Exception exception)
	{
		if (!_faulted)
		{
			ModLog.Info($"This combat's replay is incomplete ({exception.Message}); a client that diverges will reload instead of catching up.");
		}

		_faulted = true;
	}

	public static CombatReplay? Usable
	{
		get
		{
			CombatReplayWriter writer = RunManager.Instance.CombatReplayWriter;
			CombatReplay? live = writer.IsEnabled ? ReplayWriterAccess.CurrentReplay(writer) : null;
			bool usable = live != null && ReferenceEquals(live, _recording) && !_faulted && _roomsEntered == 1 && CombatManager.Instance.IsInProgress;
			return usable ? live : null;
		}
	}

	public static CombatReplay Copy(CombatReplay live) => new()
	{
		version = live.version,
		gitCommit = live.gitCommit,
		modelIdHash = live.modelIdHash,
		choiceIds = live.choiceIds.ToList(),
		rewardIds = live.rewardIds.ToList(),
		nextActionId = live.nextActionId,
		nextChecksumId = live.nextChecksumId,
		nextHookId = live.nextHookId,
		serializableRun = live.serializableRun,
		events = live.events.ToList(),
	};
}
