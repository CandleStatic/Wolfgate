using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Proteans;
using Content.Client.Popups;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Proteans;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._Common.Consent;
using Content.Shared._Mono.PersonalShield;
using Content.Shared._WG.EnergyShield;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Jittering;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>
/// The kept Protean: a stapled Protean in a harness that works as a plain modsuit for its wearer, eats, runs thin,
/// collapses and is fed back, reacts aloud unless it is hushed or neglected, can be loosened and freed by a player
/// Protean, pays for the shield it carries, and can't be reached by anything else.
/// </summary>
[TestFixture]
[TestOf(typeof(WGProteanKeptSystem))]
public sealed class ProteanKeptTest
{
    private const string KeptHarness = "WGKeptHarness";
    private const string Protean = "MobWGProtean";

    /// <summary>Spawns a kept harness and a person, and puts it on their back.</summary>
    private static (EntityUid Wearer, EntityUid Harness, EntityUid Kept) Wear(IEntityManager entities, EntityCoordinates coords)
    {
        var wearer = entities.SpawnEntity("MobHuman", coords);
        var harness = entities.SpawnEntity(KeptHarness, coords);
        Assert.That(entities.System<InventorySystem>().TryEquip(wearer, harness, "back", silent: true, force: true), "the harness should go on");
        var kept = entities.GetComponent<WGProteanHarnessComponent>(harness).Protean;
        Assert.That(kept, Is.Not.Null, "the harness should hold a kept Protean");

        var godmode = entities.System<SharedGodmodeSystem>();
        godmode.EnableGodmode(wearer);
        godmode.EnableGodmode(kept!.Value);
        return (wearer, harness, kept.Value);
    }

