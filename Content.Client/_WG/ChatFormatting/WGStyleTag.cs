using Content.Client.Stylesheets;
using Content.Shared._WG.ChatFormatting;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Configuration;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatFormatting;

/// <summary>
/// Draws the colours a player typed over their words, as this client's settings allow. The settings are read as the
/// text is drawn, so changing one changes the lines already in the chat.
/// </summary>
public sealed partial class WGStyleTag : IMarkupTagHandler
{
    /// <summary>How many tags' colours are kept between frames.</summary>
    private const int CacheSize = 512;

    [Dependency] private IConfigurationManager _cfg = default!;

    private readonly Dictionary<(string Runs, bool Brighten), Color?[]> _colors = new();

    public string Name => WGChatStyleWire.TagName;

    public void PushDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        // Every push has its pop, so a tag that draws nothing pushes the font it found.
        var font = context.Font.Peek();
        var colors = Shown(node, _cfg);
        context.Font.Push(colors == null || !context.Color.TryPeek(out var color) ? font : new WGStyleFont(font, colors, color));
    }

    public void PopDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        context.Font.Pop();
    }

    private Color?[]? Shown(MarkupNode node, IConfigurationManager cfg)
    {
        if (cfg.GetCVar(WGChatStyleCVars.Shown) == (int) WGChatStyleMode.Off || node.Value.StringValue is not { } runs)
            return null;

        var key = (runs, cfg.GetCVar(WGChatStyleCVars.Brighten));
        if (_colors.TryGetValue(key, out var colors))
            return colors;

        if (_colors.Count >= CacheSize)
            _colors.Clear();

        colors = Read(runs, key.Item2);
        _colors[key] = colors;
        return colors;
    }

    /// <summary>The colour of each character a tag covers, or null for one with none, lightened when asked for.</summary>
    public static Color?[] Read(string runs, bool brighten)
    {
        var background = WGChatStyle.Pack(StyleNano.ChatBackgroundColor);
        var packed = WGChatStyleWire.Decode(runs);
        var colors = new Color?[packed.Length];
        for (var i = 0; i < packed.Length; i++)
        {
            if (packed[i] >= 0)
                colors[i] = WGChatStyle.Unpack(brighten ? WGChatContrast.Brighten(packed[i], background) : packed[i]);
        }

        return colors;
    }
}
