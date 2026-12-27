# Tauken's Recoil Tweaker

A client-side recoil tuner for **SPT 5.0** (BepInEx 6, IL2CPP). It keeps a separate profile **per weapon** and
applies it only to **your own** shots: bots, loot, traders and the item database stay vanilla.
For SPT 4.1.6 use version 2.0.3.

Nothing is written to the game database. Multipliers are borrowed around the local player's
recoil calculations and restored immediately afterwards, so no item is left modified.

*Inspired by Recoil Standalone (watsy & son) for SPT 3.11.*

---

## What it does

| Multiplier | What it changes |
|---|---|
| Vertical recoil | Upward kick of the weapon (`RecoilForceUp`) |
| Horizontal recoil | Sideways kick (`RecoilForceBack`) |
| Dispersion | Random spread of each shot (`Weapon.GetBarrelDeviation`: the value the game adds to the bullet direction) |
| Camera kick | Camera punch (`RecoilCamera`) |
| Aim sway | Sight drift while aiming (`AimProceduralIntensity`, scaled for you only) |
| Convergence | How fast the weapon settles after a shot (`RecoilReturnSpeedHandRotation`) |
| Ergonomics | Handling and aiming speed: how fast the weapon comes up and how it sways (ergonomic weight and aiming time, scaled for you only) |

`1.0` = untouched. Lower = softer, higher = harsher. Range is `0.05 ... 3.0`.

### Two stances: aiming and hipfire

Every setting above exists **twice**: once for shooting while aiming down the sights (`2. ADS recoil`)
and once for shooting from the hip (`3. Hipfire recoil`). The game switches between the two blocks by
itself the moment you raise or lower the weapon: aiming uses the ADS numbers, shooting without aiming
uses the hipfire numbers. Nothing to press, nothing to toggle.

The switch is instant, also in the middle of a burst: raise the sights while holding the trigger and the
next shots already use the ADS numbers. The weapon keeps its current visual recoil offset, so nothing
jumps when the numbers change.

`1.0` in the hipfire block means vanilla hipfire, so leaving a block alone keeps the game's own feel for
that stance. Presets fill both blocks with the same numbers, so a fresh weapon feels the same in both
stances; tune the hipfire block alone if you want hipfire to be harsher or softer than aiming.

### Burst shape

The last three sliders change *how* the recoil behaves, not how strong it is. The game reads them
when it rebuilds the recoil parameters (taking the weapon in hands, mounting, folding a stock,
installing a mod), so **Set changes** applies them at once.

| Setting | What it changes | Range |
|---|---|---|
| Climb length | How many shots the weapon climbs before the pattern settles: below `1.0` it stops climbing sooner, above `1.0` it keeps climbing (`RecoilStableIndexShot`) | 0.25 ... 3.0 |
| Burst ramp | How the kick builds up through an automatic burst: below `1.0` the later shots are softer, above `1.0` they hit harder | 0.3 ... 1.7 |
| Return curve | How far the weapon wanders off the straight return path. Vanilla values are tiny, so only values above `2.0` are noticeable | 0.1 ... 5.0 |

## How the per-weapon part works

* Every weapon template id has its own profile, stored in
  `BepInEx/plugins/RecoilTweaker/weapons.json` - right next to the mod DLL, so the whole mod lives in one folder.
  Your F12 settings stay where every BepInEx mod keeps them: BepInEx/config/tauken.recoil.tweaker.client.cfg.
* Take a weapon in hands: its saved profile is loaded into the F12 menu. A weapon that has never been configured gets the `Soft` preset automatically, so it already feels right the first time.
* Change the sliders and click the **Set changes** button right there in the F12 window: the values are
  applied now and remembered for that weapon.
* Switch to another weapon: that weapon's own profile is loaded. Switch back: your previous values are still there.
* Only slider changes wait for **Set changes**; the preset a new weapon receives is applied the moment you take it in hands.

## Presets

One preset covers the whole recoil feel: picking it writes all ten sliders in **both** blocks (ADS and
hipfire). After that you can move any slider - that switches the weapon to `Custom`.

| Preset | Vertical | Horizontal | Dispersion | Camera | Sway | Convergence | Ergonomics | Climb | Burst | Curve |
|---|---|---|---|---|---|---|---|---|---|---|
| `Vanilla` | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 |
| `Soft` | 0.8 | 0.7 | 0.85 | 0.85 | 0.75 | 1.1 | 1.2 | 0.6 | 0.7 | 1.0 |
| `Balanced` | 0.85 | 0.8 | 0.9 | 0.85 | 0.8 | 1.15 | 1.15 | 0.85 | 0.85 | 1.0 |
| `Sharp` | 1.15 | 1.05 | 0.95 | 1.0 | 1.0 | 1.0 | 1.0 | 1.4 | 1.3 | 1.0 |
| `Laser` | 0.65 | 0.55 | 0.8 | 0.7 | 0.6 | 1.25 | 1.3 | 0.5 | 0.6 | 1.0 |

