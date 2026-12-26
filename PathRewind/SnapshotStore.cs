using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace PathRewind;

/// <summary>One checkpoint. Keyed by (run, act, map row, map col).</summary>
internal sealed class SnapshotMeta
{
    /// <summary>
    /// 2 = captured when the node is entered (before the room runs). Snapshots written by older
    /// versions were taken when the map opened, i.e. after the room had already finished, and are
    /// ignored by <see cref="SnapshotStore.Find"/> so a stale one can never be restored.
    /// </summary>
    public const int CurrentFormat = 2;

    public int Format { get; set; }
    public string RunId { get; set; }
    public int Act { get; set; }
    public int Row { get; set; }
    public int Col { get; set; }
    public int Floor { get; set; }
    public string PointType { get; set; }
    public long SaveTime { get; set; }
    /// <summary>Relative name inside ModStorage, not a filesystem path.</summary>
    public string File { get; set; }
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
    private const int MaxSnapshotsPerRun = 60;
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
    public static void Capture(SerializableRun run, RunState state)
    {
        if (!state.CurrentMapCoord.HasValue)
            return;

        MapCoord coord = state.CurrentMapCoord.Value;
        string runId = GetRunId(run);

        lock (Gate)
        {
            try
            {
                LoadIndex();

                string runKey = RunKey(runId);
                string name = $"{CheckpointsFolder}/{runKey}/a{state.CurrentActIndex}_r{coord.row}_c{coord.col}.json";
                if (!Storage.WriteText(name, SaveManager.ToJson(run)))
                {
                    MainFile.Logger.Error($"Failed to write checkpoint: {name}");
                    return;
                }

                SnapshotMeta existing = _index.Entries.FirstOrDefault(e =>
                    e.RunId == runId && e.Act == state.CurrentActIndex &&
                    e.Row == coord.row && e.Col == coord.col);

                if (existing != null)
                {
                    existing.Format = SnapshotMeta.CurrentFormat;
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
                MainFile.Logger.Info($"Checkpoint saved: act {state.CurrentActIndex}, floor {state.ActFloor}, ({coord.row},{coord.col})");
            }
            catch (Exception e)
            {
                MainFile.Logger.Error($"Failed to save checkpoint: {e.Message}\n{e.StackTrace}");
            }
        }
    }

    public static SnapshotMeta Find(string runId, int act, int row, int col)
    {
        lock (Gate)
        {
            LoadIndex();
            return _index.Entries.FirstOrDefault(e =>
                e.Format == SnapshotMeta.CurrentFormat &&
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
