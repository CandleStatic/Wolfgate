namespace Content.Server._Mono.GridClaimer;

/// <summary>
/// Marks this entity as claimable by grid claimers.
/// </summary>
[RegisterComponent]
public sealed partial class ClaimableGridComponent : Component
{
    /// <summary>
    /// The grid claimers keeping us claimed, if any.
    /// </summary>
    [DataField]
    public HashSet<EntityUid> ClaimedBy = new();

    /// <summary>
    /// Whether we're currently claimed.
    /// </summary>
    [ViewVariables]
    public bool Claimed { get => ClaimedBy.Count != 0; }

    // WOLFGATE(AsteroidMining) START: the chunk that owned the grid before it was claimed, to hand it back to
    /// <summary>The worldgen chunk this grid was taken from when it was claimed, if any.</summary>
    [ViewVariables]
    public EntityUid? WGDebrisOwner;
    // WOLFGATE END
}
