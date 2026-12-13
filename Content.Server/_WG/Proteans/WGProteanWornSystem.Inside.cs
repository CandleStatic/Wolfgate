using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Shared._Starlight.CollectiveMind;
using Content.Shared._WG.Proteans;
using Content.Shared.Chat;
using Content.Shared.Database;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.Proteans;

/// <summary>
/// The private line between a host's player, waiting inside their body, and the Protean driving it. Both type it as a
/// collective mind message (<c>+</c>); whatever the passenger says or whispers goes down it too, as they have no other
/// voice. Nobody else hears it, ghosts and admins included; the admin log keeps it as chat.
/// </summary>
public sealed partial class WGProteanWornSystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private CollectiveMindUpdateSystem _minds = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    /// <summary>
    /// Gives the driven body the line, over any collective mind it has; the passenger's prototype comes with it. The
    /// host's own mind comes back when control ends.
    /// </summary>
    private void OpenInsideLine(Entity<WGProteanControlledComponent> ent, WGProteanWearableComponent wearable)
    {
        ent.Comp.AddedMind = !TryComp(ent, out CollectiveMindComponent? mind);
        ent.Comp.OldMind = mind?.DefaultChannel;
        _minds.AddCollectiveMind(ent.Owner, wearable.InsideLine, true);
    }

    private void CloseInsideLine(Entity<WGProteanControlledComponent> ent)
    {
        if (!TryComp(ent.Comp.Protean, out WGProteanWearableComponent? wearable)
            || !TryComp(ent, out CollectiveMindComponent? mind)
            || !mind.Channels.Contains(wearable.InsideLine))
            return;

        _minds.RemoveCollectiveMind((ent.Owner, mind), wearable.InsideLine);
        if (ent.Comp.AddedMind && mind.Channels.Count == 0)
        {
            RemComp<CollectiveMindComponent>(ent);
            return;
        }

        mind.DefaultChannel = ent.Comp.OldMind;
        Dirty(ent.Owner, mind);
    }

    /// <summary>Tells both ends how to use the line.</summary>
    private void TellInsideLine(Entity<WGProteanControlledComponent> ent)
    {
        if (ent.Comp.Passenger is not { } passenger)
            return;

        if (_players.TryGetSessionByEntity(passenger, out var inside))
            _chatManager.DispatchServerMessage(inside, Loc.GetString("wg-protean-inside-hint-host"), suppressLog: true);
        if (_players.TryGetSessionByEntity(ent, out var driver))
            _chatManager.DispatchServerMessage(driver, Loc.GetString("wg-protean-inside-hint-protean"), suppressLog: true);
    }

    /// <summary>
    /// Sends a chat message down the private line if it belongs there: anything a passenger says, or a collective mind
    /// message for the line from the body being driven. Returns true when the message was dealt with, so it goes no
    /// further; called by the chat system after its own rate and length limits.
    /// </summary>
    public bool TrySendInside(EntityUid source, string message, InGameICChatType type)
    {
        EntityUid host;
        EntityUid other;
        if (TryComp(source, out WGProteanPassengerComponent? passenger))
        {
            if (type == InGameICChatType.Emote)
                return false;

            host = passenger.Host;
            other = host;
        }
        else if (type == InGameICChatType.CollectiveMind
                 && TryComp(source, out WGProteanControlledComponent? driven) && driven.Passenger is { } inside)
        {
            host = source;
            other = inside;
        }
        else
        {
            return false;
        }

        if (!TryComp(host, out WGProteanControlledComponent? controlled)
            || !TryComp(controlled.Protean, out WGProteanWearableComponent? wearable))
            return false;

        if (type == InGameICChatType.CollectiveMind)
        {
            // Typed in the channel selector it has no prefix.
            if (!message.StartsWith(SharedChatSystem.CollectiveMindPrefix))
                message = $"{SharedChatSystem.CollectiveMindPrefix} {message}";
            if (!_chat.TryProccessCollectiveMindMessage(source, message, out message, out var channel, quiet: true)
                || channel?.ID != wearable.InsideLine.Id)
                return false;
        }

        message = FormattedMessage.RemoveMarkupPermissive(_chat.SanitizeMessageReplaceWords(message.Trim()));
        if (string.IsNullOrWhiteSpace(message))
            return true;

        if (!_players.TryGetSessionByEntity(other, out var listener))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-inside-nobody"), source, source);
            return true;
        }

        var speaker = passenger == null ? controlled.Protean : host;
        var wrapped = Loc.GetString(passenger == null ? "wg-protean-inside-wrap-protean" : "wg-protean-inside-wrap-host",
            ("name", FormattedMessage.EscapeText(Name(speaker))),
            ("message", ChatSystem.WgSafeSpeech(message)));
        var colour = _proto.Index(wearable.InsideLine).Color;
        _players.TryGetSessionByEntity(source, out var sender);
        foreach (var session in new[] { sender, listener })
        {
            if (session != null)
                _chatManager.ChatMessageToOne(ChatChannel.CollectiveMind, message, wrapped, source, false, session.Channel, colour, author: sender?.UserId);
        }

        _adminLog.Add(LogType.Chat, LogImpact.Low,
            $"Protean private line from {ToPrettyString(source):user} to {ToPrettyString(other):target} in {ToPrettyString(host):host}: {message}");
        return true;
    }
}
