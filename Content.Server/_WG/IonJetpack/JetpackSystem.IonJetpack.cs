using Content.Shared.Movement.Components;

namespace Content.Server.Movement.Systems;

public sealed partial class JetpackSystem
{
    /// <summary>Whether a lit pack's wearer is in a planet's atmosphere, which a hull can carry them into unnoticed.</summary>
    public bool WgWearerInAtmosphere(Entity<JetpackComponent> pack)
    {
        return pack.Comp.JetpackUser is { } wearer && WgInAtmosphere(wearer, pack);
    }
}