`Soft` is what a freshly configured weapon starts from. `Balanced` sits between it and vanilla,
`Sharp` is punchier and climbs longer, `Laser` is the most controllable. `Custom` switches on as soon
as you move any slider and keeps exactly the values you left.
## F12 layout

```
Tauken's Recoil Tweaker
1. General
   Mod enabled                    (on/off)
   Preset                         (Vanilla / Soft / Balanced / Sharp / Laser / Custom)
2. ADS recoil
   Vertical recoil
   Horizontal recoil
   Dispersion
   Camera kick
   Aim sway
   Convergence
   Ergonomics
   Climb length
   Burst ramp
   Return curve
3. Hipfire recoil
   (the same ten sliders, used when you are not aiming)
4. Apply
   Set changes                    [ button ]
```
There are no keybinds: everything is done inside the F12 window.

## Installation

1. Use **SPT 5.0** — it already ships with **BepInEx 6 (IL2CPP)**.
2. Copy the `BepInEx` folder from the archive over your SPT 5.0 root, so that you get
   `BepInEx/plugins/RecoilTweaker/RecoilTweaker.dll`.
3. Coming from SPT 4.1.6: the mod lives in the same folder, so copy your
   `BepInEx/plugins/RecoilTweaker/weapons.json` over — the profile format is unchanged.
   If you still have the old `BepInEx/plugins/TaukenRecoilTweakerClient/` or
   `SPT_Runtime/user/mods/TaukenRecoilTweaker/` folders, delete them.
4. Start the game, press `F12`, open **Tauken's Recoil Tweaker**.

No server-side component, no dependency on other mods.

## Removal

Delete `BepInEx/plugins/RecoilTweaker/` (it holds the DLL, the README and your `weapons.json`)
The settings file in `BepInEx/config/` can be deleted too.

## How it is implemented

* `NewRecoilShotEffect` / `OldRecoilShotEffect.RecalculateRecoilParamsOnChangeWeapon` - prefix scales
  the template fields, postfix restores them, a finalizer restores them on an exception as well.
  Both postfixes run with `HarmonyPriority(Priority.Last)`, so our multiplier is applied on top of
  whatever other recoil mods did.
* `Weapon.GetBarrelDeviation(float durability)` - postfix scales the spread value that the game adds to the shot
  direction, which is what actually moves the bullet off the barrel axis. In SPT 5.0 the
  no-argument overload is inlined into its callers, so the overload that takes durability is patched.
* `Player.FirearmController.WeaponModified` - postfix rewrites the cached pellet spread of shotguns.
* `ProceduralWeaponAnimation.get_IntensityByAiming` - postfix scales the sight sway for the local player.
* `Player.FirearmController.ErgonomicWeightFunc` - postfix scales the *ergonomic weight*
  (`TotalWeight * (1 - sqrt(ergo) / 25)`), which is what weapon handling and sway are built from.
  `TotalErgonomics` itself is deliberately left alone: the game also derives the volume of your
  aiming sounds from it, so patching the getter would change how loud you are to other players.
* `ProceduralWeaponAnimation.UpdateWeaponVariables` - postfix scales `_aimingSpeed`. Aiming speed is
  not taken from the ergonomic weight above: the game computes it as
  `1 / Lerp(maxTime, minTime, curve(TotalErgonomics / 100))`, with the light/heavy weapon times
  interpolated by `TotalWeight`. The postfix rebuilds exactly those interpolations with the scaled
  stat and applies the ratio of the old and new aiming time, so the ergonomics slider speeds up or
  slows down the raise of the weapon without touching the sound volume.
* `ProceduralWeaponAnimation.InitWeaponData` - postfix rebuilds the convergence (hand rotation return
  speed) after every weapon setup, because the game recreates it from the template and the global
  aiming config on each equip, mount, stock fold or mod install.
* **Set changes** also triggers the game's own recoil recalculation, so the change is felt immediately.
* `NewRecoilShotEffect.AddRecoilForce` - postfix scales the burst multiplier that the game stores
  in `HandRotationRecoil.MultiplayerByShotIndex` for the current shot
  (`Clamp(shotIndex, 1, stable) / stable`) by a curve from `1.0` to your `Burst ramp` value.
  In SPT 5.0 `GetMultiplierByShotIndex` itself is inlined, so the patch sits on its caller.
