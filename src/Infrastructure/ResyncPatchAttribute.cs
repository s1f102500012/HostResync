namespace HostResync.Infrastructure;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
internal sealed class ResyncPatchAttribute(string id, Feature feature) : Attribute
{
	public string Id { get; } = id;

	public Feature Feature { get; } = feature;

	public bool Optional { get; init; }

	public bool CanSkipOriginal { get; init; }
}
