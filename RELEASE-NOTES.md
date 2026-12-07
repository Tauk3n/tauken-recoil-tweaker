## Tauken's Recoil Tweaker 2.0.3

Recoil tuning from the in-game F12 menu, now with separate settings for aiming down sights and for firing from the hip.

### Added

- **Two stances** - `2. ADS recoil` and `3. Hipfire recoil`, ten sliders each, switched automatically when you raise or lower the weapon, also in the middle of a burst.
- **Presets** - `Vanilla`, `Soft`, `Balanced`, `Sharp`, `Laser`. The list moved to `1. General` and fills both stances at once; a weapon you never configured gets `Soft` automatically.
- Hints under every option in F12.

### Changed

- F12 layout is now `1. General`, `2. ADS recoil`, `3. Hipfire recoil`, `4. Apply`.

### Fixed

- A weapon picked up right after firing another one no longer inherits the previous weapon's recoil, hipfire included.
- Hipfire settings of one weapon no longer show up on another weapon.
- `Set changes` applies the stance you are in and cannot write the previous weapon's sliders into a weapon you just equipped.
- `Dispersion` and `Ergonomics` now really do what the sliders say (the 2.0.2 build changed values the game does not read).

### Installing

Stop the game and the server, then copy the `BepInEx` folder from the archive into your SPT root:

```
BepInEx/plugins/RecoilTweaker/RecoilTweaker.dll
BepInEx/plugins/RecoilTweaker/README.md
```

Profiles (`weapons.json`) live next to the DLL. Settings are in `BepInEx/config/tauken.recoil.tweaker.client.cfg`.

### Updating

Copy the files over; `weapons.json` keeps every profile and is migrated automatically. Delete `SPT_Runtime/user/mods/RecoilStandalone` and `BepInEx/plugins/RecoilStandaloneClient` if you still have them from 1.0.0.
