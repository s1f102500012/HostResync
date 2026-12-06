using System.Text.Json;
using HostResync.Infrastructure;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace HostResync.Session;

internal sealed record ResyncSettings
{
	private const string FileName = "host_resync.jsonc";

	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
		PropertyNameCaseInsensitive = true,
	};

	public static ResyncSettings Default { get; } = new();

	public bool RoomSync { get; init; } = true;

	public bool CatchUp { get; init; } = true;

	public bool Reload { get; init; } = true;

	public bool Notices { get; init; } = true;

	public float CatchUpTimeScale { get; init; } = 8f;

	public int CatchUpsPerCombat { get; init; } = 2;

	public int ReloadsPerRun { get; init; } = 5;

	public static ResyncSettings LoadLocal()
	{
		string? folder = Path.GetDirectoryName(typeof(ResyncSettings).Assembly.Location);
		string? path = string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, FileName);
		if (path == null || !File.Exists(path))
		{
			return Default;
		}

		try
		{
			ResyncSettings settings = (JsonSerializer.Deserialize<ResyncSettings>(File.ReadAllText(path), JsonOptions) ?? Default).Clamped();
			ModLog.Info($"Settings loaded from {path}: {settings}.");
			return settings;
		}
		catch (Exception ex)
		{
			ModLog.Warn($"Could not read {path}, using defaults: {ex.Message}");
			return Default;
		}
	}

	public void Write(PacketWriter writer)
	{
		writer.WriteBool(RoomSync);
		writer.WriteBool(CatchUp);
		writer.WriteBool(Reload);
		writer.WriteBool(Notices);
		writer.WriteFloat(CatchUpTimeScale);
		writer.WriteInt(CatchUpsPerCombat);
		writer.WriteInt(ReloadsPerRun);
	}

	public static ResyncSettings Read(PacketReader reader) => new ResyncSettings
	{
		RoomSync = reader.ReadBool(),
		CatchUp = reader.ReadBool(),
		Reload = reader.ReadBool(),
		Notices = reader.ReadBool(),
		CatchUpTimeScale = reader.ReadFloat(),
		CatchUpsPerCombat = reader.ReadInt(),
		ReloadsPerRun = reader.ReadInt(),
	}.Clamped();

	public ResyncSettings LimitedToAvailableFeatures() => this with
	{
		RoomSync = RoomSync && Features.IsAvailable(Feature.RoomSync),
		CatchUp = CatchUp && Features.IsAvailable(Feature.CatchUp),
		Reload = Reload && Features.IsAvailable(Feature.Reload),
	};

	private ResyncSettings Clamped() => this with
	{
		CatchUpTimeScale = Math.Clamp(CatchUpTimeScale, 1f, 16f),
		CatchUpsPerCombat = Math.Max(0, CatchUpsPerCombat),
		ReloadsPerRun = Math.Max(0, ReloadsPerRun),
	};
}
