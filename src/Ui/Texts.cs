using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.Fonts;

namespace HostResync.Ui;

internal static class Texts
{
	public static string Syncing => Pick("正在修复不同步", "Recovering desync");

	public static string Reloading => Pick("检测到数据不同步，正在不断线恢复对局……", "Data desync detected; recovering the run...");

	public static string Reloaded => Pick("已修复数据不同步，当前房间从入口重新开始。", "Data desync resolved; restarting from the room entrance.");

	public static string DegradedHost => Pick(
		"自动修复不同步失败，本局之后的不同步按原版处理。可以从主菜单「继续」这局联机存档。",
		"Automatic desync recovery failed; further desyncs this run are handled as in the base game. You can resume this save from the main menu.");

	public static string DegradedClient => Pick(
		"自动修复不同步失败，本局之后的不同步按原版处理。断开后请重新加入房间。",
		"Automatic desync recovery failed; further desyncs this run are handled as in the base game. Rejoin the lobby if you get disconnected.");

	public static Font? Font
	{
		get
		{
			try
			{
				return FontManager.GetSubstituteFont(Language, FontType.Regular);
			}
			catch (Exception)
			{
				return null;
			}
		}
	}

	private static string Language
	{
		get
		{
			try
			{
				return LocManager.Instance?.Language ?? "eng";
			}
			catch (Exception)
			{
				return "eng";
			}
		}
	}

	private static string Pick(string chinese, string english) => Language is "zhs" or "zht" ? chinese : english;
}
