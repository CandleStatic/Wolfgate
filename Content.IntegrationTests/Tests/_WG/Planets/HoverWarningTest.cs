#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.Caverns;
using Content.Server._CE.ZLevels.Core;
using Content.Server._WG.Planets.Flight;
using Content.Server.Shuttles.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Planets;

/// <summary>Report 2100: a ship holding above the ground is told apart from a landed one, at its helm and its outer doors.</summary>
[TestFixture]
[TestOf(typeof(WGHoverWarningSystem))]
public sealed class HoverWarningTest
{
    [Test]
    public async Task OnlyAHoveringShipsOuterDoorsOpenOntoADrop()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var levels = server.System<CEZLevelsSystem>();
        var warnings = server.System<WGHoverWarningSystem>();

        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var ground = layers[0];
        await LayTiles(pair, ground, new Vector2i(-32, -32), new Vector2i(64, 64));

        var hull = await BuildHull(pair, await CavernFixture.MapIdOf(pair, ground));
        await MapInitHull(pair, hull);
        await AddLandingThrusters(pair, hull, 3);
        await HoldVertical(pair, hull, ShuttleButtons.None);
        var outer = EntityUid.Invalid;
        var inner = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            outer = Children(entMan, hull).Single(uid => entMan.HasComponent<DockingComponent>(uid) && entMan.HasComponent<DoorComponent>(uid));
            inner = Drydock.DrydockTest.SpawnAnchored(pair, hull, "Airlock", new Vector2i(5, 5));
            Assert.That(levels.WgHoversOverGround(hull), Is.False, "A landed ship counts as hovering.");
            Assert.That(warnings.OpensOntoDrop(outer), Is.False, "A landed ship's door warns of a drop.");
            Assert.That(levels.TryEnterTransit((hull, entMan.GetComponent<MapGridComponent>(hull)), 0.2f, preferUpperGap: true), Is.True);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(8));

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(levels.WgHoversOverGround(hull), Is.True, "A ship holding above the ground doesn't count as hovering.");
                Assert.That(warnings.OpensOntoDrop(outer), Is.True, "A hovering ship's outer door doesn't warn.");
                Assert.That(warnings.OpensOntoDrop(inner), Is.False, "A door inside the ship warns of a drop.");
            });
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }
}
