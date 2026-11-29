# Tauken's Recoil Tweaker 2.0.1

Bug-fix release: saved profiles are now applied reliably when you switch weapons, and convergence no
longer snaps back to vanilla after you touch your gear.

## Fixed

- **Saved values were sometimes not applied after switching weapons.** The game recalculates recoil
  the moment a weapon is equipped - before the F12 menu has loaded that weapon's profile - so the
  previous weapon's values (or plain vanilla) were used until the next recalculation. Your profile is
  now resolved from the weapon in hands, so the swap is correct immediately.
- **Convergence returned to vanilla** after equipping, mounting, folding a stock or installing a mod:
  the game rebuilds the return speed on every such event, and our multiplier was only applied by the
  **Set changes** button. It is now re-applied after every recalculation.
- Dispersion, aim sway and ergonomics resolve the profile from the weapon in hands as well, so they
  can never pick up the values of another weapon.

## Notes

- `weapons.json` is unchanged: profiles saved by 2.0.0 keep working, no re-tuning needed.
- No new settings, no new keybinds - install over the previous version.

## Download

`TaukenRecoilTweaker-2.0.1.zip` - see the assets below.
