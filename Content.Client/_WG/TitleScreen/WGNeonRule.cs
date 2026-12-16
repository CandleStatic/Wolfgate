using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._WG.TitleScreen;

/// <summary>
/// The spectrum rule under the lobby title, drawn from the skin's rule texture: its colours drift slowly along the tube,
/// a soft bloom sits around it, and it fades in from both ends, after Aphelion's neon rail. It holds still under
/// reduced motion, and a skin whose rule is clear draws nothing.
/// </summary>
public sealed class WGNeonRule : PanelContainer
{
    [Dependency] private IConfigurationManager _cfg = default!;

    /// <summary>Seconds for the colours to travel the whole rule once.</summary>
    public float CycleSeconds { get; set; } = 30f;

    /// <summary>Share of the width over which each end fades in.</summary>
    public float EndFade { get; set; } = 0.08f;

    /// <summary>Bloom layers: how far each reaches past the tube, in UI units, and how strongly it shows.</summary>
    private static readonly (float Reach, float Alpha)[] Bloom = { (2f, 0.28f), (5f, 0.12f), (9f, 0.05f) };

    /// <summary>Vertical slices the rule is drawn in, so the end fades and the wrap stay smooth.</summary>
    private const int Slices = 64;

    private float _phase;

    public WGNeonRule()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_cfg.GetCVar(CCVars.ReducedMotion) || CycleSeconds <= 0)
            return;
        _phase = (_phase + args.DeltaSeconds / CycleSeconds) % 1f;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (GetStyleBox() is not StyleBoxTexture { Texture: { } texture })
        {
            base.Draw(handle);
            return;
        }

        var box = PixelSizeBox;
        foreach (var (reach, alpha) in Bloom)
        {
            var grow = reach * UIScale;
            DrawTube(handle, texture, new UIBox2(box.Left, box.Top - grow, box.Right, box.Bottom + grow), alpha);
        }

        DrawTube(handle, texture, box, 1f);
    }

    /// <summary>The texture's colours across <paramref name="rect"/>, shifted by the phase and faded at both ends.</summary>
    private void DrawTube(DrawingHandleScreen handle, Texture texture, UIBox2 rect, float alpha)
    {
        var texWidth = (float) texture.Width;
        var texHeight = (float) texture.Height;
        for (var i = 0; i < Slices; i++)
        {
            var from = (float) i / Slices;
            var to = (float) (i + 1) / Slices;
            var shown = alpha * Fade((from + to) / 2f);
            if (shown <= 0.001f)
                continue;

            var left = rect.Left + rect.Width * from;
            var right = rect.Left + rect.Width * to;
            var u0 = (from + _phase) % 1f;
            var u1 = u0 + (to - from);
            var modulate = Color.White.WithAlpha(shown);

            if (u1 <= 1f)
            {
                handle.DrawTextureRectRegion(texture, new UIBox2(left, rect.Top, right, rect.Bottom),
                    new UIBox2(u0 * texWidth, 0, u1 * texWidth, texHeight), modulate);
                continue;
            }

            // The slice crosses the texture's end: draw the tail, then wrap to the start.
            var split = left + (right - left) * ((1f - u0) / (u1 - u0));
            handle.DrawTextureRectRegion(texture, new UIBox2(left, rect.Top, split, rect.Bottom),
                new UIBox2(u0 * texWidth, 0, texWidth, texHeight), modulate);
            handle.DrawTextureRectRegion(texture, new UIBox2(split, rect.Top, right, rect.Bottom),
                new UIBox2(0, 0, (u1 - 1f) * texWidth, texHeight), modulate);
        }
    }

    private float Fade(float x)
    {
        if (EndFade <= 0)
            return 1f;
        return Math.Clamp(MathF.Min(x, 1f - x) / EndFade, 0f, 1f);
    }
}
