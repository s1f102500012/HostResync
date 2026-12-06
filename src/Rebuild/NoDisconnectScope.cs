namespace HostResync.Rebuild;

internal readonly struct NoDisconnectScope : IDisposable
{
	private static int _depth;

	public static bool IsOpen => _depth > 0;

	public static NoDisconnectScope Open()
	{
		_depth++;
		return default;
	}

	public void Dispose() => _depth--;
}
