using System.Reflection;

namespace HostResync;

internal static class ModInfo
{
	public const string Id = "HostResync";
	public const string HarmonyId = "Natsuki.HostResync";

	public static readonly string Version = typeof(ModInfo).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

	public static readonly string TargetGameVersion = typeof(ModInfo).Assembly
		.GetCustomAttributes<AssemblyMetadataAttribute>()
		.FirstOrDefault(attribute => attribute.Key == nameof(TargetGameVersion))?.Value ?? "unknown";
}
