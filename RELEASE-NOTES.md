## Tauken's Recoil Tweaker 3.0.0

Recoil tuning from the in-game F12 menu, ported to **SPT 5.0** (EFT 1.3.5, BepInEx 6, IL2CPP).
All 2.0.3 features are kept: per-weapon profiles, presets and the separate ADS / hipfire stances.

### Changed for SPT 5.0

- Patches are installed through SPT's `ModulePatch` wrapper; direct Harmony `PatchAll` is not used.
- Dispersion patches `Weapon.GetBarrelDeviation(float)` (the no-argument overload is inlined in 5.0).
- Burst ramp moved to `NewRecoilShotEffect.AddRecoilForce`; `GetMultiplierByShotIndex` is inlined in 5.0.
- Reflection field access is replaced with the properties the game now exposes; notifications use the new API.
- Profiles are read/written with `System.Text.Json`; `weapons.json` format is unchanged.

### Installing

Stop the game and the server, then copy the `BepInEx` folder from the archive into your SPT 5.0 root:

```
BepInEx/plugins/RecoilTweaker/RecoilTweaker.dll
BepInEx/plugins/RecoilTweaker/README.md
```

Profiles (`weapons.json`) live next to the DLL. Settings are in `BepInEx/config/tauken.recoil.tweaker.client.cfg`.

### Updating from 2.0.3 (SPT 4.1.6)

SPT 5.0 is a new game version, so use a fresh SPT 5.0 install. Copy your
`BepInEx/plugins/RecoilTweaker/weapons.json` into the new install — profiles are compatible.
Delete any old `BepInEx/plugins/TaukenRecoilTweakerClient/` and `SPT_Runtime/user/mods/TaukenRecoilTweaker/` folders.
