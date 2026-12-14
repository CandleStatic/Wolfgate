namespace Content.Shared._WG.ChatFormatting;

/// <summary>
/// Words and the colour a player gave each character of them: <c>0xRRGGBB</c>, or <see cref="None"/> for a character
/// with no colour of its own. <see cref="Colors"/> is null when the message has no styling at all.
/// </summary>
public readonly record struct WGStyledText(string Text, int[]? Colors = null)
{
    /// <summary>The colour of a character that has none.</summary>
    public const int None = -1;

    /// <summary>Part of the words, with their colours.</summary>
    public WGStyledText Slice(int start, int length)
    {
        return new WGStyledText(Text.Substring(start, length), Colors?.AsSpan(start, length).ToArray());
    }

    /// <summary>The same styling over <paramref name="text"/>, what the words became; see <see cref="WGStyleAlign"/>.</summary>
    public WGStyledText AlignTo(string text)
    {
        return new WGStyledText(text, Colors == null ? null : WGStyleAlign.Map(Text, Colors, text));
    }
}
