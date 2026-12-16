using System.Numerics;
using Content.Shared._WG.TitleScreen;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.TitleScreen;

/// <summary>
/// The lobby title as pixel art, from its style box's texture, drawn at whole-pixel scales so it stays crisp. It shows
/// only for Wolfgate's own name on a skin that has the art, and hides the text title while it does.
/// </summary>
public sealed class WGTitleWordmark : PanelContainer
{
    /// <summary>Screen pixels per texture pixel at 100% UI scale.</summary>
    public const int BaseScale = 3;

    private string _title = string.Empty;

    /// <summary>The text title, shown whenever the art isn't.</summary>
    public Control? Fallback { get; set; }

    /// <summary>The server's cleaned name.</summary>
    public string Title
    {
        get => _title;
        set
        {
            _title = value;
            Refresh();
        }
    }

    /// <summary>Whether the skin has the art.</summary>
    public bool HasArt => Art != null;

    /// <summary>Whether the art is showing in place of the text title.</summary>
    public bool Showing { get; private set; }

    private Texture? Art => GetStyleBox() is StyleBoxTexture { Texture: { } texture } ? texture : null;

    /// <summary>Whole screen pixels per texture pixel at the current UI scale.</summary>
    private int PixelScale => Math.Max(1, (int) MathF.Round(BaseScale * UIScale));

    protected override void StylePropertiesChanged()
    {
        base.StylePropertiesChanged();
        Refresh();
    }

    protected override void UIScaleChanged()
    {
        base.UIScaleChanged();
        InvalidateMeasure();
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        if (!Showing || Art is not { } art)
            return Vector2.Zero;

        return new Vector2(art.Width, art.Height) * (PixelScale / UIScale);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        return finalSize;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        // Not base.Draw: the style box holds the art, not a panel to stretch.
        if (!Showing || Art is not { } art)
            return;

        var scale = PixelScale;
        var size = new Vector2(art.Width * scale, art.Height * scale);
        var box = PixelSizeBox;
        var origin = new Vector2(
            MathF.Round(box.Left + (box.Width - size.X) / 2f),
            MathF.Round(box.Top + (box.Height - size.Y) / 2f));
        handle.DrawTextureRect(art, UIBox2.FromDimensions(origin, size));
    }

    private void Refresh()
    {
        Showing = HasArt && WGServerName.IsWolfgate(_title);
        if (Fallback != null)
            Fallback.Visible = !Showing;
        InvalidateMeasure();
    }
}
