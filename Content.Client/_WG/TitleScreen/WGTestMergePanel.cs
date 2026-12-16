using Content.Shared._WG.TitleScreen;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.TitleScreen;

/// <summary>The lobby's list of the pull requests this build carries as test merges.</summary>
/// <remarks>
/// A row folds open on a click to show the pull request's "How to test" section; its Description button opens the whole
/// description. Hidden when the build carries no test merges or while <see cref="Suppressed"/> is set.
/// </remarks>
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

    /// <summary>Builds the panel's heading and its empty list.</summary>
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

    /// <summary>Starts following the test merge list and fills the rows.</summary>
    protected override void EnteredTree()
    {
        base.EnteredTree();
        _system = IoCManager.Resolve<IEntitySystemManager>().GetEntitySystem<WGTitleScreenSystem>();
        _system.TestMergesChanged += Rebuild;
        Rebuild();
    }

    /// <summary>Stops following the list and closes any description window it opened.</summary>
    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_system != null)
            _system.TestMergesChanged -= Rebuild;
        _window?.Close();
    }

    /// <summary>Rebuilds a row for each test merge, and hides the panel when there are none.</summary>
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

    /// <summary>One pull request's row: the folding header with its title and Open PR button, and the notes under it.</summary>
    private Control Row(WGTestMergeEntry pr)
    {
        var chevron = new WGChevron { Color = Accent, VerticalAlignment = VAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
        // Folded, the title is cut to the row and scrolls on hover; open, it wraps in full.
        var title = new WGMarqueeLabel { Text = pr.Title };
        var fullTitle = new RichTextLabel { HorizontalExpand = true, Visible = false };
        fullTitle.SetMessage(FormattedMessage.FromUnformatted(pr.Title));

        // The whole line folds the row open.
        var fold = new ContainerButton { HorizontalExpand = true, ToggleMode = true };
        var line = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        line.AddChild(chevron);
        line.AddChild(title);
        line.AddChild(fullTitle);
        fold.AddChild(line);

        var header = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        header.AddChild(fold);

        // Folded, the row offers its pull request on GitHub; open, its description in the game instead.
        Button? openPr = null;
        if (pr.Url.StartsWith(WGTestMergeWindow.LinkPrefix, StringComparison.Ordinal))
        {
            openPr = new Button
            {
                Text = Loc.GetString("wg-title-screen-test-merge-open-pr"),
                ToolTip = Loc.GetString("wg-title-screen-test-merge-open-pr-tooltip", ("number", pr.Number)),
                StyleClasses = { "ButtonSmall" },
                VerticalAlignment = VAlignment.Top,
            };
            var url = pr.Url;
            openPr.OnPressed += _ => IoCManager.Resolve<IUriOpener>().OpenUri(url);
            header.AddChild(openPr);
        }

        var notes = new RichTextLabel { HorizontalExpand = true };
        notes.SetMessage(FormattedMessage.FromMarkupPermissive(Notes(pr)), tagsAllowed: null);
        var description = new Button
        {
            Text = Loc.GetString("wg-title-screen-test-merge-description"),
            ToolTip = Loc.GetString("wg-title-screen-test-merge-description-tooltip", ("number", pr.Number)),
            StyleClasses = { "ButtonSmall" },
            HorizontalAlignment = HAlignment.Right,
        };
        description.OnPressed += _ => OpenWindow(pr);

        var details = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Visible = false,
            Margin = new Thickness(20, 2, 0, 6),
        };
        details.AddChild(notes);
        details.AddChild(description);

        fold.OnToggled += args =>
        {
            chevron.Open = args.Pressed;
            title.Visible = !args.Pressed;
            fullTitle.Visible = args.Pressed;
            details.Visible = args.Pressed;
            if (openPr != null)
                openPr.Visible = !args.Pressed;
        };

        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        row.AddChild(header);
        row.AddChild(details);
        return row;
    }

    /// <summary>The "How to test" section as markup, or a muted line saying there is none.</summary>
    public static string Notes(WGTestMergeEntry pr)
    {
        if (!string.IsNullOrWhiteSpace(pr.Body) && WGMarkdown.Section(pr.Body, HowToTestHeading) is { } section)
            return WGMarkdown.ToMarkup(section);

        // A cut description says so first: what the build kept may be blank while the notes came after it.
        var key = pr.Truncated ? "wg-title-screen-test-merge-notes-cut"
            : string.IsNullOrWhiteSpace(pr.Body) ? "wg-title-screen-test-merge-no-description"
            : "wg-title-screen-test-merge-no-test-notes";
        return $"[color={Muted.ToHex()}][italic]{FormattedMessage.EscapeText(Loc.GetString(key))}[/italic][/color]";
    }

    /// <summary>Opens the whole description in its own window, closing one already open.</summary>
    private void OpenWindow(WGTestMergeEntry pr)
    {
        _window?.Close();
        _window = new WGTestMergeWindow(pr);
        _window.OnClose += () => _window = null;
        _window.OpenCentered();
    }
}
