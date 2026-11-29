# Tauken's Recoil Tweaker — default settings

Version 1.0.0 (SPT 4.1.6). This document is the reference for the shipped defaults.

## Modes

| Mode | `applyToAllWeapons` | What changes | Who is affected |
|---|---|---|---|
| Personal (default) | `false` | only the calculation of **your** shots: recoil forces and camera punch are swapped in for the duration of the calculation and restored immediately; ergonomics is intercepted on read and multiplied for you only | nobody: bots, loot and traders stay vanilla |
| Global | `true` | server-side rescale of every weapon template | everyone: bot weapons and loot included |

`enabled: false` turns the mod off completely in either mode.

## Server config.jsonc (default values)

| Key | Value | Range | What it does | Value in the original 3.11 mod |
|---|---|---|---|---|
| `enabled` | `true` | true/false | mod is on | key did not exist |
| `applyToAllWeapons` | `false` | true/false | `false` — personal mode; `true` — global rescale of all templates | key did not exist |
| `verticalMultiplier` | `0.8` | 0.05…5 | vertical kick (`RecoilForceUp`) | 0.6 |
| `horizontalMultiplier` | `0.7` | 0.05…5 | horizontal kick (`RecoilForceBack`) | 0.4 |
| `dispersionMultiplier` | `0.85` | 0.05…5 | spread per shot (`RecolDispersion`) | 0.8 |
| `cameraMultiplier` | `0.85` | 0.05…5 | camera punch (`RecoilCamera`) | 0.8 |
| `convergenceMultiplier` | `1.0` | 0.05…5 | convergence (`Aiming.RecoilConvergenceMult`) | 1.0 |
| `swayIntensity` | `0.5` | 0.05…5 | aim drift (`Aiming.AimProceduralIntensity`) | 0.5 |
| `ergonomicsMultiplier` | `1.0` | 0.05…5 | weapon handling: template-based in global mode, `FirearmController.TotalErgonomics` for the player only in personal mode | 1.0 |

Removed from the original: `aimStability` and `mouseSensitivity` — SPT 4.x has no such fields.

## In-game menu (F12), order as shown in game

```
General
  Mod enabled            on      — turns the mod off; off restores vanilla on the server and in game
  Apply to every weapon  off     — off: my shots only; on: global rescale

Recoil
  Horizontal recoil      0.7
  Vertical recoil        0.8
  Ergonomics             1.0
  Dispersion             0.85
  Camera kick            0.85
  Aim sway               0.5
  Convergence            1.0
```

The order comes from `ConfigurationManagerAttributes.Order` (higher value = higher in the list).

## What is actually modified

- `RecoilForceUp`, `RecoilForceBack`, `RecoilCamera`, `RecolDispersion`, `Ergonomics` — fields of the weapon template.
- `Aiming.RecoilConvergenceMult`, `Aiming.AimProceduralIntensity` — global aiming configuration.

In personal mode templates are never modified: the client swaps their values for the duration
of a shot calculation and restores them right after, so bots and loot stay vanilla.
`Aim sway` and `Convergence` live in the player's aiming configuration and are applied live.

## Log checks

Server (`user/logs/spt/spt*.log`):

```
[RecoilTweaker] baseline captured for 3315 templates
[RecoilTweaker] personal mode: templates left vanilla (3315 captured), only your own shots are modified by the client
[RecoilTweaker] matched 3315, modified 271, ..., all templates      # global mode
[RecoilTweaker] config.jsonc updated from live settings
```

Client (`BepInEx/LogOutput.log`):

```
[RecoilClient] recoil patches installed
[RecoilClient] live recoil (change): personal mode, vertical x0.8 horizontal x0.7 camera x0.85 sway x0.5 convergence x1
[RecoilClient] live aiming: sway x0.5, convergence x1 on vanilla ...
```

## Notes for a release

1. Keep `applyToAllWeapons: false` (personal mode) as the default — the safest option: it affects
   nobody else, while the player's own recoil becomes softer.
2. Defaults 0.8 / 0.7 / 0.85 / 0.85 are moderate; ergonomics stays untouched (1.0).
3. The mod page must state that this is a fork of `SPT_Recoil_Standalone` by watsy & sons.
