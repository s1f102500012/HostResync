using Godot;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Settings;

namespace HostResync.CatchUp;

internal sealed class Acceleration : IDisposable
{
	private readonly double _previousTimeScale;

	private Acceleration(float timeScale)
	{
		RealFastMode = SaveManager.Instance.PrefsSave.FastMode;
		_previousTimeScale = Engine.TimeScale;
		SaveManager.Instance.PrefsSave.FastMode = FastModeType.Instant;
		Engine.TimeScale = timeScale;
	}

	public static Acceleration? Active { get; private set; }

	public FastModeType RealFastMode { get; }

	public static Acceleration Start(float timeScale)
	{
		Active?.Dispose();
		return Active = new Acceleration(timeScale);
	}

	public void Dispose()
	{
		if (!ReferenceEquals(Active, this))
		{
			return;
		}

		Active = null;
		SaveManager.Instance.PrefsSave.FastMode = RealFastMode;
		Engine.TimeScale = _previousTimeScale;
	}
}
