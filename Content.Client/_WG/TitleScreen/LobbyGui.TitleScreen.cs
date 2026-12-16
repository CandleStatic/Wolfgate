using Content.Shared._WG.TitleScreen;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.Lobby.UI;

public sealed partial class LobbyGui
{
    /// <summary>Hands the text title to the wordmark, and charges the neon rule when the player joins or readies up.</summary>
    private void InitializeTitleScreen()
    {
        TitleWordmark.Fallback = ServerName;
        ReadyButton.OnPressed += _ =>
        {
            // The toggle has already flipped: a press that leaves it up is the player unreadying.
            if (!ReadyButton.ToggleMode || ReadyButton.Pressed)
                TitleRule.PlayIfEnabled(WGNeonEffect.Charge);
        };
    }

    /// <summary>Sets the lobby title: the pixel wordmark for Wolfgate's own name where the skin has it, else the text.</summary>
    public void SetTitle(string title)
    {
        ServerName.SetMessage(FormattedMessage.FromUnformatted(title));
        TitleWordmark.Title = title;
    }

    /// <summary>Keeps the menu's copy of the countdown in step with the one over the character.</summary>
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        SyncCountdown();
    }

    /// <summary>Shows the round start countdown in the menu while the character column, which normally holds it, is hidden.</summary>
    public void SyncCountdown()
    {
        var text = StartTime.Text ?? string.Empty;
        if (MenuStartTime.Text != text)
            MenuStartTime.Text = text;
        MenuStartTime.Visible = !CharacterHero.Visible && text.Length > 0;
    }
}
