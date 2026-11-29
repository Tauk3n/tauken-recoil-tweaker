# Tauken's Recoil Tweaker 2.0.0

Client-only rewrite: the server component is gone, and every weapon can now have its own feel.

## Highlights

- **Per-weapon profiles.** Take a weapon in hands, dial in what you like, click **Set changes** -
  those values are remembered for that weapon and loaded again whenever you come back to it.
- **Presets.** `Vanilla` (everything 1.0), `Soft` (a calmer starting point), `Custom` (turns on by
  itself as soon as you move a slider).
- **No keybinds, no config files.** Everything happens inside the F12 window, like in every other
  BepInEx mod.
- **Only you.** Multipliers are applied around your own recoil calculations and restored right
  after, so bots, loot, traders and the item database stay exactly vanilla.

## Tuning options

Vertical recoil, horizontal recoil, dispersion, camera kick, aim sway, convergence and ergonomics.
`1.0` = untouched, lower is softer, higher is harsher.

## Upgrade notes

If you used 1.0.0, delete both of these before installing 2.0.0:

- `BepInEx/plugins/TaukenRecoilTweakerClient/`
- `SPT_Runtime/user/mods/TaukenRecoilTweaker/`

This release reuses the client plugin id, so the old client folder must go; the server folder is
simply no longer needed.

## Download

`TaukenRecoilTweaker-2.0.0.zip` - see the assets below.

## Credits

Inspired by Recoil Standalone (watsy & son) for SPT 3.11.
