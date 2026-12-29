using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace PathRewind;

/// <summary>Which moment of a node's room a checkpoint restores.</summary>
internal enum SnapshotKind
{
    /// <summary>Right before the room runs: the node is visited, the room has not started yet.</summary>
    Entry,
    /// <summary>
    /// Right at the room's own end-of-room save: a battle has been won and the reward screen is
    /// shown (rewards/cards not picked yet), or an event reached one of its saved states. This is
    /// the game's stock "pre-finished room" save, so it restores in singleplayer and co-op.
    /// </summary>
    Exit,
}

/// <summary>One checkpoint. Keyed by (run, act, map row, map col, kind).</summary>
internal sealed class SnapshotMeta
{
    /// <summary>
    /// Format written for new checkpoints. Formats accepted when reading:
    ///  - entry checkpoints: 2 or newer. Format 2 = written since v1.2.1 when the node is entered
    ///    (v1.2.1 entries have no Kind field and count as entry checkpoints). Formats &lt; 2 were
    ///    taken when the map opened (after the room had finished) and are ignored.
    ///  - exit checkpoints: 3 or newer. Format 3 = v1.3.0+: the game's own pre-finished-room save
    ///    (combat reward screen / event state), restorable in singleplayer and co-op. Exit entries
    ///    with format 2 came from an unreleased test build that stored a mod-only map room and are
    ///    ignored.
    /// </summary>
    public const int CurrentFormat = 3;
    public const int EntryFormat = 2;
    public const int ExitFormat = 3;

    public const string EntryKind = "entry";
    public const string ExitKind = "exit";

    public int Format { get; set; }

    /// <summary>
    /// <see cref="EntryKind"/> or <see cref="ExitKind"/>. Missing in entries written by v1.2.1 and
    /// earlier; those are entry checkpoints.
    /// </summary>
    public string Kind { get; set; }

    public string RunId { get; set; }
    public int Act { get; set; }
    public int Row { get; set; }
    public int Col { get; set; }
    public int Floor { get; set; }
    public string PointType { get; set; }
    public long SaveTime { get; set; }

    /// <summary>Relative name inside ModStorage, not a filesystem path.</summary>
    public string File { get; set; }

    [JsonIgnore]
    public bool IsExit => string.Equals(Kind, ExitKind, StringComparison.Ordinal);
}

internal sealed class SnapshotIndex
{
    public List<SnapshotMeta> Entries { get; set; } = new();
}

/// <summary>
/// Persists run snapshots as game-format JSON so they survive a game restart.
/// Uses the official ModStorage API (no global filesystem access) so the mod
/// conforms to the STS2 workshop rules. Never touches the game's own saves.
/// </summary>
internal static class SnapshotStore
{
    /// <summary>Two checkpoints (entry + exit) per node, 60 nodes kept per run.</summary>
    private const int MaxSnapshotsPerRun = 120;
    private const string IndexName = "index.json";
    private const string CheckpointsFolder = "checkpoints";

    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static SnapshotIndex _index;
    private static ModFolder Storage => ModFolder.For(MainFile.ModId);

    public static void Initialize()
    {
        try
        {
            lock (Gate)
            {
                Storage.CreateFolder(CheckpointsFolder);
                LoadIndex();
                MainFile.Logger.Info($"Snapshot storage ready ({_index.Entries.Count} saved checkpoints)");
            }
        }
        catch (Exception e)
        {
            MainFile.Logger.Error($"Failed to initialize snapshot store: {e.Message}");
        }
    }

    /// <summary>Identity of a run, stable across save/reload within the same run.</summary>
    public static string GetRunId(SerializableRun run)
    {
        string seed = run.SerializableRng?.Seed ?? "noseed";
        string character = run.Players is { Count: > 0 } ? run.Players[0].CharacterId.ToString() : "none";
        return $"{run.StartTime}_{seed}_{character}";
    }

