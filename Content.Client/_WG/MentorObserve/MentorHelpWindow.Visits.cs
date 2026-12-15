using System.Linq;
using Content.Shared._WG.MentorHelp;
using Content.Shared._WG.MentorObserve;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.MentorHelp;

/// <summary>
/// Watching and critters in the Mentor Help window: a section in the asker's column for the prompt and their controls,
/// and one in the responder's action column for watching, joining as a critter, or going back.
/// </summary>
public sealed partial class MentorHelpWindow
{
    /// <summary>Ticket, kind, critter, and whether staff go without asking.</summary>
    public event Action<int, MentorVisitKind, string?, bool>? VisitRequested;
    public event Action<bool>? VisitAnswered;
    public event Action<bool>? VisitsEnded;
    public event Action? ReturnPressed;

    // The asker's side.
    private readonly BoxContainer _visitBox = Column();
    private readonly RichTextLabel _visitText = new();
    private readonly GridContainer _visitButtons = Grid(2);

    // The responder's side.
    private readonly BoxContainer _visitSection = Column();
    private readonly GridContainer _visitWatch = Grid(2);
    private readonly OptionButton _critterPick = new() { HorizontalExpand = true };
    private readonly GridContainer _visitCritter = Grid(2);
    private string? _visitKey;

    private Control BuildVisitBox()
    {
        _visitBox.AddChild(Heading("wg-mentor-visit-section-asker"));
        _visitBox.AddChild(_visitText);
        _visitBox.AddChild(_visitButtons);
        return _visitBox;
    }

    private Control BuildVisitSection()
    {
        _visitSection.AddChild(Heading("wg-mentor-visit-section"));
        _visitSection.AddChild(_visitWatch);
        _critterPick.ToolTip = Loc.GetString("wg-mentor-critter-pick");
        _critterPick.OnItemSelected += args => _critterPick.SelectId(args.Id);
        _visitSection.AddChild(_critterPick);
        _visitSection.AddChild(_visitCritter);
        return _visitSection;
    }

    /// <summary>The asker's side: answer a prompt, see that a mentor is watching or riding, end it.</summary>
    private void UpdateVisitBox(bool open)
    {
        var visits = _state.Visits;
        _visitButtons.RemoveAllChildren();
        _visitBox.Visible = open && (_state.VisitPrompt != null || visits.Watched || visits.CritterWithMe);
        if (!_visitBox.Visible)
            return;

        if (_state.VisitPrompt is { } prompt)
        {
            _visitText.SetMessage(FormattedMessage.FromUnformatted(prompt.Kind == MentorVisitKind.Critter
                ? Loc.GetString("wg-mentor-critter-prompt", ("animal", prompt.Animal))
                : Loc.GetString("wg-mentor-watch-prompt")));
            _visitButtons.AddChild(GridButton("wg-mentor-watch-allow", null, () => VisitAnswered?.Invoke(true)));
            _visitButtons.AddChild(GridButton("wg-mentor-watch-deny", null, () => VisitAnswered?.Invoke(false)));
            return;
        }

        _visitText.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("wg-mentor-watch-active")));
        if (visits.CritterRiding)
            _visitButtons.AddChild(GridButton("wg-mentor-critter-take-out", null, () => VisitsEnded?.Invoke(true)));

        _visitButtons.AddChild(GridButton("wg-mentor-watch-stop", null, () => VisitsEnded?.Invoke(false)));
    }

    /// <summary>
    /// The mentor's side on the selected ticket: watch, join as a critter, or go back. Staff can also go at once,
    /// without waiting for the asker. Rebuilt only when what it offers changes, so the critter pick stays put.
    /// </summary>
    private void FillVisitActions(MentorHelpTicketView ticket)
    {
        var visits = _state.Visits;
        var key = $"{ticket.Id}|{ticket.Mine}|{ticket.Status}|{ticket.ClaimedByMe}|{_state.Staff}|{visits.VisitingTicket}|{visits.VisitingAsGhost}|{visits.Pending.Contains(ticket.Id)}|{string.Join(",", _state.Critters.Select(c => c.Id))}";
        if (key == _visitKey)
            return;

        _visitKey = key;
        _visitWatch.RemoveAllChildren();
        _visitCritter.RemoveAllChildren();
        _critterPick.Visible = false;
        _visitSection.Visible = false;

        if (ticket.Mine || ticket.Status == MentorTicketStatus.Closed || !ticket.ClaimedByMe && !_state.Staff)
            return;

        if (visits.VisitingTicket == ticket.Id)
        {
            _visitWatch.AddChild(GridButton(visits.VisitingAsGhost ? "wg-mentor-unbind" : "wg-mentor-action-return", null, () => ReturnPressed?.Invoke()));
            _visitSection.Visible = true;
            return;
        }

        if (visits.VisitingTicket != null)
            return;

        // While the asker hasn't answered, only staff's go-now buttons are offered.
        var waiting = visits.Pending.Contains(ticket.Id);
        if (waiting && !_state.Staff)
            return;

        if (!waiting)
            _visitWatch.AddChild(GridButton("wg-mentor-watch", null, () => VisitRequested?.Invoke(ticket.Id, MentorVisitKind.Watch, null, false)));

        if (_state.Staff)
            _visitWatch.AddChild(GridButton("wg-mentor-watch-force", null, () => VisitRequested?.Invoke(ticket.Id, MentorVisitKind.Watch, null, true)));

        _visitSection.Visible = true;
        if (_state.Critters.Count == 0)
            return;

        var selected = _critterPick.SelectedId;
        _critterPick.Clear();
        for (var i = 0; i < _state.Critters.Count; i++)
        {
            _critterPick.AddItem(_state.Critters[i].Name, i);
        }

        _critterPick.SelectId(selected >= 0 && selected < _state.Critters.Count ? selected : 0);
        _critterPick.Visible = true;
        if (!waiting)
            _visitCritter.AddChild(GridButton("wg-mentor-critter", null, () => RequestCritter(ticket.Id, false)));

        if (_state.Staff)
            _visitCritter.AddChild(GridButton("wg-mentor-critter-force", null, () => RequestCritter(ticket.Id, true)));
    }

    /// <summary>Asks to join as the picked critter, if the list still has it.</summary>
    private void RequestCritter(int ticket, bool force)
    {
        var index = _critterPick.SelectedId;
        if (index < 0 || index >= _state.Critters.Count)
            return;

        VisitRequested?.Invoke(ticket, MentorVisitKind.Critter, _state.Critters[index].Id, force);
    }
}
