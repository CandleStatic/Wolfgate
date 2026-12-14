using Content.Server._WG.ChatFormatting;
using Content.Shared._WG.ChatFormatting;
using Content.Shared.Chat;
using Content.Shared.Database;
using Robust.Shared.Player;

namespace Content.Server.Chat.Systems;

// Typed colour: the tags come off as a message is sent, and go back on as each listener's line is wrapped.
public sealed partial class ChatSystem
{
    [Dependency] private WGChatStyleBlockSystem _wgStyleBlocks = default!;

    /// <summary>The styling of each message being sent right now, the innermost send last.</summary>
    private readonly List<WGHeldStyle> _wgStyles = new();

    /// <summary>The styling a device is about to say a line again in, in place of reading tags from it.</summary>
    private (EntityUid Speaker, WGStyledText Words)? _wgRepeatedStyle;

    /// <summary>A message being sent: who sends it, what was typed, and its words with their colours.</summary>
    private sealed class WGHeldStyle
    {
        public EntityUid Source;
        public string Typed = string.Empty;
        public WGStyledText Words;
    }

    /// <summary>Puts back, when disposed, the styling that was held before a send.</summary>
    public readonly struct WGStyleScope : IDisposable
    {
        private readonly ChatSystem _chat;
        private readonly int _depth;
        private readonly (EntityUid, WGStyledText)? _repeated;

        internal WGStyleScope(ChatSystem chat, int depth, (EntityUid, WGStyledText)? repeated)
        {
            _chat = chat;
            _depth = depth;
            _repeated = repeated;
        }

        public void Dispose()
        {
            _chat._wgStyles.RemoveRange(_depth, _chat._wgStyles.Count - _depth);
            _chat._wgRepeatedStyle = _repeated;
        }
    }

    /// <summary>
    /// Takes the style tags off <paramref name="message"/> and holds what they colour until the scope is disposed, for
    /// <see cref="WgStyledSpeech"/>. The tags of a blocked player, or of anyone while styling is off, are only taken off.
    /// </summary>
    public WGStyleScope WgBeginStyle(EntityUid source, ref string message, ICommonSession? player = null, bool hideLog = false)
    {
        var typed = message;
        WGStyledText words;
        if (_wgRepeatedStyle is { } repeated && repeated.Speaker == source)
        {
            words = repeated.Words.AlignTo(message);
        }
        else
        {
            words = WGChatStyle.Parse(message);
            message = words.Text;
            player ??= CompOrNull<ActorComponent>(source)?.PlayerSession;
            if (!_configurationManager.GetCVar(WGChatStyleCVars.Enabled) || player != null && _wgStyleBlocks.IsBlocked(player.UserId))
                words = new WGStyledText(message);

            // The other log lines have the words alone.
            if (typed != message && player != null && !hideLog)
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Styled chat from {ToPrettyString(source):user}, as typed: {typed}");
        }

        var scope = new WGStyleScope(this, _wgStyles.Count, null);
        _wgStyles.Add(new WGHeldStyle { Source = source, Typed = typed, Words = words });
        _wgRepeatedStyle = null;
        return scope;
    }

    /// <summary>Until disposed, what <paramref name="source"/> sends is plain, such as an emote a typed smiley sets off.</summary>
    private WGStyleScope WgNoStyle(EntityUid source)
    {
        var scope = new WGStyleScope(this, _wgStyles.Count, _wgRepeatedStyle);
        _wgStyles.Add(new WGHeldStyle { Source = source });
        return scope;
    }

    /// <summary>
    /// Until disposed, the next line <paramref name="speaker"/> says is <paramref name="message"/> in the colours
    /// <paramref name="from"/> is saying it in now, for a radio or telephone that says it again.
    /// </summary>
    public WGStyleScope WgRepeatStyle(EntityUid speaker, EntityUid from, string message)
    {
        return WgRepeatStyle(speaker, WgStyleFor(from, message));
    }

    /// <summary>Until disposed, the next line <paramref name="speaker"/> says takes the colours of <paramref name="words"/>.</summary>
    public WGStyleScope WgRepeatStyle(EntityUid speaker, WGStyledText words)
    {
        var scope = new WGStyleScope(this, _wgStyles.Count, _wgRepeatedStyle);
        _wgRepeatedStyle = (speaker, words);
        return scope;
    }

    /// <summary>Takes <paramref name="words"/>, the message after accents, as what later versions are matched to.</summary>
    private void WgRebaseStyle(EntityUid source, string words)
    {
        if (_wgStyles.Count > 0 && _wgStyles[^1].Source == source)
            _wgStyles[^1].Words = _wgStyles[^1].Words.AlignTo(words);
    }

    /// <summary><paramref name="words"/>, a version of what <paramref name="source"/> is saying, with its colours.</summary>
    public WGStyledText WgStyleFor(EntityUid source, string words)
    {
        return _wgStyles.Count > 0 && _wgStyles[^1].Source == source
            ? _wgStyles[^1].Words.AlignTo(words)
            : new WGStyledText(words);
    }

    /// <summary>As <see cref="WgSafeSpeech"/>, with the colours <paramref name="source"/> typed the message in.</summary>
    public string WgStyledSpeech(EntityUid source, string words, bool italic = false)
    {
        return WGChatEmphasis.Safe(WgStyleFor(source, words), italic);
    }

    /// <summary>A hive message with its tags as typed, since hive chat shows them as text.</summary>
    private string WgHiveText(EntityUid source, string message)
    {
        if (_wgStyles.Count == 0 || _wgStyles[^1].Source != source || message.Length == 0)
            return message;

        var typed = _wgStyles[^1].Typed.Trim();
        return typed.Contains('[') && typed[0] == message[0] ? typed : message;
    }

    /// <summary>
    /// A player's message on one line, unless it is an emote, which may span several. The client does this before
    /// sending; a modified one might not.
    /// </summary>
    private static string WgFoldLines(string message, InGameICChatType type)
    {
        var onRadio = message.Length > 0 && message[0] is RadioCommonPrefix or RadioChannelPrefix or RadioChannelAltPrefix;
        return type == InGameICChatType.Emote && !onRadio
            ? message
            : message.Replace("\r", string.Empty).Replace('\n', ' ');
    }
}
