using System;
using BepInEx;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using EFT.Animations;
using EFT.Animations.Recoil;
using EFT.Communications;
using EFT.InventoryLogic;
using HarmonyLib;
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
    [BepInPlugin("tauken.recoil.tweaker.client", "Tauken's Recoil Tweaker", "2.0.1")]
    public class Plugin : BaseUnityPlugin
    {
        internal static Plugin Instance;
        internal static BepInEx.Logging.ManualLogSource Log;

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
        internal static ConfigEntry<bool> ApplyButton;

        private const float PollInterval = 0.25f;
        private float _nextPoll;
        private string _loadedTemplateId;
        private bool _suppress;

        /// <summary>Template id of the weapon currently in hands, or null.</summary>
        internal static string CurrentTemplateId { get; private set; }

        /// <summary>Profile of the weapon in hands, cached for the per-frame patches.</summary>
        internal static WeaponProfile CachedProfile { get; set; }

        /// <summary>Set while preset/slider values are being pushed around, not by the user.</summary>
        internal static bool SuppressEvents
        {
            get { return Instance != null && Instance._suppress; }
        }

        private void Awake()
        {
            Instance = this;
            Log = Logger;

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

            Enabled = Config.Bind("1. General", "Mod enabled", true,
                new ConfigDescription("Off: nothing is applied, recoil stays vanilla.",
                    null, new ConfigurationManagerAttributes { Order = 100 }));

            PresetEntry = Config.Bind("2. Weapon", "Preset", Preset.Vanilla,
                new ConfigDescription("Vanilla = 1.0 everywhere. Soft = classic recoil mod values. Custom = you changed the sliders yourself.",
                    null, new ConfigurationManagerAttributes { Order = 95 }));

            Vertical = Config.Bind("2. Weapon", "Vertical recoil", 1f,
                new ConfigDescription("Vertical kick of this weapon. 1.0 = untouched, 0.8 = 20% softer.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 90 }));

            Horizontal = Config.Bind("2. Weapon", "Horizontal recoil", 1f,
                new ConfigDescription("Sideways kick of this weapon. 1.0 = untouched, 0.7 = 30% softer.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 89 }));

            Dispersion = Config.Bind("2. Weapon", "Dispersion", 1f,
                new ConfigDescription("Spread added on each shot. 1.0 = untouched.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 88 }));

            Camera = Config.Bind("2. Weapon", "Camera kick", 1f,
                new ConfigDescription("Camera punch. 1.0 = untouched.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 87 }));

            Sway = Config.Bind("2. Weapon", "Aim sway", 1f,
                new ConfigDescription("Sight drift while aiming. 1.0 = untouched.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 86 }));

            Convergence = Config.Bind("2. Weapon", "Convergence", 1f,
                new ConfigDescription("How fast the weapon returns after a shot. 1.0 = untouched.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 85 }));

            Ergonomics = Config.Bind("2. Weapon", "Ergonomics", 1f,
                new ConfigDescription("Handling of this weapon. 1.0 = untouched, above 1.0 = better handling.",
                    new AcceptableValueRange<float>(0.05f, 3f), new ConfigurationManagerAttributes { Order = 84 }));

            ApplyButton = Config.Bind("2. Weapon", "Set changes", false,
                new ConfigDescription("Applies the sliders above to the weapon in your hands and remembers them for that weapon.",
                    null, new ConfigurationManagerAttributes { Order = 80, CustomDrawer = DrawApplyButton }));

            Config.SettingChanged += OnSettingChanged;

            ProfileStore.EnsureLoaded();

            Harmony harmony = new Harmony("tauken.recoil.tweaker.client");
            harmony.PatchAll(System.Reflection.Assembly.GetExecutingAssembly());

            Log.LogInfo("[RecoilTweaker] loaded; per-weapon profiles in " +
                        System.IO.Path.Combine(PluginDirectory, "weapons.json"));
        }

        private void OnSettingChanged(object sender, SettingChangedEventArgs args)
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
                ApplyPresetValues(PresetEntry.Value);
                return;
            }

            if (ReferenceEquals(setting, Vertical) || ReferenceEquals(setting, Horizontal) ||
                ReferenceEquals(setting, Dispersion) || ReferenceEquals(setting, Camera) ||
                ReferenceEquals(setting, Sway) || ReferenceEquals(setting, Convergence) ||
                ReferenceEquals(setting, Ergonomics))
            {
                if (PresetEntry.Value != Preset.Custom)
                {
                    _suppress = true;

                    try
                    {
                        PresetEntry.Value = Preset.Custom;
                    }
                    finally
                    {
                        _suppress = false;
                    }
                }
            }
        }

        private void Update()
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
                    CurrentTemplateId = null;
                    CachedProfile = null;
                }

                return;
            }

            string templateId = TemplateIdOf(weapon);

            if (templateId == null || templateId == _loadedTemplateId)
            {
                return;
            }

            _loadedTemplateId = templateId;
            CurrentTemplateId = templateId;
            LoadProfileIntoSliders(templateId);

            // The game already recalculated recoil for this weapon before the profile was loaded
            // into the menu, so refresh once with the saved values to make the swap instant.
            RefreshHeldWeapon(weapon, CachedProfile);
        }

        /// <summary>F12 drawer for "Set changes": a button, not a checkbox.</summary>
        private static void DrawApplyButton(ConfigEntryBase entry)
        {
            if (GUILayout.Button("Set changes", GUILayout.ExpandWidth(true), GUILayout.Height(24f)))
            {
                if (Instance != null)
                {
                    Instance.Commit();
                }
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
            }
            finally
            {
                _suppress = false;
            }

            CachedProfile = profile;

            Log.LogInfo("[RecoilTweaker] weapon " + templateId + " -> preset " + profile.Preset +
                        (profile.IsVanilla ? " (vanilla)" : " (v " + profile.Vertical.ToString("0.##") +
                        " / h " + profile.Horizontal.ToString("0.##") + ")"));
        }

        /// <summary>Writes the preset values into the sliders without applying them yet.</summary>
        private void ApplyPresetValues(Preset preset)
        {
            WeaponProfile source;

            if (preset == Preset.Soft)
            {
                source = ProfileStore.Soft();
            }
            else if (preset == Preset.Vanilla)
            {
                source = ProfileStore.Vanilla();
            }
            else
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

            WeaponProfile profile = new WeaponProfile
            {
                Name = weapon.Name ?? string.Empty,
                Preset = PresetEntry.Value,
                Vertical = Vertical.Value,
                Horizontal = Horizontal.Value,
                Dispersion = Dispersion.Value,
                Camera = Camera.Value,
                Sway = Sway.Value,
                Convergence = Convergence.Value,
                Ergonomics = Ergonomics.Value
            };

            ProfileStore.Put(templateId, profile);
            CachedProfile = profile;

            Log.LogInfo("[RecoilTweaker] set changes for " + templateId + " (" + profile.Name + "): preset " +
                        profile.Preset + ", vertical " + profile.Vertical.ToString("0.###") +
                        ", horizontal " + profile.Horizontal.ToString("0.###") +
                        ", dispersion " + profile.Dispersion.ToString("0.###") +
                        ", camera " + profile.Camera.ToString("0.###") +
                        ", sway " + profile.Sway.ToString("0.###") +
                        ", convergence " + profile.Convergence.ToString("0.###") +
                        ", ergonomics " + profile.Ergonomics.ToString("0.###"));

            RefreshHeldWeapon(weapon, profile);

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

                effector.OnWeaponParametersChanged();
                ApplyConvergence(pwa, effector, ((IWeapon)weapon).WeaponTemplate, profile);
            }
            catch (Exception ex)
            {
                Log.LogWarning("[RecoilTweaker] refresh failed: " + ex.Message);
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
                float ours = profile != null ? Mathf.Max(0.01f, profile.Convergence) : 1f;

                rotation.ReturnSpeed = template.RecoilReturnSpeedHandRotation *
                                       Mathf.Max(0.01f, baseConvergence) *
                                       ours;
            }
            catch (Exception ex)
            {
                Log.LogWarning("[RecoilTweaker] convergence refresh failed: " + ex.Message);
            }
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

        internal static string TemplateIdOf(Item item)
        {
            if (item == null)
            {
                return null;
            }

            try
            {
                return item.TemplateId.ToString();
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

            WeaponProfile profile = ProfileStore.Get(templateId);

            return profile != null && !profile.IsVanilla ? profile : null;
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

            return player != null && ReferenceEquals(player.HandsController, controller);
        }

        private static string ShortName(Weapon weapon)
        {
            try
            {
                if (!string.IsNullOrEmpty(weapon.ShortName))
                {
                    return weapon.ShortName;
                }

                if (!string.IsNullOrEmpty(weapon.Name))
                {
                    return weapon.Name;
                }
            }
            catch
            {
                // fall through to the generic label
            }

            return "weapon";
        }

        internal static void Notify(string message)
        {
            try
            {
                NotificationManager.DisplayMessageNotification(message,
                    ENotificationDurationType.Default, ENotificationIconType.Default, null);
            }
            catch
            {
                // notifications are cosmetic, never let them break the shot pipeline
            }
        }
    }

    /// <summary>Minimal tag type understood by BepInEx ConfigurationManager (F12).</summary>
    public class ConfigurationManagerAttributes
    {
        public int? Order;
        public Action<ConfigEntryBase> CustomDrawer;
    }
}
