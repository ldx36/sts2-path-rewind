using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;

namespace PathRewind;

/// <summary>
/// Entry point for the Path Rewind mod.
/// Mirrors Slay the Spire 1's "Path Rewind / 路径回溯": every time the run enters a map node a
/// snapshot of the run is stored, and clicking an already visited map node rewinds the run back
/// to the moment that node was entered so you can replay it or pick another route.
/// </summary>
[ModInitializer(nameof(Initialize))]
public sealed class MainFile
{
    public const string ModId = "PathRewind";

    public static Logger Logger { get; } = new(ModId, LogType.Generic);

    public static void Initialize()
    {
        Logger.Info("Path Rewind initializing.");

        Harmony harmony = new(ModId);
        harmony.PatchAll();

        SnapshotStore.Initialize();
        Logger.Info("Path Rewind initialized.");
    }
}
