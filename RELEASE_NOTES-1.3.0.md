# Path Rewind / 路径回溯 v1.3.0

修复「重启游戏后第一次打开地图，已走过节点点不动」的问题；确认框改为「取消 / 出房 / 进房」三个按钮，可以回溯到房间的进入状态或离开状态。

## 这一版改了什么

- **修复：重启游戏继续后，已走过节点第一次打开地图时无法点击**（需要重新打开地图或小退再继续）。原因：当前这一局的标识此前只在「地图打开之后」才被缓存，而打开地图时游戏会先遍历所有节点决定谁可点，那会儿标识还是空的，于是全部节点被判为不可点。现在点每个节点时都会按当前局即时解析标识，并且地图打开后再刷新一次所有节点的状态；重启游戏继续后第一次打开地图就能直接点击。
- **新增「出房」回溯点**：每个节点现在保存两种状态：
  - **进房**（与 v1.2.1 相同）：刚进入该节点房间、房间尚未开始的状态。血量、金币、牌组、遗物与随机数都回到进房前，房间从头开始，奖励重新结算。当前站着的节点也可以点「进房」，重打刚打完的房间。
  - **出房**：离开该节点房间之后的状态。该节点的奖励已结算并保留，直接回到该节点的地图上，可以马上重新选路，不会重复结算奖励。
- **确认框改为三个按钮**：「取消」「出房」「进房」。没有对应回溯点的按钮显示为不可用（例如旧版本留下的节点只有「进房」；当前节点已经是「出房」状态，没有「出房」可选）。
- **多人模式**：房主仍然可以回溯，但只能回到「进房」状态；其他玩家依旧不需要安装本 Mod。因为「出房」用到了本 Mod 自己的地图房间类型，未安装本 Mod 的玩家无法还原，所以多人模式只提供「进房」。
- **存储**：每局最多保留 120 份快照（每节点 2 份，共 60 个节点）；「出房」快照保存为同目录下的 `..._exit.json`，v1.2.1 留下的「进房」快照继续有效，无需清空存档。

## 安装

**手动安装（下载 GitHub 成品包）**

1. 下载本页面的成品 Mod 包 `PathRewind-1.3.0.zip`（每个版本只提供这一个玩家直接可用的成品包）。
2. 打开游戏根目录下的 `mods` 文件夹（若不存在请手动新建）。
3. 将下载的发布包解压至 `mods` 下的独立子文件夹中，例如 `mods\PathRewind\`（压缩包内已含 `PathRewind` 文件夹，解压后为 `mods\PathRewind\PathRewind.dll` 与 `mods\PathRewind\PathRewind.json`）。
4. 启动游戏，在模组列表中确认 `PathRewind` 已显示并启用。

也可以直接在 Steam 创意工坊订阅 **Path Rewind / 路径回溯**。

---

## English

Fixes visited nodes not being clickable the first time the map opened after restarting the game and continuing the run; the confirmation dialog now has three buttons — Cancel / Exit room / Enter room — so a node can be rewound to either its room-entry or its room-exit state.

### What changed

- **Fixed: after quitting the game and continuing the run later, visited nodes could not be clicked on the first map open** (you had to reopen the map or save and continue again). The run identity used to be cached only after the map had opened, but the game's own travelability pass runs inside the map open before that, so on a cold start every node was evaluated with an empty id and disabled. The id is now resolved from the current run whenever a node is checked, and node visuals are refreshed once after the map opens, so the first map after a restart is clickable right away.
- **New "exit room" checkpoint.** Each node now stores two states:
  - **Enter room** (same as v1.2.1): the state right before the room started. HP, gold, deck, relics and RNG are back to the pre-room values and the room plays from the beginning with rewards granted again. The node you are currently standing on can also be rewound to "enter room" to replay the room you just finished.
  - **Exit room**: the state right after the room was left. The room's rewards are settled and kept; you are back on the map at that node and can immediately pick a new route without duplicating rewards.
- **Three-button dialog**: Cancel / Exit room / Enter room. A button with no checkpoint is shown disabled (e.g. a node left by an older version only has "enter room"; the current node is already in its exit state, so it has no "exit room").
- **Co-op**: the host can still rewind, but only to the enter-room state; other players still need no mod installed. "Exit room" relies on a map-room type added by this mod, which unmodded clients cannot rebuild, so it is singleplayer-only.
- **Storage**: up to 120 checkpoints per run (two per node, 60 nodes). Exit checkpoints are stored as `..._exit.json` next to the entry files; v1.2.1 entry checkpoints remain valid, no need to clear anything.

### Manual install

1. Download `PathRewind-1.3.0.zip` from this release page (each version ships only this one ready-to-use package).
2. Open the game's `mods` folder in the game root directory (create it manually if it does not exist).
3. Extract the package into its own subfolder under `mods`, e.g. `mods\PathRewind\` (the zip already contains the `PathRewind` folder with `PathRewind.dll` and `PathRewind.json`).
4. Launch the game and make sure `PathRewind` is listed and enabled in the mod list.

Or subscribe to **Path Rewind / 路径回溯** on the Steam Workshop.

Requires game v0.115.0 or newer.
