using Content.Server._Mono.Shuttles;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.RadarMenu;
using Content.Server.Shuttles.Components;
using Content.Shared._NF.Shuttles.Events;
using Robust.Shared.Map;

namespace Content.Server._Mono.NPC.HTN;

public sealed partial class ShipSteererComponent
{
    /// <summary>Since when a helm's autopilot has had no safe way to go; once it brakes, since when it has braked.</summary>
    [ViewVariables]
    public TimeSpan? WGNoPathSince;

    /// <summary>Whether the autopilot has given up on this trip and is only bringing the ship to a stop.</summary>
    [ViewVariables]
    public bool WGNoPathBraking;

    /// <summary>The destination the two above are about; another one starts them afresh.</summary>
    [ViewVariables]
    public EntityCoordinates WGNoPathTarget;
}

public sealed partial class ShipSteeringSystem
{
    [Dependency] private ShuttleConsoleAutopilotSystem _wgAutopilot = default!;

    /// <summary>How long every way has to stay blocked before the autopilot gives up, so a passing ship is still dodged.</summary>
    private static readonly TimeSpan WGNoPathPatience = TimeSpan.FromSeconds(1.5);

    /// <summary>The longest it brakes for; a ship that can't stop itself is handed back moving.</summary>
    private static readonly TimeSpan WGNoPathBrakeLimit = TimeSpan.FromSeconds(30);

    /// <summary>The speed, in m/s, at which the ship counts as stopped.</summary>
    private const float WGStoppedSpeed = 0.5f;

    /// <summary>
    /// Whether a player's autopilot has no safe way left to its destination and should only brake. Once the ship has
    /// stopped it switches the autopilot off and says why.
    /// </summary>
    private bool WgGivesUp(ref SteeringContext ctx, in SteeringConfig config, bool noPath)
    {
        if (ctx.PilotUid is not { } pilot || !WgIsHelmAutopilot(pilot))
            return false;

        var steerer = ctx.Steerer;
        if (steerer.WGNoPathTarget != steerer.Coordinates)
        {
            steerer.WGNoPathTarget = steerer.Coordinates;
            steerer.WGNoPathSince = null;
            steerer.WGNoPathBraking = false;
        }

        var now = _wgTiming.CurTime;
        var speed = ctx.ShipBody.LinearVelocity.Length();
        if (!steerer.WGNoPathBraking)
        {
            if (!noPath)
            {
                steerer.WGNoPathSince = null;
                return false;
            }

            steerer.WGNoPathSince ??= now;
            if (now - steerer.WGNoPathSince < WGNoPathPatience)
                return false;

            steerer.WGNoPathBraking = true;
            steerer.WGNoPathSince = now;
            if (speed > WGStoppedSpeed)
                _wgAutopilot.WgTellNoPath(pilot);
        }

        if (speed > WGStoppedSpeed && now - steerer.WGNoPathSince < WGNoPathBrakeLimit)
        {
            _shuttle.SetInertiaDampening(ctx.ShipUid, ctx.ShipBody, ctx.Shuttle, ctx.ShipXform,
                speed >= config.AnchorMaxVelocity ? InertiaDampeningMode.Anchor : InertiaDampeningMode.Dampen);
            return true;
        }

        // Left dampening, so the ship stays put rather than drifting into what blocked it.
        _shuttle.SetInertiaDampening(ctx.ShipUid, ctx.ShipBody, ctx.Shuttle, ctx.ShipXform, InertiaDampeningMode.Dampen);
        _wgAutopilot.WgSwitchOffNoPath(pilot);
        RemCompDeferred<ShipSteererComponent>(pilot);
        return true;
    }

    /// <summary>
    /// Whether a pilot is a helm's own autopilot, flying to a destination a player set. A docking has its own tries and
    /// messages, and crosses close to the hull it docks with.
    /// </summary>
    private bool WgIsHelmAutopilot(EntityUid pilot)
    {
        return HasComp<ShuttleConsoleComponent>(pilot) && !HasComp<WGAutoDockComponent>(pilot) && !HasComp<WGPilotDutyComponent>(pilot);
    }
}
