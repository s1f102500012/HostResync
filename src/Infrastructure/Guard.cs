using System.Runtime.CompilerServices;

namespace HostResync.Infrastructure;

internal static class Guard
{
	public static void Run(Action body, [CallerMemberName] string site = "")
	{
		try
		{
			body();
		}
		catch (Exception ex)
		{
			Report(site, ex);
		}
	}

	public static T Run<T>(Func<T> body, T fallback, [CallerMemberName] string site = "")
	{
		try
		{
			return body();
		}
		catch (Exception ex)
		{
			Report(site, ex);
			return fallback;
		}
	}

	public static async void Forget(Task task, [CallerMemberName] string site = "")
	{
		try
		{
			await task;
		}
		catch (Exception ex)
		{
			Report(site, ex);
		}
	}

	private static void Report(string site, Exception ex) => ModLog.Error($"{site} failed: {ex}");
}
