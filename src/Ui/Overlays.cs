using Godot;
using MegaCrit.Sts2.Core.Nodes;

namespace HostResync.Ui;

internal static class Overlays
{
	private const int Layer = 120;

	public static CanvasLayer? CreateLayer(string name)
	{
		if (NGame.Instance is not { } game || !GodotObject.IsInstanceValid(game))
		{
			return null;
		}

		CanvasLayer layer = new() { Name = name, Layer = Layer };
		game.AddChild(layer);
		return layer;
	}

	public static Label CreateLabel(string text, int fontSize)
	{
		Label label = new()
		{
			Text = text,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		label.AddThemeFontSizeOverride("font_size", fontSize);
		label.AddThemeConstantOverride("outline_size", 6);
		label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.85f));
		if (Texts.Font is { } font)
		{
			label.AddThemeFontOverride("font", font);
		}

		return label;
	}

	public static void FadeOutAndFree(Node owner, CanvasItem target, double delay, double duration)
	{
		Tween tween = owner.CreateTween();
		tween.TweenProperty(target, "modulate:a", 0f, duration).SetDelay(delay);
		tween.TweenCallback(Callable.From(owner.QueueFree));
	}
}
