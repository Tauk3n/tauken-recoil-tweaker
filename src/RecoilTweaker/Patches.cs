using System;
using System.Reflection;
using EFT;
using EFT.Animations;
using EFT.Animations.NewRecoil;
using EFT.Animations.Recoil;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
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

        /// <summary>
        /// Finds one declared method by exact name and parameter count. SPT 5.0 changed several
        /// patch targets (new parameters, renamed properties), so the lookup is by shape instead
        /// of a fragile overload list; declared-only matches what the old [HarmonyPatch] did.
        /// </summary>
        private static MethodBase MethodByName(Type type, string name, int parameterCount)
        {
            System.Collections.Generic.List<MethodInfo> methods = AccessTools.GetDeclaredMethods(type);

            if (methods == null)
            {
                return null;
            }

            for (int i = 0; i < methods.Count; i++)
            {
                MethodInfo method = methods[i];

                if (method.Name == name && method.GetParameters().Length == parameterCount)
                {
                    return method;
                }
            }

            return null;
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

            return Plugin.ProfileFor(held ?? controller.Item);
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
            if (MathUtil.Abs(profile.ClimbLength - 1f) > 0.0005f)
            {
                int stableIndex = MathUtil.RoundToInt(state.StableIndex * profile.ClimbLength);
                template.RecoilStableIndexShot = MathUtil.ClampInt(stableIndex, 1, 30);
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

        internal sealed class NewShotRecoilPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod()
            {
                return MethodByName(typeof(NewRecoilShotEffect), "RecalculateRecoilParamsOnChangeWeapon", 7);
            }

            [PatchPrefix]
            private static void Prefix(WeaponTemplate __0, EFT.Player.FirearmController __2, out ShotState __state)
            {
                ApplyTo(__0, ProfileFor(__2), out __state);
            }

            [PatchPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(ref ShotState __state)
            {
                Revert(ref __state);
            }

            [PatchFinalizer]
            private static Exception Finalizer(Exception __exception, ref ShotState __state)
            {
                Revert(ref __state);

                // Returning the exception keeps the game's own failure intact instead of
                // silently swallowing it (a void finalizer would suppress it entirely).
                return __exception;
            }
        }

        internal sealed class OldShotRecoilPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod()
            {
                return MethodByName(typeof(OldRecoilShotEffect), "RecalculateRecoilParamsOnChangeWeapon", 7);
            }

            [PatchPrefix]
            private static void Prefix(WeaponTemplate __0, EFT.Player.FirearmController __2, out ShotState __state)
            {
                ApplyTo(__0, ProfileFor(__2), out __state);
            }

            [PatchPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(ref ShotState __state)
            {
                Revert(ref __state);
            }

            [PatchFinalizer]
            private static Exception Finalizer(Exception __exception, ref ShotState __state)
            {
                Revert(ref __state);

                return __exception;
            }
        }

        /// <summary>Profile that applies to this weapon instance, or null when it is not ours.</summary>
        private static WeaponProfile HeldProfile(Weapon weapon)
        {
            if (weapon == null || !Equals(Plugin.GetHeldWeapon(), weapon))
            {
                return null;
            }

            return Plugin.ProfileFor(weapon);
        }

        /// <summary>
        /// The real spread of a bullet. FirearmController.Shot builds the shot direction as
        /// direction + Random.insideUnitSphere * (... * barrelDeviation * weaponSpread), so the
        /// value returned here is what decides how far the bullet wanders off the barrel axis.
        /// Template.RecolDispersion is NOT used for that, which is why scaling it did nothing.
        /// In SPT 5.0 the no-argument overload is inlined into GetBarrelDeviation(float), so the
        /// float overload is patched instead: it is the one the game actually calls.
        /// </summary>
        internal sealed class BarrelDeviationPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod()
            {
                return MethodByName(typeof(Weapon), "GetBarrelDeviation", 1);
            }

            [PatchPostfix]
            private static void Postfix(Weapon __instance, ref float __result)
            {
                WeaponProfile profile = HeldProfile(__instance);

                if (profile != null)
                {
                    __result *= MathUtil.Max(0f, profile.Dispersion);
                }
            }
        }

        /// <summary>
        /// Shotguns keep a second spread channel: the game caches Item.TotalShotgunDispersion in
        /// FirearmController on every WeaponModified and uses it for the pellet pattern.
        /// </summary>
        internal sealed class ShotgunDispersionPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod()
            {
                return MethodByName(typeof(EFT.Player.FirearmController), "WeaponModified", 0);
            }

            [PatchPostfix]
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
        internal sealed class SwayPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod()
            {
                return MethodByName(typeof(ProceduralWeaponAnimation), "get_IntensityByAiming", 0);
            }

            [PatchPostfix]
            private static void Postfix(ProceduralWeaponAnimation __instance, ref float __result)
            {
                EFT.Player player = Plugin.MainPlayer();

                if (player == null || !Equals(player.ProceduralWeaponAnimation, __instance))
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
        internal sealed class ErgonomicsPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod()
            {
                return MethodByName(typeof(EFT.Player.FirearmController), "ErgonomicWeightFunc", 0);
            }

            [PatchPostfix]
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

                float vanillaErgonomics = MathUtil.Max(0f, __instance.TotalErgonomics);
                float tweakedErgonomics = MathUtil.Max(0f, vanillaErgonomics * MathUtil.Max(0.05f, profile.Ergonomics));

                float vanillaFactor = 1f - MathUtil.Sqrt(vanillaErgonomics) / 25f;
                float tweakedFactor = 1f - MathUtil.Sqrt(tweakedErgonomics) / 25f;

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
        internal sealed class AimSpeedPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod()
            {
                return MethodByName(typeof(ProceduralWeaponAnimation), "UpdateWeaponVariables", 0);
            }

            [PatchPostfix]
            private static void Postfix(ProceduralWeaponAnimation __instance)
            {
                EFT.Player player = Plugin.MainPlayer();

                if (player == null || !Equals(player.ProceduralWeaponAnimation, __instance))
                {
                    return;
                }

                Weapon held = Plugin.GetHeldWeapon();
                WeaponProfile profile = Plugin.ProfileFor(held);

                Plugin.ApplyAimSpeed(__instance, player.HandsController as EFT.Player.FirearmController, profile);

                // Same moment, same reason: the game just rebuilt the hand rotation process, so the
                // configured return speed has to go back in. Doing it here (instead of a poll) means
                // nothing ever recalculates the recoil while a burst is running.
                WeaponTemplate template = held == null ? null : held.Template;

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
        internal sealed class ConvergencePatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod()
            {
                return MethodByName(typeof(ProceduralWeaponAnimation), "InitWeaponData", 4);
            }

            [PatchPostfix]
            private static void Postfix(ProceduralWeaponAnimation __instance)
            {
                EFT.Player player = Plugin.MainPlayer();

                if (player == null || !Equals(player.ProceduralWeaponAnimation, __instance))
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

                Plugin.ApplyConvergence(__instance, __instance.Shootingg, weapon.Template, profile);
                Plugin.NoteWeaponSetup(weapon);
            }
        }

        /// <summary>
        /// Burst ramp. In SPT 4.x, NewRecoilShotEffect.AddRecoilForce stored
        /// GetMultiplierByShotIndex() (= Clamp(shotIndex, 1, stableIndex)/stableIndex) into
        /// HandRotationRecoil.MultiplayerByShotIndex, so scaling that stored value ramps the
        /// kick of an automatic burst from 1.0 to the profile's Burst value without touching
        /// the single shot strength or the pattern fields.
        /// In SPT 5.0 GetMultiplierByShotIndex is inlined into AddRecoilForce, so the same
        /// multiplication is done in a postfix of AddRecoilForce, right after the value is set.
        /// </summary>
        internal sealed class BurstRampPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod()
            {
                return MethodByName(typeof(NewRecoilShotEffect), "AddRecoilForce", 1);
            }

            [PatchPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(NewRecoilShotEffect __instance)
            {
                try
                {
                    EFT.Player.FirearmController controller = __instance._firearmController;

                    if (!Plugin.IsLocal(controller))
                    {
                        return;
                    }

                    WeaponProfile profile = Plugin.ProfileFor(Plugin.GetHeldWeapon());

                    if (profile == null || MathUtil.Abs(profile.Burst - 1f) < 0.0005f)
                    {
                        return;
                    }

                    int shotIndex = __instance._autoFireShotIndex;
                    int stableIndex = __instance.RecoilStableShotIndex;
                    NewRotationRecoilProcess rotation = __instance.HandRotationRecoil;

                    if (rotation == null)
                    {
                        return;
                    }

                    float t = stableIndex <= 1 ? 0f : MathUtil.Clamp01((shotIndex - 1f) / (stableIndex - 1f));
                    float burst = MathUtil.Clamp(profile.Burst, 0.3f, 1.7f);

                    rotation.MultiplayerByShotIndex *= MathUtil.Lerp(1f, burst, t);
                }
                catch
                {
                    // Never let a cosmetic tweak break the shot pipeline.
                }
            }
        }
    }
}
