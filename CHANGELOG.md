# Changelog

All notable changes to this project are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
versioning follows [Semantic Versioning](https://semver.org/).

## [1.0.0] - 2026-11-29

First public release for SPT 4.1.6.

### Added

- Port of `SPT_Recoil_Standalone 3.11.x` (watsy & son) to the SPT 4.x C# server:
  `RecoilForceUp`, `RecoilForceBack`, `RecolDispersion`, `RecoilCamera`, `Ergonomics`,
  plus the global `Aiming.RecoilConvergenceMult` and `Aiming.AimProceduralIntensity`.
- Personal mode (default): Harmony prefixes/postfixes on
  `NewRecoilShotEffect.RecalculateRecoilParamsOnChangeWeapon` and
  `OldRecoilShotEffect.RecalculateRecoilParamsOnChangeWeapon` swap recoil values only for the
  local player's shot and restore the template immediately, so bots, loot and traders stay vanilla.
- Ergonomics in personal mode applies to the player only (`FirearmController.TotalErgonomics`).
- Global mode (`Apply to every weapon`): server-side rescale of every weapon template,
  applied from a captured baseline so repeated applies never drift.
- In-game F12 menu (BepInEx ConfigurationManager) with sliders; changes apply live in the
  running game and are saved to `config.jsonc` without losing comments.
- HTTP routes on the local server: `/recoil/apply`, `/recoil/state`, `/recoil/reset`.
- `Mod enabled = off` restores vanilla values on the server and in the running game.

### Notes

- The client never rescales weapon templates: stats in the stash and in the modding screen
  always come from the server and stay vanilla. Global mode is server-side and becomes
  visible after a game restart.
- `aimStability` and `mouseSensitivity` from the 3.11 mod were removed in SPT 4.x and are
  not part of the config.

[1.0.0]: https://github.com/Tauk3n/tauken-recoil-tweaker/releases/tag/v1.0.0
