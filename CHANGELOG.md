# Changelog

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
