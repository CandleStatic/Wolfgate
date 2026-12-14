#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._WG.ChatFormatting;
using Content.Server.Chat.Systems;
using Content.Shared._WG.ChatFormatting;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.ChatFormatting;

/// <summary>Colours a player types reach listeners on their words, and nowhere staff or the game took them off.</summary>
[TestFixture]
[TestOf(typeof(ChatSystem))]
public sealed class ChatStyleTest
{
    private const string Typed = "[color=#ff0000]crimson[/color] words";

    private static ChatUIController Controller(TestPair pair)
    {
        return pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
    }

    /// <summary>The markup of the last line the client got on the channel.</summary>
    private static async Task<string> LastLine(TestPair pair, ChatChannel channel)
    {
        await pair.RunTicksSync(10);
        string? raw = null;
        await pair.Client.WaitPost(() => raw = Controller(pair).History.Select(h => h.Msg).LastOrDefault(m => m.Channel == channel)?.WrappedMessage);
        Assert.That(raw, Is.Not.Null, $"No {channel} line reached the client.");
        Assert.DoesNotThrow(() => FormattedMessage.FromMarkupOrThrow(raw!), "The line the listener got doesn't parse.");
        return raw!;
    }

    /// <summary>The colour each letter of a word in the line was sent with.</summary>
    private static int[] ColorsOf(string markup, string word)
    {
        int[] colors = [];
        foreach (var node in FormattedMessage.FromMarkupOrThrow(markup).Nodes)
        {
            if (node.Name == WGChatStyleWire.TagName)
                colors = node.Closing ? [] : WGChatStyleWire.Decode(node.Value.StringValue!);
            else if (node.Name == null && node.Value.StringValue!.IndexOf(word, StringComparison.OrdinalIgnoreCase) is >= 0 and var at)
                return colors.Skip(at).Take(word.Length).ToArray();
        }

        return [];
    }

    [Test]
    public async Task TypedColorsReachListenersOnTheirWords()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var chat = pair.Server.System<ChatSystem>();

        foreach (var (type, channel) in new[]
                 {
                     (InGameICChatType.Speak, ChatChannel.Local),
                     (InGameICChatType.Whisper, ChatChannel.Whisper),
                     (InGameICChatType.Emote, ChatChannel.Emotes),
                 })
        {
            await pair.Server.WaitPost(() => chat.TrySendInGameICMessage(player.Body, Typed, type, ChatTransmitRange.Normal));
            var raw = await LastLine(pair, channel);
            Assert.Multiple(() =>
            {
                Assert.That(ColorsOf(raw, "crimson"), Is.All.EqualTo(0xFF0000).And.Length.EqualTo(7), $"{type}: {raw}");
                Assert.That(ColorsOf(raw, "words"), Is.All.EqualTo(WGStyledText.None), $"{type}: {raw}");
            });
        }

        // Quoted words in an emote and the narration around them are styled apart.
        await pair.Server.WaitPost(() => chat.TrySendInGameICMessage(player.Body,
            "waves. \"[color=#00ff00]Hello[/color] there\" and [color=#0000ff]bows[/color]", InGameICChatType.Emote, ChatTransmitRange.Normal));
        var emote = await LastLine(pair, ChatChannel.Emotes);
        Assert.Multiple(() =>
        {
            Assert.That(ColorsOf(emote, "Hello"), Is.All.EqualTo(0x00FF00).And.Length.EqualTo(5), emote);
            Assert.That(ColorsOf(emote, "bows"), Is.All.EqualTo(0x0000FF).And.Length.EqualTo(4), emote);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ADeviceRepeatsALineInItsColors()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var chat = pair.Server.System<ChatSystem>();

        await pair.Server.WaitPost(() =>
        {
            var device = pair.Server.EntMan.SpawnEntity(null, player.Map.GridCoords);
            var message = Typed;
            using (chat.WgBeginStyle(player.Body, ref message))
            {
                Assert.That(message, Is.EqualTo("crimson words"));
                using (chat.WgRepeatStyle(device, player.Body, message))
                {
                    chat.TrySendInGameICMessage(device, message, InGameICChatType.Speak, ChatTransmitRange.Normal, nameOverride: "radio", ignoreActionBlocker: true);
                }

                Assert.That(chat.WgStyleFor(player.Body, message).Colors, Is.Not.Null, "The line it repeats keeps its colors.");
            }

            Assert.That(chat.WgStyleFor(player.Body, message).Colors, Is.Null, "Nothing is held once the message is sent.");
        });

        var raw = await LastLine(pair, ChatChannel.Local);
        Assert.Multiple(() =>
        {
            Assert.That(raw, Does.Contain("radio"));
            Assert.That(ColorsOf(raw, "crimson"), Is.All.EqualTo(0xFF0000).And.Length.EqualTo(7), raw);
            Assert.That(raw, Does.Not.Contain("[color=#ff0000]"), "The device must not print the tag.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ABlockedPlayersWordsArrivePlain()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var chat = pair.Server.System<ChatSystem>();
        var blocks = pair.Server.System<WGChatStyleBlockSystem>();

        async Task SetBlocked(bool blocked)
        {
            Task<bool>? task = null;
            await pair.Server.WaitPost(() => task = blocks.SetBlocked(player.Session.UserId, blocked, "test"));
            for (var i = 0; i < 300 && !task!.IsCompleted; i++)
            {
                await pair.RunTicksSync(1);
            }

            Assert.That(task!.IsCompletedSuccessfully && task.Result, Is.True, "The block wasn't saved.");
        }

        await SetBlocked(true);
        await pair.Server.WaitPost(() => chat.TrySendInGameICMessage(player.Body, Typed, InGameICChatType.Speak, ChatTransmitRange.Normal));
        var raw = await LastLine(pair, ChatChannel.Local);
        Assert.Multiple(() =>
        {
            Assert.That(raw, Does.Contain("rimson words"));
            Assert.That(raw, Does.Not.Contain(WGChatStyleWire.TagName));
            Assert.That(raw, Does.Not.Contain("[color=#ff0000]"));
        });

        await SetBlocked(false);
        Assert.That(blocks.IsBlocked(player.Session.UserId), Is.False);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AStyleTagAtTheStartIsNotOoc()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await GenitalConsentTestHelpers.AttachToNewBody(pair);

        await pair.Client.WaitAssertion(() =>
        {
            var controller = Controller(pair);
            Assert.Multiple(() =>
            {
                Assert.That(Split("[color=red]hi"), Is.EqualTo((ChatSelectChannel.None, "[color=red]hi")));
                Assert.That(Split("[gradient=red,blue]hi"), Is.EqualTo((ChatSelectChannel.None, "[gradient=red,blue]hi")));
                Assert.That(Split("[color=red hi"), Is.EqualTo((ChatSelectChannel.None, "[color=red hi")), "An unfinished tag stays put too.");
                Assert.That(Split("[color=red]@waves"), Is.EqualTo((ChatSelectChannel.Emotes, "[color=red]waves")));
                Assert.That(Split("[color=red][hi"), Is.EqualTo((ChatSelectChannel.None, "[color=red][hi")));
                Assert.That(Split("[hi"), Is.EqualTo((ChatSelectChannel.OOC, "hi")), "Any other bracket is still OOC.");
            });

            (ChatSelectChannel, string) Split(string text)
            {
                var split = controller.SplitInputContents(text);
                return (split.chatChannel, split.text);
            }
        });

        await pair.CleanReturnAsync();
    }
}
