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

    private bool _enabled;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGStasisCVars.CatchUp, value => _enabled = value, true);
    }

    /// <summary>
    /// Applies an absence to one entity that was paused for it. Does nothing for one under a minute. True if a plant
    /// grew, which can cost as much as waking a whole slice of other things.
    /// </summary>
    public bool CatchUp(EntityUid uid, TimeSpan elapsed)
    {
        if (!_enabled || elapsed < Shortest || TerminatingOrDeleted(uid))
            return false;

        var grew = false;
        if (HasComp<PerishableComponent>(uid))
            _rotting.WGAdvanceRot(uid, elapsed);

        if (TryComp<PlantHolderComponent>(uid, out var plant) && plant.Seed != null && plant.CycleDelay > TimeSpan.Zero)
        {
            grew = true;
            var cycles = (int) Math.Min(MaxPlantCycles, elapsed.TotalSeconds / plant.CycleDelay.TotalSeconds);
            for (var i = 0; i < cycles && plant.Seed != null; i++)
            {
                plant.ForceUpdate = true;
                _plants.Update(uid, plant);
            }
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

        return grew;
    }
}
