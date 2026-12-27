# Changelog

All notable changes to this project are documented here.
The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [3.0.0] - 2026-12-26

### Changed

- Ported to **SPT 5.0** (EFT 1.3.5, BepInEx 6, IL2CPP, .NET 10). For SPT 4.1.6 use 2.0.3.
- Patches are installed through SPT's `ModulePatch` wrapper instead of `Harmony.PatchAll`; the
  plugin uses `BasePlugin.Load` and an injected `MonoBehaviour` runner for `Update`/`OnDestroy`.
- Dispersion patches `Weapon.GetBarrelDeviation(float)` — the no-argument overload is inlined in 5.0.
- Burst ramp patches `NewRecoilShotEffect.AddRecoilForce` and scales
  `HandRotationRecoil.MultiplayerByShotIndex` — `GetMultiplierByShotIndex` is inlined in 5.0.
- Reflection fields replaced with the exposed properties (`ShotgunDispersion`, `_aimingSpeed`,
  `_aimSwayBlender`, `_autoFireShotIndex`); item ids come from `StringTemplateId`.
- Notifications use the 5-argument `NotificationManager.DisplayMessageNotification`.
- Profiles are serialized with `System.Text.Json`; the `weapons.json` format is unchanged.

## [2.0.3] - 2026-12-07

### Added

- Two stances: `ADS recoil` and `Hipfire recoil` blocks with ten settings each. The game switches between them automatically when you raise or lower the weapon, including in the middle of a burst.
- New presets `Balanced`, `Sharp` and `Laser` next to `Vanilla` and `Soft`. The preset list moved to `1. General` and fills both stances at once.
- One-line hints under every option in F12.

### Changed

- Moving any slider switches the weapon to `Custom`, picking a preset switches it back.
- F12 layout is now `1. General`, `2. ADS recoil`, `3. Hipfire recoil`, `4. Apply`.

### Fixed

- A weapon picked up right after firing another one no longer inherits the previous weapon's recoil, hipfire included.
- Hipfire settings of one weapon no longer show up on another weapon.
- `Set changes` applies the stance you are in and can no longer write the previous weapon's sliders into a weapon you just equipped.
- Dispersion now really changes the spread, shotgun pellets included, and Ergonomics really changes how fast the weapon comes up. The 2.0.2 build changed values the game does not read at those places.
- Ergonomics no longer changes how loud your aiming sounds to other players.
- Turning the mod off restores vanilla values immediately. `weapons.json` is written atomically with a `.bak` copy, and a broken file is kept instead of being overwritten.

### Notes

- Updating from 2.0.2: copy the files over your install. `weapons.json` keeps every profile and is migrated automatically.

## [2.0.2] - 2026-12-05

### Added

- A weapon you have never configured now gets the **Soft** preset the moment you take it in hands, so
  switching every new gun from `Vanilla` by hand is no longer needed.

### Changed

- **Soft preset** is softer now: convergence `1.1` and ergonomics `1.2` (vertical `0.8`, horizontal
  `0.7`, dispersion `0.85`, camera `0.85`, sway `0.75` stay as they were).
- Profiles that still hold the previous Soft numbers are moved to the new ones on load. Profiles you
  tuned yourself (`Custom`) are left alone.
- Ergonomics now also changes how fast the weapon comes up, not only how it handles in your hands.

### Fixed

- **Dispersion** now really changes the spread of the bullets; before, the slider did nothing at all.
- Ergonomics no longer changes how loud your aiming sounds to other players.
- Switching **Mod enabled** off now restores vanilla values immediately instead of on the next weapon setup.
- `weapons.json` is saved safely: the previous version is kept as a backup, an unreadable file is
  preserved instead of being silently replaced, and unusable values can no longer break recoil.
- Changes are felt right after **Set changes**, without re-equipping the weapon.

### Notes

- Updating from 2.0.0 / 2.0.1: just copy the files over, `weapons.json` keeps working.
## [2.0.1] - 2026-11-29

### Fixed

- **Saved values were sometimes not applied after switching weapons.** The game recalculates recoil
  the moment a weapon is equipped, which happened before the F12 menu had loaded that weapon's
  profile - so the values of the previous weapon (or plain vanilla) were used until the next
  recalculation. Profiles are now resolved from the weapon in hands, not from the menu state.
- **Convergence returned to vanilla** after any weapon setup (equipping, mounting, folding a stock,
  installing a mod): the game rebuilds the return speed on every such event and our multiplier was
  only applied by the **Set changes** button. It is now re-applied after every recalculation.
- Dispersion, aim sway and ergonomics now resolve the profile from the weapon in hands as well, so
  they can never pick up the values of another weapon.

### Notes

- `weapons.json` format is unchanged: existing profiles keep working.
## [2.0.0] - 2026-11-29

### Changed

- Rewritten as a **client-side only** BepInEx plugin. The server mod, its HTTP routes and its
  `config.jsonc` are gone; the mod no longer has a server-side component at all.
- A separate profile **per weapon template**: take a weapon in hands, tune it, and its values are
  remembered for that weapon.
- Profiles are loaded automatically when you switch weapons; weapons without a profile stay `Vanilla`.
- Presets `Vanilla` / `Soft` / `Custom`; `Custom` switches on as soon as you move a slider.
- Changes are applied only by the **Set changes** button inside the F12 window - no keybinds.
- Multipliers are borrowed around the local player's recoil calculations and restored immediately,
  so bots, loot, traders and the item database stay vanilla.
- `weapons.json` is stored next to the mod DLL in `BepInEx/plugins/RecoilTweaker/`.

### Removed

- `Apply to every weapon`, `Apply key` (F9), `Auto apply on change`, `Reset key` (F10) and `Server url`.
- The server component and its per-profile config file.

## [1.0.0] - 2026-11-29

### Added

- First public release: server-side recoil multipliers plus live in-game settings from F12.
- Personal mode: only your own shots were modified, bots and loot stayed vanilla.

[2.0.2]: https://github.com/Tauk3n/tauken-recoil-tweaker/releases/tag/v2.0.2
[2.0.1]: https://github.com/Tauk3n/tauken-recoil-tweaker/releases/tag/v2.0.1
[2.0.0]: https://github.com/Tauk3n/tauken-recoil-tweaker/releases/tag/v2.0.0
[1.0.0]: https://github.com/Tauk3n/tauken-recoil-tweaker/releases/tag/v1.0.0
