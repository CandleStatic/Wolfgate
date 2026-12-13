using Content.Server.Atmos.Components;
using Content.Shared._WG.Proteans;
using Content.Shared.Atmos;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class BarotraumaSystem
{
    /// <summary>
    /// The pressure a worn Protean feels, which is whatever its host does through their suit and body; null for anyone
    /// else. A host who pressure can't hurt at all shares that too.
    /// </summary>
    private float? WgProteanHostFeels(EntityUid uid, float pressure, Func<EntityUid, BarotraumaComponent, float, float> feels)
    {
        if (!TryComp(uid, out WGProteanWornComponent? worn))
            return null;

        return TryComp(worn.Host, out BarotraumaComponent? host)
            ? feels(worn.Host, host, pressure)
            : Atmospherics.OneAtmosphere;
    }
}
