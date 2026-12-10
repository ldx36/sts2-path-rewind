using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;

namespace PathRewind;

/// <summary>
/// Entry point for the Path Rewind mod.
/// Mirrors Slay the Spire 1's "Path Rewind / 路径回溯": every time you open the
/// map a snapshot of the current run is stored, and clicking an already visited
/// map node rewinds the run back to that point so you can pick another route.
/// </summary>
[ModInitializer(nameof(Initialize))]
public sealed class MainFile
{
    public const string ModId = "PathRewind";

    public static Logger Logger { get; } = new(ModId, LogType.Generic);

    public static void Initialize()
    {
        Logger.Info("Path Rewind initializing (STS2 v0.114.0).");

        Harmony harmony = new(ModId);
        harmony.PatchAll();

        SnapshotStore.Initialize();
        Logger.Info("Path Rewind initialized.");
    }
}
