using Content.Server.Movement.Systems;
using Content.Server.Power.EntitySystems;
using Content.Server.PowerCell;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.IonJetpack;

/// <summary>The ion jetpack lights on a charged cell, drains it, and cuts out when it is spent or pulled.</summary>
[TestFixture]
public sealed class IonJetpackTest
{
    private const string Pack = "WGJetpackIon";

    [Test]
    public async Task RunsOnItsCellTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var jetpacks = entities.System<JetpackSystem>();
        var cells = entities.System<PowerCellSystem>();
        var batteries = entities.System<BatterySystem>();
        var slots = entities.System<ItemSlotsSystem>();
        var map = await pair.CreateTestMap();
        EntityUid mob = default, pack = default;

        bool Lit() => entities.HasComponent<ActiveJetpackComponent>(pack) && entities.HasComponent<JetpackUserComponent>(mob);
        void Toggle(bool on) => jetpacks.SetEnabled(pack, entities.GetComponent<JetpackComponent>(pack), on, mob);

        await server.WaitAssertion(() =>
        {
            // In open space, away from the test grid.
            var space = new MapCoordinates(50f, 50f, map.MapId);
            mob = entities.SpawnEntity("MobHuman", space);
            pack = entities.SpawnEntity(Pack, space);
            Assert.That(entities.System<InventorySystem>().TryEquip(mob, pack, "back", force: true), "it should go on the back");
        });
        await pair.RunTicksSync(5);

        var full = 0f;
        await server.WaitAssertion(() =>
        {
            Assert.That(cells.TryGetBatteryFromSlot(pack, out var battery), "it should come with a cell");
            full = battery!.CurrentCharge;
            Toggle(true);
            Assert.That(Lit(), "it should light in space on a charged cell");
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(cells.TryGetBatteryFromSlot(pack, out var cell, out var battery));
            Assert.That(Lit());
            Assert.That(full - battery!.CurrentCharge, Is.InRange(2f, 6f), "about one a second");
            batteries.SetCharge(cell!.Value, 0.5f, battery);
        });
        await pair.RunSeconds(2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(Lit(), Is.False, "a spent cell cuts it");
            Toggle(true);
            Assert.That(Lit(), Is.False, "and it won't light again on it");

            Assert.That(cells.TryGetBatteryFromSlot(pack, out var cell, out var battery));
            batteries.SetCharge(cell!.Value, full, battery);
            Toggle(true);
            Assert.That(Lit(), "charged again, it lights");
            Assert.That(slots.TryEject(pack, "cell_slot", null, out _, excludeUserAudio: true), "the cell should come out");
        });
        await pair.RunSeconds(2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(Lit(), Is.False, "without a cell it cuts out");
            entities.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }
}
