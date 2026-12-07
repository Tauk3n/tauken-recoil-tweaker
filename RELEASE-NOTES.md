## Tauken's Recoil Tweaker 2.0.3

Two bullets in one:

- **Two stances** - `2. ADS recoil` and `3. Hipfire recoil` blocks with the same ten sliders, switched automatically when you raise or lower the weapon, also in the middle of a burst.
- **New presets** - `Vanilla`, `Soft`, `Balanced`, `Sharp`, `Laser`; a preset fills both blocks at once, `Soft` is applied to a weapon you have never configured.

### Highlights

- `Dispersion` actually changes the spread now (it was patching a method the game never calls).
- `Ergonomics` changes how fast the weapon comes up, without making your aiming louder to other players.
- A weapon taken right after another one keeps its own recoil - no more hipfire values borrowed from the previous gun.
- Cleaner F12: hints under every option, presets in `1. General`, `Set changes` at the bottom in `4. Apply`. `Kick angle` and `Settle step` are gone.
- Safer files: atomic save with `weapons.json.bak`, broken files are kept instead of overwritten, values are clamped on load.

### Installing

Stop the game and the server, then copy both folders into your SPT root:

```
BepInEx/plugins/RecoilTweaker/RecoilTweaker.dll
BepInEx/plugins/RecoilTweaker/README.md
```

Profiles (`weapons.json`) live next to the DLL. Settings are in `BepInEx/config/tauken.recoil.tweaker.client.cfg`.

### Updating

Updating from 2.0.0 - 2.0.2: copy the files over. Your `weapons.json` is migrated automatically - the aiming values are copied into the new hipfire block so the old feel is kept. Delete `SPT_Runtime/user/mods/RecoilStandalone` and `BepInEx/plugins/RecoilStandaloneClient` if you still have them from 1.0.0.
