using System.Linq;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.Mentors;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Mentors;

/// <summary>
/// Pending mentor applications in the ticket panel's layout: the list on the left, the selected one's answers and
/// record in the middle, Approve or Deny with a reason and a reapply wait on the right.
/// In the staff Mentors tab and, for Senior Mentors, in the mentor window (D3).
/// </summary>
public sealed class MentorApplicationsControl : BoxContainer
{
    [Dependency] private IEntitySystemManager _systems = default!;

    private readonly ListContainer _list = new() { Toggle = true, Group = true, VerticalExpand = true };
    private readonly Label _empty;
    private readonly Label _placeholder;
    private readonly PanelContainer _answersPanel;
    private readonly BoxContainer _answers = MentorUi.Column(4);
    private readonly Label _name = MentorUi.Line();
    private readonly Label _summary = MentorUi.Line(sub: true);
    private readonly LineEdit _days = new() { HorizontalExpand = true };
    private readonly LineEdit _reason = new() { HorizontalExpand = true };
    private readonly Button _approve;
    private readonly ConfirmButton _deny;
    private readonly RichTextLabel _result = new() { HorizontalExpand = true, Margin = new Thickness(0, 6, 0, 0) };

    private List<MentorApplicationRow> _rows = new();
    private int? _selected;
    private WGClientMentorPageSystem? _system;

    public MentorApplicationsControl()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;

        // Left: the waiting applications.
        _list.GenerateItem = GenerateRow;
        _list.ItemPressed = (_, data) =>
        {
            if (data is MentorApplicationRowData row)
                Select(row.Id);
        };
        _empty = MentorUi.Note(Loc.GetString("wg-mentor-review-none"));
        var left = MentorUi.Column(4);
        left.MinWidth = 190;
        left.SizeFlagsStretchRatio = 1;
        left.VerticalExpand = true;
        left.AddChild(_list);
        left.AddChild(_empty);

        // Middle: the answers.
        _placeholder = MentorUi.Note(Loc.GetString("wg-mentor-review-none-selected"), centered: true);
        _answers.Margin = new Thickness(8, 6);
        _answersPanel = MentorUi.ContentPanel(MentorUi.Scroll(_answers));
        var middle = MentorUi.Column();
        middle.MinWidth = 260;
        middle.SizeFlagsStretchRatio = 2;
        middle.VerticalExpand = true;
        middle.Margin = new Thickness(4, 0);
        middle.AddChild(_placeholder);
        middle.AddChild(_answersPanel);

        // Right: the review.
        var side = MentorUi.Column();
        side.Margin = new Thickness(4, 0, 4, 4);
        side.AddChild(MentorUi.Heading(Loc.GetString("wg-mentor-review-section"), first: true));
        side.AddChild(_name);
        side.AddChild(_summary);

        side.AddChild(new Label { Text = Loc.GetString("wg-mentor-review-days"), StyleClasses = { "LabelSubText" }, Margin = new Thickness(0, 6, 0, 0) });
        _days.PlaceHolder = Loc.GetString("wg-mentor-review-days-default");
        _days.IsValid = text => text.Length <= 4 && text.All(char.IsDigit);
        side.AddChild(_days);

        _reason.PlaceHolder = Loc.GetString("wg-mentor-tab-reason");
        _reason.OnTextChanged += _ => UpdateActions();
        side.AddChild(_reason);

        _approve = MentorUi.Action(Loc.GetString("wg-mentor-tab-approve"));
        _approve.OnPressed += _ =>
        {
            if (Selected() is { } application)
                _system?.Review(application.Id, true, "", 0);
        };
        _deny = MentorUi.Confirm(Loc.GetString("wg-mentor-tab-deny"), Loc.GetString("wg-mentor-review-deny-confirm"));
        _deny.OnPressed += _ =>
        {
            if (Selected() is not { } application || _reason.Text.Trim().Length == 0)
                return;

            _system?.Review(application.Id, false, _reason.Text, int.TryParse(_days.Text, out var wait) ? wait : 0);
        };
        var actions = MentorUi.Grid();
        actions.AddChild(_approve);
        actions.AddChild(_deny);
        side.AddChild(actions);
        side.AddChild(_result);

        var right = MentorUi.Scroll(side);
        right.MinWidth = 250;
        right.SizeFlagsStretchRatio = 1;

        var content = MentorUi.Split(middle, right);
        content.SizeFlagsStretchRatio = 3;
        AddChild(MentorUi.Dark(MentorUi.Split(left, content)));

