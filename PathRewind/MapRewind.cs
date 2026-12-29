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
///   1. Capture two checkpoints per node, both from the game's own saves:
///      - "entry": right before the room runs (<c>SaveManager.SaveRun(null, ...)</c> at the top of
///        <c>RunManager.EnterMapPointInternal</c>: the node is visited, the room is not created yet).
///      - "exit": the room's own "pre-finished" save (<c>SaveManager.SaveRun(preFinishedRoom, ...)</c>
///        when a battle is won - reward screen, rewards/cards not chosen yet - and when an event
///        changes state). That is the game's vanilla save shape (a finished combat/event room), so
///        the stock load path restores it and it works for unmodded co-op clients too.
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
    /// "Exit" checkpoint for the node whose room reached its own end-of-room save: right after a
    /// battle is won (reward screen, rewards/cards not chosen yet) or when an event changes state.
    /// The run is saved exactly as the game itself saves it (<c>ToSave(preFinishedRoom)</c>), so the
    /// vanilla load path re-opens that finished room - in singleplayer and in co-op alike, because
    /// it carries a stock combat/event room instead of a mod-only one.
    /// </summary>
    internal static void CaptureRoomExitSnapshot(AbstractRoom preFinishedRoom)
    {
        try
        {
            RunManager runManager = RunManager.Instance;
            if (RewindScopeHelper.Current(runManager) == RewindScope.None)
                return;
            if (preFinishedRoom == null)
                return;

            RunState state = runManager.DebugOnlyGetState();
            if (state == null || !state.CurrentMapCoord.HasValue || state.CurrentMapPoint == null)
                return;

            SerializableRun save = runManager.ToSave(preFinishedRoom);
            if (save == null || save.PreFinishedRoom == null)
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
    /// Called after the map screen opened. Refreshes the cached run id and the point visuals so
    /// clickable nodes never depend on the order in which the game evaluated them (the
    /// travelability pass inside Open runs before this hook, so a cold start has to redo it).
    /// </summary>
    internal static void OnMapOpened(NMapScreen screen, bool isOpenedFromTopBar)
    {
        try
        {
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
            return HasAnySnapshot(runId, state.CurrentActIndex, target);
        }
        catch (Exception e)
        {
            MainFile.Logger.Error($"Rewind target check failed: {e.Message}");
            return false;
        }
    }

    private static bool HasAnySnapshot(string runId, int act, MapCoord target)
    {
        if (SnapshotStore.Find(runId, act, target.row, target.col, SnapshotKind.Entry) != null)
            return true;

        // The exit checkpoint is the game's own pre-finished-room save, which unmodded clients
        // understand as well, so it is offered in singleplayer and co-op alike (current node too).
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
            int act = state.CurrentActIndex;

            SnapshotMeta entry = SnapshotStore.Find(runId, act, target.row, target.col, SnapshotKind.Entry);
            SnapshotMeta exit = SnapshotStore.Find(runId, act, target.row, target.col, SnapshotKind.Exit);

            bool coop = RewindScopeHelper.Current(RunManager.Instance) == RewindScope.CoopHost;
            bool canEnter = entry != null;
            bool canExit = exit != null;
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
/// Hooks the game's two run-save shapes:
///  - <c>SaveRun(null, ...)</c>: the room-entry save at the top of <c>EnterMapPointInternal</c>
///    (node visited, room not rolled yet) -> "enter room" checkpoint.
///  - <c>SaveRun(preFinishedRoom, ...)</c>: the room's own end-of-room save, written when a combat
///    is won (<c>EndCombatInternal</c> marks the room pre-finished and saves before the reward
///    screen) and when an event changes state -> "exit room" checkpoint.
/// </summary>
[HarmonyPatch(typeof(SaveManager), "SaveRun")]
internal static class RoomEntrySavePatch
{
    [HarmonyPrefix]
    private static void Prefix(AbstractRoom preFinishedRoom)
    {
        if (preFinishedRoom == null)
            MapRewind.CaptureRoomEntrySnapshot();
        else
            MapRewind.CaptureRoomExitSnapshot(preFinishedRoom);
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
