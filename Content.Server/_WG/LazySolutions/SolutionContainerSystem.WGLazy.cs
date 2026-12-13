using Content.Server._WG.LazySolutions;
using Robust.Shared.Configuration;

namespace Content.Server.Chemistry.Containers.EntitySystems;

/// <summary>Reads the lazy solution switch, which only the server has.</summary>
public sealed partial class SolutionContainerSystem
{
    [Dependency] private IConfigurationManager _wgCfg = default!;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_wgCfg, WGLazySolutionsCVars.Enabled, value => WGLazy = value, true);
    }
}