        ShowSelected();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        if (!_systems.TryGetEntitySystem(out _system))
            return;

        _system.ApplicationsReceived += OnApplications;
        _system.StaffResult += OnResult;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_system != null)
        {
            _system.ApplicationsReceived -= OnApplications;
            _system.StaffResult -= OnResult;
        }

        _system = null;
    }

    public void Request()
    {
        _result.SetMessage(FormattedMessage.Empty);
        _system?.RequestStaff(MentorStaffView.Applications);
    }

    private void OnResult(string message)
    {
        _result.SetMessage(FormattedMessage.FromUnformatted(message), Color.Khaki);
    }

    private void OnApplications(WGMentorStaffApplicationsEvent ev)
    {
        _rows = ev.Rows;
        if (_selected is { } id && _rows.All(r => r.Id != id))
            _selected = null;

        var data = new List<ListData>();
        if (_rows.Count > 0)
        {
            data.Add(new MentorListGroupData(Loc.GetString("wg-mentor-review-group"), _rows.Count));
            data.AddRange(_rows.Select(r => new MentorApplicationRowData(r.Id)));
        }

        _list.PopulateList(data);
        _empty.Visible = _rows.Count == 0;
        ShowSelected();
    }

    private void GenerateRow(ListData data, ListContainerButton button)
    {
        var label = MentorUi.ListRow(data, button);
        if (data is not MentorApplicationRowData row || _rows.FirstOrDefault(r => r.Id == row.Id) is not { } application)
            return;

        label.Text = Loc.GetString("wg-mentor-review-row",
            ("id", application.Id), ("player", application.Name), ("hours", application.Hours));
        if (application.Record.Count > 0)
            label.FontColorOverride = MentorUi.Warm;

        var tooltip = Header(application);
        if (application.Record.Count > 0)
            tooltip += "\n" + string.Join("\n", application.Record);
        button.ToolTip = tooltip;
    }

    private void Select(int id)
    {
        if (_selected != id)
        {
            _reason.Clear();
            _days.Clear();
        }

        _selected = id;
        ShowSelected();
    }

    private MentorApplicationRow? Selected()
    {
        return _selected is { } id ? _rows.FirstOrDefault(r => r.Id == id) : null;
    }

    private void ShowSelected()
    {
        var application = Selected();
        _placeholder.Visible = application == null;
        _answersPanel.Visible = application != null;
        MentorUi.SetLine(_name, application?.Name ?? Loc.GetString("wg-mentor-review-pick-first"));
        MentorUi.SetLine(_summary, application != null ? Header(application) : "");
        _answers.RemoveAllChildren();
        UpdateActions();

        if (application == null)
            return;

        _answers.AddChild(MentorUi.Heading(application.Name, first: true));
        foreach (var id in MentorForm.Questions)
        {
            _answers.AddChild(MentorUi.Text(Loc.GetString($"form-{id}"), Color.Gray));
            if (application.Answers.TryGetValue(id, out var answer) && answer.Trim().Length > 0)
                _answers.AddChild(MentorUi.Text(answer));
            else
                _answers.AddChild(MentorUi.Note(Loc.GetString("wg-mentor-review-no-answer")));
        }

        _answers.AddChild(MentorUi.Heading(Loc.GetString("wg-mentor-review-record")));
        if (application.Record.Count == 0)
            _answers.AddChild(MentorUi.Note(Loc.GetString("wg-mentor-review-record-none")));

        foreach (var concern in application.Record)
        {
            _answers.AddChild(MentorUi.Text(concern, MentorUi.Warm));
        }
    }

    private void UpdateActions()
    {
        var picked = Selected() != null;
        var reason = _reason.Text.Trim().Length > 0;
        _approve.Disabled = !picked;
        _approve.ToolTip = Loc.GetString(picked ? "wg-mentor-review-approve-tooltip" : "wg-mentor-review-pick-first");
        _deny.Disabled = !picked || !reason;
        _deny.ToolTip = Loc.GetString(!picked
            ? "wg-mentor-review-pick-first"
            : reason ? "wg-mentor-review-deny-tooltip" : "wg-mentor-review-no-reason");
    }

    private static string Header(MentorApplicationRow application)
    {
        return Loc.GetString("wg-mentor-review-header",
            ("id", application.Id), ("player", application.Name), ("hours", application.Hours),
            ("date", application.CreatedAt.ToString("yyyy-MM-dd")));
    }
}

/// <summary>A pending application's row in the list.</summary>
public sealed record MentorApplicationRowData(int Id) : ListData;
