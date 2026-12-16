using Content.Shared._WG.TitleScreen;
using Robust.Shared.Utility;

namespace Content.Client.Lobby.UI;

public sealed partial class LobbyGui
{
    /// <summary>Hands the text title to the wordmark, and charges the neon rule when Join Round or Ready is pressed.</summary>
    private void InitializeTitleScreen()
    {
        TitleWordmark.Fallback = ServerName;
        ReadyButton.OnPressed += _ => TitleRule.PlayIfEnabled(WGNeonEffect.Charge);
    }

    /// <summary>Sets the lobby title: the pixel wordmark for Wolfgate's own name where the skin has it, else the text.</summary>
    public void SetTitle(string title)
    {
        ServerName.SetMessage(FormattedMessage.FromUnformatted(title));
        TitleWordmark.Title = title;
    }
}
