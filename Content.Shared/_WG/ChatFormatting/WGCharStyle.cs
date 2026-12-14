namespace Content.Shared._WG.ChatFormatting;

/// <summary>How a character of styled chat moves.</summary>
public enum WGMotion : byte
{
    None,
    Shake,
    Wave,

    /// <summary>Flickers to other letters and back.</summary>
    Scramble,
}

/// <summary>
/// The styling a player gave one character: a colour, or the drifting rainbow in place of one, and a motion. The default
/// is no styling at all.
/// </summary>
public readonly record struct WGCharStyle(int Value)
{
    private const int ColorMask = 0xFFFFFF;
    private const int ColorBit = 1 << 24;
    private const int RainbowBit = 1 << 25;
    private const int MotionShift = 26;

    /// <summary>A character in the colour <paramref name="rgb"/>, <c>0xRRGGBB</c>.</summary>
    public static WGCharStyle Colored(int rgb)
    {
        return new WGCharStyle(rgb & ColorMask | ColorBit);
    }

    public bool IsNone => Value == 0;

    public bool HasColor => (Value & ColorBit) != 0;

    public bool Rainbow => (Value & RainbowBit) != 0;

    /// <summary>The colour as <c>0xRRGGBB</c>; only meant for a character that <see cref="HasColor"/>.</summary>
    public int Color => Value & ColorMask;

    public WGMotion Motion => (WGMotion) (Value >> MotionShift & 3);

    /// <summary>Whether the character changes from one frame to the next.</summary>
    public bool Moves => Rainbow || Motion != WGMotion.None;

    public WGCharStyle WithColor(int rgb)
    {
        return Colored(rgb).WithMotion(Motion);
    }

    public WGCharStyle WithRainbow()
    {
        return new WGCharStyle(RainbowBit).WithMotion(Motion);
    }

    public WGCharStyle WithMotion(WGMotion motion)
    {
        return new WGCharStyle(Value & ~(3 << MotionShift) | (int) motion << MotionShift);
    }
}
