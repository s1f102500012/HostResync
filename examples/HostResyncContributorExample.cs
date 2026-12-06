using System;
using System.IO;

[AttributeUsage(AttributeTargets.Class)]
internal sealed class HostResyncContributorAttribute : Attribute
{
}

[HostResyncContributor]
internal static class HostResyncContributorExample
{
	public const string Key = "mymod.run_state";
	public const int Version = 1;

	private static int _bonusCounter;

	public static byte[]? CaptureRun()
	{
		using MemoryStream stream = new();
		using BinaryWriter writer = new(stream);
		writer.Write(_bonusCounter);
		return stream.ToArray();
	}

	public static void ApplyRun(byte[] data)
	{
		using MemoryStream stream = new(data);
		using BinaryReader reader = new(stream);
		_bonusCounter = reader.ReadInt32();
	}

	public static void BeforeReload()
	{
	}

	public static void AfterReload()
	{
	}
}
