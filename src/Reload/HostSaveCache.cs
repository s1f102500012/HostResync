using System.Text.Json;
using MegaCrit.Sts2.Core.Saves;

namespace HostResync.Reload;

internal static class HostSaveCache
{
	private static SerializableRun? _latest;

	public static void Remember(SerializableRun save) => _latest = Clone(save);

	public static void Forget() => _latest = null;

	public static async Task<SerializableRun?> Latest()
	{
		if (SaveManager.Instance.CurrentRunSaveTask is { } pending)
		{
			try
			{
				await pending;
			}
			catch (Exception ex)
			{
				ModLog.Warn($"The pending save failed: {ex.Message}");
			}
		}

		return _latest == null ? null : Clone(_latest);
	}

	private static SerializableRun Clone(SerializableRun save)
	{
		var typeInfo = JsonSerializationUtility.GetTypeInfo<SerializableRun>();
		return JsonSerializer.Deserialize(JsonSerializer.SerializeToUtf8Bytes(save, typeInfo), typeInfo)!;
	}
}
