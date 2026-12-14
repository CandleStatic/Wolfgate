namespace Content.Shared._WG.ChatFormatting;

/// <summary>Lightens colours that are too close to the chat's dark background to read.</summary>
public static class WGChatContrast
{
    /// <summary>The contrast text needs, by the WCAG's measure.</summary>
    public const float Readable = 4.5f;

    /// <summary>
    /// <paramref name="color"/> (<c>0xRRGGBB</c>), mixed with just enough white to stand out from
    /// <paramref name="background"/>; unchanged when it already does. Mixing with white keeps the hue.
    /// </summary>
    public static int Brighten(int color, int background, float ratio = Readable)
    {
        var target = (Luminance(background) + 0.05f) * ratio - 0.05f;
        if (Luminance(color) >= target)
            return color;

        var low = 0f;
        var high = 1f;
        for (var i = 0; i < 10; i++)
        {
            var middle = (low + high) / 2f;
            if (Luminance(WGChatStyle.Mix(color, 0xFFFFFF, middle)) < target)
                low = middle;
            else
                high = middle;
        }

        return WGChatStyle.Mix(color, 0xFFFFFF, high);
    }

    /// <summary>The contrast between two colours, from 1 for the same to 21 for black on white.</summary>
    public static float Ratio(int a, int b)
    {
        var first = Luminance(a) + 0.05f;
        var second = Luminance(b) + 0.05f;
        return Math.Max(first, second) / Math.Min(first, second);
    }

    private static float Luminance(int color)
    {
        return 0.2126f * Linear(color >> 16 & 0xFF) + 0.7152f * Linear(color >> 8 & 0xFF) + 0.0722f * Linear(color & 0xFF);
    }

    private static float Linear(int channel)
    {
        var value = channel / 255f;
        return value <= 0.04045f ? value / 12.92f : MathF.Pow((value + 0.055f) / 1.055f, 2.4f);
    }
}
