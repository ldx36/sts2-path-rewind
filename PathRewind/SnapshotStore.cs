using System.Text.Json;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace PathRewind;

/// <summary>One checkpoint. Keyed by (run, act, map row, map col).</summary>
internal sealed class SnapshotMeta
{
    public string RunId { get; set; }
    public int Act { get; set; }
    public int Row { get; set; }
    public int Col { get; set; }
    public int Floor { get; set; }
    public string PointType { get; set; }
    public long SaveTime { get; set; }
    public string File { get; set; }
}

internal sealed class SnapshotIndex
{
    public List<SnapshotMeta> Entries { get; set; } = new();
}

/// <summary>
/// Persists run snapshots as game-format JSON so they survive a game restart.
/// Stored under %APPDATA%\SlayTheSpire2\PathRewind and never touches game saves.
/// </summary>
internal static class SnapshotStore
{
    private const int MaxSnapshotsPerRun = 60;

    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static SnapshotIndex _index;
    private static string RootDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SlayTheSpire2", "PathRewind");

    private static string IndexPath => Path.Combine(RootDir, "index.json");

    public static void Initialize()
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(RootDir);
                LoadIndex();
                MainFile.Logger.Info($"Snapshot directory: {RootDir} ({_index.Entries.Count} saved checkpoints)");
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

                string fileName = $"a{state.CurrentActIndex}_r{coord.row}_c{coord.col}.json";
                string runDir = Path.Combine(RootDir, Sanitize(runId));
                Directory.CreateDirectory(runDir);
                string fullPath = Path.Combine(runDir, fileName);

                // Game's own serializer keeps schema/version handling intact.
                File.WriteAllText(fullPath, SaveManager.ToJson(run));

                SnapshotMeta existing = _index.Entries.FirstOrDefault(e =>
                    e.RunId == runId && e.Act == state.CurrentActIndex &&
                    e.Row == coord.row && e.Col == coord.col);

                if (existing != null)
                {
                    existing.SaveTime = run.SaveTime;
                    existing.Floor = state.ActFloor;
                    existing.PointType = state.CurrentMapPoint?.PointType.ToString() ?? "";
                    existing.File = fullPath;
                }
                else
                {
                    _index.Entries.Add(new SnapshotMeta
                    {
                        RunId = runId,
                        Act = state.CurrentActIndex,
                        Row = coord.row,
                        Col = coord.col,
                        Floor = state.ActFloor,
                        PointType = state.CurrentMapPoint?.PointType.ToString() ?? "",
                        SaveTime = run.SaveTime,
                        File = fullPath,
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
                e.RunId == runId && e.Act == act && e.Row == row && e.Col == col && File.Exists(e.File));
        }
    }

    public static string ReadJson(SnapshotMeta meta)
    {
        lock (Gate)
        {
            return File.Exists(meta.File) ? File.ReadAllText(meta.File) : null;
        }
    }

    private static void LoadIndex()
    {
        if (_index != null)
            return;

        try
        {
            _index = File.Exists(IndexPath)
                ? JsonSerializer.Deserialize<SnapshotIndex>(File.ReadAllText(IndexPath), JsonOptions) ?? new SnapshotIndex()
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
        Directory.CreateDirectory(RootDir);
        File.WriteAllText(IndexPath, JsonSerializer.Serialize(_index, JsonOptions));
    }

    private static void Prune(string runId)
    {
        var entries = _index.Entries.Where(e => e.RunId == runId).OrderBy(e => e.SaveTime).ToList();
        for (int i = 0; i < entries.Count - MaxSnapshotsPerRun; i++)
        {
            var stale = entries[i];
            try { if (File.Exists(stale.File)) File.Delete(stale.File); } catch { /* ignore */ }
            _index.Entries.Remove(stale);
        }
    }

    private static string Sanitize(string value)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            value = value.Replace(c, '_');
        return value;
    }
}
