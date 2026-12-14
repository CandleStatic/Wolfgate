namespace Content.Shared._WG.ChatFormatting;

/// <summary>
/// Words and the styling a player gave each character of them. <see cref="Styles"/> is null when the message has none.
/// </summary>
public readonly record struct WGStyledText(string Text, WGCharStyle[]? Styles = null)
{
    /// <summary>Part of the words, with their styling.</summary>
    public WGStyledText Slice(int start, int length)
    {
        if (Styles == null)
            return new WGStyledText(Text.Substring(start, length));

        var styles = new WGCharStyle[length];
        Array.Copy(Styles, start, styles, 0, length);
        return new WGStyledText(Text.Substring(start, length), styles);
    }

    /// <summary>The same styling over <paramref name="text"/>, what the words became; see <see cref="WGStyleAlign"/>.</summary>
    public WGStyledText AlignTo(string text)
    {
        return new WGStyledText(text, Styles == null ? null : WGStyleAlign.Map(Text, Styles, text));
    }
}
