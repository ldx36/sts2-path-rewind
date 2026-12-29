using Godot;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace PathRewind;

/// <summary>
/// Restores a saved SerializableRun.
///
/// Singleplayer follows the same setup path the game uses when continuing a run.
/// Co-op is host-only and uses the game's own "continue a saved co-op run" flow
/// (<see cref="NMultiplayerSubmenu.StartHost"/>): the host ends the current session and re-hosts
/// the snapshot as a load lobby, so clients receive the rewound run through the stock protocol
/// (ClientLoadJoinResponseMessage / LobbyBeginLoadedRunMessage) without this mod.
/// </summary>
internal static class Rewinder
{
    private const int MainMenuWaitFrames = 240;

    private static bool _busy;

    public static bool CanRewind()
    {
        if (_busy || NGame.Instance == null)
            return false;

        RunManager runManager = RunManager.Instance;
        if (runManager == null || runManager.IsChangingRooms)
            return false;

        return RewindScopeHelper.Current(runManager) != RewindScope.None;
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

            switch (RewindScopeHelper.Current(RunManager.Instance))
            {
                case RewindScope.Singleplayer:
                    await RewindSingleplayerAsync(meta, save);
                    break;
                case RewindScope.CoopHost:
                    if (meta.IsExit)
                    {
                        // An "exit" checkpoint carries a MapRoom as its restored room. That is a
                        // mod-side extension; unmodded clients would fail to rebuild it, so the
                        // exit state is only offered in singleplayer.
                        MainFile.Logger.Warn("Exit-room rewinds are singleplayer-only; co-op uses enter-room checkpoints.");
                        break;
                    }
                    await RewindCoopAsync(meta, save);
                    break;
                default:
                    MainFile.Logger.Warn("Rewind skipped: co-op rewinds can only be started by the host.");
                    break;
            }
        }
        catch (Exception e)
        {
            MainFile.Logger.Error($"Rewind failed: {e.Message}\n{e.StackTrace}");
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>In-place restore for a singleplayer run.</summary>
    private static async Task RewindSingleplayerAsync(SnapshotMeta meta, SerializableRun save)
    {
        try
        {
            RunState state = RunState.FromSerializable(save);

            MainFile.Logger.Info("Rewinding singleplayer run...");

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
    }

    /// <summary>
    /// Co-op restore. The game has no "push a whole run state" message, so the only way an
    /// unmodded client can pick the rewound run up is the native rejoin/load path. We therefore
    /// validate the snapshot first, end the session, and re-host the snapshot exactly like the
    /// vanilla "continue a multiplayer save" button does.
    /// </summary>
    private static async Task RewindCoopAsync(SnapshotMeta meta, SerializableRun save)
    {
        RunManager runManager = RunManager.Instance;
        INetGameService netService = runManager.NetService;

        if (netService == null || netService.Type != NetGameType.Host)
            throw new InvalidOperationException("Only the co-op host can rewind this run.");

        ulong hostId = netService.NetId;
        if (save.Players == null || save.Players.Count == 0 || save.Players.All(p => p.NetId != hostId))
            throw new InvalidOperationException("Checkpoint does not contain the local host player.");

        // Throws when the snapshot cannot be rebuilt at all. Do this before the session is torn
        // down so a broken checkpoint can never end the game for everyone else.
        _ = RunState.FromSerializable(save);

        MainFile.Logger.Info(
            $"Co-op rewind to act {meta.Act + 1}, floor {meta.Floor}: ending the session and re-hosting the checkpoint.");

        NRunMusicController.Instance?.StopMusic();
        runManager.CleanUp(true); // disconnects every client; unmodded clients land on the main menu

        await NGame.Instance.ReturnToMainMenuAfterRun();

        NMainMenu menu = await WaitForMainMenuAsync();
        NMainMenuSubmenuStack stack = menu?.SubmenuStack;
        if (stack == null)
            throw new InvalidOperationException("Main menu is unavailable, cannot re-host the rewound run.");

        NMultiplayerSubmenu submenu = stack.GetSubmenuType<NMultiplayerSubmenu>();
        if (submenu == null)
            throw new InvalidOperationException("Multiplayer menu is unavailable, cannot re-host the rewound run.");

        stack.Push(submenu);

        // Give the previous host socket a moment to be released before binding the same port again
        // (the ENet path reuses 33771). Frame waits keep us on the Godot main thread.
        await WaitFramesAsync(45);

        // Vanilla "host a saved co-op run": opens the Steam/ENet host and the load lobby that
        // carries our checkpoint. Friends rejoin with the stock game and get this run back.
        submenu.StartHost(save);

        MainFile.Logger.Info("Rewound run is hosted again as a co-op load lobby; waiting for players to rejoin.");
    }

    private static async Task<NMainMenu> WaitForMainMenuAsync()
    {
        for (int i = 0; i < MainMenuWaitFrames; i++)
        {
            NMainMenu menu = NGame.Instance?.MainMenu;
            if (menu != null && menu.SubmenuStack != null)
                return menu;

            await NextFrameAsync();
        }

        return NGame.Instance?.MainMenu;
    }

    private static async Task WaitFramesAsync(int frames)
    {
        for (int i = 0; i < frames; i++)
            await NextFrameAsync();
    }

    private static async Task NextFrameAsync()
    {
        SceneTree tree = NGame.Instance?.GetTree();
        if (tree == null)
            return;

        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }
}
