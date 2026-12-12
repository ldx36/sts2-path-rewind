using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace PathRewind;

/// <summary>
/// Where a rewind is allowed to happen.
///
/// Singleplayer rewinds the run in place. A co-op run is host-only: the host re-hosts the
/// snapshot through the game's own "continue a co-op save" flow, so the other players never
/// need this mod installed.
/// </summary>
internal enum RewindScope
{
    None,
    Singleplayer,
    CoopHost,
}

internal static class RewindScopeHelper
{
    /// <summary>
    /// Only the local authority of a run may rewind it: the singleplayer owner or the co-op host.
    /// A co-op client always gets <see cref="RewindScope.None"/>, so the map stays untouched for them
    /// even when they happen to have the mod installed.
    /// </summary>
    internal static RewindScope Current(RunManager runManager)
    {
        if (runManager == null || !runManager.IsInProgress || runManager.IsGameOver)
            return RewindScope.None;

        NetGameType? type = runManager.NetService?.Type;
        if (type == NetGameType.Singleplayer)
            return RewindScope.Singleplayer;
        if (type == NetGameType.Host)
            return RewindScope.CoopHost;
        return RewindScope.None;
    }
}
