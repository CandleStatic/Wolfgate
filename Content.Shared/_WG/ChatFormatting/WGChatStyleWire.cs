using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Content.Shared._WG.ChatFormatting;

/// <summary>
/// The one tag styled words are sent in, <c>[wgstyle="5:ff0000:0000ff,3"]</c>, with the words whole inside it so
/// filters and codewords still match. Its runs are a length alone, a length and a colour, or a length and the two
/// colours it blends between. Only the server writes it; one a player types is escaped.
/// </summary>
public static class WGChatStyleWire
{
    public const string TagName = "wgstyle";

    /// <summary>The most characters a tag's runs cover; more is cut off.</summary>
    private const int MaxLength = 50_000;

    /// <summary>The longest blend tried, which bounds the work of writing a long message.</summary>
    private const int MaxBlend = 128;

    /// <summary>How far a channel may be from the blend it is sent as.</summary>
    private const int Tolerance = 1;

    // An escaped character is matched first, so a tag a player typed, which is escaped, is never taken for a real one.
    private static readonly Regex Tags = new(@"\\.|\[/?" + TagName + @"[^\]]*\]", RegexOptions.Singleline);

    /// <summary>The colours as the tag's runs.</summary>
    public static string Encode(IReadOnlyList<int> colors)
    {
        var runs = new StringBuilder();
        for (var start = 0; start < colors.Count;)
        {
            var flat = 1;
            while (start + flat < colors.Count && colors[start + flat] == colors[start])
            {
                flat++;
            }

            var blend = BlendLength(colors, start);
            if (runs.Length > 0)
                runs.Append(',');

            var length = Math.Max(flat, blend);
            runs.Append(length.ToString(CultureInfo.InvariantCulture));
            if (colors[start] >= 0)
            {
                runs.Append(':').Append(colors[start].ToString("x6", CultureInfo.InvariantCulture));
                if (blend > flat)
                    runs.Append(':').Append(colors[start + length - 1].ToString("x6", CultureInfo.InvariantCulture));
            }

            start += length;
        }

        return runs.ToString();
    }

    /// <summary>The colour of every character the runs cover; what can't be read ends them.</summary>
    public static int[] Decode(string runs)
    {
        var colors = new List<int>();
        foreach (var run in runs.Split(','))
        {
            var parts = run.Split(':');
            if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var length)
                || parts.Length > 3
                || length > MaxLength - colors.Count)
                break;

            var from = WGStyledText.None;
            if (parts.Length > 1 && !TryReadColor(parts[1], out from))
                break;

            var to = from;
            if (parts.Length > 2 && !TryReadColor(parts[2], out to))
                break;

            for (var i = 0; i < length; i++)
            {
                colors.Add(from == to ? from : Step(from, to, i, length));
            }
        }

        return colors.ToArray();
    }

    /// <summary><paramref name="markup"/> without its style tags; the words inside them stay.</summary>
    public static string Strip(string markup)
    {
        return markup.Contains(TagName)
            ? Tags.Replace(markup, match => match.Value[0] == '\\' ? match.Value : string.Empty)
            : markup;
    }

    /// <summary>How many characters from <paramref name="start"/> one even blend covers.</summary>
    private static int BlendLength(IReadOnlyList<int> colors, int start)
    {
        var length = 1;
        if (colors[start] < 0)
            return length;

        while (length < MaxBlend && start + length < colors.Count && colors[start + length] >= 0
               && IsBlend(colors, start, length + 1))
        {
            length++;
        }

        return length;
    }

    private static bool IsBlend(IReadOnlyList<int> colors, int start, int length)
    {
        var from = colors[start];
        var to = colors[start + length - 1];
        for (var i = 1; i < length - 1; i++)
        {
            var sent = Step(from, to, i, length);
            var actual = colors[start + i];
            for (var shift = 0; shift <= 16; shift += 8)
            {
                if (Math.Abs((sent >> shift & 0xFF) - (actual >> shift & 0xFF)) > Tolerance)
                    return false;
            }
        }

        return true;
    }

    private static int Step(int from, int to, int index, int length)
    {
        return length <= 1 ? from : WGChatStyle.Mix(from, to, (float) index / (length - 1));
    }

    private static bool TryReadColor(string hex, out int color)
    {
        color = WGStyledText.None;
        return hex.Length == 6
               && int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out color);
    }
}
