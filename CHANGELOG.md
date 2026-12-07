# Changelog

All notable changes to this project are documented here.
The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [2.0.3] - 2026-12-07

### Added

- **Two stances**: `2. ADS recoil` and `3. Hipfire recoil` blocks with the same ten sliders, switched
  automatically when the weapon is raised or lowered - also in the middle of a burst.
- New presets next to `Vanilla` and `Soft`: `Balanced`, `Sharp` and `Laser`. A preset writes all ten
  sliders of both blocks at once and is applied automatically to a weapon that was never configured.
- Readable weapon names in `weapons.json` instead of the raw localization keys.

### Changed

- One settings page per purpose: the old `2. Weapon` and `3. Character` sections are gone, the preset
  list lives in `1. General`, and `Set changes` sits at the bottom in its own `4. Apply` section.
- Every option has a one-line hint; the two pattern sliders that did nothing useful (`Kick angle`,
  `Settle step`) were removed.
- `Soft` also shapes the burst now (`Climb length` 0.6, `Burst ramp` 0.7).
- Settings stay in `BepInEx/config/tauken.recoil.tweaker.client.cfg`; profiles stay next to the plugin,
  are written atomically and keep a `weapons.json.bak`.

### Fixed

- `Dispersion` really widens the spread: barrel deviation for every shot and the pellet pattern of
  shotguns. It was patching a method that the game never calls.
- `Ergonomics` changes how fast the weapon comes up (the game derives aiming speed from the ergonomic
  weight) without changing how loud your aiming sounds to other players.
- A weapon taken right after another one keeps its own recoil: the profile is resolved through the
  weapon in hands, and a swap that the game did not recalculate is refreshed once, never mid-burst.
- Hipfire values of one weapon no longer show up on another one, and the burst length is no longer
  left scaled on the shared weapon template, so the pattern stops drifting.
- `Set changes` applies the block of the current stance (hipfire included) and can no longer write the
  previous weapon's sliders into a freshly equipped one.
- Turning the mod off restores vanilla behaviour immediately; out-of-range values in `weapons.json` are
  clamped on load, a broken file is set aside as `weapons.json.broken-<date>` instead of being
  overwritten, and a failure in a patch can no longer swallow game exceptions.

### Notes

- Updating from 2.0.0 - 2.0.2: copy the files over, `weapons.json` is migrated automatically.
- The `Presets`, `Kick angle` and `Settle step` keys left in the old `.cfg` are ignored.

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
