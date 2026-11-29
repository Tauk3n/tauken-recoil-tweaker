# Changelog

All notable changes to this project are documented here.
The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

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

[2.0.1]: https://github.com/Tauk3n/tauken-recoil-tweaker/releases/tag/v2.0.1
[2.0.0]: https://github.com/Tauk3n/tauken-recoil-tweaker/releases/tag/v2.0.0
[1.0.0]: https://github.com/Tauk3n/tauken-recoil-tweaker/releases/tag/v1.0.0
