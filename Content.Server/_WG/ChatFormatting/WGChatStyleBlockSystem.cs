using System.Threading;
using System.Threading.Tasks;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Shared.Database;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.ChatFormatting;

/// <summary>Players staff stopped from colouring their chat. Their tags are dropped and their words go out plain.</summary>
public sealed partial class WGChatStyleBlockSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private UserDbDataManager _userDb = default!;

    /// <summary>The blocked players who are connected.</summary>
    private readonly HashSet<NetUserId> _blocked = new();

    public override void Initialize()
    {
        base.Initialize();
        _userDb.AddOnLoadPlayer(LoadPlayer);
        _userDb.AddOnPlayerDisconnect(player => _blocked.Remove(player.UserId));
    }

    /// <summary>Whether a connected player's chat styling is blocked.</summary>
    public bool IsBlocked(NetUserId user)
    {
        return _blocked.Contains(user);
    }

    /// <summary>Blocks a player's chat styling, or lifts the block, until changed again. False when the database doesn't know them.</summary>
    public async Task<bool> SetBlocked(NetUserId user, bool blocked, string actor)
    {
        if (!await _db.SetChatStyleBlockedAsync(user.UserId, blocked))
            return false;

        // Kept for a player who isn't connected too: they load it again when they join.
        if (blocked)
            _blocked.Add(user);
        else
            _blocked.Remove(user);

        _adminLog.Add(LogType.Chat, LogImpact.Medium,
            $"{actor} {(blocked ? "blocked" : "unblocked")} chat styling for {user.UserId}");
        return true;
    }

    private async Task LoadPlayer(ICommonSession player, CancellationToken cancel)
    {
        var blocked = await _db.GetChatStyleBlockedAsync(player.UserId.UserId, cancel);
        cancel.ThrowIfCancellationRequested();
        if (blocked)
            _blocked.Add(player.UserId);
        else
            _blocked.Remove(player.UserId);
    }
}
