using Content.Shared._WG.TitleScreen;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.TitleScreen;

/// <summary>
/// The lobby's list of test merged pull requests, each with a link to it on GitHub. Hidden when the build carries none
/// or while <see cref="Suppressed"/> is set.
/// </summary>
public sealed class WGTestMergePanel : PanelContainer
{
    /// <summary>Only links here are opened.</summary>
    private const string LinkPrefix = "https://github.com/";

    private static readonly Color Accent = Color.FromHex("#f0a830");
    private static readonly Color Muted = Color.FromHex("#9aa3ad");

    private readonly BoxContainer _rows;
    private WGTitleScreenSystem? _system;
    private bool _suppressed;

    /// <summary>Keeps the panel hidden, as in character setup.</summary>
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
            BorderThickness = new Thickness(5, 0, 0, 0),
            ContentMarginLeftOverride = 18,
            ContentMarginRightOverride = 18,
            ContentMarginTopOverride = 10,
            ContentMarginBottomOverride = 12,
        };

        var heading = new Label
        {
            Text = Loc.GetString("wg-title-screen-test-merges"),
            StyleClasses = { "LabelHeading" },
            FontColorOverride = Accent,
        };
        _rows = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
        var scroll = new ScrollContainer
        {
            HScrollEnabled = false,
            ReturnMeasure = true,
            MaxHeight = 150,
            Margin = new Thickness(0, 6, 0, 0),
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

    private static Control Row(WGTestMergeEntry pr)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 10 };
        row.AddChild(new Label
        {
            Text = Loc.GetString("wg-title-screen-test-merge-title", ("number", pr.Number), ("title", pr.Title)),
            ClipText = true,
            HorizontalExpand = true,
        });
        if (!string.IsNullOrWhiteSpace(pr.Author))
        {
            row.AddChild(new Label
            {
                Text = Loc.GetString("wg-title-screen-test-merge-author", ("author", pr.Author)),
                FontColorOverride = Muted,
            });
        }

        if (pr.Url.StartsWith(LinkPrefix, StringComparison.Ordinal))
        {
            var open = new Button
            {
                Text = Loc.GetString("wg-title-screen-test-merge-open"),
                ToolTip = Loc.GetString("wg-title-screen-test-merge-open-tooltip", ("number", pr.Number)),
            };
            var url = pr.Url;
            open.OnPressed += _ => IoCManager.Resolve<IUriOpener>().OpenUri(url);
            row.AddChild(open);
        }

        return row;
    }
}