    /// <summary>Lets a kept Protean run thin, then out of mass as if it had been thin for this many seconds.</summary>
    internal static async Task Starve(TestPair pair, EntityUid kept, int thinFor)
    {
        var server = pair.Server;
        var nanomass = server.EntMan.System<WGNanomassSystem>();
        await server.WaitPost(() => nanomass.SetMass(kept, 2f));
        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            var comp = server.EntMan.GetComponent<WGProteanKeptComponent>(kept);
            Assert.That(comp.ThinSince, Is.Not.Null, "it should know since when it has been thin");
            comp.ThinSince = server.Timing.CurTime - TimeSpan.FromSeconds(thinFor);
            nanomass.SetMass(kept, 0f);
        });
        await pair.RunSeconds(2f);
    }

    /// <summary>It spawns in the harness with only its body, powers the suit, and comes off like a bag.</summary>
    [Test]
    public async Task WearTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        EntityUid wearer = default, harness = default, kept = default;

        await server.WaitPost(() => (wearer, harness, kept) = Wear(entities, map.GridCoords));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var containers = entities.System<SharedContainerSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(entities.GetComponent<WGProteanKeptComponent>(kept).Harness, Is.EqualTo(harness));
                Assert.That(containers.TryGetContainingContainer(kept, out var rider) && rider.Owner == harness
                            && rider.ID == WGProteanWornComponent.RiderContainer, "it should ride in the harness");
                Assert.That(entities.HasComponent<WGProteanWearableComponent>(kept), Is.False, "it can't be worn as a player");
                Assert.That(entities.HasComponent<WGProteanAbilitiesComponent>(kept), Is.False, "it has no abilities");
                Assert.That(entities.HasComponent<WGProteanFormsComponent>(kept), Is.False, "it has no forms");
                Assert.That(entities.HasComponent<WGProteanPetsComponent>(kept), Is.False, "it has no pet");
                Assert.That(entities.HasComponent<WGProteanPatternsComponent>(kept), Is.False, "it learns no plates");
                Assert.That(entities.HasComponent<GhostRoleComponent>(kept), Is.False, "it is no ghost role");
                Assert.That(entities.HasComponent<GhostTakeoverAvailableComponent>(kept), Is.False);
                Assert.That(entities.GetComponent<WGProteanHarnessComponent>(harness).Host, Is.EqualTo(wearer), "the wearer should be its host");
                Assert.That(entities.System<WGProteanHarnessSystem>().GetHarness(kept)?.Owner, Is.EqualTo(harness));
                Assert.That(entities.System<ModSuitSystem>().GetBattery((harness, entities.GetComponent<ModSuitComponent>(harness)))?.Owner,
                    Is.EqualTo(entities.System<WGNanomassSystem>().GetSeed(kept)?.Owner), "the suit should run on its seed");
            });

            Assert.That(entities.System<InventorySystem>().TryUnequip(wearer, "back", silent: true), "it should come off like a bag");
            Assert.That(entities.GetComponent<WGProteanHarnessComponent>(harness).Host, Is.Null);
            Assert.That(entities.Deleted(harness), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Plates cost mass a little faster than a Protean's, thin drops them, and stowed it costs a sixteenth.</summary>
    [Test]
    public async Task UpkeepTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var modSuit = entities.System<ModSuitSystem>();
        EntityUid wearer = default, harness = default, kept = default;
        Entity<ModSuitComponent> suit = default;
        var start = 0f;

        await server.WaitPost(() => (wearer, harness, kept) = Wear(entities, map.GridCoords));
        await pair.RunTicksSync(5);
        await server.WaitPost(() =>
        {
            suit = (harness, entities.GetComponent<ModSuitComponent>(harness));
            modSuit.ToggleAllParts(suit, wearer);
        });
        await pair.RunSeconds(5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(modSuit.GetDeployedParts(suit), Is.Not.Empty, "the plates should deploy onto the wearer");
            Assert.That(modSuit.TryToggleActivation(suit, wearer), "the suit should start");
        });
        await pair.RunSeconds(8f);

        await server.WaitAssertion(() =>
        {
            Assert.That(suit.Comp.State, Is.EqualTo(ModSuitState.Active));
            Assert.That(suit.Comp.Powered, "its mass should power the suit");
            nanomass.SetMass(kept, 100f);
            start = nanomass.GetMass(kept);
        });
        await pair.RunSeconds(30f);

        await server.WaitAssertion(() =>
        {
            var comp = entities.GetComponent<WGNanomassComponent>(kept);
            var rate = (start - nanomass.GetMass(kept)) / 30f;
            Assert.That(comp.Pooled, Is.False, "deployed, it should pay full upkeep");
            Assert.That(rate, Is.GreaterThan(comp.Upkeep * 1.05f), "plates should cost more than idling");
            // Upkeep dominates; the suit's own draw is a fifth more than on a player Protean's harness.
            Assert.That(100f / rate / 60f, Is.InRange(20f, 32f), "a full load should last under half an hour in plates");

            nanomass.SetMass(kept, 1f);
            Assert.That(modSuit.GetDeployedParts(suit), Is.Empty, "running thin should drop the plates");
            nanomass.SetMass(kept, 100f);
        });
        await pair.RunSeconds(3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<WGNanomassComponent>(kept).Pooled, "stowed, it should rest");
            start = nanomass.GetMass(kept);
        });
        await pair.RunSeconds(32f);

        await server.WaitAssertion(() =>
        {
            var upkeep = entities.GetComponent<WGNanomassComponent>(kept).Upkeep;
            var rate = (start - nanomass.GetMass(kept)) / 32f;
            Assert.That(rate, Is.GreaterThan(0f), "stowed, it should still eat");
            Assert.That(rate, Is.LessThan(upkeep / 8f), "stowed, it should cost about a sixteenth");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The wearer feeds it through the harness, and it reacts; nobody feeds it while it isn't worn.</summary>
    [Test]
    public async Task FeedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var hands = entities.System<SharedHandsSystem>();
        var interaction = entities.System<SharedInteractionSystem>();
        EntityUid wearer = default, harness = default, kept = default, bystander = default, refused = default;

        await server.WaitPost(() => (wearer, harness, kept) = Wear(entities, map.GridCoords));
        await pair.RunTicksSync(5);
        await pair.RunSeconds(3f);

        await server.WaitPost(() =>
        {
            nanomass.SetMass(kept, 30f);
            var steel = entities.SpawnEntity("SheetSteel", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(wearer, steel));
            interaction.InteractUsing(wearer, steel, harness, map.GridCoords);
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(nanomass.GetMass(kept), Is.GreaterThan(31f), "the wearer should feed it through the harness");
            Assert.That(entities.GetComponent<WGProteanKeptComponent>(kept).Recent, Does.Contain(WGProteanKeptReaction.Fed),
                "being fed should draw a reaction");

            Assert.That(entities.System<InventorySystem>().TryUnequip(wearer, "back", silent: true));
            nanomass.SetMass(kept, 30f);
            bystander = entities.SpawnEntity("MobHuman", map.GridCoords);
            refused = entities.SpawnEntity("SheetSteel", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(bystander, refused));
            interaction.InteractUsing(bystander, refused, harness, map.GridCoords);
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
            Assert.That(nanomass.GetMass(kept), Is.LessThanOrEqualTo(30f), "nobody but a wearer should feed it"));

        await pair.CleanReturnAsync();
    }

    /// <summary>At 0 mass it collapses and stays in the harness; it never reforms by itself, and fed to 40 it does.</summary>
    [Test]
    public async Task CollapseTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var containers = entities.System<SharedContainerSystem>();
        EntityUid wearer = default, harness = default, kept = default;

        await server.WaitPost(() => (wearer, harness, kept) = Wear(entities, map.GridCoords));
        await pair.RunTicksSync(5);
        await Starve(pair, kept, 61);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanDormantComponent>(kept), "it should collapse at 0 mass");
                Assert.That(containers.TryGetContainingContainer(kept, out var rider) && rider.Owner == harness,
                    "it should stay in the harness");
                Assert.That(nanomass.GetSeed(kept), Is.Not.Null, "its seed should stay with it");
                Assert.That(entities.GetComponent<WGProteanKeptHarnessComponent>(harness).NeglectCollapses, Is.EqualTo(1),
                    "starving should count as neglect");
                Assert.That(entities.GetComponent<WGProteanKeptComponent>(kept).Recent, Does.Contain(WGProteanKeptReaction.Collapse));
                Assert.That(entities.GetComponent<ModSuitComponent>(harness).Powered, Is.False, "the suit should get nothing from it");
            });
        });
        await pair.RunSeconds(5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGProteanDormantComponent>(kept), "it should never reform by itself");
            var seed = nanomass.GetSeed(kept)!.Value.Owner;
            entities.GetComponent<WGProteanSeedComponent>(seed).ReformTime = TimeSpan.FromSeconds(1);
            var steel = entities.SpawnEntity("SheetSteel", map.GridCoords);
            Assert.That(nanomass.TryAbsorb((kept, entities.GetComponent<WGNanomassComponent>(kept)), steel, wearer), "the wearer should feed the seed");
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanDormantComponent>(kept), Is.False, "fed to 40 it should reform");
                Assert.That(containers.TryGetContainingContainer(kept, out var rider) && rider.Owner == harness,
                    "it should reform in the harness");
                Assert.That(entities.GetComponent<WGProteanKeptComponent>(kept).Recent, Does.Contain(WGProteanKeptReaction.Reform));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Emptied before it had been thin a minute, it collapses without that counting as neglect.</summary>
    [Test]
    public async Task SuddenCollapseTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        EntityUid harness = default, kept = default, quick = default, quickKept = default;

        await server.WaitPost(() =>
        {
            (_, harness, kept) = Wear(entities, map.GridCoords);
            (_, quick, quickKept) = Wear(entities, map.GridCoords);
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() => nanomass.SetMass(kept, 0f));
        await Starve(pair, quickKept, 50);

        await server.WaitAssertion(() =>
        {
            foreach (var (suit, mob) in new[] { (harness, kept), (quick, quickKept) })
            {
                Assert.That(entities.HasComponent<WGProteanDormantComponent>(mob), "it should still collapse");
                Assert.That(entities.GetComponent<WGProteanKeptHarnessComponent>(suit).NeglectCollapses, Is.Zero);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The wearer is told of a pulse their kept Protean takes.</summary>
    [Test]
    public async Task EmpNoticeTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var popups = pair.Client.System<PopupSystem>();
        EntityUid wearer = default, kept = default;

        await server.WaitPost(() =>
        {
            (wearer, _, kept) = Wear(entities, map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, wearer);
        });
        await pair.RunTicksSync(10);
        await server.WaitPost(() => entities.System<SharedEmpSystem>().DoEmpEffects(kept, 1000f, TimeSpan.FromSeconds(1)));
        await pair.RunTicksSync(10);

        await pair.Client.WaitAssertion(() =>
            Assert.That(popups.CursorLabels.Select(l => l.Text), Does.Contain(Loc.GetString("wg-protean-kept-emp")), "the wearer heard nothing"));

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Starved once, it answers a reach only when it feels like it; starved twice, it only sighs and gasps to itself and
    /// hardly ever speaks. With the starvations gone it is itself again.
    /// </summary>
    [Test]
    public async Task NeglectedVoiceTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var system = entities.System<WGProteanKeptSystem>();
        EntityUid wearer = default, harness = default, kept = default;
        WGProteanKeptComponent comp = default;
        WGProteanKeptHarnessComponent suit = default;

        // Whether it answers the wearer's hand.
        async Task<bool> Reached()
        {
            await server.WaitAssertion(() =>
            {
                comp.Recent.Clear();
                comp.NextOfKind.Clear();
                comp.NextReaction = TimeSpan.Zero;
                Assert.That(system.StartReach((harness, suit), wearer));
            });
            await pair.RunSeconds(3f);
            return comp.Recent.Contains(WGProteanKeptReaction.Reached);
        }

        // The emotes and lines of forty idle moments.
        HashSet<string> Idle(out int spoke)
        {
            spoke = 0;
            var emotes = new HashSet<string>();
            for (var i = 0; i < 40; i++)
            {
                comp.NextBark = TimeSpan.Zero;
                Assert.That(system.React((kept, comp), WGProteanKeptReaction.Idle, force: true));
                emotes.Add(comp.LastEmote!.Value.Id);
                if (comp.LastBark != null)
                    spoke++;
            }

            return emotes;
        }

        await server.WaitPost(() =>
        {
            (wearer, harness, kept) = Wear(entities, map.GridCoords);
            comp = entities.GetComponent<WGProteanKeptComponent>(kept);
            suit = entities.GetComponent<WGProteanKeptHarnessComponent>(harness);
        });
        await pair.RunSeconds(3f);

        Assert.That(comp.ShyReachChance, Is.EqualTo(0.5f));
        comp.ShyReachChance = 0f;
        Assert.That(await Reached(), "unstarved, it always answers");
        suit.NeglectCollapses = 1;
        Assert.That(await Reached(), Is.False);
        comp.ShyReachChance = 1f;
        Assert.That(await Reached());

        await server.WaitAssertion(() =>
        {
            comp.Barks[WGProteanKeptReaction.Idle] = new() { "wg-protean-kept-bark-worn-1" };
            comp.BarkChance = 1f;
            Assert.That(comp.WithdrawnBarkChance, Is.LessThan(0.1f));
            comp.WithdrawnBarkChance = 0f;

            suit.NeglectCollapses = 2;
            Assert.That(Idle(out var spoke), Is.SubsetOf(new[] { "Sigh", "Gasp" }));
            Assert.That(spoke, Is.Zero, "starved twice, it keeps its words to itself");

            suit.NeglectCollapses = 1;
            Assert.That(Idle(out spoke), Does.Contain("Squish").Or.Contain("Bubble"), "with one taken off it is livelier");
            Assert.That(spoke, Is.EqualTo(40));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Hushed by its wearer, it ignores the small things and answers a reach in silence, but still says it is hungry.</summary>
    [Test]
    public async Task HushTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var system = entities.System<WGProteanKeptSystem>();
        var verbs = entities.System<SharedVerbSystem>();
        EntityUid wearer = default, harness = default, kept = default, bystander = default;

        Verb Find(EntityUid user, string key) => verbs.GetLocalVerbs(harness, user, typeof(Verb)).FirstOrDefault(v => v.Text == Loc.GetString(key));

        await server.WaitPost(() =>
        {
            (wearer, harness, kept) = Wear(entities, map.GridCoords);
            bystander = entities.SpawnEntity("MobHuman", map.GridCoords);
        });
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            var comp = entities.GetComponent<WGProteanKeptComponent>(kept);
            Entity<WGProteanKeptComponent> mob = (kept, comp);
            Assert.That(Find(bystander, "wg-protean-kept-hush-verb"), Is.Null, "only its wearer can quiet it");
            Find(wearer, "wg-protean-kept-hush-verb").Act!.Invoke();
            Assert.That(comp.Hushed);

            Assert.Multiple(() =>
            {
                foreach (var small in new[] { WGProteanKeptReaction.Idle, WGProteanKeptReaction.Vacuum, WGProteanKeptReaction.WearerHurt })
                {
                    Assert.That(system.React(mob, small, force: true), Is.False, $"{small} should pass in silence");
                }

                Assert.That(system.React(mob, WGProteanKeptReaction.Reached, force: true), "it should still feel a hand");
                Assert.That(comp.LastEmote, Is.Null, "and make no sound of it");
                Assert.That(comp.LastBark, Is.Null);
                foreach (var loud in new[] { WGProteanKeptReaction.Hungry, WGProteanKeptReaction.Thin, WGProteanKeptReaction.Collapse })
                {
                    Assert.That(system.React(mob, loud, force: true) && comp.LastEmote != null, $"{loud} should still be heard");
                }
            });

            Find(wearer, "wg-protean-kept-unhush-verb").Act!.Invoke();
            Assert.That(system.React(mob, WGProteanKeptReaction.Idle, force: true) && comp.LastEmote != null, "let speak, it does");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A player Protean beside one nobody wears loosens its staple over a minute, with the harness shaking meanwhile: its
    /// mass spills, it collapses without that counting as neglect, and the staple can be pulled. Putting it on stops them.
    /// </summary>
    [Test]
    public async Task LoosenTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var verbs = entities.System<SharedVerbSystem>();
        var inventory = entities.System<InventorySystem>();
        EntityUid wearer = default, harness = default, kept = default, protean = default;
        WGProteanKeptHarnessComponent comp = default;

        Verb Find(EntityUid user, string key) => verbs.GetLocalVerbs(harness, user, typeof(Verb)).FirstOrDefault(v => v.Text == Loc.GetString(key));

        await server.WaitPost(() =>
        {
            (wearer, harness, kept) = Wear(entities, map.GridCoords);
            comp = entities.GetComponent<WGProteanKeptHarnessComponent>(harness);
            protean = entities.SpawnEntity(Protean, map.GridCoords);
            entities.System<SharedGodmodeSystem>().EnableGodmode(protean);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(comp.LoosenTime, Is.EqualTo(TimeSpan.FromSeconds(60)));
            comp.LoosenTime = TimeSpan.FromSeconds(4);
            Assert.That(entities.System<WGProteanKeptSystem>().CanLoosen((harness, comp), out _), Is.False, "not while someone wears it");
            Assert.That(inventory.TryUnequip(wearer, "back", silent: true, force: true));
            Assert.That(Find(wearer, "wg-protean-kept-loosen-verb"), Is.Null, "only a Protean can");
            Find(protean, "wg-protean-kept-loosen-verb").Act!.Invoke();
            Assert.That(entities.HasComponent<JitteringComponent>(harness), "the harness should show it");
            Assert.That(inventory.TryEquip(wearer, harness, "back", silent: true, force: true));
            Assert.That(entities.HasComponent<JitteringComponent>(harness), Is.False, "someone putting it on should stop them");
        });
        await pair.RunSeconds(6f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGProteanDormantComponent>(kept), Is.False);
            Assert.That(inventory.TryUnequip(wearer, "back", silent: true, force: true));
            Find(protean, "wg-protean-kept-loosen-verb").Act!.Invoke();
        });
        await pair.RunSeconds(6f);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanDormantComponent>(kept), "it should collapse");
                Assert.That(comp.NeglectCollapses, Is.Zero, "which is nobody's neglect");
                Assert.That(entities.HasComponent<JitteringComponent>(harness), Is.False);
                Assert.That(entities.EntityQuery<WGProteanSlurryComponent>().Sum(s => s.Mass), Is.GreaterThan(50f), "its mass should spill");
                Assert.That(Find(protean, "wg-protean-kept-loosen-verb"), Is.Null);
                Assert.That(Find(protean, "wg-protean-kept-free-verb"), Is.Not.Null, "and the staple should come out now");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The Aegis shield costs the Protean behind it a fifth of what it stops, and holds nothing once it is thin.</summary>
    [Test]
    public async Task ShieldTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var modSuit = entities.System<ModSuitSystem>();
        EntityUid wearer = default, harness = default, kept = default;
        Entity<ModSuitComponent> suit = default;

        await server.WaitPost(() =>
        {
            (wearer, harness, kept) = Wear(entities, map.GridCoords);
            suit = (harness, entities.GetComponent<ModSuitComponent>(harness));
            Assert.That(entities.System<WGProteanKeptSystem>().TrySetPattern(harness, "WGPatternAsfAegis"));
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() => modSuit.ToggleAllParts(suit, wearer));
        await pair.RunSeconds(5f);
        await server.WaitAssertion(() => Assert.That(modSuit.TryToggleActivation(suit, wearer), "the suit should start"));
        await pair.RunSeconds(10f);
        await server.WaitAssertion(() =>
            Assert.That(entities.System<ItemToggleSystem>().TryActivate(harness, wearer, predicted: false), "the shield should switch on"));
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            var field = entities.GetComponent<PersonalShieldComponent>(harness);
            Assert.That(field.IsUp);
            entities.System<SharedGodmodeSystem>().DisableGodmode(wearer);
            field.Runtime.Charge = field.Shield.MaxCharge;
            nanomass.SetMass(kept, 100f);

            void Shoot(int amount)
            {
                var damage = new DamageSpecifier { DamageDict = { ["Piercing"] = amount } };
                entities.System<DamageableSystem>().TryChangeDamage(wearer, damage, tool: entities.SpawnEntity("Bullet45_ACPFMJ", map.GridCoords));
            }

            Shoot(40);
            Assert.That(field.Runtime.Charge, Is.EqualTo(field.Shield.MaxCharge - 40f).Within(0.01f), "the shield should stop the shot");
            Assert.That(nanomass.GetMass(kept), Is.EqualTo(92f).Within(0.01f), "at 0.2 mass a point");

            // Enough to run it thin: the shield goes with the suit.
            nanomass.SetMass(kept, 6f);
            Shoot(40);
            Assert.That(entities.GetComponent<WGNanomassComponent>(kept).Thin);
            var block = new WGEnergyShieldBlockAttemptEvent(wearer, null, null, WGShieldHitKind.Projectile, false, true);
            entities.EventBus.RaiseLocalEvent(harness, ref block);
            Assert.That(block.Blocked, Is.False, "thin, it should stop nothing");
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
            Assert.That(entities.HasComponent<PersonalShieldComponent>(harness), Is.False, "and the suit it ran on is off"));

        await pair.CleanReturnAsync();
    }

    /// <summary>Examine says it is stapled, and tells another Protean it is awake in there.</summary>
    [Test]
    public async Task ExamineTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var examine = entities.System<ExamineSystemShared>();
        EntityUid harness = default, human = default, protean = default;

        await server.WaitPost(() =>
        {
            harness = entities.SpawnEntity(KeptHarness, map.GridCoords);
            human = entities.SpawnEntity("MobHuman", map.GridCoords);
            protean = entities.SpawnEntity(Protean, map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var seen = examine.GetExamineText(harness, human).ToString();
            var felt = examine.GetExamineText(harness, protean).ToString();
            Assert.Multiple(() =>
            {
                Assert.That(seen, Does.Contain(Loc.GetString("wg-protean-kept-examine-staple")), "it should say it is stapled");
                Assert.That(seen, Does.Not.Contain(Loc.GetString("wg-protean-kept-examine-protean")));
                Assert.That(felt, Does.Contain(Loc.GetString("wg-protean-kept-examine-protean")), "a Protean should feel it");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A player Protean frees a collapsed one nobody wears: it becomes a ghost role in its own seed, the harness is its
    /// own, and the freed event goes out.
    /// </summary>
    [Test]
    public async Task FreeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var verbs = entities.System<SharedVerbSystem>();
        var containers = entities.System<SharedContainerSystem>();
        var probe = entities.System<KeptFreedProbeSystem>();
        var freeText = string.Empty;
        EntityUid harness = default, kept = default, human = default, protean = default;

        await server.WaitPost(() =>
        {
            freeText = Loc.GetString("wg-protean-kept-free-verb");
            probe.Freed.Clear();
            harness = entities.SpawnEntity(KeptHarness, map.GridCoords);
            human = entities.SpawnEntity("MobHuman", map.GridCoords);
            protean = entities.SpawnEntity(Protean, map.GridCoords);
            kept = entities.GetComponent<WGProteanHarnessComponent>(harness).Protean!.Value;
            var godmode = entities.System<SharedGodmodeSystem>();
            godmode.EnableGodmode(human);
            godmode.EnableGodmode(protean);
            godmode.EnableGodmode(kept);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(verbs.GetLocalVerbs(harness, protean, typeof(Verb)).Any(v => v.Text == freeText), Is.False,
                "an awake one can't be freed");
            nanomass.SetMass(kept, 0f);
        });
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGProteanDormantComponent>(kept));
            Assert.That(verbs.GetLocalVerbs(harness, human, typeof(Verb)).Any(v => v.Text == freeText), Is.False,
                "only a Protean can pull the staple");
            var verb = verbs.GetLocalVerbs(harness, protean, typeof(Verb)).FirstOrDefault(v => v.Text == freeText);
            Assert.That(verb, Is.Not.Null, "a Protean should be able to free a collapsed one nobody wears");
            verb!.Act!.Invoke();
        });
        await pair.RunSeconds(8f);

        await server.WaitAssertion(() =>
        {
            var dormant = entities.GetComponent<WGProteanDormantComponent>(kept);
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanKeptComponent>(kept), Is.False, "the staple should be out");
                Assert.That(entities.HasComponent<WGProteanKeptHarnessComponent>(harness), Is.False);
                Assert.That(entities.HasComponent<GhostRoleComponent>(kept), "it should be a ghost role");
                Assert.That(entities.HasComponent<GhostTakeoverAvailableComponent>(kept));
                Assert.That(entities.HasComponent<WGProteanWearableComponent>(kept), "it should be a whole Protean");
                Assert.That(entities.HasComponent<WGProteanPatternsComponent>(kept));
                Assert.That(containers.TryGetContainingContainer(kept, out var holder) && holder.Owner == dormant.Seed,
                    "it should wait in its own seed");
                Assert.That(entities.System<InventorySystem>().TryGetSlotEntity(kept, "back", out var back) && back == harness,
                    "the harness should be its own");
                Assert.That(entities.GetComponent<WGProteanHarnessComponent>(harness).Protean, Is.EqualTo(kept));
                Assert.That(probe.Freed.Any(e => e.Harness == harness && e.Protean == kept && e.Freer == protean),
                    "the freed event should go out");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Its wearer, or a Protean at the harness, can reach for it and draw a reaction; nobody else can, and not once it
    /// has collapsed.
    /// </summary>
    [Test]
    public async Task ReachTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var verbs = entities.System<SharedVerbSystem>();
        EntityUid wearer = default, harness = default, kept = default, bystander = default, protean = default;

        // A worn harness can't be clicked by anyone else, so others go through its wearer.
        Verb Reach(EntityUid target, EntityUid user) => verbs.GetLocalVerbs(target, user, Verb.VerbTypes)
            .FirstOrDefault(v => v.Text == Loc.GetString("wg-protean-kept-reach-verb"));

        await server.WaitPost(() =>
        {
            (wearer, harness, kept) = Wear(entities, map.GridCoords);
            bystander = entities.SpawnEntity("MobHuman", map.GridCoords);
            protean = entities.SpawnEntity(Protean, map.GridCoords);
            entities.System<SharedGodmodeSystem>().EnableGodmode(protean);
        });
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            Assert.That(Reach(harness, bystander), Is.Null, "a stranger shouldn't reach into it");
            Assert.That(Reach(wearer, bystander), Is.Null);
            Assert.That(Reach(wearer, protean), Is.Not.Null, "a Protean should be able to reach for it");
            var verb = Reach(harness, wearer);
            Assert.That(verb, Is.Not.Null, "the wearer should be able to reach for it");
            Assert.That(entities.GetComponent<WGProteanKeptComponent>(kept).Recent, Does.Not.Contain(WGProteanKeptReaction.Reached));
            verb.Act!.Invoke();
        });
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<WGProteanKeptComponent>(kept).Recent, Does.Contain(WGProteanKeptReaction.Reached),
                "it should answer");
            entities.GetComponent<WGProteanKeptComponent>(kept).Recent.Clear();
            entities.GetComponent<WGProteanKeptComponent>(kept).NextOfKind.Clear();
            Reach(wearer, protean).Act!.Invoke();
        });
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<WGProteanKeptComponent>(kept).Recent, Does.Contain(WGProteanKeptReaction.Reached),
                "it should answer a Protean at its wearer's back");
            Assert.That(entities.System<InventorySystem>().TryUnequip(wearer, "back", silent: true, force: true));
            Assert.That(Reach(harness, protean), Is.Not.Null, "and one at a harness nobody wears");
            Assert.That(Reach(harness, wearer), Is.Null, "its wearer reaches for it only while wearing it");
            Assert.That(entities.System<InventorySystem>().TryEquip(wearer, harness, "back", silent: true, force: true));
            entities.System<WGNanomassSystem>().SetMass(kept, 0f);
        });
        await pair.RunSeconds(2f);
        await server.WaitAssertion(() => Assert.That(Reach(harness, wearer), Is.Null, "a collapsed one can't answer"));

        await pair.CleanReturnAsync();
    }

    /// <summary>It goes hungry before it runs thin, and its seams flicker then, or only dim with reduced motion.</summary>
    [Test]
    public async Task SeamTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        EntityUid kept = default;

        await server.WaitPost(() => kept = Wear(entities, map.GridCoords).Kept);
        await pair.RunSeconds(2f);
        foreach (var (mass, hungry) in new[] { (100f, false), (15f, true), (80f, false) })
        {
            await server.WaitPost(() => nanomass.SetMass(kept, mass));
            await pair.RunSeconds(2f);
            await server.WaitAssertion(() =>
                Assert.That(entities.GetComponent<WGProteanKeptComponent>(kept).Hungry, Is.EqualTo(hungry), $"at {mass} mass"));
        }

        var seconds = Enumerable.Range(0, 200).Select(i => i / 20d).ToList();
        var flicker = seconds.Select(t => WGProteanPlateGrowthSystem.SeamGlow(true, false, t)).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(seconds.Select(t => WGProteanPlateGrowthSystem.SeamGlow(false, false, t)), Is.All.EqualTo(1f), "fed, they hold steady");
            Assert.That(flicker, Is.All.InRange(0f, 1f));
            Assert.That(flicker.Max() - flicker.Min(), Is.GreaterThan(0.4f), "hungry, they flicker");
            Assert.That(seconds.Select(t => WGProteanPlateGrowthSystem.SeamGlow(true, true, t)).Distinct().Count(), Is.EqualTo(1),
                "reduced motion holds them still");
            Assert.That(WGProteanPlateGrowthSystem.SeamGlow(true, true, 0d), Is.LessThan(1f), "but dimmer");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>It answers no to every consent, has no anatomy, and lists no verbs to anyone but examine.</summary>
    [Test]
    public async Task GuardrailTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var verbs = entities.System<SharedVerbSystem>();
        var consent = entities.System<SharedConsentSystem>();
        EntityUid wearer = default, harness = default, kept = default, bystander = default;

        await server.WaitPost(() =>
        {
            (wearer, harness, kept) = Wear(entities, map.GridCoords);
            bystander = entities.SpawnEntity("MobHuman", map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var undergarments = Loc.GetString("wg-verb-category-undergarments");
            Assert.Multiple(() =>
            {
                foreach (var toggle in server.ProtoMan.EnumeratePrototypes<ConsentTogglePrototype>())
                {
                    Assert.That(consent.HasConsent(kept, toggle.ID), Is.False, $"it should not consent to {toggle.ID}");
                }

                Assert.That(entities.HasComponent<GenitalsComponent>(kept), Is.False);

                foreach (var user in new[] { wearer, bystander })
                {
                    var listed = verbs.GetLocalVerbs(kept, user, Verb.VerbTypes)
                        .Where(v => v is not ExamineVerb)
                        .Select(v => v.Text)
                        .ToList();
                    Assert.That(listed, Is.Empty, $"{entities.ToPrettyString(user)} should reach no verb on it");

                    var onHarness = verbs.GetLocalVerbs(harness, user, Verb.VerbTypes);
                    Assert.That(onHarness.Any(v => v.Category?.Text == undergarments), Is.False,
                        "nothing intimate should reach it through the harness");
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
