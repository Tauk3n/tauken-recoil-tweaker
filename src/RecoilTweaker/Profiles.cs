using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using Newtonsoft.Json;

namespace RecoilTweaker
{
    /// <summary>
    /// How a weapon profile was produced. Purely informational: the multiplers are
    /// always the source of truth, the preset only says how they got there.
    /// </summary>
    public enum Preset
    {
        Vanilla = 0,
        Soft = 1,
        Custom = 2
    }

    /// <summary>
    /// Per-weapon multiplier set. 1.0 means "untouched", so a profile without a
    /// record behaves exactly like vanilla.
    /// </summary>
    public sealed class WeaponProfile
    {
        public string Name { get; set; } = string.Empty;
        public Preset Preset { get; set; } = Preset.Vanilla;

        public float Vertical { get; set; } = 1f;
        public float Horizontal { get; set; } = 1f;
        public float Dispersion { get; set; } = 1f;
        public float Camera { get; set; } = 1f;
        public float Sway { get; set; } = 1f;
        public float Convergence { get; set; } = 1f;
        public float Ergonomics { get; set; } = 1f;

        [JsonIgnore]
        public bool IsVanilla
        {
            get
            {
                return Near(Vertical, 1f) && Near(Horizontal, 1f) && Near(Dispersion, 1f) &&
                       Near(Camera, 1f) && Near(Sway, 1f) && Near(Convergence, 1f) && Near(Ergonomics, 1f);
            }
        }

        public WeaponProfile Clone()
        {
            return new WeaponProfile
            {
                Name = Name,
                Preset = Preset,
                Vertical = Vertical,
                Horizontal = Horizontal,
                Dispersion = Dispersion,
                Camera = Camera,
                Sway = Sway,
                Convergence = Convergence,
                Ergonomics = Ergonomics
            };
        }

        private static bool Near(float a, float b)
        {
            return Math.Abs(a - b) < 0.0005f;
        }
    }

    internal sealed class ProfileFile
    {
        public int Version { get; set; } = 1;

        public Dictionary<string, WeaponProfile> Weapons { get; set; } =
            new Dictionary<string, WeaponProfile>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Persists the per-weapon profiles in weapons.json NEXT TO THE MOD DLL, so installing or
    /// removing the mod is a matter of one folder. The file is keyed by the weapon template id,
    /// so it survives item renaming, weapon mods and re-bought copies of the same gun.
    /// A copy of the previous state is kept as weapons.json.bak on every save.
    /// </summary>
    public static class ProfileStore
    {
        /// <summary>Preset equal to vanilla values.</summary>
        public static WeaponProfile Vanilla()
        {
            return new WeaponProfile { Preset = Preset.Vanilla };
        }

        /// <summary>
        /// Preset that reproduces the classic Recoil Standalone feel. It is also the profile a
        /// weapon gets the first time it is taken in hands, so no manual switch from Vanilla is
        /// needed.
        /// </summary>
        public static WeaponProfile Soft()
        {
            return new WeaponProfile
            {
                Preset = Preset.Soft,
                Vertical = 0.8f,
                Horizontal = 0.7f,
                Dispersion = 0.85f,
                Camera = 0.85f,
                Sway = 0.75f,
                Convergence = 1.1f,
                Ergonomics = 1.2f
            };
        }

        private static readonly Dictionary<string, WeaponProfile> Profiles =
            new Dictionary<string, WeaponProfile>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Same limits as the F12 sliders (AcceptableValueRange).</summary>
        private const float MinMultiplier = 0.05f;
        private const float MaxMultiplier = 3f;

        private static bool _loaded;

        /// <summary>Profiles live next to the mod DLL, so the whole mod state is in one folder.</summary>
        private static string FilePath
        {
            get { return Path.Combine(Plugin.PluginDirectory, "weapons.json"); }
        }

        public static void EnsureLoaded()
        {
            if (_loaded)
            {
                return;
            }

            _loaded = true;

            try
            {
                if (!File.Exists(FilePath))
                {
                    return;
                }

                string json = File.ReadAllText(FilePath);
                ProfileFile file;

                try
                {
                    file = JsonConvert.DeserializeObject<ProfileFile>(json);
                }
                catch (Exception ex)
                {
                    // Never let a broken file turn into "no profiles": keep a copy so the user
                    // can recover it after fixing the JSON by hand.
                    Quarantine("it could not be parsed (" + ex.Message + ")");

                    return;
                }

                if (file?.Weapons == null)
                {
                    Quarantine("it contains no weapon list");

                    return;
                }

                Profiles.Clear();

                int repaired = 0;
                int migrated = 0;

                foreach (KeyValuePair<string, WeaponProfile> pair in file.Weapons)
                {
                    if (string.IsNullOrEmpty(pair.Key) || pair.Value == null)
                    {
                        continue;
                    }

                    WeaponProfile profile = Normalize(pair.Value, ref repaired);

                    // Profiles that still carry the old Soft numbers are moved to the current
                    // Soft preset, so an update does not leave the whole arsenal on stale values.
                    if (MigrateOldSoft(profile))
                    {
                        migrated++;
                    }

                    Profiles[pair.Key] = profile;
                }

                if (repaired > 0)
                {
                    Plugin.Log.LogWarning("[RecoilTweaker] " + repaired +
                                          " profile value(s) in weapons.json were out of range and were clamped");
                }

                if (migrated > 0)
                {
                    Save();

                    Plugin.Log.LogInfo("[RecoilTweaker] " + migrated +
                                       " profile(s) moved from the old Soft preset to the current one");
                }

                Plugin.Log.LogInfo("[RecoilTweaker] loaded " + Profiles.Count + " weapon profile(s) from " + FilePath);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("[RecoilTweaker] could not read " + FilePath + ": " + ex.Message);
            }
        }

