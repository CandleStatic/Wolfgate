#nullable enable
using Content.Client._WG.TitleScreen;
using ServerTitleScreen = Content.Server._WG.TitleScreen.WGTitleScreenSystem;

namespace Content.IntegrationTests.Tests._WG.TitleScreen;

/// <summary>A connected client hears the shift status for its window title, and the test merge list.</summary>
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
}
