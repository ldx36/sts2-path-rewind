using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.Reaction;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace PathRewind;

/// <summary>
/// Restores a saved SerializableRun by following the same setup path the game
/// uses when continuing a run (as used by other STS2 save-scumming mods).
/// </summary>
internal static class Rewinder
{
    private static bool _busy;

    public static bool CanRewind()
    {
        if (_busy || NGame.Instance == null)
            return false;

        RunManager runManager = RunManager.Instance;
        return runManager != null
               && runManager.IsInProgress
               && !runManager.IsGameOver
               && !runManager.IsChangingRooms
               && runManager.IsSingleplayerOrFakeMultiplayer
               && runManager.NetService?.Type == NetGameType.Singleplayer;
    }

    public static async Task RewindAsync(SnapshotMeta meta)
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            string json = SnapshotStore.ReadJson(meta);
            if (string.IsNullOrEmpty(json))
            {
                MainFile.Logger.Error("Checkpoint file is missing.");
                return;
            }

            ReadSaveResult<SerializableRun> loaded = SaveManager.FromJson<SerializableRun>(json);
            if (!loaded.Success || loaded.SaveData == null)
            {
                MainFile.Logger.Error($"Checkpoint could not be parsed: {loaded.ErrorMessage}");
                return;
            }

            SerializableRun save = loaded.SaveData;
            RunState state = RunState.FromSerializable(save);

            MainFile.Logger.Info("Rewinding run...");

            // Same sequence the game uses when continuing a run, and the same one
            // proven by the QuickRestart mod: stop music, graceful cleanup, restore.
            NRunMusicController.Instance?.StopMusic();
            RunManager.Instance.CleanUp(true);

            await RunManager.Instance.SetUpSavedSingleplayer(state, save);

            NGame.Instance.ReactionContainer?.InitializeNetworking(new NetSingleplayerGameService());
            await NGame.Instance.LoadRun(state, save.PreFinishedRoom);

            MainFile.Logger.Info($"Rewound to act {meta.Act + 1}, floor {meta.Floor}.");
        }
        catch (Exception e)
        {
            MainFile.Logger.Error($"Rewind failed: {e.Message}\n{e.StackTrace}");
            try
            {
                RunManager.Instance.CleanUp(true);
                await NGame.Instance.ReturnToMainMenuAfterRun();
            }
            catch (Exception recoveryError)
            {
                MainFile.Logger.Error($"Recovery failed: {recoveryError.Message}");
            }
        }
        finally
        {
            _busy = false;
        }
    }
}
