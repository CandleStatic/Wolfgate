using Robust.Shared.Configuration;

namespace Content.Shared._WG.ChatFormatting;

/// <summary>How much of the styling in other players' chat the client draws.</summary>
public enum WGChatStyleMode
{
    Full = 0,

    /// <summary>The words as if they were never styled. 1 is kept for colours without motion.</summary>
    Off = 2,
}

/// <summary>Settings for coloured chat.</summary>
[CVarDefs]
public sealed class WGChatStyleCVars
{
    /// <summary>Whether players can colour their in-character chat; off, their tags are dropped and the words go out plain.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.chat.style_enabled", true, CVar.SERVERONLY | CVar.ARCHIVE);

    /// <summary>How much styling this client draws, as a <see cref="WGChatStyleMode"/>.</summary>
    public static readonly CVarDef<int> Shown =
        CVarDef.Create("wg.chat.style_shown", (int) WGChatStyleMode.Full, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Whether this client lightens player colours too dark to read against the chat.</summary>
    public static readonly CVarDef<bool> Brighten =
        CVarDef.Create("wg.chat.style_brighten", true, CVar.CLIENTONLY | CVar.ARCHIVE);
}