* In SPT 5.0 (IL2CPP) every patch is installed through SPT's `ModulePatch` wrapper; direct
  Harmony `PatchAll` is not used, reflection-only field access is replaced with the exposed
  properties (`ShotgunDispersion`, `_aimingSpeed`, `_aimSwayBlender`, `_autoFireShotIndex`), and
  the JSON profiles are read/written with `System.Text.Json`.
* The shape fields (`RecoilStableIndexShot` for `Climb length`, `RecoilReturnPathOffsetHandRotation`
  for `Return curve`) are scaled inside the same borrow-and-restore prefix as the kick strengths, so
  the per-shot code simply uses the new values.

Every patch checks that the call belongs to the local player, so nothing leaks to AI.

## Limitations

* Client-side only: it cannot change what the server sends to other players - and it does not need to.
* Sway and ergonomics are global values in the engine; they are scaled per call for the local player only.
* Your profile is bound to the weapon template, not to the exact instance: two identical rifles share the same values.
* `weapons.json` sits next to the DLL in `BepInEx/plugins/RecoilTweaker/`; the BepInEx `.cfg` with the
  sliders stays in the standard `BepInEx/config/` folder, as every BepInEx mod does.
* Profiles are read when the weapon is taken in hands, so the F12 menu always shows the weapon you are holding.

## Changelog

### 3.0.0 (SPT 5.0)

- Ported to SPT 5.0 (EFT 1.3.5, BepInEx 6, IL2CPP, .NET 10).
- Patches installed through SPT's `ModulePatch`; no direct Harmony `PatchAll`.
- Dispersion now patches `Weapon.GetBarrelDeviation(float)` (no-arg overload is inlined in 5.0).
- Burst ramp moved to `NewRecoilShotEffect.AddRecoilForce` (`GetMultiplierByShotIndex` is inlined in 5.0).
- Replaced reflection field access with the new properties; notifications use the 5-argument API.
- Profiles serialized with `System.Text.Json`; `weapons.json` format is unchanged.

### 2.0.3

- Two stances: `2. ADS recoil` and `3. Hipfire recoil`, ten settings each, switched automatically - even in the middle of a burst.
- Presets `Vanilla`, `Soft`, `Balanced`, `Sharp`, `Laser` moved to `1. General` and fill both stances at once.
- Hints under every option.
- Fixed: a weapon no longer inherits the previous weapon's recoil, hipfire settings stay with their weapon, `Set changes` applies the stance you are in.
- Fixed: dispersion and ergonomics now really do what the sliders say - the 2.0.2 build changed values the game does not read.

### 2.0.2
* A weapon that was never configured now starts from the `Soft` preset as soon as you take it in
  hands - no manual switch from `Vanilla` any more.
* `Soft` preset is softer: convergence `1.1`, ergonomics `1.2`. Profiles still carrying the old Soft
  numbers are updated on load; your own `Custom` profiles are left alone.
* Fixed: `Dispersion` did nothing; it now really changes the spread of the bullets.
* Ergonomics now also changes how fast the weapon comes up, and it no longer changes how loud your
  aiming sounds to other players.
* Fixed: turning the mod off now restores vanilla values immediately.
* `weapons.json` is saved safely: previous version kept as a backup, a broken file is preserved
  instead of being replaced, unusable values can no longer break recoil.
### 2.0.1
* Fixed: saved values were sometimes not applied after switching weapons (recoil is recalculated on
  equip, before the menu loads the profile - profiles are now resolved from the weapon in hands).
* Fixed: convergence returned to vanilla after equipping, mounting, folding a stock or installing a mod.
* Dispersion, aim sway and ergonomics resolve the profile from the weapon in hands too.
* `weapons.json` is compatible with 2.0.0.

### 2.0.0
* Rewritten as a **client-side only** mod: the server component, its routes and `config.jsonc` are gone.
* A separate profile **per weapon**: take a rifle in hands, tune it, and its values are remembered.
* Profiles are loaded automatically when you switch weapons; unconfigured weapons stay `Vanilla`.
* Presets `Vanilla` / `Soft` / `Custom`; `Custom` switches on as soon as you move a slider.
* Changes are applied only by the **Set changes** button inside the F12 window - no keybinds.
* Multipliers are borrowed around your own recoil calculations and restored immediately, so bots,
  loot, traders and the item database stay exactly vanilla.
* `weapons.json` is stored next to the mod DLL in `BepInEx/plugins/RecoilTweaker/`.
* Removed `Apply to every weapon`, `Apply key`, `Auto apply on change`, `Reset key` and `Server url`.

### 1.0.0
* First public release: server-side multipliers plus live in-game settings from F12.
