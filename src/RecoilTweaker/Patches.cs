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
            public bool Active;
        }

        /// <summary>Profile that currently applies, or null when there is nothing to do.</summary>
        private static WeaponProfile ProfileFor(EFT.Player.FirearmController controller)
        {
            if (controller == null || !Plugin.IsLocal(controller))
            {
                return null;
            }

            return Plugin.ProfileFor(controller.Item);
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
            state.Active = true;

            template.RecoilForceUp = state.Up * profile.Vertical;
            template.RecoilForceBack = state.Back * profile.Horizontal;

            if (state.Camera > 0f)
            {
                template.RecoilCamera = state.Camera * profile.Camera;
            }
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

                Plugin.ApplyShotgunDispersion(__instance, Plugin.ProfileFor(__instance.Item));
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

                WeaponProfile profile = Plugin.ProfileFor(__instance.Item);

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

                Plugin.ApplyAimSpeed(__instance, player.HandsController as EFT.Player.FirearmController,
                    Plugin.ProfileFor(Plugin.GetHeldWeapon()));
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
            }
        }
    }
}