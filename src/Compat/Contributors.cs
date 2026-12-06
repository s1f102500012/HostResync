using System.Reflection;
using HostResync.Infrastructure;

namespace HostResync.Compat;

internal static class Contributors
{
	private const string AttributeName = "HostResyncContributorAttribute";

	private sealed record Contributor(string Key, int Version, Func<byte[]?> Capture, Action<byte[]> Apply, Action? BeforeReload, Action? AfterReload);

	private static readonly Lazy<IReadOnlyList<Contributor>> All = new(Discover);

	public static IReadOnlyList<Contribution> CaptureAll() =>
		All.Value
			.Select(contributor => (contributor, data: Guard.Run(contributor.Capture, null, $"{contributor.Key}.CaptureRun")))
			.Where(entry => entry.data != null)
			.Select(entry => new Contribution(entry.contributor.Key, entry.contributor.Version, entry.data!))
			.ToList();

	public static void ApplyAll(IReadOnlyList<Contribution> contributions)
	{
		foreach (Contribution contribution in contributions)
		{
			Contributor? contributor = All.Value.FirstOrDefault(candidate => candidate.Key == contribution.Key);
			if (contributor == null)
			{
				ModLog.Warn($"No local contributor for {contribution.Key}; its state stays as it is on this machine.");
			}
			else if (contributor.Version != contribution.Version)
			{
				ModLog.Warn($"Contributor {contribution.Key} is version {contributor.Version} here but {contribution.Version} on the host; skipped.");
			}
			else
			{
				Guard.Run(() => contributor.Apply(contribution.Data), $"{contribution.Key}.ApplyRun");
			}
		}
	}

	public static void BeforeReload() => Notify(contributor => contributor.BeforeReload, nameof(BeforeReload));

	public static void AfterReload() => Notify(contributor => contributor.AfterReload, nameof(AfterReload));

	private static void Notify(Func<Contributor, Action?> pick, string hook)
	{
		foreach (Contributor contributor in All.Value)
		{
			if (pick(contributor) is { } callback)
			{
				Guard.Run(callback, $"{contributor.Key}.{hook}");
			}
		}
	}

	private static IReadOnlyList<Contributor> Discover()
	{
		List<Contributor> found = [];
		foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies().Where(assembly => !assembly.IsDynamic))
		{
			foreach (Type type in LoadableTypes(assembly).Where(IsContributor))
			{
				if (TryBind(type) is { } contributor)
				{
					found.Add(contributor);
					ModLog.Info($"Contributor {contributor.Key} v{contributor.Version} from {assembly.GetName().Name}.");
				}
			}
		}

		return found;
	}

	private static bool IsContributor(Type type) =>
		type is { IsAbstract: true, IsSealed: true } && type.GetCustomAttributes(false).Any(attribute => attribute.GetType().Name == AttributeName);

	private static Contributor? TryBind(Type type)
	{
		const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
		string? key = ReadMember(type, "Key") as string;
		int? version = ReadMember(type, "Version") as int?;
		MethodInfo? capture = type.GetMethod("CaptureRun", Static, Type.EmptyTypes);
		MethodInfo? apply = type.GetMethod("ApplyRun", Static, [typeof(byte[])]);
		if (key == null || version == null || capture?.ReturnType != typeof(byte[]) || apply == null)
		{
			ModLog.Warn($"{type.FullName} is marked as a contributor but lacks Key, Version, byte[]? CaptureRun() or ApplyRun(byte[]); ignored.");
			return null;
		}

		return new Contributor(
			key,
			version.Value,
			capture.CreateDelegate<Func<byte[]?>>(),
			apply.CreateDelegate<Action<byte[]>>(),
			type.GetMethod("BeforeReload", Static, Type.EmptyTypes)?.CreateDelegate<Action>(),
			type.GetMethod("AfterReload", Static, Type.EmptyTypes)?.CreateDelegate<Action>());
	}

	private static object? ReadMember(Type type, string name)
	{
		const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
		return type.GetField(name, Static)?.GetValue(null) ?? type.GetProperty(name, Static)?.GetValue(null);
	}

	private static IEnumerable<Type> LoadableTypes(Assembly assembly)
	{
		try
		{
			return assembly.GetTypes();
		}
		catch (ReflectionTypeLoadException ex)
		{
			return ex.Types.OfType<Type>();
		}
	}
}
