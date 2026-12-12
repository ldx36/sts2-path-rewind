# Path Rewind / 路径回溯 v1.2.0

点击地图上已走过的节点，回到经过该节点之后的状态，重新选路线。每次打开地图自动存快照。

## 这一版改了什么

- **改用游戏官方 `ModStorage` 存快照**：符合 Workshop 规则第 5 条（不得使用全局文件系统），同时完全不碰游戏原存档。
- **`min_game_version` = `0.115.0`**：`ModStorage` 是这个版本才有的 API，低版本请用 1.1.0。
- 文档补充了逐条规则对照表。

## 多人

只有房主能回溯；其他玩家**不需要安装本 Mod**，用原版「加入游戏」重进房主即可继续这一局。房主回溯时会用游戏自带的「继续联机存档」流程重开大厅。

## 安装

把 `PathRewind` 文件夹放到 `<Slay the Spire 2>/mods/PathRewind/`，或直接订阅创意工坊。

## English

Click any visited map node to rewind the run to the state right after it. Snapshots are written through the game's official `ModStorage` API (Workshop rule 5). Co-op rewind is host-only; clients do not need the mod.
Requires game v0.115.0 or newer.
