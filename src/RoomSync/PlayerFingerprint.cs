using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace HostResync.RoomSync;

internal sealed class PlayerFingerprint
{
	private readonly SerializablePlayer _player;
	private readonly IReadOnlyList<(string Section, byte[] Bytes)> _sections;

	private PlayerFingerprint(SerializablePlayer player)
	{
		_player = player;
		_sections =
		[
			Section("vitals", writer =>
			{
				writer.WriteInt(player.CurrentHp);
				writer.WriteInt(player.MaxHp);
				writer.WriteInt(player.MaxEnergy);
				writer.WriteInt(player.Gold);
				writer.WriteInt(player.MaxPotionSlotCount);
				writer.WriteInt(player.BaseOrbSlotCount);
			}),
			Section("deck", writer => writer.WriteList(player.Deck)),
			Section("relics", writer => writer.WriteList(player.Relics)),
			Section("potions", writer => writer.WriteList(player.Potions)),
			Section("rng", writer => writer.Write(player.Rng)),
			Section("odds", writer => writer.Write(player.Odds)),
			Section("relic grab bag", writer => writer.Write(player.RelicGrabBag)),
			Section("extra fields", writer => writer.Write(player.ExtraFields)),
		];
	}

	public ulong NetId => _player.NetId;

	public static PlayerFingerprint Of(SerializablePlayer player) => new(player);

	public string? DescribeDifference(PlayerFingerprint other)
	{
		List<string> differences = _sections
			.Zip(other._sections)
			.Where(pair => !pair.First.Bytes.AsSpan().SequenceEqual(pair.Second.Bytes))
			.Select(pair => pair.First.Section == "vitals" ? DescribeVitals(other._player) : pair.First.Section)
			.ToList();
		return differences.Count == 0 ? null : string.Join(", ", differences);
	}

	private string DescribeVitals(SerializablePlayer other)
	{
		IEnumerable<string> changed = new (string Name, int Mine, int Theirs)[]
			{
				("hp", _player.CurrentHp, other.CurrentHp),
				("max hp", _player.MaxHp, other.MaxHp),
				("max energy", _player.MaxEnergy, other.MaxEnergy),
				("gold", _player.Gold, other.Gold),
				("potion slots", _player.MaxPotionSlotCount, other.MaxPotionSlotCount),
				("orb slots", _player.BaseOrbSlotCount, other.BaseOrbSlotCount),
			}
			.Where(value => value.Mine != value.Theirs)
			.Select(value => $"{value.Name} {value.Mine}/{value.Theirs}");
		return string.Join(", ", changed);
	}

	private static (string, byte[]) Section(string name, Action<PacketWriter> write)
	{
		PacketWriter writer = new();
		write(writer);
		writer.ZeroByteRemainder();
		return (name, writer.Buffer.AsSpan(0, writer.BytePosition).ToArray());
	}
}
