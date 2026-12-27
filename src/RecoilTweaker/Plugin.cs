using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using Comfort.Common;
using EFT;
using EFT.Animations;
using EFT.Animations.NewRecoil;
using EFT.Animations.Recoil;
using EFT.Communications;
using EFT.InventoryLogic;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace RecoilTweaker
{
    /// <summary>
    /// Client-side recoil tweaker with per-weapon profiles.
    ///
    /// Nothing is written to the item database and no template is left modified:
    /// the multipliers are only applied around the local player's own recoil
    /// calculations, then everything is restored. Bots, loot and traders are not
    /// affected.
    /// </summary>
    [BepInPlugin(Guid, PluginName, Version)]
    public class Plugin : BasePlugin
    {
        internal const string Guid = "tauken.recoil.tweaker.client";
        internal const string PluginName = "Tauken's Recoil Tweaker";
        internal const string Version = "3.0.0";

        internal static Plugin Instance;

        // BepInEx 6's BasePlugin has an instance property named Log. A static field with the
        // same name would hide it, so it is reintroduced explicitly as the mod's shared logger.
        internal static new BepInEx.Logging.ManualLogSource Log;

        /// <summary>Folder the mod DLL lives in (BepInEx/plugins/RecoilTweaker).</summary>
        internal static string PluginDirectory = ".";

        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<Preset> PresetEntry;
        internal static ConfigEntry<float> Vertical;
        internal static ConfigEntry<float> Horizontal;
        internal static ConfigEntry<float> Dispersion;
        internal static ConfigEntry<float> Camera;
        internal static ConfigEntry<float> Sway;
        internal static ConfigEntry<float> Convergence;
        internal static ConfigEntry<float> Ergonomics;

        internal static ConfigEntry<float> ClimbLength;
        internal static ConfigEntry<float> ReturnCurve;
        internal static ConfigEntry<float> Burst;

        internal static ConfigEntry<float> HipVertical;
        internal static ConfigEntry<float> HipHorizontal;
        internal static ConfigEntry<float> HipDispersion;
        internal static ConfigEntry<float> HipCamera;
        internal static ConfigEntry<float> HipSway;
        internal static ConfigEntry<float> HipConvergence;
        internal static ConfigEntry<float> HipErgonomics;
        internal static ConfigEntry<float> HipClimbLength;
        internal static ConfigEntry<float> HipReturnCurve;
        internal static ConfigEntry<float> HipBurst;
        internal static ConfigEntry<bool> ApplyButton;


        private const float PollInterval = 0.25f;
        private float _nextPoll;
        private string _loadedTemplateId;
        private bool _suppress;

        /// <summary>Aiming state the cached profile was built for.</summary>
        private bool _lastAiming;
        private bool _aimingPending;
        private float _aimingSince;
        private float _refreshAt;
        private int _refreshTries;

        /// <summary>Weapon the game itself set up last, and when.</summary>
        private static string _setupTemplateId;
        private static float _setupAt;



        /// <summary>Weapon whose profile is currently loaded into the F12 controls.</summary>
        private string _slidersTemplateId;

        /// <summary>Profile of the weapon in hands, cached for the per-frame patches.</summary>
        internal static WeaponProfile CachedProfile { get; set; }

        private static string _stanceCacheId;
        private static bool _stanceCacheAiming;
        private static WeaponProfile _stanceCacheProfile;

        /// <summary>Forgets the stance resolved on the fly; call after every profile change.</summary>
        private static void InvalidateStanceCache()
        {
            _stanceCacheId = null;
            _stanceCacheProfile = null;
        }

        private ModRunner _runner;

        public override void Load()
        {
            Instance = this;
            Log = base.Log;

            try
            {
                string location = typeof(Plugin).Assembly.Location;

                if (!string.IsNullOrEmpty(location))
                {
                    PluginDirectory = System.IO.Path.GetDirectoryName(location) ?? ".";
                }
            }
            catch
            {
                PluginDirectory = System.IO.Path.Combine(BepInEx.Paths.PluginPath, "RecoilTweaker");
            }

            // 2.1.0 merged two F12 sections into "2. ADS recoil": keep the values a player
            // already tuned by renaming the old section headers before the sliders are bound.
            MigrateSectionNames();

            // Sliders are rewritten on every weapon swap (the profile of the new gun is pushed
            // into the menu), and with SaveOnConfigSet each of those writes would rewrite the
            // .cfg file. Save explicitly instead: on "Set changes" and on quit.
            Config.SaveOnConfigSet = false;

            Enabled = Config.Bind("1. General", "Mod enabled", true,
                new ConfigDescription("Master switch. Off = the game's own recoil, nothing is touched.",
                    null, new ConfigurationManagerAttributes { Order = 10 }));

            PresetEntry = Config.Bind("1. General", "Preset", Preset.Vanilla,
                new ConfigDescription("Whole recoil feel in one click: Vanilla = untouched, Soft = gentle, Balanced = middle ground, Sharp = punchy and climbing, Laser = maximum control. Writes every slider in both recoil blocks; move any slider to get Custom.",
                    null, new ConfigurationManagerAttributes { Order = 20 }));

            Vertical = Config.Bind("2. ADS recoil", "Vertical recoil", 1f,
                new ConfigDescription("How hard the barrel kicks up. 0.8 = 20% less climb, 1.2 = 20% more.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 20 }));

            Horizontal = Config.Bind("2. ADS recoil", "Horizontal recoil", 1f,
                new ConfigDescription("Sideways kick. 0.7 = 30% less left-right sway.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 21 }));

            Dispersion = Config.Bind("2. ADS recoil", "Dispersion", 1f,
                new ConfigDescription("Random spread of each shot. 0.5 = twice tighter, 2.0 = twice wider.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 22 }));

            Camera = Config.Bind("2. ADS recoil", "Camera kick", 1f,
                new ConfigDescription("How much the camera punches with each shot.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 23 }));

            Sway = Config.Bind("2. ADS recoil", "Aim sway", 1f,
                new ConfigDescription("How much the sight drifts while aiming down the sights.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 24 }));

            Convergence = Config.Bind("2. ADS recoil", "Convergence", 1f,
                new ConfigDescription("How fast the barrel settles back after a shot. Higher = snappier.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 25 }));

            Ergonomics = Config.Bind("2. ADS recoil", "Ergonomics", 1f,
                new ConfigDescription("Weapon handling: come up to the sights faster, less weight penalty.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 26 }));

            ClimbLength = Config.Bind("2. ADS recoil", "Climb length", 1f,
                new ConfigDescription("How many shots the barrel keeps climbing before the burst settles. 0.5 = settles twice as fast, 2.0 = climbs twice as long.",
                    new AcceptableValueRange<float>(0.25f, 3f), new ConfigurationManagerAttributes { Order = 27 }));

            Burst = Config.Bind("2. ADS recoil", "Burst ramp", 1f,
                new ConfigDescription("Kick of the later shots in a burst. 0.7 = later shots are softer, 1.3 = they hit harder.",
                    new AcceptableValueRange<float>(0.3f, 1.7f), new ConfigurationManagerAttributes { Order = 28 }));

            ReturnCurve = Config.Bind("2. ADS recoil", "Return curve", 1f,
                new ConfigDescription("How far the barrel wanders off the straight return path. Vanilla values are tiny, so only values above 2.0 are noticeable.",
                    new AcceptableValueRange<float>(0.1f, 5f), new ConfigurationManagerAttributes { Order = 29 }));

            HipVertical = Config.Bind("3. Hipfire recoil", "Vertical recoil", 1f,
                new ConfigDescription("Barrel kick up while shooting from the hip. 0.8 = 20% less climb, 1.2 = 20% more.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 10 }));

            HipHorizontal = Config.Bind("3. Hipfire recoil", "Horizontal recoil", 1f,
                new ConfigDescription("Sideways kick while shooting from the hip.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 11 }));

            HipDispersion = Config.Bind("3. Hipfire recoil", "Dispersion", 1f,
                new ConfigDescription("Random spread of each shot from the hip.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 12 }));

            HipCamera = Config.Bind("3. Hipfire recoil", "Camera kick", 1f,
                new ConfigDescription("Camera punch per shot from the hip.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 13 }));

            HipSway = Config.Bind("3. Hipfire recoil", "Aim sway", 1f,
                new ConfigDescription("Sight drift from the hip.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 14 }));

            HipConvergence = Config.Bind("3. Hipfire recoil", "Convergence", 1f,
                new ConfigDescription("How fast the barrel settles after a hipfire shot.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 15 }));

            HipErgonomics = Config.Bind("3. Hipfire recoil", "Ergonomics", 1f,
                new ConfigDescription("Weapon handling while firing from the hip.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 16 }));

            HipClimbLength = Config.Bind("3. Hipfire recoil", "Climb length", 1f,
                new ConfigDescription("How many hipfire shots the barrel keeps climbing.",
                    new AcceptableValueRange<float>(0.25f, 3f), new ConfigurationManagerAttributes { Order = 17 }));

            HipBurst = Config.Bind("3. Hipfire recoil", "Burst ramp", 1f,
                new ConfigDescription("Kick of the later hipfire shots in a burst.",
                    new AcceptableValueRange<float>(0.3f, 1.7f), new ConfigurationManagerAttributes { Order = 18 }));

            HipReturnCurve = Config.Bind("3. Hipfire recoil", "Return curve", 1f,
                new ConfigDescription("Barrel wander off the return path after a hipfire shot.",
                    new AcceptableValueRange<float>(0.1f, 5f), new ConfigurationManagerAttributes { Order = 19 }));

            ApplyButton = Config.Bind("4. Apply", "Set changes", false,
                new ConfigDescription("Applies the sliders to the weapon in your hands and remembers them for it.",
                    null, new ConfigurationManagerAttributes { Order = 10, CustomDrawer = DrawApplyButton }));



            Config.SettingChanged += OnSettingChanged;

            ProfileStore.EnsureLoaded();

            // SPT 5.0 runs on IL2CPP: the runner is a managed class injected into the game's
            // IL2CPP runtime, and its Update/OnDestroy are called by Unity like any other
            // MonoBehaviour. It replaces the Update/OnDestroy methods of the old BepInEx 5 plugin.
            try
            {
                Il2CppInjection.RegisterAll(typeof(Plugin).Assembly, Log);
            }
            catch (Exception ex)
            {
                Log.LogWarning("[RecoilTweaker] type injection failed: " + ex.Message);
            }

            _runner = AddComponent<ModRunner>();

            EnablePatches();

            Log.LogInfo("[RecoilTweaker] loaded; per-weapon profiles in " +
                        System.IO.Path.Combine(PluginDirectory, "weapons.json"));
        }

        /// <summary>
        /// Enables every patch explicitly. SPT 5.0 disables mods that call Harmony's PatchAll
        /// directly; ModulePatch is its supported wrapper (it also reports missing targets and is
        /// understood by the IL2CPP analyzer). A patch that cannot be installed is logged and
        /// skipped so one changed game method does not take the whole mod down.
        /// </summary>
        private void EnablePatches()
        {
            EnablePatch(new Patches.NewShotRecoilPatch(), "NewShotRecoil");
            EnablePatch(new Patches.OldShotRecoilPatch(), "OldShotRecoil");
            EnablePatch(new Patches.BarrelDeviationPatch(), "BarrelDeviation");
            EnablePatch(new Patches.ShotgunDispersionPatch(), "ShotgunDispersion");
            EnablePatch(new Patches.SwayPatch(), "Sway");
            EnablePatch(new Patches.ErgonomicsPatch(), "Ergonomics");
            EnablePatch(new Patches.AimSpeedPatch(), "AimSpeed");
            EnablePatch(new Patches.ConvergencePatch(), "Convergence");
            EnablePatch(new Patches.BurstRampPatch(), "BurstRamp");
        }

        private static void EnablePatch(ModulePatch patch, string name)
        {
            try
            {
                patch.Enable();
            }
            catch (Exception ex)
            {
                Log.LogWarning("[RecoilTweaker] patch " + name + " not installed: " + ex.Message);
            }
        }

        /// <summary>
        /// Renames the F12 sections of builds before 2.1.0 so their values are not lost when the
        /// weapon and character sliders were merged into one list.
        /// </summary>
        private void MigrateSectionNames()
        {
            try
            {
                string path = Config.ConfigFilePath;

                if (!System.IO.File.Exists(path))
                {
                    return;
                }

                string text = System.IO.File.ReadAllText(path);

                if (!text.Contains("[2. Weapon]") && !text.Contains("[3. Character]") &&
                    !text.Contains("[2. Recoil features]") && !text.Contains("[3. Apply]"))
                {
                    return;
                }

                text = text.Replace("[2. Weapon]", "[2. ADS recoil]")
                    .Replace("[3. Character]", "[2. ADS recoil]")
                    .Replace("[2. Recoil features]", "[2. ADS recoil]")
                    .Replace("[3. Apply]", "[4. Apply]");

                System.IO.File.WriteAllText(path, text);
                Config.Reload();
            }
            catch (Exception ex)
            {
                Log.LogWarning("[RecoilTweaker] could not rename the old config sections: " + ex.Message);
            }
        }

        /// <summary>Writes the F12 state to the .cfg (SaveOnConfigSet is off to avoid churn).</summary>
        internal void SaveConfigOnShutdown()
        {
            try
            {
                Config.Save();
            }
            catch (Exception ex)
            {
                Log.LogWarning("[RecoilTweaker] could not save config on shutdown: " + ex.Message);
            }
        }

        public override bool Unload()
        {
            SaveConfigOnShutdown();
            return true;
        }

        private void OnSettingChanged(object sender, SettingChangedEventArgs args)
        {
            try
            {
                HandleSettingChanged(args);
            }
            catch (Exception ex)
            {
                Log.LogWarning("[RecoilTweaker] setting change failed: " + ex.Message);
            }
        }

        private void HandleSettingChanged(SettingChangedEventArgs args)
        {
            if (_suppress || args == null || args.ChangedSetting == null)
            {
                return;
            }

            ConfigEntryBase setting = args.ChangedSetting;

            if (ReferenceEquals(setting, Enabled))
            {
                Weapon held = GetHeldWeapon();

                if (held != null)
                {
                    RefreshHeldWeapon(held, ActiveProfile);
                }

                return;
            }

            if (ReferenceEquals(setting, PresetEntry))
            {
                // One preset covers the whole feel: it writes every slider below.
                ApplyPresetValues(PresetEntry.Value);
                return;
            }

            if (ReferenceEquals(setting, Vertical) || ReferenceEquals(setting, Horizontal) ||
                ReferenceEquals(setting, Dispersion) || ReferenceEquals(setting, Camera) ||
                ReferenceEquals(setting, Sway) || ReferenceEquals(setting, Convergence) ||
                ReferenceEquals(setting, Ergonomics) || ReferenceEquals(setting, ClimbLength) ||
                ReferenceEquals(setting, Burst) || ReferenceEquals(setting, ReturnCurve) ||
                ReferenceEquals(setting, HipVertical) || ReferenceEquals(setting, HipHorizontal) ||
                ReferenceEquals(setting, HipDispersion) || ReferenceEquals(setting, HipCamera) ||
                ReferenceEquals(setting, HipSway) || ReferenceEquals(setting, HipConvergence) ||
                ReferenceEquals(setting, HipErgonomics) || ReferenceEquals(setting, HipClimbLength) ||
                ReferenceEquals(setting, HipBurst) || ReferenceEquals(setting, HipReturnCurve))
            {
                // A hand-made mix is not a preset any more.
                SetPresetEntry(Preset.Custom);
            }
        }

        private void SetPresetEntry(Preset preset)
        {
            if (PresetEntry.Value == preset)
            {
                return;
            }

            _suppress = true;

            try
            {
                PresetEntry.Value = preset;
            }
            finally
            {
                _suppress = false;
            }
        }

        /// <summary>Called by the injected runner every frame; exceptions must not escape into Unity.</summary>
        internal void Tick()
        {
            try
            {
                TickCore();
            }
            catch (Exception ex)
            {
                Log.LogWarning("[RecoilTweaker] update failed: " + ex.Message);
            }
        }

        private void TickCore()
        {
            if (Time.time < _nextPoll)
            {
                return;
            }

            _nextPoll = Time.time + PollInterval;

            Weapon weapon = GetHeldWeapon();

            if (weapon == null)
            {
                if (_loadedTemplateId != null)
                {
                    _loadedTemplateId = null;
                    CachedProfile = null;
                }

                return;
            }

            string templateId = TemplateIdOf(weapon);

            if (templateId == null)
            {
                return;
            }

            if (templateId != _loadedTemplateId)
            {
                _loadedTemplateId = templateId;

                // A weapon that has never been configured starts from the Soft preset instead of
                // Vanilla, so the first time it is taken in hands it already feels right.
                if (!ProfileStore.Has(templateId))
                {
                    WeaponProfile soft = ProfileStore.Soft();

                    soft.Name = SavedName(weapon);
                    ProfileStore.Put(templateId, soft);

                    Log.LogInfo("[RecoilTweaker] new weapon " + templateId + " (" + soft.Name +
                                ") -> default preset Soft");
                }

                LoadProfileIntoSliders(templateId);
                _refreshAt = Time.time + 0.2f;
                _refreshTries = 0;

                // No forced refresh here. The game recalculates the recoil parameters itself when a
                // weapon comes into hands (InitWeaponData -> SubscribeToWeapon ->
                // OnWeaponParametersChanged) and our prefixes are already in that path, so the saved
                // profile is applied anyway. Repeating the calculation from here was a 2.0.2
                // regression: the extra RecalculateRecoilParamsOnChangeWeapon ran while
                // IncomingRotationStrengthMultiplier was still wound up by the previous weapon's
                // shots, which produced a one-off kick far above vanilla right after a weapon swap.
            }

            // Stance switch: the recoil parameters are baked when the game recalculates them, so
            // changing between aiming and hipfire has to re-run that calculation. It waits for the
            SyncStance(weapon);
            ApplyPendingRefresh(weapon);
        }


        /// <summary>
        /// The game recalculates the recoil parameters only while the weapon is being set up, and
        /// at that moment the controller can still report the weapon that was in hands before.
        /// One refresh shortly after the swap makes sure the weapon in hands got its numbers.
        /// </summary>
        private void ApplyPendingRefresh(Weapon weapon)
        {
            if (_refreshAt <= 0f || Time.time < _refreshAt)
            {
                return;
            }

            if (!Enabled.Value || _loadedTemplateId == null || !Equals(GetHeldWeapon(), weapon))
            {
                _refreshAt = 0f;

                return;
            }

            // The setup path already recalculated the recoil with this weapon, so there is
            // nothing to repair - and a second reset would only restart the climb.
            if (string.Equals(_setupTemplateId, _loadedTemplateId, StringComparison.OrdinalIgnoreCase) &&
                Time.time - _setupAt < 1.5f)
            {
                _refreshAt = 0f;

                return;
            }

            // Never recalculate in the middle of a burst: the process reset restarts the climb.
            // After a few tries the shot counter is assumed to be stale, so the refresh happens
            // anyway instead of waiting for a burst that never ends.
            if (BurstInProgress() && _refreshTries < 5)
            {
                _refreshTries++;
                _refreshAt = Time.time + 0.2f;

                return;
            }

            _refreshAt = 0f;

            WeaponProfile profile = ProfileFor(weapon);

            if (profile != null)
            {
                Log.LogInfo("[RecoilTweaker] " + _loadedTemplateId +
                            ": no recalculation after the weapon swap, applying the profile");
                RefreshHeldWeapon(weapon, profile);
            }
        }

        /// <summary>Remembers that the game recalculated the recoil for this weapon by itself.</summary>
        internal static void NoteWeaponSetup(Weapon weapon)
        {
            if (weapon == null)
            {
                return;
            }

            _setupTemplateId = TemplateIdOf(weapon);
            _setupAt = Time.time;
        }

        /// <summary>True while an automatic burst is still running.</summary>
        private static bool BurstInProgress()
        {
            try
            {
                EFT.Player player = MainPlayer();
                ProceduralWeaponAnimation pwa = player == null ? null : player.ProceduralWeaponAnimation;
                ShotEffector effector = pwa == null ? null : pwa.Shootingg;
                IRecoilShotEffect effect = effector == null ? null : effector.CurrentRecoilEffect;
                NewRecoilShotEffect newEffect = effect == null ? null : effect.TryCast<NewRecoilShotEffect>();

                return newEffect != null && newEffect._autoFireShotIndex > 1;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>F12 drawer for "Set changes": a button, not a checkbox.</summary>
        private static void DrawApplyButton(ConfigEntryBase entry)
        {
            try
            {
                GUILayoutOption[] options = new GUILayoutOption[]
                {
                    GUILayout.ExpandWidth(true),
                    GUILayout.Height(24f)
                };

                if (GUILayout.Button("Set changes", options))
                {
                    if (Instance != null)
                    {
                        Instance.Commit();
                    }
                }
            }
            catch (Exception ex)
            {
                Log.LogWarning("[RecoilTweaker] apply button draw failed: " + ex.Message);
            }
        }

        /// <summary>Puts the saved profile of a weapon into the F12 controls.</summary>
        private void LoadProfileIntoSliders(string templateId)
        {
            WeaponProfile profile = ProfileStore.Get(templateId);

            _suppress = true;

            try
            {
                PresetEntry.Value = profile.IsVanilla && !ProfileStore.Has(templateId) ? Preset.Vanilla : profile.Preset;
                Vertical.Value = profile.Vertical;
                Horizontal.Value = profile.Horizontal;
                Dispersion.Value = profile.Dispersion;
                Camera.Value = profile.Camera;
                Sway.Value = profile.Sway;
                Convergence.Value = profile.Convergence;
                Ergonomics.Value = profile.Ergonomics;
                ClimbLength.Value = profile.ClimbLength;
                ReturnCurve.Value = profile.ReturnCurve;
                Burst.Value = profile.Burst;

                HipVertical.Value = profile.HipVertical;
                HipHorizontal.Value = profile.HipHorizontal;
                HipDispersion.Value = profile.HipDispersion;
                HipCamera.Value = profile.HipCamera;
                HipSway.Value = profile.HipSway;
                HipConvergence.Value = profile.HipConvergence;
                HipErgonomics.Value = profile.HipErgonomics;
                HipClimbLength.Value = profile.HipClimbLength;
                HipBurst.Value = profile.HipBurst;
                HipReturnCurve.Value = profile.HipReturnCurve;
            }
            finally
            {
                _suppress = false;
            }

            _lastAiming = AimingNow();
            _slidersTemplateId = templateId;
            CachedProfile = EffectiveStance(profile);
            InvalidateStanceCache();

            Log.LogInfo("[RecoilTweaker] weapon " + templateId + " -> preset " + profile.Preset +
                        (profile.IsVanilla ? " (vanilla)" : " (v " + profile.Vertical.ToString("0.##") +
                        " / h " + profile.Horizontal.ToString("0.##") + ")"));
        }

        /// <summary>Writes the preset values into the sliders without applying them yet.</summary>
        private void ApplyPresetValues(Preset preset)
        {
            WeaponProfile source;

            if (!ProfileStore.TryPreset(preset, out source))
            {
                return;
            }

            _suppress = true;

            try
            {
                Vertical.Value = source.Vertical;
                Horizontal.Value = source.Horizontal;
                Dispersion.Value = source.Dispersion;
                Camera.Value = source.Camera;
                Sway.Value = source.Sway;
                Convergence.Value = source.Convergence;
                Ergonomics.Value = source.Ergonomics;
                ClimbLength.Value = source.ClimbLength;
                Burst.Value = source.Burst;
                ReturnCurve.Value = source.ReturnCurve;

                HipVertical.Value = source.HipVertical;
                HipHorizontal.Value = source.HipHorizontal;
                HipDispersion.Value = source.HipDispersion;
                HipCamera.Value = source.HipCamera;
                HipSway.Value = source.HipSway;
                HipConvergence.Value = source.HipConvergence;
                HipErgonomics.Value = source.HipErgonomics;
                HipClimbLength.Value = source.HipClimbLength;
                HipBurst.Value = source.HipBurst;
                HipReturnCurve.Value = source.HipReturnCurve;
            }
            finally
            {
                _suppress = false;
            }
        }

        /// <summary>"Set changes": remembers the sliders for the weapon in hands and applies them now.</summary>
        private void Commit()
        {
            Weapon weapon = GetHeldWeapon();

            if (weapon == null)
            {
                Notify("Recoil: no weapon in hands");
                return;
            }

            string templateId = TemplateIdOf(weapon);

            if (templateId == null)
            {
                Notify("Recoil: unknown weapon");
                return;
            }

            if (!string.Equals(_slidersTemplateId, templateId, StringComparison.OrdinalIgnoreCase))
            {
                LoadProfileIntoSliders(templateId);
                Notify("Recoil: " + ShortName(weapon) + " loaded, press Set changes again");

                return;
            }

            WeaponProfile profile = new WeaponProfile
            {
                Name = SavedName(weapon),
                Preset = PresetEntry.Value,
                Vertical = Vertical.Value,
                Horizontal = Horizontal.Value,
                Dispersion = Dispersion.Value,
                Camera = Camera.Value,
                Sway = Sway.Value,
                Convergence = Convergence.Value,
                Ergonomics = Ergonomics.Value,
                ClimbLength = ClimbLength.Value,
                ReturnCurve = ReturnCurve.Value,
                Burst = Burst.Value,
                HipVertical = HipVertical.Value,
                HipHorizontal = HipHorizontal.Value,
                HipDispersion = HipDispersion.Value,
                HipCamera = HipCamera.Value,
                HipSway = HipSway.Value,
                HipConvergence = HipConvergence.Value,
                HipErgonomics = HipErgonomics.Value,
                HipClimbLength = HipClimbLength.Value,
                HipBurst = HipBurst.Value,
                HipReturnCurve = HipReturnCurve.Value,
                Schema = ProfileStore.CurrentSchema
            };

            ProfileStore.Put(templateId, profile);
            _lastAiming = AimingNow();
            CachedProfile = EffectiveStance(profile);
            InvalidateStanceCache();

            try
            {
                Config.Save();
            }
            catch (Exception ex)
            {
                Log.LogWarning("[RecoilTweaker] could not save config: " + ex.Message);
            }

            Log.LogInfo("[RecoilTweaker] set changes for " + templateId + " (" + profile.Name + "): preset " +
                        profile.Preset + ", vertical " + profile.Vertical.ToString("0.###") +
                        ", horizontal " + profile.Horizontal.ToString("0.###") +
                        ", dispersion " + profile.Dispersion.ToString("0.###") +
                        ", camera " + profile.Camera.ToString("0.###") +
                        ", sway " + profile.Sway.ToString("0.###") +
                        ", convergence " + profile.Convergence.ToString("0.###") +
                        ", ergonomics " + profile.Ergonomics.ToString("0.###") +
                        ", climb " + profile.ClimbLength.ToString("0.###") +
                        ", returnCurve " + profile.ReturnCurve.ToString("0.###") +
                        ", burst " + profile.Burst.ToString("0.###"));

            RefreshHeldWeapon(weapon, EffectiveStance(profile));

            Notify(profile.IsVanilla
                ? "Recoil: " + ShortName(weapon) + " is vanilla"
                : "Recoil: " + ShortName(weapon) + " set (v " + profile.Vertical.ToString("0.##") + ", h " +
                  profile.Horizontal.ToString("0.##") + ")");
        }

        /// <summary>Re-runs the game's own recoil parameter calculation so the change is felt immediately.</summary>
        internal static void RefreshHeldWeapon(Weapon weapon, WeaponProfile profile)
        {
            try
            {
                EFT.Player player = MainPlayer();

                if (player == null || weapon == null)
                {
                    return;
                }

                ProceduralWeaponAnimation pwa = player.ProceduralWeaponAnimation;

                if (pwa == null)
                {
                    return;
                }

                ShotEffector effector = pwa.Shootingg;

                if (effector == null)
                {
                    return;
                }

                EFT.Player.FirearmController controller = player.HandsController as EFT.Player.FirearmController;

                // Nothing may be applied while the mod is off; passing null restores vanilla
                // values, so turning the switch off also undoes a previous change immediately.
                if (!Enabled.Value)
                {
                    profile = null;
                }

                // The ergonomic weight has to be recomputed first: the aim speed below is derived from it.
                if (controller != null)
                {
                    controller.RecalculateErgonomic();
                }

                // One recalculation only. UpdateWeaponVariables already calls OnWeaponParametersChanged,
                // and a second pass in the same frame resets the hand rotation twice - that is what made
                // repeated weapon/stance switches feel like the old numbers were mixed in.
                pwa.UpdateWeaponVariables();

                ApplyConvergence(pwa, effector, weapon.Template, profile);
                ApplyShotgunDispersion(controller, profile);
            }
            catch (Exception ex)
            {
                Log.LogWarning("[RecoilTweaker] refresh failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Shotguns keep a second spread channel: the game copies Item.TotalShotgunDispersion into
        /// the firearm controller on every WeaponModified and uses it for the pellet pattern.
        /// We rewrite that copy so a slider change is felt without re-equipping the weapon.
        /// </summary>
        internal static void ApplyShotgunDispersion(EFT.Player.FirearmController controller, WeaponProfile profile)
        {
            try
            {
                if (controller == null)
                {
                    return;
                }

                Weapon weapon = controller.Item;

                if (weapon == null)
                {
                    return;
                }

                float multiplier = profile != null && !profile.IsVanilla ? MathUtil.Max(0f, profile.Dispersion) : 1f;

                // SPT 5.0 exposes the cached value as a real property instead of the old
                // compiler-generated float_4 field, so no reflection is needed here any more.
                controller.ShotgunDispersion = weapon.TotalShotgunDispersion * multiplier;
            }
            catch (Exception ex)
            {
                Log.LogWarning("[RecoilTweaker] shotgun dispersion refresh failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Convergence lives in the return speed of the hand rotation process, which the
        /// game computes from the template and the global aiming config. We rebuild that
        /// single number with our multiplier on top.
        /// </summary>
        internal static void ApplyConvergence(ProceduralWeaponAnimation pwa, ShotEffector effector,
            WeaponTemplate template, WeaponProfile profile)
        {
            if (pwa == null || effector == null || template == null)
            {
                return;
            }

            try
            {
                IRecoilShotEffect effect = effector.CurrentRecoilEffect;

                if (effect == null)
                {
                    return;
                }

                RotationRecoilProcessBase rotation = effect.HandRotationRecoilEffect;

                if (rotation == null)
                {
                    return;
                }

                float baseConvergence = pwa.Aiming != null ? pwa.Aiming.RecoilConvergenceMult : 1f;
                float ours = profile != null ? MathUtil.Max(0.01f, profile.Convergence) : 1f;

                rotation.ReturnSpeed = template.RecoilReturnSpeedHandRotation *
                                       MathUtil.Max(0.01f, baseConvergence) *
                                       ours;

            }
            catch (Exception ex)
            {
                Log.LogWarning("[RecoilTweaker] convergence refresh failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Aiming speed (how fast the weapon comes up) is not built from the ergonomic weight we
        /// patch for handling: ProceduralWeaponAnimation.UpdateWeaponVariables computes it as
        /// 1 / Lerp(maxTime, minTime, curve(TotalErgonomics / 100)), where maxTime and minTime are
        /// interpolated between the light and heavy weapon times by the weapon's TotalWeight.
        /// We rebuild exactly those two interpolations with the scaled stat and put the ratio of
        /// the old and new aiming time on top of the value the game just calculated.
        /// In SPT 5.0 _aimingSpeed and _aimSwayBlender are real properties, not fields.
        /// </summary>
        internal static void ApplyAimSpeed(ProceduralWeaponAnimation pwa,
            EFT.Player.FirearmController controller, WeaponProfile profile)
        {
            if (pwa == null || controller == null)
            {
                return;
            }

            Weapon weapon = controller.Item;
            EFT.GlobalConfiguration.AimingConfiguration aiming = pwa.Aiming;

            if (weapon == null || aiming == null)
            {
                return;
            }

            float multiplier = profile != null && !profile.IsVanilla
                ? MathUtil.Max(0.05f, profile.Ergonomics)
                : 1f;

            if (MathUtil.Abs(multiplier - 1f) < 0.001f)
            {
                return;
            }

            float weightFactor = MathUtil.InverseLerp(aiming.LightWeight, aiming.HeavyWeight, weapon.TotalWeight);
            float maxTime = MathUtil.Lerp(aiming.MaxTimeLight, aiming.MaxTimeHeavy, weightFactor);
            float minTime = MathUtil.Lerp(aiming.MinTimeLight, aiming.MinTimeHeavy, weightFactor);

            float vanillaErgonomics = MathUtil.Max(0f, controller.TotalErgonomics);
            float timeOld = MathUtil.Lerp(maxTime, minTime, ErgonomicsCurve(vanillaErgonomics / 100f));
            float timeNew = MathUtil.Lerp(maxTime, minTime,
                ErgonomicsCurve(MathUtil.Clamp01(vanillaErgonomics * multiplier / 100f)));

            if (timeOld <= 0.0001f || timeNew <= 0.0001f)
            {
                return;
            }

            float speed = pwa._aimingSpeed * MathUtil.Clamp(timeOld / timeNew, 0.2f, 5f);

            pwa._aimingSpeed = speed;

            // The sway blender runs with SwayFalloff / aiming speed, so it has to follow the new speed.
            if (speed > 0.0001f)
            {
                EFT.Player.ValueBlender blender = pwa._aimSwayBlender;

                if (blender != null)
                {
                    blender.Speed = pwa.SwayFalloff / speed;
                }
            }
        }

        private static float ErgonomicsCurve(float normalized)
        {
            normalized = MathUtil.Clamp01(normalized);

            return normalized >= 0.25f
                ? 2f * normalized - normalized * normalized
                : 0.25f + 3f * normalized * normalized;
        }

        internal static EFT.Player MainPlayer()
        {
            GameWorld world = Singleton<GameWorld>.Instance;

            return world != null ? world.MainPlayer : null;
        }

        /// <summary>Weapon currently held by the local player, or null.</summary>
        internal static Weapon GetHeldWeapon()
        {
            try
            {
                EFT.Player player = MainPlayer();

                if (player == null)
                {
                    return null;
                }

                EFT.Player.FirearmController controller = player.HandsController as EFT.Player.FirearmController;

                return controller != null ? controller.Item : null;
            }
            catch
            {
                return null;
            }
        }

        private static Item _lastItem;
        private static string _lastItemId;

        internal static string TemplateIdOf(Item item)
        {
            if (item == null)
            {
                return null;
            }

            // This is called for every shot and from the recoil/sway getters, so the string
            // allocation is cached per item instead of being repeated on every call.
            if (Equals(item, _lastItem) && _lastItemId != null)
            {
                return _lastItemId;
            }

            try
            {
                string id = item.StringTemplateId;
                _lastItem = item;
                _lastItemId = id;

                return id;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>True when the player is currently aiming down the sights.</summary>
        internal static bool AimingNow()
        {
            try
            {
                EFT.Player player = MainPlayer();

                if (player == null)
                {
                    return false;
                }

                EFT.Player.FirearmController controller = player.HandsController as EFT.Player.FirearmController;

                return controller != null && controller.IsAiming;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// The stored profile with the multipliers of the current stance in the regular fields:
        /// aiming uses the ADS block, hipfire copies the hipfire block over. Returning a copy per
        /// stance keeps every patch unchanged - they always read the same ten fields.
        /// </summary>
        internal static WeaponProfile EffectiveStance(WeaponProfile profile)
        {
            if (profile == null || AimingNow())
            {
                return profile;
            }

            WeaponProfile hip = profile.Clone();

            hip.Vertical = profile.HipVertical;
            hip.Horizontal = profile.HipHorizontal;
            hip.Dispersion = profile.HipDispersion;
            hip.Camera = profile.HipCamera;
            hip.Sway = profile.HipSway;
            hip.Convergence = profile.HipConvergence;
            hip.Ergonomics = profile.HipErgonomics;
            hip.ClimbLength = profile.HipClimbLength;
            hip.ReturnCurve = profile.HipReturnCurve;
            hip.Burst = profile.HipBurst;

            return hip;
        }

        /// <summary>
        /// Rebuilds the cached profile when the stance changed and applies it at once - also in the
        /// middle of a burst, so raising the sights switches the numbers immediately.
        /// </summary>
        private void SyncStance(Weapon weapon)
        {
            if (weapon == null || _loadedTemplateId == null)
            {
                return;
            }

            bool aiming = AimingNow();

            if (aiming == _lastAiming)
            {
                _aimingPending = aiming;
                _aimingSince = Time.time;

                return;
            }

            // IsAiming flickers while the weapon is being raised, and every switch rebuilds the
            // recoil, so only a stance that stays put for a moment counts.
            if (_aimingPending != aiming)
            {
                _aimingPending = aiming;
                _aimingSince = Time.time;

                return;
            }

            if (Time.time - _aimingSince < 0.15f)
            {
                return;
            }

            _lastAiming = aiming;

            CachedProfile = EffectiveStance(ProfileStore.Get(_loadedTemplateId));

            if (Enabled.Value && CachedProfile != null && !CachedProfile.IsVanilla)
            {
                RecoilProcessBase rotation = HandRotation();

                Vector3 offset = rotation == null ? Vector3.zero : rotation.Current;

                RefreshHeldWeapon(weapon, CachedProfile);

                if (rotation != null)
                {
                    rotation.Current = offset;
                }

                return;
            }

            RefreshHeldWeapon(weapon, null);
        }

        /// <summary>The hand rotation process of the local player, or null when nothing is held.</summary>
        private static RotationRecoilProcessBase HandRotation()
        {
            try
            {
                EFT.Player player = MainPlayer();
                ProceduralWeaponAnimation pwa = player == null ? null : player.ProceduralWeaponAnimation;
                ShotEffector effector = pwa == null ? null : pwa.Shootingg;
                IRecoilShotEffect effect = effector == null ? null : effector.CurrentRecoilEffect;

                return effect == null ? null : effect.HandRotationRecoilEffect;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Profile of the given item, resolved from the saved profiles on every call.
        /// Deliberately independent of the F12 state: the game may recalculate recoil while
        /// the menu still shows the previous weapon, and then the old values would be applied.
        /// </summary>
        internal static WeaponProfile ProfileFor(Item item)
        {
            if (!Enabled.Value)
            {
                return null;
            }

            string templateId = TemplateIdOf(item);

            if (templateId == null || !ProfileStore.Has(templateId))
            {
                return null;
            }

            bool aiming = AimingNow();

            if (_stanceCacheProfile != null && _stanceCacheAiming == aiming &&
                string.Equals(_stanceCacheId, templateId, StringComparison.OrdinalIgnoreCase))
            {
                return _stanceCacheProfile.IsVanilla ? null : _stanceCacheProfile;
            }

            WeaponProfile stored = ProfileStore.Get(templateId);

            if (stored == null)
            {
                return null;
            }

            WeaponProfile effective = EffectiveStance(stored);

            _stanceCacheId = templateId;
            _stanceCacheAiming = aiming;
            _stanceCacheProfile = effective;

            return effective == null || effective.IsVanilla ? null : effective;
        }

        /// <summary>Profile that should be applied right now, or null when the mod is off / weapon is vanilla.</summary>
        internal static WeaponProfile ActiveProfile
        {
            get
            {
                if (!Enabled.Value)
                {
                    return null;
                }

                WeaponProfile profile = CachedProfile;

                return profile != null && !profile.IsVanilla ? profile : null;
            }
        }

        /// <summary>True when the given firearm controller belongs to the local player.</summary>
        internal static bool IsLocal(EFT.Player.FirearmController controller)
        {
            if (controller == null)
            {
                return false;
            }

            EFT.Player player = MainPlayer();

            return player != null && Equals(player.HandsController, controller);
        }

        /// <summary>Human readable name stored in weapons.json (for the file, not for the UI).</summary>
        private static string SavedName(Weapon weapon)
        {
            try
            {
                // 4.1.6 exposes only localization keys on the template ("<id> ShortName"),
                // so the readable name has to come from the locale helper.
                string localized = weapon.LocalizedShortName();

                if (!string.IsNullOrEmpty(localized) &&
                    !ProfileStore.IsPlaceholderName(localized, weapon.TemplateId.ToString()))
                {
                    return localized;
                }

                if (weapon.Template != null && !string.IsNullOrEmpty(weapon.Template.Name) &&
                    !ProfileStore.IsPlaceholderName(weapon.Template.Name, weapon.TemplateId.ToString()))
                {
                    return weapon.Template.Name;
                }
            }
            catch
            {
                // fall through to the empty name
            }

            return string.Empty;
        }

        private static string ShortName(Weapon weapon)
        {
            string name = SavedName(weapon);

            return string.IsNullOrEmpty(name) ? "weapon" : name;
        }

        /// <summary>Show a short message on the HUD; notifications are cosmetic only.</summary>
        internal static void Notify(string message)
        {
            try
            {
                NotificationManager.DisplayMessageNotification(message,
                    ENotificationDurationType.Default, ENotificationIconType.Default,
                    new Il2CppSystem.Nullable<UnityEngine.Color>(), false);
            }
            catch
            {
                // notifications are cosmetic, never let them break the shot pipeline
            }
        }
    }

    /// <summary>
    /// Update/OnDestroy host for the IL2CPP build. Unity calls these messages on the injected
    /// MonoBehaviour; everything the mod does per frame goes through Plugin.Tick so an exception
    /// can never escape into the native game loop.
    /// </summary>
    public class ModRunner : MonoBehaviour
    {
        public ModRunner(IntPtr pointer) : base(pointer)
        {
        }

        private void Update()
        {
            Plugin plugin = Plugin.Instance;

            if (plugin != null)
            {
                plugin.Tick();
            }
        }

        private void OnDestroy()
        {
            Plugin plugin = Plugin.Instance;

            if (plugin != null)
            {
                plugin.SaveConfigOnShutdown();
            }
        }
    }

    /// <summary>Minimal tag type understood by BepInEx ConfigurationManager (F12).</summary>
    public class ConfigurationManagerAttributes
    {
        public int? Order;
        public Action<ConfigEntryBase> CustomDrawer;

        /// <summary>Hidden behind the Advanced toggle of ConfigurationManager when true.</summary>
        public bool? IsAdvanced;
    }
}
