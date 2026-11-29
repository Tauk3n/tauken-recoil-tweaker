# Tauken's Recoil Tweaker — SPT 4.1.6

Version 1.0.0.

Source: https://github.com/Tauk3n/tauken-recoil-tweaker

A C# port of `SPT_Recoil_Standalone 3.11.x` (by watsy & sons) to the SPT 4.x server,
plus an in-game settings menu (F12) that applies changes immediately — no config editing,
no restarts, no key presses.

## What's inside

| Part | Where it goes | What it does |
|---|---|---|
| `SPT_Runtime/user/mods/TaukenRecoilTweaker/` | server | stores the settings; in global mode rescales weapon templates |
| `BepInEx/plugins/TaukenRecoilTweakerClient/` | client | F12 menu, sends values to the server and applies them live in the running game |

The client part is optional: without it the mod still works from `config.jsonc`
(global mode only).

## Requirements

- SPT 4.1.6 (SPTarkov.Server.Core 4.1.6).
- BepInEx 5.4.23.x and Harmony (0Harmony) for the client part — both ship with SPT.
- No other mods required. No conflicts with SAIN, MoreBots or Realism: the mod does not
  touch AI, and in personal mode it does not touch weapon templates at all.

## Two modes

**Personal mode (default): `Apply to every weapon = off`.**
The server leaves weapon templates completely vanilla. The client plugin adjusts the recoil
of **your own shots only**, at the moment the shot is calculated. Bot weapons, loot on the
floor, trader stock and other players' guns stay fully vanilla. Ergonomics works the same
way: it is intercepted when your weapon handling is calculated, so no template is modified.
Weapon stats in the stash and in the modding screen are always vanilla.

**Global mode: `Apply to every weapon = on`.**
The server rescales the templates of every weapon in the game, bots included. Use it if you
want weapons to be lighter in their actual properties (ergonomics, numbers in the stash),
not just in the feel of shooting. Global mode is applied on the server, so its effect becomes
visible after a game restart.

## Installation

1. Copy the folders from the archive into your SPT folder, replacing existing files:

```
BepInEx\plugins\TaukenRecoilTweakerClient\  ->  <SPT>\BepInEx\plugins\TaukenRecoilTweakerClient\
SPT_Runtime\user\mods\TaukenRecoilTweaker\  ->  <SPT>\SPT_Runtime\user\mods\TaukenRecoilTweaker\
```

(if your runtime folder has a different name, look for `user\mods` next to `SPT.Server.exe`)

2. Restart the server and the game.
3. Check the server log `user/logs/spt/spt*.log` for:

```
[RecoilTweaker] baseline captured for 3315 templates
[RecoilTweaker] personal mode: templates left vanilla (3315 captured), only your own shots are modified by the client
```

### Uninstall

Delete `BepInEx\plugins\TaukenRecoilTweakerClient`, `SPT_Runtime\user\mods\TaukenRecoilTweaker`
and `BepInEx\config\tauken.recoil.tweaker.client.cfg`.

## In-game settings (F12)

Open the game, go to the hideout (shooting range) or a raid, press **F12** and open the
section **Tauken's Recoil Tweaker - in-game settings**.

```
General
  Mod enabled            on/off   — turn the whole mod off: vanilla recoil comes back
  Apply to every weapon  on/off   — off: your own shots only; on: every weapon in the game

Recoil
  Horizontal recoil      0.7      — horizontal kick (RecoilForceBack)
  Vertical recoil        0.8      — vertical kick (RecoilForceUp)
  Ergonomics             1.0      — weapon handling (personal mode: yours only)
  Dispersion             0.85     — spread per shot (RecolDispersion)
  Camera kick            0.85     — camera punch (RecoilCamera)
  Aim sway               0.5      — aim drift (global AimProceduralIntensity)
  Convergence            1.0      — convergence (global RecoilConvergenceMult)
```

Values are multipliers: `0.5` = half, `1` = vanilla. About one second after the last change
the values are sent to the server and applied in the running game, so you can feel the
difference immediately, without leaving the hideout. A notification
`Recoil: live update, ...` confirms it.

`Mod enabled = off` restores vanilla recoil both on the server and in the running game
(notification `Recoil: mod disabled, vanilla recoil restored`); the slider values are kept,
so turning it back on applies them again.

Client settings live in `BepInEx/config/tauken.recoil.tweaker.client.cfg`.
The server address is fixed: `https://127.0.0.1:6969` (local SPT server).

## Server config

`user/mods/TaukenRecoilTweaker/config.jsonc` — the same values as in F12, read on server
start. When you change values from the game, only the numbers and flags in this file are
updated; the comments are preserved.

```jsonc
{
  "enabled": true,              // false = mod disabled, vanilla recoil
  "applyToAllWeapons": false,   // false = personal mode (your shots only), true = every weapon in the game
  "verticalMultiplier": 0.8,    // vertical kick
  "horizontalMultiplier": 0.7,  // horizontal kick
  "dispersionMultiplier": 0.85, // spread per shot
  "cameraMultiplier": 0.85,     // camera punch
  "convergenceMultiplier": 1.0, // convergence (global RecoilConvergenceMult)
  "swayIntensity": 0.5,         // aim drift (global AimProceduralIntensity)
  "ergonomicsMultiplier": 1.0   // weapon handling
}
```

In global mode the log line looks like `matched 3315, modified 271, ..., all templates`.

## How it works

