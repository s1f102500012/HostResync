using HostResync.Infrastructure;
using HostResync.Net;
using HostResync.Rebuild;
using HostResync.Session;
using HostResync.Ui;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Replay;
using MegaCrit.Sts2.Core.Runs;

namespace HostResync.CatchUp;

internal sealed class ClientCatchUp : IDisposable
{
	private readonly ResyncSession _session;
	private PlayerChoiceSynchronizer? _choices;
	private uint _nextOwnChoiceId;

	public ClientCatchUp(ResyncSession session)
	{
		_session = session;
		_session.Channel.On<CatchUpStart>(OnStart);
		_session.Channel.On<EchoChoice>((echo, _) => Current?.OnEcho(echo));
		_session.Channel.On<CatchUpAbort>((abort, _) => Current?.Abort(abort.Epoch));
	}

	public CatchUpRun? Current { get; private set; }

	public void OnRunInitialized()
	{
		if (_choices != null)
		{
			_choices.PlayerChoiceReceived -= OnPlayerChoice;
		}

		_choices = RunManager.Instance.PlayerChoiceSynchronizer;
		_choices.PlayerChoiceReceived += OnPlayerChoice;
		_nextOwnChoiceId = 0;
	}

	public FreezeOverlay? YieldToReload() => Current?.YieldToReload();

	public void Dispose()
	{
		Current?.Abort(epoch: null);
		if (_choices != null)
		{
			_choices.PlayerChoiceReceived -= OnPlayerChoice;
		}
	}

	private void OnPlayerChoice(Player player, uint choiceId, NetPlayerChoiceResult _)
	{
		if (LocalContext.IsMe(player))
		{
			_nextOwnChoiceId = Math.Max(_nextOwnChoiceId, choiceId + 1);
		}
	}

	private void OnStart(CatchUpStart start, ulong _)
	{
		if (Current != null || !_session.Allows(Feature.CatchUp))
		{
			ModLog.Warn($"Ignored catch-up {start.Epoch}: {(Current != null ? "one is already running" : "catch-up is off")}. The host will fall back to a reload.");
			return;
		}

		CatchUpRun run = new(_session, start, _nextOwnChoiceId);
		Current = run;
		_session.Operations.Enqueue(async () =>
		{
			try
			{
				await run.Execute();
			}
			finally
			{
				Current = null;
			}
		}, $"Catch-up {start.Epoch}");
	}
}

internal sealed class CatchUpRun
{
	private static readonly TimeSpan ReplacementTimeout = TimeSpan.FromSeconds(30);

	private readonly ResyncSession _session;
	private readonly CatchUpStart _start;
	private readonly uint _nextOwnChoiceId;
	private readonly ReplayStream _stream;
	private readonly TailHold _hold;
	private readonly List<ulong> _players;
	private readonly CancellationTokenSource _abort = new();
	private FreezeOverlay? _overlay;
	private Acceleration? _acceleration;
	private bool _supersededByReload;

	public CatchUpRun(ResyncSession session, CatchUpStart start, uint nextOwnChoiceId)
	{
		_session = session;
		_start = start;
		_nextOwnChoiceId = nextOwnChoiceId;
		_stream = new ReplayStream(start.Replay.events);
		_hold = new TailHold(_stream);
		_players = RunManager.Instance.RunLobby?.PlayerIds.ToList() ?? [];

		_session.Gate.Install(_hold);
		_overlay = FreezeOverlay.Capture(Texts.Syncing, centered: false);
		_acceleration = Acceleration.Start(session.Settings.CatchUpTimeScale);
		_session.EnterMode(SessionMode.CatchingUp);
	}

	public bool IsFrozen => _overlay != null;

	public async Task Execute()
	{
		NetPump? pump = null;
		try
		{
			_abort.Token.ThrowIfCancellationRequested();
			pump = await RunTeardown.Run(_session.Net);
			_abort.Token.ThrowIfCancellationRequested();
			_session.Channel.Send(new EpochAck(_start.Epoch));

			await RunRebuilder.EnterRecordedCombat(_session.Net, _start.Replay, _players, _start.Contributions, _abort.Token);
			pump.Dispose();
			await Frames.Until(() => !RunManager.Instance.ActionExecutor.IsPaused, _abort.Token);

			await new ReplayFeeder(_stream, _session.Gate).Run(_abort.Token);
			_session.Gate.Remove(_hold);
			_session.Channel.Send(new CaughtUp(_start.Epoch, RunManager.Instance.ChecksumTracker.NextId));
			ModLog.Info($"Caught up with the host (catch-up {_start.Epoch}).");
		}
		catch (Exception ex) when (_abort.IsCancellationRequested)
		{
			ModLog.Info($"Catch-up {_start.Epoch} aborted{(ex is OperationCanceledException ? "" : $" ({ex.GetType().Name}: {ex.Message})")}.");
			await AwaitReplacement();
		}
		catch (Exception ex)
		{
			ModLog.Error($"Catch-up {_start.Epoch} failed: {ex}");
			_session.Gate.Remove(_hold);
			await RunRecovery.Abandon(_session, $"catch-up failed: {ex.Message}");
		}
		finally
		{
			pump?.Dispose();
			GoLive();
			_session.LeaveMode(SessionMode.CatchingUp);
		}
	}

	public void OnEcho(EchoChoice echo)
	{
		if (echo.Epoch != _start.Epoch)
		{
			return;
		}

		ulong me = _session.Net.NetId;
		_stream.Append(new ReplayEntry(
			new CombatReplayEvent { eventType = CombatReplayEventType.PlayerChoice, playerId = me, choiceId = echo.ChoiceId, playerChoiceResult = echo.Result },
			null,
			me));
	}

	public void Abort(uint? epoch)
	{
		if (epoch == null || epoch == _start.Epoch)
		{
			_hold.Discard();
			_abort.Cancel();
		}
	}

	public FreezeOverlay? YieldToReload()
	{
		_supersededByReload = true;
		_abort.Cancel();
		_session.Gate.Remove(_hold);
		_acceleration?.Dispose();
		_acceleration = null;
		FreezeOverlay? overlay = _overlay;
		_overlay = null;
		return overlay;
	}

	public bool ShouldReplayLocalChoice(Player player)
	{
		int slot = RunManager.Instance.DebugOnlyGetState()?.GetPlayerSlotIndex(player) ?? -1;
		IReadOnlyList<uint> nextIds = RunManager.Instance.PlayerChoiceSynchronizer.ChoiceIds;
		if (slot < 0 || slot >= nextIds.Count || nextIds[slot] == 0)
		{
			return false;
		}

		uint choiceId = nextIds[slot] - 1;
		if (choiceId < _nextOwnChoiceId || _stream.Contains(player.NetId, choiceId))
		{
			return true;
		}

		ModLog.Info($"Choice {choiceId} is live; showing it to the player while the replay finishes.");
		GoLive();
		return false;
	}

	private async Task AwaitReplacement()
	{
		await Frames.Until(() => _supersededByReload || !_session.IsActive || !_session.Net.IsConnected, ReplacementTimeout);
		_session.Gate.Remove(_hold);
		if (!_supersededByReload)
		{
			await RunRecovery.Abandon(_session, $"catch-up {_start.Epoch} was abandoned and no reload followed");
		}
	}

	private void GoLive()
	{
		_acceleration?.Dispose();
		_acceleration = null;
		_overlay?.Release();
		_overlay = null;
	}
}