        /// <summary>Keeps the unusable file for the user and starts with an empty profile list.</summary>
        private static void Quarantine(string reason)
        {
            try
            {
                string backup = FilePath + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");

                File.Copy(FilePath, backup, true);

                Plugin.Log.LogError("[RecoilTweaker] " + FilePath + " is unusable because " + reason +
                                    ". A copy was kept as " + backup +
                                    " - fix it and restart the game to get your profiles back.");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("[RecoilTweaker] could not back up " + FilePath + ": " + ex.Message);
            }
        }

        /// <summary>
        /// Replaces a profile that still holds the previous Soft preset numbers with the current
        /// Soft values. Returns true when the profile was changed.
        /// </summary>
        private static bool MigrateOldSoft(WeaponProfile profile)
        {
            if (profile.Preset != Preset.Soft)
            {
                return false;
            }

            bool isOldSoft = Near(profile.Vertical, 0.8f) && Near(profile.Horizontal, 0.7f) &&
                             Near(profile.Dispersion, 0.85f) && Near(profile.Camera, 0.85f) &&
                             Near(profile.Sway, 0.75f) && Near(profile.Convergence, 1f) &&
                             Near(profile.Ergonomics, 1f);

            if (!isOldSoft)
            {
                return false;
            }

            WeaponProfile current = Soft();

            profile.Vertical = current.Vertical;
            profile.Horizontal = current.Horizontal;
            profile.Dispersion = current.Dispersion;
            profile.Camera = current.Camera;
            profile.Sway = current.Sway;
            profile.Convergence = current.Convergence;
            profile.Ergonomics = current.Ergonomics;

            return true;
        }

        private static bool Near(float a, float b)
        {
            return Math.Abs(a - b) < 0.0005f;
        }

        /// <summary>Clamps every multiplier into the same range the F12 sliders allow.</summary>
        private static WeaponProfile Normalize(WeaponProfile profile, ref int repaired)
        {
            bool changed = false;

            profile.Vertical = ClampMultiplier(profile.Vertical, ref changed);
            profile.Horizontal = ClampMultiplier(profile.Horizontal, ref changed);
            profile.Dispersion = ClampMultiplier(profile.Dispersion, ref changed);
            profile.Camera = ClampMultiplier(profile.Camera, ref changed);
            profile.Sway = ClampMultiplier(profile.Sway, ref changed);
            profile.Convergence = ClampMultiplier(profile.Convergence, ref changed);
            profile.Ergonomics = ClampMultiplier(profile.Ergonomics, ref changed);

            if (changed)
            {
                repaired++;
            }

            return profile;
        }

        private static float ClampMultiplier(float value, ref bool changed)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
            {
                changed = true;

                return 1f;
            }

            float clamped = Math.Min(MaxMultiplier, Math.Max(MinMultiplier, value));

            if (Math.Abs(clamped - value) > 0.000001f)
            {
                changed = true;
            }

            return clamped;
        }

        /// <summary>Saved profile for a template id, or a vanilla profile if none.</summary>
        public static WeaponProfile Get(string templateId)
        {
            EnsureLoaded();

            WeaponProfile profile;

            if (!string.IsNullOrEmpty(templateId) && Profiles.TryGetValue(templateId, out profile) && profile != null)
            {
                return profile;
            }

            return Vanilla();
        }

        public static bool Has(string templateId)
        {
            EnsureLoaded();

            return !string.IsNullOrEmpty(templateId) && Profiles.ContainsKey(templateId);
        }

        public static void Put(string templateId, WeaponProfile profile)
        {
            if (string.IsNullOrEmpty(templateId) || profile == null)
            {
                return;
            }

            EnsureLoaded();

            Profiles[templateId] = profile;
            Save();
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Plugin.PluginDirectory);

                ProfileFile file = new ProfileFile();

                foreach (KeyValuePair<string, WeaponProfile> pair in Profiles)
                {
                    file.Weapons[pair.Key] = pair.Value;
                }

                string json = JsonConvert.SerializeObject(file, Formatting.Indented);
                string temp = FilePath + ".tmp";

                // Write to a temporary file first and swap it in: a crash or a full disk in the
                // middle of the write can never leave a half-written weapons.json behind.
                File.WriteAllText(temp, json);

                if (File.Exists(FilePath))
                {
                    File.Replace(temp, FilePath, FilePath + ".bak");
                }
                else
                {
                    File.Move(temp, FilePath);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("[RecoilTweaker] could not write " + FilePath + ": " + ex.Message);
            }
        }
    }
}
