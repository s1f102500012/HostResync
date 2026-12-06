using Godot;
using HostResync.Infrastructure;

namespace HostResync.Ui;

internal static class Notice
{
	public static void Show(string text, bool enabled) => Guard.Run(() =>
	{
		if (!enabled || Overlays.CreateLayer("HostResyncNotice") is not { } layer)
		{
			return;
		}

		Label label = Overlays.CreateLabel(text, 22);
		label.SetAnchorsPreset(Control.LayoutPreset.TopWide);
		label.OffsetTop = 24;
		label.OffsetBottom = 64;
		layer.AddChild(label);
		Overlays.FadeOutAndFree(layer, label, delay: 4.0, duration: 0.6);
	});
}
