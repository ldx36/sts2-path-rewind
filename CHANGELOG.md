# Changelog

## 1.3.0
- Fixed: after quitting the game completely and continuing the run later, visited nodes were not clickable the first time the map opened; the map had to be reopened or the run saved and re-continued. The run identity is now resolved lazily from the current `RunState` the first time any node is evaluated (the game's own travelability pass inside `NMapScreen.Open` runs before any map-open hook, so the previously cached id was still empty on a cold start), and node visuals are refreshed once after the map opens.
- New: two checkpoints per node — **enter room** (state right before the room starts, as in v1.2.1) and **exit room** (state right after the room is left: rewards settled, map open at that node, a new route can be picked). The exit checkpoint is recorded as `RunManager.ToSave(new MapRoom())` when the map opens on its own after a room (never from the top-bar map while inside a room); a prefix on `AbstractRoom.FromSerializable` restores it to a `MapRoom`, so the native load path puts the player back on the map at that node instead of re-rolling the room.
- Changed: the confirmation dialog now has three buttons — **Cancel / Exit room / Enter room** (中文：取消 / 出房 / 进房). A state without a checkpoint is shown disabled with a tooltip; the current node can be rewound to "enter room" to replay the room that was just finished; "exit room" is not offered on the current node (already in that state) nor in co-op.
- Co-op: only the enter-room checkpoint can be rewound to (the exit checkpoint carries a mod-side `MapRoom`, which unmodded clients cannot rebuild); clients still need no mod installed.
- Snapshots: limit raised to 120 per run (two per node, 60 nodes); exit checkpoints are stored as `..._exit.json` next to the existing entry files, and v1.2.1 entry checkpoints remain valid (old index entries without a `Kind` field count as enter-room).
- Snapshot file names, storage location and JSON index are unchanged; same `min_game_version` 0.115.0.

## 1.2.1
- Release assets: each GitHub release now ships only one ready-to-use mod package, `PathRewind-<version>.zip` (contains `PathRewind/PathRewind.dll` + `PathRewind/PathRewind.json`). The `-src` and `-workshop` zips were removed, and the v1.2.1 assets uploaded on 2026-12-27 (which were wrapped in multipart form headers and therefore unreadable by standard unzip tools) were replaced with a valid archive.
- Docs: manual install steps now say to download the ready-to-use package, extract it into its own subfolder under the game's `mods` folder (e.g. `mods\PathRewind\`), then confirm `PathRewind` is listed and enabled in the in-game mod list.
- Fixed: after a rewind the room was entered in its *finished* state (player HP/gold/deck, RNG and map history already included that room) because snapshots were taken when the map opened, i.e. after the room had ended. Snapshots are now captured at room entry, mirroring the game's own save point (`SaveManager.SaveRun(null, ...)` inside `RunManager.EnterMapPointInternal`, after the node is marked visited and before its room is rolled/created), so a rewind re-enters the node's room from its beginning with the pre-room state.
- Snapshot format bumped to 2: snapshots written by v1.2.0 and earlier (post-room state) are ignored instead of being restored.
- The rewind confirmation dialog (title, body, buttons) now follows the current game language (Chinese for `zhs`/`zht`, English otherwise).
- Build: `PathRewind.csproj` now resolves the game assemblies from `Sts2DataDir` (default `E:\steam\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64`, overridable with `-p:Sts2DataDir=` or `STS2_DATA_DIR`).

## 1.2.0
- Snapshots are now stored through the game's official `ModStorage` API (`MegaCrit.Sts2.Core.Modding.ModStorage`), as required by megacrit.com/sts2-mod-rules rule 5. No global filesystem access.
- `min_game_version` raised to `0.115.0` (the version that introduced `ModStorage`).
- Docs: added a per-rule Workshop compliance table.

## 1.1.0
- Co-op is host-only: only the host records snapshots and can click visited nodes; clients keep fully vanilla behaviour and do not need the mod installed.
- `affects_gameplay` set to `false` so clients without the mod are not rejected by the multiplayer mod handshake.
- Rewinding in co-op restarts the lobby through the game's own "continue co-op run" flow (`NMultiplayerSubmenu.StartHost`).
- Fixed snapshot storage to a real API present in the shipping game build.

## 1.0.1
- First public build: snapshot on every map open, click a visited node to rewind to the state right after it.
