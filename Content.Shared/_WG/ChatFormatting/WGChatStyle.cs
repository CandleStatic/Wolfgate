using System.Text;

namespace Content.Shared._WG.ChatFormatting;

/// <summary>
/// The style tags a player can type into chat: <c>[color=red]</c> and <c>[gradient=#f00,#00f]</c>. They come off the
/// message here and turn into a colour per character. Any other tag is left in the words for the chat to escape.
/// </summary>
public static class WGChatStyle
{
    public const string ColorTag = "color";
    public const string GradientTag = "gradient";

    /// <summary>The most colours one gradient takes.</summary>
    public const int MaxGradientColors = 8;

    /// <summary>The longest a tag can be, so a lone bracket doesn't search the whole message for its end.</summary>
    private const int MaxTagLength = 160;

    /// <summary>One tag as typed: its name, its colours (null for a close tag) and the index just after it.</summary>
    private readonly record struct Tag(string Name, int[]? Colors, int End);

    /// <summary>A stretch of the words under one tag.</summary>
    private sealed class Stretch
    {
        public string Name = string.Empty;
        public int[] Colors = Array.Empty<int>();
        public int Start;
        public int End;
    }

    /// <summary>
    /// Takes the style tags off a typed message. A tag left open runs to the end, a close tag with nothing to close is
    /// dropped, and the innermost tag colours a character under several. A backslash before a tag leaves it as text.
    /// </summary>
    public static WGStyledText Parse(string typed)
    {
        if (!typed.Contains('['))
            return new WGStyledText(typed);

        var words = new StringBuilder(typed.Length);
        var owners = new List<int>(typed.Length);
        var stretches = new List<Stretch>();
        var open = new List<int>();
        var found = false;

        for (var i = 0; i < typed.Length; i++)
        {
            // An escaped character and its backslash both stay; the chat's own escaping deals with them.
            var escaped = typed[i] == '\\' && i + 1 < typed.Length && typed[i + 1] is '[' or '\\';
            if (!escaped && TryReadTag(typed, i, out var tag))
            {
                found = true;
                i = tag.End - 1;
                if (tag.Colors != null)
                {
                    open.Add(stretches.Count);
                    stretches.Add(new Stretch { Name = tag.Name, Colors = tag.Colors, Start = words.Length, End = -1 });
                    continue;
                }

                for (var level = open.Count - 1; level >= 0; level--)
                {
                    if (stretches[open[level]].Name != tag.Name)
                        continue;

                    stretches[open[level]].End = words.Length;
                    open.RemoveAt(level);
                    break;
                }

                continue;
            }

            var owner = open.Count > 0 ? open[^1] : -1;
            words.Append(typed[i]);
            owners.Add(owner);
            if (!escaped)
                continue;

            i++;
            words.Append(typed[i]);
            owners.Add(owner);
        }

        if (!found)
            return new WGStyledText(typed);

        var text = words.ToString();
        var colors = new int[text.Length];
        var styled = false;
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = WGStyledText.None;
            if (owners[i] < 0)
                continue;

            var stretch = stretches[owners[i]];
            var end = stretch.End < 0 ? text.Length : stretch.End;
            colors[i] = Blend(stretch.Colors, i - stretch.Start, end - stretch.Start);
            styled = true;
        }

        return new WGStyledText(text, styled ? colors : null);
    }

    /// <summary>How many characters at the start of <paramref name="typed"/> are style tags; 0 when it opens with none.</summary>
    public static int LeadingTags(string typed)
    {
        var end = 0;
        while (TryReadTag(typed, end, out var tag))
        {
            end = tag.End;
        }

        return end;
    }

    /// <summary>
    /// Whether <paramref name="typed"/> opens with a style tag's name, even if the tag isn't finished or can't be read, as
    /// in <c>[color=red hi</c>. Such a message was never meant for a channel whose prefix is a bracket.
    /// </summary>
    public static bool OpensLikeTag(string typed)
    {
        if (!typed.StartsWith('['))
            return false;

        var end = 1;
        while (end < typed.Length && typed[end] is '/' or ' ')
        {
            end++;
        }

        var start = end;
        while (end < typed.Length && char.IsLetter(typed[end]))
        {
            end++;
        }

        var name = typed.Substring(start, end - start).ToLowerInvariant();
        var after = typed.Substring(end).TrimStart();
        return name is ColorTag or GradientTag && after.Length > 0 && after[0] is '=' or ']';
    }

    /// <summary>The colour <paramref name="index"/> of <paramref name="length"/> steps along a row of colours.</summary>
    private static int Blend(int[] colors, int index, int length)
    {
        if (colors.Length == 1 || length <= 1)
            return colors[0];

        var along = (float) index / (length - 1) * (colors.Length - 1);
        var step = Math.Min((int) along, colors.Length - 2);
        return Mix(colors[step], colors[step + 1], along - step);
    }

    /// <summary>A colour <paramref name="amount"/> of the way from one to another.</summary>
    public static int Mix(int from, int to, float amount)
    {
        return Channel(16) << 16 | Channel(8) << 8 | Channel(0);

        int Channel(int shift)
        {
            var a = from >> shift & 0xFF;
            var b = to >> shift & 0xFF;
            return (int) MathF.Round(a + (b - a) * amount);
        }
    }

    /// <summary>A colour as <c>0xRRGGBB</c>; its opacity is dropped, so text can't be hidden.</summary>
    public static int Pack(Color color)
    {
        return Channel(color.R) << 16 | Channel(color.G) << 8 | Channel(color.B);

        int Channel(float value)
        {
            return (int) MathF.Round(Math.Clamp(value, 0f, 1f) * 255f);
        }
    }

    /// <summary>The colour of a packed <c>0xRRGGBB</c>.</summary>
    public static Color Unpack(int color)
    {
        return new Color((byte) (color >> 16 & 0xFF), (byte) (color >> 8 & 0xFF), (byte) (color & 0xFF));
    }

    private static bool TryReadTag(string typed, int start, out Tag tag)
    {
        tag = default;
        if (start >= typed.Length || typed[start] != '[')
            return false;

        var end = typed.IndexOf(']', start, Math.Min(MaxTagLength, typed.Length - start));
        if (end < 0)
            return false;

        var content = typed.Substring(start + 1, end - start - 1).Trim();
        if (content.StartsWith('/'))
        {
            var closed = content.Substring(1).Trim().ToLowerInvariant();
            if (closed is not (ColorTag or GradientTag))
                return false;

            tag = new Tag(closed, null, end + 1);
            return true;
        }

        var equals = content.IndexOf('=');
        if (equals < 0)
            return false;

        var name = content.Substring(0, equals).Trim().ToLowerInvariant();
        var values = content.Substring(equals + 1).Trim().Trim('"').Split(',');
        if (name is not (ColorTag or GradientTag)
            || name == ColorTag && values.Length != 1
            || name == GradientTag && values.Length is < 2 or > MaxGradientColors)
            return false;

        var colors = new int[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            if (!Color.TryParse(values[i].Trim(), out var color))
                return false;

            colors[i] = Pack(color);
        }

        tag = new Tag(name, colors, end + 1);
        return true;
    }
}
