#nullable enable
using System.IO;
using System.Linq;
using Content.Server._WG.LazySolutions;
using Content.Server.Cargo.Systems;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.LazySolutions;

/// <summary>What is in food, organs and materials stays data until something asks for it, and is then as it always was.</summary>
[TestFixture]
[TestOf(typeof(WGLazySolutionsCVars))]
public sealed class LazySolutionsTest
{
    private static readonly string[] Waiting = { "SheetSteel1", "FoodApple", "FoodBreadPlain", "OrganHumanHeart", "CableApcStack1" };

    [Test]
    public async Task SolutionsWaitUntilAskedFor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var solutions = server.System<SharedSolutionContainerSystem>();
        var pricing = server.System<PricingSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            foreach (var id in Waiting)
            {
                server.CfgMan.SetCVar(WGLazySolutionsCVars.Enabled, false);
                var made = entMan.SpawnEntity(id, map.GridCoords);
                server.CfgMan.SetCVar(WGLazySolutionsCVars.Enabled, true);
                var lazy = entMan.SpawnEntity(id, map.GridCoords);

                var comp = entMan.GetComponent<SolutionContainerManagerComponent>(lazy);
                Assert.That(Made(entMan, lazy), Is.Zero, $"{id} made a solution nobody asked for");
                Assert.That(comp.Solutions, Is.Not.Null.And.Not.Empty, $"{id} lost its solutions");

                Assert.That(pricing.GetPrice(lazy), Is.EqualTo(pricing.GetPrice(made)).Within(0.001), $"{id} is priced differently");
                Assert.That(Made(entMan, lazy), Is.Zero, $"pricing {id} made its solutions");

                foreach (var name in comp.Solutions!.Keys.ToArray())
                {
                    Assert.That(solutions.TryGetSolution(made, name, out _, out var expected), $"{id} has no {name} made the old way");
                    Assert.That(solutions.TryGetSolution(lazy, name, out var entity, out var actual), $"{id} gives no {name} when asked");
                    Assert.That(actual!.Contents, Is.EquivalentTo(expected!.Contents), $"{id}'s {name} holds something else");
                    Assert.That(actual.MaxVolume, Is.EqualTo(expected.MaxVolume), $"{id}'s {name} has another size");
                    Assert.That(solutions.TryGetSolution(lazy, name, out var again), Is.True);
                    Assert.That(again!.Value.Owner, Is.EqualTo(entity!.Value.Owner), $"{id}'s {name} was made twice");
                }

                Assert.That(comp.Solutions, Is.Null, $"{id} still lists solutions it has made");
                entMan.DeleteEntity(made);
                entMan.DeleteEntity(lazy);
            }

            // What a beaker holds shows on it, so the client needs the entity.
            var beaker = entMan.SpawnEntity("Beaker", map.GridCoords);
            Assert.That(Made(entMan, beaker), Is.GreaterThan(0), "a beaker's solution should be made at once");
            entMan.DeleteEntity(beaker);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Asking for all of them, or for more room in one, makes them with what they held.</summary>
    [Test]
    public async Task EnumeratingAndEnsuringKeepTheContents()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var solutions = server.System<SharedSolutionContainerSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGLazySolutionsCVars.Enabled, true);
            var apple = entMan.SpawnEntity("FoodApple", map.GridCoords);
            var held = entMan.GetComponent<SolutionContainerManagerComponent>(apple).Solutions!["food"].Volume;
            Assert.That(held, Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(solutions.EnumerateSolutions(apple).Single(found => found.Name == "food").Solution.Comp.Solution.Volume, Is.EqualTo(held));

            var other = entMan.SpawnEntity("FoodApple", map.GridCoords);
            Assert.That(solutions.EnsureSolution(other, "food", out bool existed, out var ensured, FixedPoint2.New(500)), Is.True);
            Assert.That(existed, Is.True, "the apple's food was passed off as new");
            Assert.That(ensured!.Volume, Is.EqualTo(held), "making room emptied the apple");
            Assert.That(ensured.MaxVolume, Is.EqualTo(FixedPoint2.New(500)));

            entMan.DeleteEntity(apple);
            entMan.DeleteEntity(other);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An item on a saved grid comes back with what it held, made or not, and not with a second helping.</summary>
    [Test]
    public async Task ASavedGridKeepsWhatWasLeft()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var loader = server.System<MapLoaderSystem>();
        var solutions = server.System<SharedSolutionContainerSystem>();
        var pricing = server.System<PricingSystem>();
        var map = await pair.CreateTestMap();
        var yaml = string.Empty;
        var whole = FixedPoint2.Zero;
        var left = FixedPoint2.New(1);
        var price = 0.0;

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGLazySolutionsCVars.Enabled, true);
            var untouched = entMan.SpawnEntity("FoodApple", map.GridCoords);
            whole = entMan.GetComponent<SolutionContainerManagerComponent>(untouched).Solutions!["food"].Volume;
            var bitten = entMan.SpawnEntity("FoodApple", map.GridCoords);
            Assert.That(solutions.TryGetSolution(bitten, "food", out var food, out _), Is.True);
            solutions.SplitSolution(food!.Value, whole - left);
            price = pricing.GetPrice(untouched) + pricing.GetPrice(bitten);

            using var writer = new StringWriter();
            Assert.That(loader.TrySaveGrid(map.Grid.Owner, writer), Is.True);
            yaml = writer.ToString();
        });

        await server.WaitAssertion(() =>
        {
            server.System<SharedMapSystem>().CreateMap(out var loadedMap);
            using var reader = new StringReader(yaml);
            Assert.That(loader.TryLoadGrid(loadedMap, reader, "lazy-solutions-test", out var loaded), Is.True);

            var apples = new System.Collections.Generic.List<EntityUid>();
            var children = entMan.GetComponent<TransformComponent>(loaded!.Value.Owner).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (entMan.GetComponent<MetaDataComponent>(child).EntityPrototype?.ID == "FoodApple")
                    apples.Add(child);
            }

            Assert.That(apples, Has.Count.EqualTo(2));
            Assert.That(apples.Sum(apple => pricing.GetPrice(apple)), Is.EqualTo(price).Within(0.001), "loading changed what the apples are worth");
            var volumes = apples.Select(apple =>
            {
                // Ensuring is what would pour a stale copy from the prototype in again.
                solutions.EnsureSolution(apple, "food", out bool _, out var found);
                return found!.Volume;
            }).OrderBy(volume => volume).ToArray();
            Assert.That(volumes, Is.EqualTo(new[] { left, whole }), "an apple came back with more or less than it was saved with");
            server.System<SharedMapSystem>().DeleteMap(loadedMap);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The solution entities an entity holds.</summary>
    private static int Made(IEntityManager entMan, EntityUid uid)
    {
        var count = 0;
        var children = entMan.GetComponent<TransformComponent>(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (entMan.HasComponent<ContainedSolutionComponent>(child))
                count++;
        }

        return count;
    }
}
