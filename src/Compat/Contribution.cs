using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace HostResync.Compat;

internal sealed record Contribution(string Key, int Version, byte[] Data)
{
	public static void WriteAll(PacketWriter writer, IReadOnlyList<Contribution> contributions)
	{
		writer.WriteInt(contributions.Count);
		foreach (Contribution contribution in contributions)
		{
			writer.WriteString(contribution.Key);
			writer.WriteInt(contribution.Version);
			writer.WriteInt(contribution.Data.Length);
			writer.WriteBytes(contribution.Data, contribution.Data.Length);
		}
	}

	public static IReadOnlyList<Contribution> ReadAll(PacketReader reader)
	{
		int count = reader.ReadInt();
		List<Contribution> contributions = new(count);
		for (int i = 0; i < count; i++)
		{
			string key = reader.ReadString();
			int version = reader.ReadInt();
			byte[] data = new byte[reader.ReadInt()];
			reader.ReadBytes(data, data.Length);
			contributions.Add(new Contribution(key, version, data));
		}

		return contributions;
	}
}
