using Content.Shared._WG.TitleScreen;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.TitleScreen;

/// <summary>
/// The lobby's list of test merged pull requests, as wide as the menu. A row folds open on a click to show the pull
/// request's "How to test" section; its Description button opens the whole description. Hidden when the build carries
/// no test merges or while <see cref="Suppressed"/> is set.
/// </summary>
public sealed class WGTestMergePanel : PanelContainer
{
    /// <summary>The heading whose section a folded-open row shows.</summary>
    public const string HowToTestHeading = "How to test";

    private static readonly Color Accent = Color.FromHex("#f0a830");
    private static readonly Color Muted = Color.FromHex("#9aa3ad");

    private readonly BoxContainer _rows;
    private WGTitleScreenSystem? _system;
    private WGTestMergeWindow? _window;
    private bool _suppressed;

    /// <summary>Keeps the panel hidden.</summary>
    public bool Suppressed
    {
        get => _suppressed;
        set
        {
            _suppressed = value;
            UpdateVisible();
        }
    }

    public WGTestMergePanel()
    {
        Visible = false;
        HorizontalExpand = true;
        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = Color.FromHex("#12161fe6"),
            BorderColor = Accent,
            BorderThickness = new Thickness(3, 0, 0, 0),
            ContentMarginLeftOverride = 12,
            ContentMarginRightOverride = 10,
            ContentMarginTopOverride = 8,
            ContentMarginBottomOverride = 10,
        };

        var heading = new Label
        {
            Text = Loc.GetString("wg-title-screen-test-merges"),
            StyleClasses = { "LabelHeading" },
            FontColorOverride = Accent,
        };
        _rows = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
        var scroll = new ScrollContainer
        {
            HScrollEnabled = false,
            ReturnMeasure = true,
            MaxHeight = 220,
            Margin = new Thickness(0, 4, 0, 0),
        };
        scroll.AddChild(_rows);

        var column = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        column.AddChild(heading);
        column.AddChild(scroll);
        AddChild(column);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _system = IoCManager.Resolve<IEntitySystemManager>().GetEntitySystem<WGTitleScreenSystem>();
        _system.TestMergesChanged += Rebuild;
        Rebuild();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_system != null)
            _system.TestMergesChanged -= Rebuild;
        _window?.Close();
    }

    private void Rebuild()
    {
        _rows.RemoveAllChildren();
        foreach (var pr in _system?.TestMerges ?? Array.Empty<WGTestMergeEntry>())
            _rows.AddChild(Row(pr));
        UpdateVisible();
    }

    private void UpdateVisible()
    {
        Visible = !_suppressed && _rows.ChildCount > 0;
    }

    private Control Row(WGTestMergeEntry pr)
    {
        var numbered = Loc.GetString("wg-title-screen-test-merge-title", ("number", pr.Number), ("title", pr.Title));
        var chevron = new WGChevron { Color = Accent, VerticalAlignment = VAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
        // Folded, the title is cut to the row and scrolls on hover; open, it wraps in full. The number is in the tooltip.
        var title = new WGMarqueeLabel { Text = pr.Title, ToolTip = numbered };
        var fullTitle = new RichTextLabel { HorizontalExpand = true, Visible = false, ToolTip = numbered };
        fullTitle.SetMessage(FormattedMessage.FromUnformatted(pr.Title));

        // The whole line folds the row open; the Description button opens the full text instead.
        var fold = new ContainerButton { HorizontalExpand = true, ToggleMode = true };
        var line = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        line.AddChild(chevron);
        line.AddChild(title);
        line.AddChild(fullTitle);
        fold.AddChild(line);

        var description = new Button
        {
            Text = Loc.GetString("wg-title-screen-test-merge-description"),
            ToolTip = Loc.GetString("wg-title-screen-test-merge-description-tooltip", ("number", pr.Number)),
            StyleClasses = { "ButtonSmall" },
            VerticalAlignment = VAlignment.Top,
        };
        description.OnPressed += _ => OpenWindow(pr);

        var header = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        header.AddChild(fold);
        header.AddChild(description);

        var notes = new RichTextLabel { HorizontalExpand = true };
        notes.SetMessage(FormattedMessage.FromMarkupPermissive(Notes(pr)), tagsAllowed: null);
        var details = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Visible = false,
            Margin = new Thickness(20, 2, 0, 6),
        };
        details.AddChild(notes);

        fold.OnToggled += args =>
        {
            chevron.Open = args.Pressed;
            title.Visible = !args.Pressed;
            fullTitle.Visible = args.Pressed;
            details.Visible = args.Pressed;
            // Open, the title takes the whole line and the button sits under the notes instead.
            description.Orphan();
            description.HorizontalAlignment = args.Pressed ? HAlignment.Right : HAlignment.Stretch;
            (args.Pressed ? details : header).AddChild(description);
        };

        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        row.AddChild(header);
        row.AddChild(details);
        return row;
    }

    /// <summary>The "How to test" section as markup, or a muted line saying there is none.</summary>
    private static string Notes(WGTestMergeEntry pr)
    {
        if (!string.IsNullOrWhiteSpace(pr.Body) && WGMarkdown.Section(pr.Body, HowToTestHeading) is { } section)
            return WGMarkdown.ToMarkup(section);

        var key = string.IsNullOrWhiteSpace(pr.Body)
            ? "wg-title-screen-test-merge-no-description"
            : "wg-title-screen-test-merge-no-test-notes";
        return $"[color={Muted.ToHex()}][italic]{FormattedMessage.EscapeText(Loc.GetString(key))}[/italic][/color]";
    }

    private void OpenWindow(WGTestMergeEntry pr)
    {
        _window?.Close();
        _window = new WGTestMergeWindow(pr);
        _window.OnClose += () => _window = null;
        _window.OpenCentered();
    }
}