- **Personal mode (client):** Harmony prefixes/postfixes on
  `NewRecoilShotEffect.RecalculateRecoilParamsOnChangeWeapon` and
  `OldRecoilShotEffect.RecalculateRecoilParamsOnChangeWeapon`. For the local player's
  firearm only, the weapon template's `RecoilForceUp`, `RecoilForceBack` and `RecoilCamera`
  are scaled for the duration of that call and restored immediately afterwards. Ergonomics
  is intercepted on `FirearmController.TotalErgonomics`. Aim sway and convergence are
  written into the player's own `AimingConfiguration` (`AimProceduralIntensity`,
  `RecoilConvergenceMult`) on top of the captured vanilla baseline, then the recoil effect
  cache is refreshed with `ShotEffector.OnWeaponParametersChanged()`.
- **Global mode (server):** the server captures a baseline of all weapon templates on load
  and writes `baseline × multiplier` into the live templates (RecoilForceUp, RecoilForceBack,
  RecolDispersion, RecoilCamera, Ergonomics) and into the two global aiming values.
  `Mod enabled = off` restores the baseline, so the operation is idempotent and never drifts.

## Limitations

- Only `RecoilForceUp`, `RecoilForceBack`, `RecolDispersion`, `Ergonomics` and `RecoilCamera`
  of an item are touched, plus two global aiming values (`Aiming.RecoilConvergenceMult`,
  `Aiming.AimProceduralIntensity`). SPT 4.x no longer has per-item `Convergence`/`AimSway`
  fields.
- In personal mode ergonomics changes only for you; the number shown on the item in the stash
  stays vanilla, because the UI reads the template, not the runtime value.
- `Aim sway` and `Convergence` are global aiming parameters: in personal mode they are
  applied to your player only and do not affect bots, but they are global by nature.
- `aimStability` and `mouseSensitivity` from the 3.11 mod were removed from SPT 4.x, so they
  are no longer in the config.
- Values are clamped to 0.05…5; invalid values fall back to the default.

## Changelog

**1.0.0** — first public release for SPT 4.1.6.

- Port of `SPT_Recoil_Standalone 3.11.x` to the SPT 4.x C# server: `RecoilForceUp`,
  `RecoilForceBack`, `RecolDispersion`, `RecoilCamera`, `Ergonomics` + global
  `RecoilConvergenceMult` and `AimProceduralIntensity`.
- Personal mode by default: only the player's shots are modified, weapon templates stay vanilla.
- Global mode (`Apply to every weapon`) rescales the templates of every weapon.
- Ergonomics in personal mode applies to the player only (`FirearmController.TotalErgonomics`).
- F12 menu with sliders; changes apply instantly, no restarts, no key bindings.
- Settings are stored in `config.jsonc` with comments; editing from the game changes numbers only.
- `Mod enabled = off` restores vanilla values on the server and in the running game.
- Note: the client does not rescale weapon templates. Stash and modding stats are always
  vanilla, because templates come from the server; personal mode only changes your own shots.
  Global mode rescales templates on the server and becomes visible after a game restart.

## Credits and license

MIT, same as the original. Original mod — watsy & son (`SPT_Recoil_Standalone` for SPT 3.11).
SPT 4.x port and the client part — Tauken.

## Building from source

The mod is not built against NuGet packages: it references the assemblies of an installed
SPT 4.1.6, so a local game installation is required.

```
Requirements
  .NET 10 SDK                    https://dotnet.microsoft.com/download
  SPT 4.1.6 installed            (BepInEx, EscapeFromTarkov_Data, SPT_Runtime)

Build
  set SPT_DIR=D:\SPT             :: or pass -SPTDir D:\SPT
  .\build.ps1

  # or directly
  dotnet build src\RecoilTweaker\RecoilTweaker.csproj       -c Release
  dotnet build src\RecoilTweakerClient\RecoilTweakerClient.csproj -c Release

Pack
  .\package.ps1 -Version 1.0.0
```

The SPT folder is resolved in this order: `-SPTDir` parameter → `SPT_DIR` environment
variable → the fallback in `Directory.Build.props` (`C:\SPT`). Output DLLs are copied to
`artifacts/`, the installable archive is written to `dist/`.

## Repository layout

```
src/RecoilTweaker/          server mod (net10.0, IOnLoad + StaticRouter)
src/RecoilTweakerClient/    BepInEx client plugin (netstandard2.1, F12 menu + Harmony patches)
packaging/                  files shipped inside the mod folder (config.jsonc, package.json, INSTALL.txt)
docs/DEFAULT-SETTINGS.md    every setting, its default, range and effect
build.ps1, package.ps1      build and pack scripts
Directory.Build.props       resolves the SPT install path for both projects
```

## Verifying a build

Every release artifact is built from a tagged commit by the scripts above. The DLLs in
`artifacts/` are deterministic builds, and their SHA256 hashes are printed by `build.ps1`.
To check that a downloaded archive matches this source:

1. Check out the release tag, e.g. `git checkout v1.0.0`.
2. Run `.\build.ps1 -SPTDir <your SPT folder>`.
3. Compare the SHA256 of `artifacts/RecoilTweaker.dll` and `artifacts/RecoilTweakerClient.dll`
   with the hashes listed in the release notes.

If you only want to inspect the code, nothing has to be installed: the two source files
(`src/RecoilTweaker/RecoilTweakerMod.cs`, `src/RecoilTweakerClient/RecoilTweakerClientPlugin.cs`)
contain the whole mod.
