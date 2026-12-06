using Godot;
using HostResync.Infrastructure;

namespace HostResync.Ui;

internal sealed class FreezeOverlay
{
	private readonly CanvasLayer? _layer;
	private readonly Control? _root;
	private Label? _caption;

	private FreezeOverlay(CanvasLayer? layer, Control? root, Label? caption)
	{
		_layer = layer;
		_root = root;
		_caption = caption;
	}

	public static FreezeOverlay Capture(string caption, bool centered) => Guard.Run(() =>
	{
		if (Overlays.CreateLayer("HostResyncFreeze") is not { } layer)
		{
			return new FreezeOverlay(null, null, null);
		}

		Control root = new() { MouseFilter = Control.MouseFilterEnum.Stop };
		root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		layer.AddChild(root);

		Image frame = layer.GetViewport().GetTexture().GetImage();
		TextureRect still = new()
		{
			Texture = ImageTexture.CreateFromImage(frame),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		still.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		root.AddChild(still);

		Label label = CreateCaption(caption, centered);
		root.AddChild(label);
		return new FreezeOverlay(layer, root, label);
	}, new FreezeOverlay(null, null, null));

	public FreezeOverlay Retitle(string caption, bool centered)
	{
		Guard.Run(() =>
		{
			if (_root == null || !GodotObject.IsInstanceValid(_root))
			{
				return;
			}

			_caption?.QueueFree();
			_caption = CreateCaption(caption, centered);
			_root.AddChild(_caption);
		});
		return this;
	}

	public void Release() => Guard.Run(() =>
	{
		if (_layer != null && _root != null && GodotObject.IsInstanceValid(_layer))
		{
			_root.MouseFilter = Control.MouseFilterEnum.Ignore;
			Overlays.FadeOutAndFree(_layer, _root, delay: 0, duration: 0.25);
		}
	});

	private static Label CreateCaption(string caption, bool centered)
	{
		Label label = Overlays.CreateLabel(caption, centered ? 30 : 18);
		if (centered)
		{
			label.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		}
		else
		{
			label.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
			label.GrowHorizontal = Control.GrowDirection.Begin;
			label.GrowVertical = Control.GrowDirection.Begin;
			label.OffsetRight = -28;
			label.OffsetBottom = -20;
		}

		return label;
	}
}
