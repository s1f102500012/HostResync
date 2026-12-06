using HostResync.Gate;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game.Checksums;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace HostResync.CatchUp;

internal sealed class HostVerifier : IInboundFilter, IDisposable
{
	private const int MatchesAfterCaughtUp = 3;

	private readonly ulong _peerId;
	private readonly ChecksumHistory _history;
	private readonly List<NetChecksumData> _ahead = [];
	private readonly TaskCompletionSource<string?> _outcome = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private uint _nextExpected;
	private bool _acknowledged;
	private uint? _caughtUpTarget;
	private int _matchesSinceCaughtUp;

	public HostVerifier(ulong peerId, ChecksumHistory history)
	{
		_peerId = peerId;
		_history = history;
		_history.Generated += OnHostGenerated;
	}

	public Task<string?> Outcome => _outcome.Task;

	public void Acknowledge(uint firstChecksumId)
	{
		_acknowledged = true;
		_nextExpected = firstChecksumId;
	}

	public void OnCaughtUp(uint clientNextId, uint hostNextId)
	{
		if (clientNextId > hostNextId)
		{
			Fail($"the client computed checksum ids up to {clientNextId}, past the host's {hostNextId}");
		}
		else if (clientNextId != _nextExpected || _ahead.Count > 0)
		{
			Fail($"the client reported next checksum {clientNextId}, but {_nextExpected} was expected with {_ahead.Count} unverified");
		}
		else
		{
			_caughtUpTarget = hostNextId;
		}
	}

	public void Conclude() => _outcome.TrySetResult(null);

	public Verdict Inspect(INetMessage message, ulong senderId)
	{
		if (senderId != _peerId || message is not ChecksumDataMessage checksum)
		{
			return Verdict.Pass;
		}

		if (_acknowledged && !_outcome.Task.IsCompleted)
		{
			Receive(checksum.checksumData);
		}

		return Verdict.Consume;
	}

	public void Dispose() => _history.Generated -= OnHostGenerated;

	private void Receive(NetChecksumData remote)
	{
		if (remote.id != _nextExpected)
		{
			Fail($"the client sent checksum {remote.id} where {_nextExpected} was expected");
			return;
		}

		_nextExpected++;
		if (_history.TryGet(remote.id, out uint local, out string context))
		{
			Compare(remote, local, context);
		}
		else
		{
			_ahead.Add(remote);
		}
	}

	private void OnHostGenerated(uint id)
	{
		int index = _ahead.FindIndex(remote => remote.id == id);
		if (index >= 0 && _history.TryGet(id, out uint local, out string context))
		{
			NetChecksumData remote = _ahead[index];
			_ahead.RemoveAt(index);
			Compare(remote, local, context);
		}
	}

	private void Compare(NetChecksumData remote, uint local, string context)
	{
		if (remote.checksum != local)
		{
			Fail($"checksum {remote.id} ({context}) still differs after the rebuild");
			return;
		}

		if (_caughtUpTarget is { } target && ++_matchesSinceCaughtUp >= MatchesAfterCaughtUp && remote.id + 1 >= target)
		{
			_outcome.TrySetResult(null);
		}
	}

	private void Fail(string reason) => _outcome.TrySetResult(reason);
}
