#nullable enable
using System.Linq;
using Content.Server.NPC.HTN;
using Content.Shared._WG.RMCCore.OnCollide;
using Content.Shared._WG.Xenonids.Construction.AcidPillar;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared._WG.Xenonids.Spray;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

/// <summary>A hive's acid pillar sprays and hurts hostile mobs in range, humanoid or not, and leaves wild xenos alone.</summary>
[TestFixture]
public sealed class XenoAcidPillarTest
{
    [TestCase("MobHuman")]
    [TestCase("MobFrog")]
    public async Task PillarHurtsHostileMob(string targetProto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid pillar = default, target = default;
        await server.WaitPost(() =>
        {
            var maps = entities.System<SharedMapSystem>();
            for (var x = -1; x <= 5; x++)
            for (var y = -1; y <= 1; y++)
                maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);

            var hives = entities.System<SharedXenoHiveSystem>();
            var hive = entities.SpawnEntity("CMXenoHive", MapCoordinates.Nullspace);
            var weeds = entities.SpawnEntity("XenoHiveWeeds", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            hives.SetHive(weeds, hive);
            pillar = entities.SpawnEntity("HiveAcidPillarXeno", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            hives.SetHive(pillar, hive);
            target = entities.SpawnEntity(targetProto, new EntityCoordinates(map.Grid, 3.5f, 0.5f));
        });

        var sprayed = false;
        var damage = FixedPoint2.Zero;
        for (var i = 0; i < 30 && damage <= FixedPoint2.Zero; i++)
        {
            await pair.RunSeconds(0.1f);
            await server.WaitPost(() =>
            {
                sprayed |= entities.EntityQuery<XenoAcidSplatterComponent>().Any();
                damage = entities.GetComponent<DamageableComponent>(target).TotalDamage;
            });
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(sprayed, "The pillar should spray acid at the target.");
            Assert.That(damage, Is.GreaterThan(FixedPoint2.Zero), $"The acid should hurt the {targetProto}.");

            var sound = entities.GetComponent<AcidPillarComponent>(pillar).Sound;
            Assert.That(sound, Is.TypeOf<SoundPathSpecifier>(), "The pillar should have a firing sound.");
            var path = ((SoundPathSpecifier) sound!).Path;
            Assert.That(server.ResolveDependency<IResourceManager>().ContentFileExists(path), $"{path} should exist.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A wild xeno standing in the line of acid a pillar sprays at someone behind it isn't hurt; that someone is.</summary>
    [Test]
    public async Task PillarAcidPassesWildXeno()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid wild = default, human = default;
        await server.WaitPost(() =>
        {
            var maps = entities.System<SharedMapSystem>();
            for (var x = -1; x <= 5; x++)
            for (var y = -1; y <= 1; y++)
                maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);

            var hives = entities.System<SharedXenoHiveSystem>();
            var hive = entities.SpawnEntity("CMXenoHive", MapCoordinates.Nullspace);
            var weeds = entities.SpawnEntity("XenoHiveWeeds", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            hives.SetHive(weeds, hive);
            var pillar = entities.SpawnEntity("HiveAcidPillarXeno", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            hives.SetHive(pillar, hive);
            wild = entities.SpawnEntity("WGXenoDroneWild", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            // Without its AI it stands still instead of going for the human.
            entities.RemoveComponent<HTNComponent>(wild);
            human = entities.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 3.5f, 0.5f));
        });

        bool burntHuman = false, burntWild = false, reachedWild = false;
        for (var i = 0; i < 40; i++)
        {
            await pair.RunSeconds(0.1f);
            await server.WaitPost(() =>
            {
                var at = entities.GetComponent<TransformComponent>(wild).LocalPosition;
                var acids = entities.EntityQueryEnumerator<XenoAcidSplatterComponent, DamageOnCollideComponent, TransformComponent>();
                while (acids.MoveNext(out _, out _, out var acid, out var xform))
                {
                    burntHuman |= acid.Damaged.Contains(human);
                    burntWild |= acid.Damaged.Contains(wild);
                    reachedWild |= (xform.LocalPosition - at).Length() < 0.5f;
                }
            });
        }

        Assert.Multiple(() =>
        {
            Assert.That(reachedWild, "No acid landed where the wild xeno stands, so the test shows nothing.");
            Assert.That(burntHuman, "The pillar's acid never hurt the human.");
            Assert.That(burntWild, Is.False, "The pillar's acid hurt the wild xeno.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A wild xeno is in no hive, but the pillar doesn't take it for an enemy.</summary>
    [Test]
    public async Task PillarSparesWildXeno()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitPost(() =>
        {
            var maps = entities.System<SharedMapSystem>();
            for (var x = -1; x <= 5; x++)
            for (var y = -1; y <= 1; y++)
                maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);

            var hives = entities.System<SharedXenoHiveSystem>();
            var hive = entities.SpawnEntity("CMXenoHive", MapCoordinates.Nullspace);
            var weeds = entities.SpawnEntity("XenoHiveWeeds", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            hives.SetHive(weeds, hive);
            var pillar = entities.SpawnEntity("HiveAcidPillarXeno", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            hives.SetHive(pillar, hive);
            entities.SpawnEntity("WGXenoDroneWild", new EntityCoordinates(map.Grid, 3.5f, 0.5f));
        });

        for (var i = 0; i < 30; i++)
        {
            await pair.RunSeconds(0.1f);
            await server.WaitAssertion(() =>
                Assert.That(entities.EntityQuery<XenoAcidSplatterComponent>(), Is.Empty, "The pillar sprayed a wild xeno."));
        }

        await pair.CleanReturnAsync();
    }
}
