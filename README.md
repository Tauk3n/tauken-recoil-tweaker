# Tauken's Recoil Tweaker

A client-side recoil tuner for **SPT 4.1.6**. It keeps a separate profile **per weapon** and
applies it only to **your own** shots: bots, loot, traders and the item database stay vanilla.

Nothing is written to the game database. Multipliers are borrowed around the local player's
recoil calculations and restored immediately afterwards, so no item is left modified.

*Inspired by Recoil Standalone (watsy & son) for SPT 3.11.*

---

## What it does

| Multiplier | What it changes |
|---|---|
| Vertical recoil | Upward kick of the weapon (`RecoilForceUp`) |
| Horizontal recoil | Sideways kick (`RecoilForceBack`) |
| Dispersion | Spread added per shot (`RecolDispersion`) |
| Camera kick | Camera punch (`RecoilCamera`) |
| Aim sway | Sight drift while aiming (`AimProceduralIntensity`, scaled for you only) |
| Convergence | How fast the weapon settles after a shot (`RecoilReturnSpeedHandRotation`) |
| Ergonomics | Handling of the weapon in your hands (`TotalErgonomics`, scaled for you only) |

`1.0` = untouched. Lower = softer, higher = harsher. Range is `0.05 ... 3.0`.

## How the per-weapon part works

* Every weapon template id has its own profile, stored in
  `BepInEx/plugins/RecoilTweaker/weapons.json` - right next to the mod DLL, so the whole mod lives in one folder.
* Take a weapon in hands: its saved profile (or `Vanilla`, if it has none) is loaded into the F12 menu.
* Change the sliders and click the **Set changes** button right there in the F12 window: the values are
  applied now and remembered for that weapon.
* Switch to another weapon: that weapon's own profile is loaded. Switch back: your previous values are still there.
* Nothing is applied until you click **Set changes** - moving sliders alone changes nothing.

## Presets

* `Vanilla` - everything `1.0`.
* `Soft` - the classic recoil-mod values: vertical `0.8`, horizontal `0.7`, dispersion `0.85`,
  camera `0.85`, sway `0.75`, convergence `1.0`, ergonomics `1.0`.
* `Custom` - switches on automatically as soon as you move any slider yourself.

## F12 layout

```
Tauken's Recoil Tweaker
1. General
   Mod enabled                    (on/off)
2. Weapon
   Preset                         (Vanilla / Soft / Custom)
   Vertical recoil
   Horizontal recoil
   Dispersion
   Camera kick
   Aim sway
   Convergence
   Ergonomics
   Set changes                    [ button ]
```

There are no keybinds: everything is done inside the F12 window.

## Installation

1. Install **BepInEx 5.4.23.x** for SPT 4.1.6 (it ships with SPT).
2. Copy the `BepInEx` folder from the archive over your SPT root, so that you get
   `BepInEx/plugins/RecoilTweaker/RecoilTweaker.dll`.
3. Remove the old `BepInEx/plugins/TaukenRecoilTweakerClient/` folder and the old
   `SPT_Runtime/user/mods/TaukenRecoilTweaker/` folder if you had the previous version:
   this build replaces them and uses the same plugin id.
4. Start the game, press `F12`, open **Tauken's Recoil Tweaker**.

No server-side component, no dependency on other mods.

## Removal

Delete `BepInEx/plugins/RecoilTweaker/` (it holds the DLL, the README and your `weapons.json`)
and, if you want a clean slate, `BepInEx/config/tauken.recoil.tweaker.client.cfg`.

## How it is implemented

* `NewRecoilShotEffect` / `OldRecoilShotEffect.RecalculateRecoilParamsOnChangeWeapon` - prefix scales
  the template fields, postfix (and a finalizer, for safety) restores them.
* `ShotEffector.CalculateRecoilParameters` - same borrow-and-restore for `RecolDispersion`.
* `ProceduralWeaponAnimation.get_IntensityByAiming` - postfix scales the value for the local player.
* `Player.FirearmController.get_TotalErgonomics` - postfix scales the value for the local player.
* Convergence is rebuilt from the template and the global aiming config whenever you click
  **Set changes**, and the game's own recoil recalculation is triggered right away.

Every patch checks that the call belongs to the local player, so nothing leaks to AI.

## Limitations

* Client-side only: it cannot change what the server sends to other players - and it does not need to.
* Sway and ergonomics are global values in the engine; they are scaled per call for the local player only.
* Your profile is bound to the weapon template, not to the exact instance: two identical rifles share the same values.
* `weapons.json` sits next to the DLL in `BepInEx/plugins/RecoilTweaker/`; the BepInEx `.cfg` with the
  sliders stays in the standard `BepInEx/config/` folder, as every BepInEx mod does.
* Profiles are read when the weapon is taken in hands, so the F12 menu always shows the weapon you are holding.

## Changelog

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
