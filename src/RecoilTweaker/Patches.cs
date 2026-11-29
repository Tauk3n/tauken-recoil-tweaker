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

        private static readonly FieldInfo WeaponField = AccessTools.Field(typeof(ShotEffector), "_weapon");

        /// <summary>Profile that currently applies, or null when there is nothing to do.</summary>
        private static WeaponProfile ProfileFor(EFT.Player.FirearmController controller)
        {
            if (controller == null || !Plugin.IsLocal(controller))
            {
                return null;
            }

            return Plugin.ActiveProfile;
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

            private static void Postfix(ref ShotState __state)
            {
                Revert(ref __state);
            }

            private static void Finalizer(ref ShotState __state)
            {
                Revert(ref __state);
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

            private static void Postfix(ref ShotState __state)
            {
                Revert(ref __state);
            }

            private static void Finalizer(ref ShotState __state)
            {
                Revert(ref __state);
            }
        }

        internal struct DispersionState
        {
            public WeaponTemplate Template;
            public int Dispersion;
            public bool Active;
        }

        /// <summary>Spread is an int field on the template, read once per parameter recalculation.</summary>
        [HarmonyPatch(typeof(ShotEffector), "CalculateRecoilParameters")]
        internal static class DispersionPatch
        {
            private static void Prefix(ShotEffector __instance, out DispersionState __state)
            {
                __state = default(DispersionState);

                EFT.Player player = Plugin.MainPlayer();

                if (player == null || player.ProceduralWeaponAnimation == null ||
                    !ReferenceEquals(player.ProceduralWeaponAnimation.Shootingg, __instance))
                {
                    return;
                }

                WeaponProfile profile = Plugin.ActiveProfile;

                if (profile == null)
                {
                    return;
                }

                try
                {
                    IWeapon weapon = WeaponField != null
                        ? WeaponField.GetValue(__instance) as IWeapon
                        : null;

                    WeaponTemplate template = weapon != null ? weapon.WeaponTemplate : null;

                    if (template == null)
                    {
                        return;
                    }

                    __state.Template = template;
                    __state.Dispersion = template.RecolDispersion;
                    __state.Active = true;

                    template.RecolDispersion = Mathf.Max(0, Mathf.RoundToInt(__state.Dispersion * profile.Dispersion));
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning("[RecoilTweaker] dispersion patch failed: " + ex.Message);
                    __state.Active = false;
                }
            }

            private static void Postfix(ref DispersionState __state)
            {
                if (!__state.Active || __state.Template == null)
                {
                    return;
                }

                __state.Template.RecolDispersion = __state.Dispersion;
                __state.Active = false;
            }

            private static void Finalizer(ref DispersionState __state)
            {
                if (!__state.Active || __state.Template == null)
                {
                    return;
                }

                __state.Template.RecolDispersion = __state.Dispersion;
                __state.Active = false;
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

                WeaponProfile profile = Plugin.ActiveProfile;

                if (profile != null)
                {
                    __result *= profile.Sway;
                }
            }
        }

        /// <summary>Handling: the local player's ergonomics only.</summary>
        [HarmonyPatch(typeof(EFT.Player.FirearmController), "get_TotalErgonomics")]
        internal static class ErgonomicsPatch
        {
            private static void Postfix(EFT.Player.FirearmController __instance, ref float __result)
            {
                if (!Plugin.IsLocal(__instance))
                {
                    return;
                }

                WeaponProfile profile = Plugin.ActiveProfile;

                if (profile != null)
                {
                    __result *= profile.Ergonomics;
                }
            }
        }
    }
}
