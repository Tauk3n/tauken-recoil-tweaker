## Tauken's Recoil Tweaker 1.0.0 — SPT 4.1.6

A C# port of **SPT_Recoil_Standalone 3.11.x** (by watsy & sons) to the SPT 4.x server, with
an in-game settings menu: move a slider in **F12** and feel the change in the shooting range
immediately — no config editing, no restarts.

### What you get

- **Personal mode (default):** weapon templates stay vanilla; only *your own shots* are
  adjusted. Bots, loot and traders are untouched, and stash/modding stats stay vanilla.
- **Global mode:** server-side rescale of every weapon template (visible after a game restart).
- **F12 sliders:** horizontal recoil, vertical recoil, ergonomics, dispersion, camera kick,
  aim sway, convergence — applied live, saved to `config.jsonc` with its comments preserved.
- `Mod enabled = off` restores vanilla recoil on the server and in the running game.

### Installation

1. Copy `BepInEx/` and `SPT_Runtime/` from the archive into your SPT folder (merge/replace).
2. Restart the server and the game.
3. Press F12 → *Tauken's Recoil Tweaker - in-game settings*.

Requires SPT 4.1.6 and the BepInEx that ships with it. No other mods needed.

### Files

| File | SHA256 |
|---|---|
| `RecoilTweaker.dll` (server) | `FDB819D711CDB8E11DD43CB158453A449293549B10917314E7B85E93FC07AC71` |
| `RecoilTweakerClient.dll` (client) | `2F4395144AEA474734B4D27A8FBA16D99733A45B4C3A6A41760A5A656B44F68E` |

The archive is built from the `v1.0.0` tag by `build.ps1` + `package.ps1`; the same hashes are
printed by the build script, so anyone can rebuild and compare.

### Credits

Original mod: **watsy & son** — `SPT_Recoil_Standalone` for SPT 3.11 (MIT).
SPT 4.x port and the client part: **Tauken**. Licensed under MIT.