    /// <summary>Save a checkpoint for the current map coordinate.</summary>
    public static void Capture(SerializableRun run, RunState state, SnapshotKind kind)
    {
        if (!state.CurrentMapCoord.HasValue)
            return;

        MapCoord coord = state.CurrentMapCoord.Value;
        string runId = GetRunId(run);
        string kindKey = KindKey(kind);

        lock (Gate)
        {
            try
            {
                LoadIndex();

                string runKey = RunKey(runId);
                // Entry checkpoints keep the original file name so snapshots written by v1.2.1 stay valid.
                string suffix = kind == SnapshotKind.Exit ? "_exit" : "";
                string name = $"{CheckpointsFolder}/{runKey}/a{state.CurrentActIndex}_r{coord.row}_c{coord.col}{suffix}.json";
                if (!Storage.WriteText(name, SaveManager.ToJson(run)))
                {
                    MainFile.Logger.Error($"Failed to write checkpoint: {name}");
                    return;
                }

                SnapshotMeta existing = _index.Entries.FirstOrDefault(e =>
                    e.RunId == runId && e.Act == state.CurrentActIndex &&
                    e.Row == coord.row && e.Col == coord.col && KindOf(e) == kindKey);

                if (existing != null)
                {
                    existing.Format = SnapshotMeta.CurrentFormat;
                    existing.Kind = kindKey;
                    existing.SaveTime = run.SaveTime;
                    existing.Floor = state.ActFloor;
                    existing.PointType = state.CurrentMapPoint?.PointType.ToString() ?? "";
                    existing.File = name;
                }
                else
                {
                    _index.Entries.Add(new SnapshotMeta
                    {
                        Format = SnapshotMeta.CurrentFormat,
                        Kind = kindKey,
                        RunId = runId,
                        Act = state.CurrentActIndex,
                        Row = coord.row,
                        Col = coord.col,
                        Floor = state.ActFloor,
                        PointType = state.CurrentMapPoint?.PointType.ToString() ?? "",
                        SaveTime = run.SaveTime,
                        File = name,
                    });
                }

                Prune(runId);
                SaveIndex();
                MainFile.Logger.Info(
                    $"Checkpoint saved ({kindKey}): act {state.CurrentActIndex}, floor {state.ActFloor}, ({coord.row},{coord.col})");
            }
            catch (Exception e)
            {
                MainFile.Logger.Error($"Failed to save checkpoint: {e.Message}\n{e.StackTrace}");
            }
        }
    }

    public static SnapshotMeta Find(string runId, int act, int row, int col, SnapshotKind kind)
    {
        string kindKey = KindKey(kind);
        int minFormat = kind == SnapshotKind.Exit ? SnapshotMeta.ExitFormat : SnapshotMeta.EntryFormat;
        lock (Gate)
        {
            LoadIndex();
            return _index.Entries.FirstOrDefault(e =>
                e.Format >= minFormat && KindOf(e) == kindKey &&
                e.RunId == runId && e.Act == act && e.Row == row && e.Col == col && Storage.Exists(e.File));
        }
    }

    public static string ReadJson(SnapshotMeta meta)
    {
        lock (Gate)
        {
            return meta != null ? Storage.ReadText(meta.File) : null;
        }
    }

    private static string KindKey(SnapshotKind kind) =>
        kind == SnapshotKind.Exit ? SnapshotMeta.ExitKind : SnapshotMeta.EntryKind;

    /// <summary>Legacy entries have no Kind field and are entry checkpoints.</summary>
    private static string KindOf(SnapshotMeta meta) =>
        meta.IsExit ? SnapshotMeta.ExitKind : SnapshotMeta.EntryKind;

    private static void LoadIndex()
    {
        if (_index != null)
            return;

        try
        {
            string text = Storage.ReadText(IndexName);
            _index = text != null
                ? JsonSerializer.Deserialize<SnapshotIndex>(text, JsonOptions) ?? new SnapshotIndex()
                : new SnapshotIndex();
        }
        catch (Exception e)
        {
            MainFile.Logger.Warn($"Could not read checkpoint index, starting fresh: {e.Message}");
            _index = new SnapshotIndex();
        }

        _index.Entries ??= new List<SnapshotMeta>();
    }

    private static void SaveIndex()
    {
        if (!Storage.WriteText(IndexName, JsonSerializer.Serialize(_index, JsonOptions)))
            MainFile.Logger.Warn("Could not write checkpoint index.");
    }

    private static void Prune(string runId)
    {
        var entries = _index.Entries.Where(e => e.RunId == runId).OrderBy(e => e.SaveTime).ToList();
        for (int i = 0; i < entries.Count - MaxSnapshotsPerRun; i++)
        {
            var stale = entries[i];
            try { Storage.Delete(stale.File); } catch { /* ignore */ }
            _index.Entries.Remove(stale);
        }
    }

    /// <summary>Short, stable folder key for a run; avoids long or invalid path names.</summary>
    private static string RunKey(string runId)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(runId));
        return "run_" + Convert.ToHexString(hash.AsSpan(0, 8)).ToLowerInvariant();
    }
}
