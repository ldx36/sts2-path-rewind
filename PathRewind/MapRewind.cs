using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace PathRewind;

/// <summary>
/// Map UI integration.
///
/// STS2 disables already-travelled nodes, so a plain OnSelected hook never fires.
/// We therefore do three things:
///   1. Capture a run snapshot every time the run enters a new map node. The game itself saves the
///      run at that exact moment (<c>SaveManager.SaveRun(null, ...)</c> at the top of
///      <c>EnterMapPointInternal</c>, before the room for the node is rolled and created), so the
///      snapshot holds the same "just about to enter the room" state as the vanilla save: the map
///      coordinate is already marked visited, but the room has not run yet (pre-room player state,
///      pre-room RNG, no map history entry for the node). Rewinding to a node re-enters its room
///      from the start instead of after it was finished.
///   2. Treat travelled nodes that have a checkpoint as "travelable" for input only
///      (get_IsTravelable prefix), which makes the game enable the button.
///   3. Intercept OnRelease (the real click handler) and offer a rewind instead of travel.
/// </summary>
internal static class MapRewind
{
    private static readonly FieldInfo CoordField =
        typeof(MapPoint).GetField("coord", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    private static bool _pendingConfirmation;
    private static string _runId;
    private static int _act;

    /// <summary>
    /// Snapshot for the node that is about to be entered. Called from the game's own room-entry save
    /// (<see cref="RoomEntrySavePatch"/>), i.e. after the map coordinate was added to the visited
    /// list and before the room is created.
    /// </summary>
    internal static void CaptureRoomEntrySnapshot()
    {
        try
        {
            RunManager runManager = RunManager.Instance;
            // Snapshot only where a rewind can actually be started: singleplayer, or the co-op host.
            // A co-op client never captures, so it never gets the rewind UI either.
            if (RewindScopeHelper.Current(runManager) == RewindScope.None)
                return;

            RunState state = runManager.DebugOnlyGetState();
            if (state == null || !state.CurrentMapCoord.HasValue)
                return;

            SerializableRun save = runManager.ToSave(null);
            if (save == null || save.PreFinishedRoom != null)
                return;

            _runId = SnapshotStore.GetRunId(save);
            _act = state.CurrentActIndex;
            SnapshotStore.Capture(save, state);
        }
        catch (Exception e)
        {
            MainFile.Logger.Error($"Capture failed: {e.Message}\n{e.StackTrace}");
        }
    }

    /// <summary>
    /// Only re-reads the run identity when the map opens, so checkpoints recorded for this run stay
    /// clickable after continuing a run. Snapshots themselves are never taken here: a map opens
    /// after the room has finished, which is exactly the state a rewind must not restore.
    /// </summary>
    internal static void OnMapOpened()
    {
        try
        {
            RunManager runManager = RunManager.Instance;
            if (RewindScopeHelper.Current(runManager) == RewindScope.None)
                return;

            RunState state = runManager.DebugOnlyGetState();
            if (state == null || !state.CurrentMapCoord.HasValue)
                return;

            SerializableRun save = runManager.ToSave(null);
            if (save == null)
                return;

            _runId = SnapshotStore.GetRunId(save);
            _act = state.CurrentActIndex;
        }
        catch (Exception e)
        {
            MainFile.Logger.Error($"Map open refresh failed: {e.Message}\n{e.StackTrace}");
        }
    }

    /// <summary>True when this node can be clicked to rewind.</summary>
    internal static bool HasRewindTarget(NMapPoint node)
    {
        try
        {
            if (_pendingConfirmation || string.IsNullOrEmpty(_runId) || node == null || node.Point == null)
                return false;
            if (!Rewinder.CanRewind())
                return false;
            if (node.State != MapPointState.Traveled)
                return false;

            RunState state = RunManager.Instance.DebugOnlyGetState();
            if (state == null || !state.CurrentMapCoord.HasValue)
                return false;

            MapCoord target = GetCoord(node.Point);
            MapCoord current = state.CurrentMapCoord.Value;
            if (target.row == current.row && target.col == current.col)
                return false;

            return SnapshotStore.Find(_runId, _act, target.row, target.col) != null;
        }
        catch (Exception e)
        {
            MainFile.Logger.Error($"Rewind target check failed: {e.Message}");
            return false;
        }
    }

    /// <summary>Returns true when the original click must be swallowed.</summary>
    internal static bool TryIntercept(NMapPoint node)
    {
        try
        {
            if (node == null || node.Point == null || _pendingConfirmation)
                return false;
            if (!HasRewindTarget(node))
                return false;

            MapCoord target = GetCoord(node.Point);
            SnapshotMeta meta = SnapshotStore.Find(_runId, _act, target.row, target.col);
            if (meta == null)
                return false;

            bool coop = RewindScopeHelper.Current(RunManager.Instance) == RewindScope.CoopHost;
            MainFile.Logger.Info(
                $"Rewind requested -> act {meta.Act + 1}, floor {meta.Floor}, ({meta.Row},{meta.Col}){(coop ? " [co-op host]" : "")}");
            _pendingConfirmation = true;
            ConfirmDialog.Ask(meta, coop, () =>
            {
                _pendingConfirmation = false;
                TaskHelper.RunSafely(Rewinder.RewindAsync(meta));
            }, () =>
            {
                _pendingConfirmation = false;
                node.RefreshVisualsInstantly();
            });
            return true;
        }
        catch (Exception e)
        {
            MainFile.Logger.Error($"Click interception failed: {e.Message}\n{e.StackTrace}");
            return false;
        }
    }

    private static MapCoord GetCoord(MapPoint point)
    {
        if (CoordField != null && CoordField.GetValue(point) is MapCoord c)
            return c;

        // Fallback: match against the run's visited coordinates by map point identity.
        RunState state = RunManager.Instance.DebugOnlyGetState();
        foreach (MapCoord candidate in state.VisitedMapCoords)
        {
            MapPoint known = state.Map?.GetPoint(candidate);
            if (known != null && ReferenceEquals(known, point))
                return candidate;
        }
        return default;
    }
}

/// <summary>
/// Re-enable travelled nodes that have a checkpoint so they can receive clicks.
/// OnRelease checks IsTravelable before doing anything; RefreshState uses it to
/// call Enable()/Disable(). This single patch covers both.
/// </summary>
[HarmonyPatch(typeof(NMapPoint), "get_IsTravelable")]
internal static class IsTravelablePatch
{
    [HarmonyPrefix]
    private static bool Prefix(NMapPoint __instance, ref bool __result)
    {
        if (!MapRewind.HasRewindTarget(__instance))
            return true;

        __result = true;
        return false;
    }
}

/// <summary>The real click handler for a map node.</summary>
[HarmonyPatch(typeof(NMapPoint), "OnRelease")]
internal static class MapPointReleasePatch
{
    [HarmonyPrefix]
    private static bool Prefix(NMapPoint __instance)
    {
        return !MapRewind.TryIntercept(__instance);
    }
}

/// <summary>
/// The game's own "entering a map node" save. <c>RunManager.EnterMapPointInternal</c> calls
/// <c>SaveManager.SaveRun(null, true)</c> right after the destination coordinate became the current
/// (and visited) map coordinate and before it rolls/creates the room for that node. Saves taken
/// with a non-null <c>preFinishedRoom</c> come from inside a room that already ran (event state
/// changed, combat ended) and are not room-entry saves, so they are ignored.
/// </summary>
[HarmonyPatch(typeof(SaveManager), "SaveRun")]
internal static class RoomEntrySavePatch
{
    [HarmonyPrefix]
    private static void Prefix(AbstractRoom preFinishedRoom)
    {
        if (preFinishedRoom == null)
            MapRewind.CaptureRoomEntrySnapshot();
    }
}

[HarmonyPatch(typeof(NMapScreen), "Open")]
internal static class MapOpenedPatch
{
    [HarmonyPostfix]
    private static void Postfix()
    {
        MapRewind.OnMapOpened();
    }
}
