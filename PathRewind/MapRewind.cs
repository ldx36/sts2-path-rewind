using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace PathRewind;

/// <summary>
/// Map UI integration.
///
/// STS2 disables already-travelled nodes, so a plain OnSelected hook never fires.
/// We therefore do three things:
///   1. Capture two checkpoints per node:
///      - "entry" when the node is entered: the game itself saves the run at that exact moment
///        (<c>SaveManager.SaveRun(null, ...)</c> at the top of <c>EnterMapPointInternal</c>, before
///        the room for the node is rolled and created), so the snapshot holds the pre-room state.
///      - "exit" when the room has been left and the map opens (only the map shown after a room,
///        not the map opened from the top bar while standing in a room). That snapshot is the
///        post-room state and marks a <see cref="MapRoom"/> as its restored room, so loading it
///        puts the player back on the map at that node instead of re-creating the room.
///   2. Treat travelled nodes that have a checkpoint as "travelable" for input only
///      (get_IsTravelable prefix), which makes the game enable the button.
///   3. Intercept OnRelease (the real click handler) and offer a rewind instead of travel.
/// </summary>
internal static class MapRewind
{
    private static readonly FieldInfo CoordField =
        typeof(MapPoint).GetField("coord", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    private static bool _pendingConfirmation;

    // Run identity for the current RunState instance. Resolved lazily on first use, never only on
    // map-open: the map's very first travelability pass (NMapScreen.Open -> RecalculateTravelability)
    // evaluates every node before any map-open postfix runs, so relying on a cached id that was
    // filled in by an earlier map open left the first map after a game restart (continue run)
    // without clickable nodes until the map was reopened or the run was saved and continued again.
    private static RunState _contextState;
    private static string _contextRunId;

    /// <summary>Run id and state of the run that is currently in progress.</summary>
    internal static bool TryGetContext(out RunState state, out string runId)
    {
        state = null;
        runId = null;

        RunManager runManager = RunManager.Instance;
        if (runManager == null)
            return false;

        state = runManager.DebugOnlyGetState();
        if (state == null)
            return false;

        if (_contextRunId != null && ReferenceEquals(_contextState, state))
        {
            runId = _contextRunId;
            return true;
        }

        try
        {
            SerializableRun save = runManager.ToSave(null);
            if (save == null)
                return false;

            string id = SnapshotStore.GetRunId(save);
            if (string.IsNullOrEmpty(id))
                return false;

            _contextState = state;
            _contextRunId = id;
            runId = id;
            return true;
        }
        catch (Exception e)
        {
            MainFile.Logger.Error($"Could not resolve the current run id: {e.Message}");
            return false;
        }
    }

    /// <summary>
    /// "Entry" checkpoint for the node that is about to be entered. Called from the game's own
    /// room-entry save (<see cref="RoomEntrySavePatch"/>), i.e. after the map coordinate was added
    /// to the visited list and before the room is created.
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

            _contextState = state;
            _contextRunId = SnapshotStore.GetRunId(save);
            SnapshotStore.Capture(save, state, SnapshotKind.Entry);
        }
        catch (Exception e)
        {
            MainFile.Logger.Error($"Entry capture failed: {e.Message}\n{e.StackTrace}");
        }
    }

    /// <summary>
    /// "Exit" checkpoint for the node whose room was just left. Called when the map opens on its
    /// own after a room (never from the top-bar map button opened while still inside a room).
    /// The saved run carries a serialized <see cref="MapRoom"/> so that loading it enters the map
    /// at this node instead of rolling the node's room again.
    /// </summary>
    internal static void CaptureRoomExitSnapshot()
    {
        try
        {
            RunManager runManager = RunManager.Instance;
            if (RewindScopeHelper.Current(runManager) == RewindScope.None)
                return;

            RunState state = runManager.DebugOnlyGetState();
            if (state == null || !state.CurrentMapCoord.HasValue || state.CurrentMapPoint == null)
                return;

            // The room of this node is registered in the map history as soon as it is created; a
            // fresh act (no history yet) and the map opened from the top bar are skipped here.
            if (state.GetHistoryEntryFor(state.MapLocation) == null)
                return;

            SerializableRun save = runManager.ToSave(new MapRoom());
            if (save == null)
                return;

            _contextState = state;
            _contextRunId = SnapshotStore.GetRunId(save);
            SnapshotStore.Capture(save, state, SnapshotKind.Exit);
        }
        catch (Exception e)
        {
            MainFile.Logger.Error($"Exit capture failed: {e.Message}\n{e.StackTrace}");
        }
    }

    /// <summary>
    /// Called after the map screen opened. The map after a room marks the end of that room's
    /// "exit" state; the top-bar map does not. Also refreshes the cached run id and the point
    /// visuals so clickable nodes never depend on the order in which the game evaluated them.
    /// </summary>
    internal static void OnMapOpened(NMapScreen screen, bool isOpenedFromTopBar)
    {
        try
        {
            if (!isOpenedFromTopBar)
                CaptureRoomExitSnapshot();
            else
                _ = TryGetContext(out _, out _);

            // Re-evaluate Enable/Disable now that the run context is known (the travelability pass
            // inside Open() may have run before the context could be resolved on a cold start).
            if (screen != null && NGame.Instance != null &&
                RewindScopeHelper.Current(RunManager.Instance) != RewindScope.None)
            {
                screen.RefreshAllPointVisuals();
            }
        }
        catch (Exception e)
        {
            MainFile.Logger.Error($"Map open handling failed: {e.Message}\n{e.StackTrace}");
        }
    }

    /// <summary>True when this node can be clicked to rewind.</summary>
    internal static bool HasRewindTarget(NMapPoint node)
    {
        try
        {
            if (_pendingConfirmation || node == null || node.Point == null)
                return false;
            // Only the run scope matters here (not "can a rewind start right now"): the node must
            // stay enabled while the game is still finishing room transitions / a load, otherwise
            // a map that opens during a rewind would come up with every visited node disabled.
            if (NGame.Instance == null || RewindScopeHelper.Current(RunManager.Instance) == RewindScope.None)
                return false;
            if (node.State != MapPointState.Traveled)
                return false;

            if (!TryGetContext(out RunState state, out string runId))
                return false;
            if (!state.CurrentMapCoord.HasValue)
                return false;

            MapCoord target = GetCoord(node.Point);
            MapCoord current = state.CurrentMapCoord.Value;
            return HasAnySnapshot(runId, state.CurrentActIndex, target, current);
        }
        catch (Exception e)
        {
            MainFile.Logger.Error($"Rewind target check failed: {e.Message}");
            return false;
        }
    }

    private static bool HasAnySnapshot(string runId, int act, MapCoord target, MapCoord current)
    {
        // Re-entering the room from its start works for every visited node, including the node the
        // player is standing on right now (that is how a just-finished room is played again).
        if (SnapshotStore.Find(runId, act, target.row, target.col, SnapshotKind.Entry) != null)
            return true;

        bool atCurrent = target.row == current.row && target.col == current.col;
        if (atCurrent)
            return false; // the current node is already in its exit state

        // Co-op rewinds hand the snapshot to unmodded clients through the stock load lobby, which
        // only understands vanilla room types; the map-room "exit" checkpoint is singleplayer only.
        if (RewindScopeHelper.Current(RunManager.Instance) != RewindScope.Singleplayer)
            return false;

        return SnapshotStore.Find(runId, act, target.row, target.col, SnapshotKind.Exit) != null;
    }

    /// <summary>
    /// Handles a click on a node that <see cref="HasRewindTarget"/> accepted. The click is always
    /// swallowed (the vanilla travel handler must never run for these nodes); a dialog is only
    /// shown when a rewind may start right now.
    /// </summary>
    internal static void TryIntercept(NMapPoint node)
    {
        try
        {
            if (_pendingConfirmation || node == null || node.Point == null)
                return;
            // Busy rewinding or the game is still changing rooms: ignore the click.
            if (!Rewinder.CanRewind())
                return;
            if (!TryGetContext(out RunState state, out string runId) || !state.CurrentMapCoord.HasValue)
                return;

            MapCoord target = GetCoord(node.Point);
            MapCoord current = state.CurrentMapCoord.Value;
            int act = state.CurrentActIndex;

            SnapshotMeta entry = SnapshotStore.Find(runId, act, target.row, target.col, SnapshotKind.Entry);
            SnapshotMeta exit = SnapshotStore.Find(runId, act, target.row, target.col, SnapshotKind.Exit);

            bool coop = RewindScopeHelper.Current(RunManager.Instance) == RewindScope.CoopHost;
            bool atCurrent = target.row == current.row && target.col == current.col;
            bool canEnter = entry != null;
            bool canExit = exit != null && !atCurrent && !coop;
            if (!canEnter && !canExit)
            {
                SafeRefresh(node);
                return;
            }

            SnapshotMeta display = entry ?? exit;
            MainFile.Logger.Info(
                $"Rewind requested -> act {display.Act + 1}, floor {display.Floor}, ({display.Row},{display.Col})" +
                $" [enter={canEnter}, exit={canExit}]{(coop ? " [co-op host]" : "")}");

            _pendingConfirmation = true;
            ConfirmDialog.Ask(
                display,
                coop,
                canEnter,
                canExit,
                onEnter: () =>
                {
                    _pendingConfirmation = false;
                    TaskHelper.RunSafely(Rewinder.RewindAsync(entry));
                },
                onExit: () =>
                {
                    _pendingConfirmation = false;
                    TaskHelper.RunSafely(Rewinder.RewindAsync(exit));
                },
                onCancel: () =>
                {
                    _pendingConfirmation = false;
                    SafeRefresh(node);
                });
        }
        catch (Exception e)
        {
            _pendingConfirmation = false;
            MainFile.Logger.Error($"Click interception failed: {e.Message}\n{e.StackTrace}");
        }
    }

    private static void SafeRefresh(NMapPoint node)
    {
        try
        {
            if (node != null && GodotObject.IsInstanceValid(node))
                node.RefreshVisualsInstantly();
        }
        catch
        {
            // The node was already freed (map closed); nothing to refresh.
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
        if (!MapRewind.HasRewindTarget(__instance))
            return true;

        MapRewind.TryIntercept(__instance);
        return false;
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
    private static void Postfix(NMapScreen __instance, bool isOpenedFromTopBar)
    {
        MapRewind.OnMapOpened(__instance, isOpenedFromTopBar);
    }
}

/// <summary>
/// Lets a save carry a <see cref="MapRoom"/> as its restored room. The "exit" checkpoint uses
/// this so loading it enters the map at that node (<c>NGame.LoadRun</c> ->
/// <c>RunManager.LoadIntoLatestMapCoord</c> -> <c>EnterMapPointInternal</c>); vanilla only ever
/// saves combat and event rooms there and throws on anything else.
/// </summary>
[HarmonyPatch(typeof(AbstractRoom), nameof(AbstractRoom.FromSerializable))]
internal static class RoomFromSerializablePatch
{
    [HarmonyPrefix]
    private static bool Prefix(SerializableRoom serializableRoom, ref AbstractRoom __result)
    {
        if (serializableRoom == null || serializableRoom.RoomType != RoomType.Map)
            return true;

        __result = new MapRoom();
        return false;
    }
}
