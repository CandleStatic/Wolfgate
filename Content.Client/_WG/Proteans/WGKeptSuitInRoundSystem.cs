using Content.Shared._WG.Proteans;

namespace Content.Client._WG.Proteans;

/// <summary>Which of the player's characters are in the round, so the creator can't offer to sell their kept suits.</summary>
public sealed class WGKeptSuitInRoundSystem : EntitySystem
{
    private readonly HashSet<int> _slots = new();

    /// <summary>Raised when the server says it changed.</summary>
    public event Action? Changed;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGKeptSuitInRoundEvent>(OnInRound);
    }

    /// <summary>Whether the character in a slot is in the round.</summary>
    public bool InRound(int? slot)
    {
        return slot is { } index && _slots.Contains(index);
    }

    private void OnInRound(WGKeptSuitInRoundEvent args)
    {
        _slots.Clear();
        _slots.UnionWith(args.Slots);
        Changed?.Invoke();
    }
}
