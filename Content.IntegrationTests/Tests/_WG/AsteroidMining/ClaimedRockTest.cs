#nullable enable
using Content.Server._Mono.GridClaimer;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.Piping.Components;
using Content.Server.Atmos.Piping.Trinary.Components;
using Content.Server.Worldgen.Components.Debris;
using Content.Server.Worldgen.Systems;
using Content.Server.Worldgen.Systems.Debris;
using Content.Server.Worldgen.Systems.GC;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.AsteroidMining;

/// <summary>A rock claimed with a banner leaves its world chunk and holds air; once unclaimed it unloads with the chunk again (feedback 2189).</summary>
[TestFixture]
[TestOf(typeof(GridClaimerSystem))]
public sealed class ClaimedRockTest
{
    private const string Banner = "BannerNanotrasen";

    [Test]
    public async Task ClaimedRockIsKeptAndHoldsAir()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var claims = server.System<GridClaimerSystem>();
        var debris = server.System<DebrisFeaturePlacerSystem>();
        var map = await pair.CreateTestMap();
        EntityUid rock = default, chunk = default, filter = default, first = default, second = default;

        await server.WaitPost(() =>
        {
            chunk = em.SpawnEntity(null, new MapCoordinates(200f, 0f, map.MapId));
            em.EnsureComponent<DebrisFeaturePlacerControllerComponent>(chunk);

            var maps = server.System<SharedMapSystem>();
            var grid = server.ResolveDependency<IMapManager>().CreateGridEntity(map.MapId);
            rock = grid.Owner;
            server.System<SharedTransformSystem>().SetWorldPosition(rock, new System.Numerics.Vector2(200f, 0f));
            em.EnsureComponent<ClaimableGridComponent>(rock);
            debris.AdoptDebris(chunk, rock);
            for (var x = 0; x < 5; x++)
            for (var y = 0; y < 5; y++)
            {
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }

            filter = em.SpawnEntity("GasFilterOn", new EntityCoordinates(rock, 1.5f, 1.5f));
            first = em.SpawnEntity(Banner, new EntityCoordinates(rock, 2.5f, 2.5f));
            second = em.SpawnEntity(Banner, new EntityCoordinates(rock, 3.5f, 2.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<GridAtmosphereComponent>(rock), Is.False, "An unclaimed rock was given an atmosphere.");
            Assert.That(em.GetComponent<AtmosDeviceComponent>(filter).JoinedGrid, Is.Null);

            claims.ClaimGrid(rock, (first, em.GetComponent<GridClaimerComponent>(first)));
            claims.ClaimGrid(rock, (second, em.GetComponent<GridClaimerComponent>(second)));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(em.HasComponent<OwnedDebrisComponent>(rock), Is.False, "The chunk still owns the claimed rock.");
                Assert.That(em.HasComponent<GridAtmosphereComponent>(rock), "The claimed rock can't hold air.");
                Assert.That(em.GetComponent<AtmosDeviceComponent>(filter).JoinedGrid, Is.EqualTo(rock),
                    "A device built before the claim isn't running.");
                Assert.That(em.GetComponent<GasFilterComponent>(filter).Enabled, "Claiming the rock switched its filter off.");
            }

            // A rock queued when its chunk last unloaded is still in the queue when it is claimed.
            var collect = new TryCancelGC();
            em.EventBus.RaiseLocalEvent(rock, ref collect);
            Assert.That(collect.Cancelled, "The claimed rock would be collected from the queue.");

            UnloadChunk();
            claims.UnclaimGrid((first, em.GetComponent<GridClaimerComponent>(first)));
            Assert.That(em.HasComponent<OwnedDebrisComponent>(rock), Is.False, "One banner of two came down and the rock was let go.");
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(rock), "The claimed rock was deleted with its chunk.");

            claims.UnclaimGrid((second, em.GetComponent<GridClaimerComponent>(second)));
            Assert.That(debris.GetDebrisOwner(rock), Is.EqualTo(chunk), "The rock wasn't handed back to its chunk.");
            UnloadChunk();
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
            Assert.That(em.EntityExists(rock), Is.False, "The rock nobody claims outlived its chunk."));

        await pair.CleanReturnAsync();
        return;

        void UnloadChunk()
        {
            var unload = new WorldChunkUnloadedEvent(chunk, Vector2i.Zero);
            em.EventBus.RaiseLocalEvent(chunk, ref unload);
        }
    }
}
