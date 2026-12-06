namespace HostResync.Infrastructure;

internal enum Feature
{
	Core,

	RoomSync,

	Rebuild,

	CatchUp,

	Reload,
}

internal static class Features
{
	private static readonly Dictionary<Feature, List<string>> Problems = new();

	public static bool IsAvailable(Feature feature) => !Problems.ContainsKey(feature) && Prerequisites(feature).All(IsAvailable);

	public static void Disable(Feature feature, string reason)
	{
		if (!Problems.TryGetValue(feature, out List<string>? reasons))
		{
			Problems[feature] = reasons = new List<string>();
		}

		reasons.Add(reason);
	}

	private static Feature[] Prerequisites(Feature feature) => feature switch
	{
		Feature.Core => [],
		Feature.CatchUp or Feature.Reload => [Feature.Core, Feature.Rebuild],
		_ => [Feature.Core],
	};

	public static void Report()
	{
		foreach (Feature feature in Enum.GetValues<Feature>())
		{
			if (Problems.TryGetValue(feature, out List<string>? reasons))
			{
				ModLog.Error($"Feature {feature} is disabled: {string.Join("; ", reasons)}.");
			}
		}
	}
}
