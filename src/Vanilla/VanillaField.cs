using System.Reflection;
using HarmonyLib;
using HostResync.Infrastructure;

namespace HostResync.Vanilla;

internal sealed class VanillaField<T>
{
	private readonly FieldInfo? _field;

	private VanillaField(FieldInfo? field) => _field = field;

	public bool IsResolved => _field != null;

	public static VanillaField<T> Of(Type owner, string name, Feature feature) => new(VanillaMembers.Resolve(owner, name, typeof(T), feature));

	public static VanillaField<T> OfNested(Type outer, string nestedType, string name, Feature feature)
	{
		Type? owner = AccessTools.Inner(outer, nestedType);
		if (owner == null)
		{
			VanillaMembers.Missing($"{outer.Name}.{nestedType}", feature);
			return new VanillaField<T>(null);
		}

		return Of(owner, name, feature);
	}

	public T Get(object owner) => (T)_field!.GetValue(owner)!;

	public void Set(object owner, T value) => _field!.SetValue(owner, value);
}

internal sealed class VanillaMethod<TDelegate>
	where TDelegate : Delegate
{
	private readonly TDelegate? _invoke;

	private VanillaMethod(TDelegate? invoke) => _invoke = invoke;

	public bool IsResolved => _invoke != null;

	public TDelegate Invoke => _invoke!;

	public static VanillaMethod<TDelegate> Of(Type owner, string name, Type[] parameters, Feature feature)
	{
		MethodInfo? method = AccessTools.Method(owner, name, parameters);
		if (method == null || method.IsStatic)
		{
			VanillaMembers.Missing($"{owner.Name}.{name}({string.Join(", ", parameters.Select(type => type.Name))})", feature);
			return new VanillaMethod<TDelegate>(null);
		}

		return new VanillaMethod<TDelegate>(AccessTools.MethodDelegate<TDelegate>(method));
	}
}

internal static class VanillaMembers
{
	private static readonly List<string> MissingMembers = [];

	public static FieldInfo? Resolve(Type owner, string name, Type expected, Feature feature)
	{
		FieldInfo? field = AccessTools.Field(owner, name);
		if (field != null && expected.IsAssignableFrom(field.FieldType))
		{
			return field;
		}

		Missing(field == null ? $"{owner.Name}.{name}" : $"{owner.Name}.{name} (now {field.FieldType.Name})", feature);
		return null;
	}

	public static void Missing(string member, Feature feature)
	{
		MissingMembers.Add(member);
		Features.Disable(feature, $"vanilla member {member} not found");
	}

	public static void Report()
	{
		if (MissingMembers.Count > 0)
		{
			ModLog.Error($"Missing vanilla members: {string.Join(", ", MissingMembers)}.");
		}
	}
}
