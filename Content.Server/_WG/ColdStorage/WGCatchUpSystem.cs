using Content.Server.Atmos.Rotting;
using Content.Server.Botany.Components;
using Content.Server.Botany.Systems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Power.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server._WG.ColdStorage;

/// <summary>
/// Applies the time a grid spent in stasis to what keeps going with nobody there: rot, plants and batteries
/// that recharge themselves. A ship is only frozen with its power off, so nothing that needs power is caught up.
/// </summary>
public sealed class WGCatchUpSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private RottingSystem _rotting = default!;
    [Dependency] private PlantHolderSystem _plants = default!;
    [Dependency] private BatterySystem _battery = default!;

    /// <summary>Shorter absences are not worth making up for.</summary>
    public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(60);

    /// <summary>Most growth cycles a plant is given at once: an hour's worth at the usual 15 s.</summary>
    public const int MaxPlantCycles = 240;

    /// <summary>Growth cycles done between two looks at the clock.</summary>
    private const int PlantCyclesAtOnce = 8;

    private bool _enabled;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGStasisCVars.CatchUp, value => _enabled = value, true);
    }

    /// <summary>
    /// Applies an absence to one entity that was paused for it. Does nothing for one under a minute. Gives how many
    /// cycles a plant is to <see cref="Grow"/>, which costs too much to do at once.
    /// </summary>
    public int CatchUp(EntityUid uid, TimeSpan elapsed)
    {
        if (!_enabled || elapsed < Shortest || TerminatingOrDeleted(uid))
            return 0;

        var cycles = 0;
        if (HasComp<PerishableComponent>(uid))
            _rotting.WGAdvanceRot(uid, elapsed);

        if (TryComp<PlantHolderComponent>(uid, out var plant) && plant.Seed != null && plant.CycleDelay > TimeSpan.Zero)
        {
            cycles = (int) Math.Min(MaxPlantCycles, elapsed.TotalSeconds / plant.CycleDelay.TotalSeconds);
        }

        if (TryComp<BatterySelfRechargerComponent>(uid, out var recharger)
            && recharger.AutoRecharge
            && recharger.AutoRechargeRate > 0f
            && TryComp<BatteryComponent>(uid, out var battery)
            && battery.CurrentCharge < battery.MaxCharge)
        {
            // Only the part of the absence after its recharge cooldown ran out counts.
            var now = _timing.CurTime;
            var from = now - elapsed;
            if (recharger.NextAutoRecharge > TimeSpan.Zero && recharger.NextAutoRecharge > from)
                from = recharger.NextAutoRecharge;

            if (from < now)
            {
                var charge = battery.CurrentCharge + recharger.AutoRechargeRate * (float) (now - from).TotalSeconds;
                _battery.SetCharge(uid, MathF.Min(battery.MaxCharge, charge), battery);
            }
        }

        return cycles;
    }

    /// <summary>Grows a plant by a few of the cycles it is owed; gives how many are left.</summary>
    public int Grow(EntityUid uid, int cycles)
    {
        if (TerminatingOrDeleted(uid) || !TryComp<PlantHolderComponent>(uid, out var plant))
            return 0;

        var now = Math.Min(cycles, PlantCyclesAtOnce);
        for (var i = 0; i < now && plant.Seed != null; i++)
        {
            plant.ForceUpdate = true;
            _plants.Update(uid, plant);
        }

        return plant.Seed == null ? 0 : cycles - now;
    }
}
