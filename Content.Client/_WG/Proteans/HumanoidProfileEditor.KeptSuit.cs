using Content.Client._WG.Proteans;
using Content.Client._WG.Proteans.UI;
using Content.Shared._WG.Proteans;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

/// <summary>
/// The Kept suit tab, after Augments: buying the kept harness and its plates. One save pays for both tabs, so each shows
/// what the other adds to the bill.
/// </summary>
public sealed partial class HumanoidProfileEditor
{
    private WGKeptSuitEditor _keptSuit = default!;

    private void InitializeKeptSuit()
    {
        _keptSuit = new WGKeptSuitEditor { HorizontalExpand = true, VerticalExpand = true };
        var tab = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(8),
            Children =
            {
                new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _keptSuit } },
            },
        };

        TabContainer.AddChild(tab);
        tab.SetPositionInParent(AugmentsTab.GetPositionInParent() + 1);
        TabContainer.SetTabTitle(tab, Loc.GetString("wg-kept-suit-tab"));

        _keptSuit.OnChanged += suit =>
        {
            if (Profile == null)
                return;

            Profile = Profile.WithKeptSuit(suit);
            SetDirty();
            UpdateKeptSuit();
        };
        _keptSuit.OnInRoundChanged += UpdateKeptSuit;

        // Confirming saves the profile, which buys and sells on the server; same checks as the Save button.
        _keptSuit.OnConfirm += () =>
        {
            if (Profile == null)
                return;

            if (AnatomyClearedOnSave())
            {
                OpenAnatomySaveConfirm(() => Save?.Invoke());
                return;
            }

            GenitalEditor.ResetPreview();
            Save?.Invoke();
        };
    }

    /// <summary>Shows the profile's suit, and both tabs' shares of the bill on each of them.</summary>
    private void UpdateKeptSuit()
    {
        if (Profile == null)
            return;

        var inRound = _entManager.TrySystem(out WGKeptSuitInRoundSystem? rounds) && rounds.InRound(CharacterSlot);
        var bill = WGKeptSuitRules.CreatorBill(Profile, _prototypeManager, inRound);
        _keptSuit.SetProfile(Profile, bill, inRound);
        AugmentEditor.SetSuitBill(bill);
    }
}
