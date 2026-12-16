#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.TitleScreen;
using Content.Client.Lobby.UI;
using Content.Shared._WG.TitleScreen;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using ServerTitleScreen = Content.Server._WG.TitleScreen.WGTitleScreenSystem;

namespace Content.IntegrationTests.Tests._WG.TitleScreen;

/// <summary>A connected client hears the shift status for its window title, and the lobby lists test merges.</summary>
[TestFixture]
public sealed class WGTitleScreenTest
{
    [Test]
    public async Task ClientGetsStatus()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        await pair.RunTicksSync(10);

        var expected = default((int Round, int Players, int? Defcon));
        await server.WaitPost(() => expected = server.System<ServerTitleScreen>().Current());

        await client.WaitAssertion(() =>
        {
            var system = client.System<WGTitleScreenSystem>();
            Assert.That(system.Status, Is.Not.Null, "the client was never sent the shift status");
            Assert.That(system.Status!.PlayerCount, Is.EqualTo(expected.Players));
            Assert.That(system.Status.PlayerCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(system.Status.RoundId, Is.EqualTo(expected.Round));
            // The test build ships no test merge stamp.
            Assert.That(system.TestMerges, Is.Empty);
            Assert.That(ServerTitleScreen.TestMerges(), Is.Empty);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The panel lists each merge, links only GitHub URLs, and sits under the menu page across the left side, clear of
    /// the chat.
    /// </summary>
    [Test]
    public async Task TestMergePanelListsMerges()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var client = pair.Client;
        var ui = client.ResolveDependency<IUserInterfaceManager>();

        await client.WaitAssertion(() =>
        {
            var system = client.System<WGTitleScreenSystem>();
            var screen = (LobbyGui) ui.ActiveScreen!;
            Assert.That(screen.TestMerges.Visible, Is.False, "no test merges, no panel");

            system.SetTestMerges(new List<WGTestMergeEntry>
            {
                new(1067, "The Pocket Worlds", "author", "https://github.com/VanguardControl/Wolfgate/pull/1067"),
                new(9, "Not a GitHub link", "author", "https://example.com/pull/9"),
            });
            var viewport = new Vector2(1280, 720);
            screen.Measure(viewport);
            screen.Arrange(UIBox2.FromDimensions(Vector2.Zero, viewport));

            var panel = screen.TestMerges;
            Assert.That(panel.VisibleInTree, Is.True);
            var labels = Descendants(panel).OfType<Label>().Select(label => label.Text).ToList();
            Assert.That(labels, Does.Contain("#1067 The Pocket Worlds"));
            Assert.That(labels, Does.Contain("#9 Not a GitHub link"));
            Assert.That(Descendants(panel).OfType<Button>().Count(), Is.EqualTo(1), "only the GitHub link gets a button");

            var page = Descendants(screen).Single(control => control.Name == "LobbyMenuPage");
            var menu = Descendants(screen).Single(control => control.Name == "LobbyMenu");
            Assert.That(panel.GlobalPosition.Y, Is.GreaterThanOrEqualTo(page.GlobalPosition.Y + page.Height - 1));
            Assert.That(panel.GlobalPosition.Y + panel.Height, Is.LessThanOrEqualTo(viewport.Y + 1));
            Assert.That(panel.GlobalPosition.X + panel.Width, Is.LessThanOrEqualTo(screen.Chat.GlobalPosition.X));
            Assert.That(panel.Width, Is.GreaterThan(menu.Width), "the panel spans more than the menu column");

            panel.Suppressed = true;
            Assert.That(panel.Visible, Is.False);
            panel.Suppressed = false;
            system.SetTestMerges(new List<WGTestMergeEntry>());
            Assert.That(panel.Visible, Is.False);
        });

        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (var child in root.Children)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }
}
