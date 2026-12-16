using Content.Shared._WG.TitleScreen;

namespace Content.Client.Lobby.UI;

public sealed partial class LobbyGui
{
    /// <summary>The title's neon rule charges up when the player presses Join Round or Ready.</summary>
    private void InitializeTitleScreen()
    {
        ReadyButton.OnPressed += _ => TitleRule.PlayIfEnabled(WGNeonEffect.Charge);
    }
}
