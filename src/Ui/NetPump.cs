using Godot;
using HostResync.Infrastructure;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;

namespace HostResync.Ui;

internal sealed class NetPump : IDisposable
{
	private readonly INetGameService _net;
	private readonly SceneTree? _tree;
	private readonly Callable _tick;

	public NetPump(INetGameService net)
	{
		_net = net;
		_tick = Callable.From(Tick);
		_tree = NGame.Instance?.GetTree();
		_tree?.Connect(SceneTree.SignalName.ProcessFrame, _tick);
	}

	public void Dispose()
	{
		if (_tree != null && GodotObject.IsInstanceValid(_tree) && _tree.IsConnected(SceneTree.SignalName.ProcessFrame, _tick))
		{
			_tree.Disconnect(SceneTree.SignalName.ProcessFrame, _tick);
		}
	}

	private void Tick()
	{
		if (NRun.Instance == null && _net.IsConnected)
		{
			Guard.Run(_net.Update, nameof(NetPump));
		}
	}
}
