using System;
using System.Reflection;
using EFT;
using EFT.Animations;
using EFT.Animations.NewRecoil;
using EFT.Animations.Recoil;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace RecoilTweaker
{
    /// <summary>
    /// All patches are strictly "borrow and return": the template fields are scaled for the
    /// duration of a single call made for the local player and restored right after it. No
    /// value stays changed, so bots, loot and the stash always see the vanilla numbers.
    /// </summary>
    internal static class Patches
    {
        internal struct ShotState
        {
            public WeaponTemplate Template;
            public float Up;
            public float Back;
            public float Camera;
            public int StableIndex;
            public float ReturnOffset;
            public bool Active;
        }

        /// <summary>Profile that currently applies, or null when there is nothing to do.</summary>
        private static WeaponProfile ProfileFor(EFT.Player.FirearmController controller)
        {
            if (controller == null || !Plugin.IsLocal(controller))
            {
                return null;
            }

            // The game recalculates recoil while the controller can still report the previous
            // weapon, so the weapon actually in hands wins for the local player.
            Weapon held = Plugin.GetHeldWeapon();

            return Plugin.ProfileFor(held ?? (Item)controller.Item);
        }

        internal static void ApplyTo(WeaponTemplate template, WeaponProfile profile, out ShotState state)
        {
            state = default(ShotState);

            if (template == null || profile == null)
            {
                return;
            }

            state.Template = template;
            state.Up = template.RecoilForceUp;
            state.Back = template.RecoilForceBack;
            state.Camera = template.RecoilCamera;
            state.StableIndex = template.RecoilStableIndexShot;
            state.ReturnOffset = template.RecoilReturnPathOffsetHandRotation;
            state.Active = true;

            template.RecoilForceUp = state.Up * profile.Vertical;
            template.RecoilForceBack = state.Back * profile.Horizontal;

            if (state.Camera > 0f)
            {
                template.RecoilCamera = state.Camera * profile.Camera;
            }

            // Pattern shape: for how many shots the barrel climbs, and how far it wanders off the
            // straight return path. Both are read once, when the game rebuilds the recoil
            // processes, so scaling the template here is enough.
            if (Mathf.Abs(profile.ClimbLength - 1f) > 0.0005f)
            {
                template.RecoilStableIndexShot =
                    Mathf.Clamp(Mathf.RoundToInt(state.StableIndex * profile.ClimbLength), 1, 30);
            }

            template.RecoilReturnPathOffsetHandRotation = state.ReturnOffset * profile.ReturnCurve;
        }

        internal static void Revert(ref ShotState state)
        {
            if (!state.Active || state.Template == null)
            {
                return;
            }

            state.Template.RecoilForceUp = state.Up;
            state.Template.RecoilForceBack = state.Back;
            state.Template.RecoilCamera = state.Camera;

            // StableIndex has to come back as well: the template object is shared by every item of
            // this model (stash, loot, bots), so a value left behind leaks to other weapons and the
            // next recalculation scales it again.
            state.Template.RecoilStableIndexShot = state.StableIndex;
            state.Template.RecoilReturnPathOffsetHandRotation = state.ReturnOffset;
            state.Active = false;
        }

        [HarmonyPatch(typeof(NewRecoilShotEffect), "RecalculateRecoilParamsOnChangeWeapon")]
        internal static class NewShotRecoilPatch
        {
            private static void Prefix(WeaponTemplate template, EFT.Player.FirearmController firearmController,
                out ShotState __state)
            {
                ApplyTo(template, ProfileFor(firearmController), out __state);
            }

            [HarmonyPriority(Priority.Last)]
            private static void Postfix(ref ShotState __state)
            {
                Revert(ref __state);
            }

            private static Exception Finalizer(Exception __exception, ref ShotState __state)
            {
                Revert(ref __state);

                // Returning the exception keeps the game's own failure intact instead of
                // silently swallowing it (a void finalizer would suppress it entirely).
                return __exception;
            }
        }

        [HarmonyPatch(typeof(OldRecoilShotEffect), "RecalculateRecoilParamsOnChangeWeapon")]
        internal static class OldShotRecoilPatch
        {
            private static void Prefix(WeaponTemplate template, EFT.Player.FirearmController firearmController,
                out ShotState __state)
            {
                ApplyTo(template, ProfileFor(firearmController), out __state);
            }

            [HarmonyPriority(Priority.Last)]
            private static void Postfix(ref ShotState __state)
            {
                Revert(ref __state);
            }

            private static Exception Finalizer(Exception __exception, ref ShotState __state)
            {
                Revert(ref __state);

                return __exception;
            }
        }

        /// <summary>Profile that applies to this weapon instance, or null when it is not ours.</summary>
        private static WeaponProfile HeldProfile(Weapon weapon)
        {
            if (weapon == null || !ReferenceEquals(Plugin.GetHeldWeapon(), weapon))
            {
                return null;
            }

            return Plugin.ProfileFor(weapon);
        }

        /// <summary>
        /// The real spread of a bullet. FirearmController.Shot builds the shot direction as
        /// direction + Random.insideUnitSphere * (... * barrelDeviation * weaponSpread), so the
        /// value returned here is what decides how far the bullet wanders off the barrel axis.
        /// Template.RecolDispersion is NOT used for that in 4.x, which is why scaling it did nothing.
        /// </summary>
        [HarmonyPatch(typeof(Weapon), "GetBarrelDeviation", new Type[] { })]
        internal static class BarrelDeviationPatch
        {
            private static void Postfix(Weapon __instance, ref float __result)
            {
                WeaponProfile profile = HeldProfile(__instance);

                if (profile != null)
                {
                    __result *= Mathf.Max(0f, profile.Dispersion);
                }
            }
        }

        /// <summary>
        /// Shotguns keep a second spread channel: the game caches Item.TotalShotgunDispersion in
        /// FirearmController on every WeaponModified and uses it for the pellet pattern.
        /// </summary>
        [HarmonyPatch(typeof(EFT.Player.FirearmController), "WeaponModified")]
        internal static class ShotgunDispersionPatch
        {
            private static void Postfix(EFT.Player.FirearmController __instance)
            {
                if (!Plugin.IsLocal(__instance))
                {
                    return;
                }

                Plugin.ApplyShotgunDispersion(__instance, Plugin.ProfileFor(Plugin.GetHeldWeapon()));
            }
        }

        /// <summary>Sight sway: the getter returns the global value, we scale it per player.</summary>
        [HarmonyPatch(typeof(ProceduralWeaponAnimation), "get_IntensityByAiming")]
        internal static class SwayPatch
        {
            private static void Postfix(ProceduralWeaponAnimation __instance, ref float __result)
            {
                EFT.Player player = Plugin.MainPlayer();

                if (player == null || !ReferenceEquals(player.ProceduralWeaponAnimation, __instance))
                {
                    return;
                }

                WeaponProfile profile = Plugin.ProfileFor(Plugin.GetHeldWeapon());

                if (profile != null)
                {
                    __result *= profile.Sway;
                }
            }
        }

        /// <summary>
        /// Handling: the game turns ergonomics into an "ergonomic weight" as
        /// TotalWeight * (1 - sqrt(ergo) / 25) and uses that for aim speed and sway.
        /// We scale that weight as if the ergonomics stat itself had changed, instead of
        /// scaling TotalErgonomics: the getter is also read by CalculateAimingSoundVolume,
        /// so patching it would silently change how loud your aiming is to other players.
        /// </summary>
        [HarmonyPatch(typeof(EFT.Player.FirearmController), "ErgonomicWeightFunc")]
        internal static class ErgonomicsPatch
        {
            private static void Postfix(EFT.Player.FirearmController __instance, ref float __result)
            {
                if (!Plugin.IsLocal(__instance))
                {
                    return;
                }

                WeaponProfile profile = Plugin.ProfileFor(Plugin.GetHeldWeapon());

                if (profile == null)
                {
                    return;
                }

                float vanillaErgonomics = Mathf.Max(0f, __instance.TotalErgonomics);
                float tweakedErgonomics = Mathf.Max(0f, vanillaErgonomics * Mathf.Max(0.05f, profile.Ergonomics));

                float vanillaFactor = 1f - Mathf.Sqrt(vanillaErgonomics) / 25f;
                float tweakedFactor = 1f - Mathf.Sqrt(tweakedErgonomics) / 25f;

                if (vanillaFactor < 0.01f)
                {
                    vanillaFactor = 0.01f;
                }

                __result *= tweakedFactor / vanillaFactor;

                if (__result < 0f)
                {
                    __result = 0f;
                }
            }
        }
        /// <summary>
        /// Aiming speed: UpdateWeaponVariables rebuilds _aimingSpeed from TotalErgonomics and the
        /// weapon weight, independently of the ergonomic weight patched above. The postfix adds
        /// the ergonomics multiplier to that computed speed.
        /// </summary>
        [HarmonyPatch(typeof(ProceduralWeaponAnimation), "UpdateWeaponVariables")]
        internal static class AimSpeedPatch
        {
            private static void Postfix(ProceduralWeaponAnimation __instance)
            {
                EFT.Player player = Plugin.MainPlayer();

                if (player == null || !ReferenceEquals(player.ProceduralWeaponAnimation, __instance))
                {
                    return;
                }

                Weapon held = Plugin.GetHeldWeapon();
                WeaponProfile profile = Plugin.ProfileFor(held);

                Plugin.ApplyAimSpeed(__instance, player.HandsController as EFT.Player.FirearmController, profile);

                // Same moment, same reason: the game just rebuilt the hand rotation process, so the
                // configured return speed has to go back in. Doing it here (instead of a poll) means
                // nothing ever recalculates the recoil while a burst is running.
                WeaponTemplate template = held == null ? null : ((IWeapon)held).WeaponTemplate;

                if (template != null)
                {
                    Plugin.ApplyConvergence(__instance, __instance.Shootingg, template, profile);
                }
            }
        }

        /// <summary>
        /// Convergence is the return speed of the hand rotation process, and the game rebuilds it
        /// from the template and the global aiming config on every weapon setup. It therefore has
        /// to be re-applied after each of those recalculations, not only when "Set changes" is used.
        /// </summary>
        [HarmonyPatch(typeof(ProceduralWeaponAnimation), "InitWeaponData")]
        internal static class ConvergencePatch
        {
            private static void Postfix(ProceduralWeaponAnimation __instance)
            {
                EFT.Player player = Plugin.MainPlayer();

                if (player == null || !ReferenceEquals(player.ProceduralWeaponAnimation, __instance))
                {
                    return;
                }

                Weapon weapon = Plugin.GetHeldWeapon();

                if (weapon == null)
                {
                    return;
                }

                WeaponProfile profile = Plugin.ProfileFor(weapon);

                if (profile == null)
                {
                    return;
                }

                Plugin.ApplyConvergence(__instance, __instance.Shootingg, ((IWeapon)weapon).WeaponTemplate, profile);
                Plugin.NoteWeaponSetup(weapon);
            }
        }

        /// <summary>
        /// Burst ramp. NewRecoilShotEffect.AddRecoilForce uses GetMultiplierByShotIndex() to grow
        /// the kick of the automatic burst: it returns Clamp(shotIndex, 1, stableIndex)/stableIndex,
        /// so the strength ramps linearly from 1/N to 1. We multiply that ramp by a curve from 1.0
        /// to the profile's Burst value, which lets the burst either settle down (&lt; 1) or keep
        /// building up (&gt; 1) without touching the single shot strength or the pattern fields.
        /// </summary>
        [HarmonyPatch(typeof(NewRecoilShotEffect), "GetMultiplierByShotIndex")]
        internal static class BurstRampPatch
        {
            private static readonly FieldInfo ShotIndexField =
                AccessTools.Field(typeof(NewRecoilShotEffect), "_autoFireShotIndex");

            private static readonly FieldInfo StableIndexField =
                AccessTools.Field(typeof(NewRecoilShotEffect), "RecoilStableShotIndex");

            private static readonly FieldInfo ControllerField =
                AccessTools.Field(typeof(NewRecoilShotEffect), "_firearmController");

            [HarmonyPriority(Priority.Last)]
            private static void Postfix(NewRecoilShotEffect __instance, ref float __result)
            {
                try
                {
                    if (ShotIndexField == null || StableIndexField == null || ControllerField == null)
                    {
                        return;
                    }

                    EFT.Player.FirearmController controller =
                        ControllerField.GetValue(__instance) as EFT.Player.FirearmController;

                    if (!Plugin.IsLocal(controller))
                    {
                        return;
                    }

                    WeaponProfile profile = Plugin.ProfileFor(Plugin.GetHeldWeapon());

                    if (profile == null || Mathf.Abs(profile.Burst - 1f) < 0.0005f)
                    {
                        return;
                    }

                    int shotIndex = (int)ShotIndexField.GetValue(__instance);
                    int stableIndex = (int)StableIndexField.GetValue(__instance);

                    float t = stableIndex <= 1 ? 0f : Mathf.Clamp01((shotIndex - 1f) / (stableIndex - 1f));
                    float burst = Mathf.Clamp(profile.Burst, 0.3f, 1.7f);

                    __result *= Mathf.Lerp(1f, burst, t);
                }
                catch
                {
                    // Never let a cosmetic tweak break the shot pipeline.
                }
            }
        }
    }
}