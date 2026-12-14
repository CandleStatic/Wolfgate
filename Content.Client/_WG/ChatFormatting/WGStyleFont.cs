using System.Numerics;
using System.Text;
using Robust.Client.Graphics;

namespace Content.Client._WG.ChatFormatting;

/// <summary>
/// Another font that gives each character drawn its own colour, counting them as they come. It measures as the font
/// inside it does, so text wraps the same. One is made for each time a tag is drawn.
/// </summary>
public sealed class WGStyleFont : Font
{
    private readonly Font _inner;
    private readonly Color?[] _colors;

    /// <summary>The colour the words have without the styling.</summary>
    private readonly Color _plain;

    private int _at;

    public WGStyleFont(Font inner, Color?[] colors, Color plain)
    {
        _inner = inner;
        _colors = colors;
        _plain = plain;
    }

    public override int GetAscent(float scale) => _inner.GetAscent(scale);

    public override int GetHeight(float scale) => _inner.GetHeight(scale);

    public override int GetDescent(float scale) => _inner.GetDescent(scale);

    public override int GetLineHeight(float scale) => _inner.GetLineHeight(scale);

    public override CharMetrics? GetCharMetrics(Rune rune, float scale, bool fallback = true)
        => _inner.GetCharMetrics(rune, scale, fallback);

    public override float DrawChar(DrawingHandleBase handle, Rune rune, Vector2 baseline, float scale, Color color, bool fallback = true)
        => _inner.DrawChar(handle, rune, baseline, scale, Next(rune, color), fallback);

    public override float DrawCharOutline(DrawingHandleBase handle, Rune rune, Vector2 baseline, float scale, TextOutline outline, bool fallback = true)
        => _inner.DrawCharOutline(handle, rune, baseline, scale, outline, fallback);

    /// <summary>
    /// The colour to draw the next character in, given the one the markup asks for. One put inside the words, such as a
    /// filter's highlight, wins. The line's opacity is kept, for the chat's fade.
    /// </summary>
    public Color Next(Rune rune, Color color)
    {
        var at = _at;
        // The colours are by UTF-16 character; a rune outside the basic plane takes two.
        _at += rune.Utf16SequenceLength;
        return color == _plain && at < _colors.Length && _colors[at] is { } styled
            ? styled.WithAlpha(color.A)
            : color;
    }
}
