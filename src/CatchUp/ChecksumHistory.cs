using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;

namespace HostResync.CatchUp;

internal sealed class ChecksumHistory : IDisposable
{
	private readonly Dictionary<uint, (uint Checksum, string Context)> _entries = new();
	private ChecksumTracker? _tracker;

	public ChecksumHistory() => ReplayTap.RecordingStarted += _entries.Clear;

	public event Action<uint>? Generated;

	public void Attach(ChecksumTracker tracker)
	{
		Detach();
		_tracker = tracker;
		_tracker.ChecksumGenerated += OnGenerated;
	}

	public bool TryGet(uint id, out uint checksum, out string context)
	{
		bool found = _entries.TryGetValue(id, out var entry);
		(checksum, context) = entry;
		return found;
	}

	public void Dispose()
	{
		ReplayTap.RecordingStarted -= _entries.Clear;
		Detach();
	}

	private void OnGenerated(NetChecksumData data, string context, NetFullCombatState _)
	{
		_entries[data.id] = (data.checksum, context);
		Generated?.Invoke(data.id);
	}

	private void Detach()
	{
		if (_tracker != null)
		{
			_tracker.ChecksumGenerated -= OnGenerated;
			_tracker = null;
		}
	}
}
