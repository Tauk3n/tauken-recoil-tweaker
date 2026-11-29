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
    /// Persists the per-weapon profiles in BepInEx/config/TaukenRecoilTweaker/weapons.json.
    /// The file is keyed by the weapon template id, so it survives item renaming,
    /// weapon mods and re-bought copies of the same gun.
    /// </summary>
    public static class ProfileStore
    {
        /// <summary>Preset equal to vanilla values.</summary>
        public static WeaponProfile Vanilla()
        {
            return new WeaponProfile { Preset = Preset.Vanilla };
        }

        /// <summary>Preset that reproduces the classic Recoil Standalone feel.</summary>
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
                Convergence = 1f,
                Ergonomics = 1f
            };
        }

        private static readonly Dictionary<string, WeaponProfile> Profiles =
            new Dictionary<string, WeaponProfile>(StringComparer.OrdinalIgnoreCase);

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
                ProfileFile file = JsonConvert.DeserializeObject<ProfileFile>(json);

                if (file?.Weapons == null)
                {
                    return;
                }

                Profiles.Clear();

                foreach (KeyValuePair<string, WeaponProfile> pair in file.Weapons)
                {
                    if (!string.IsNullOrEmpty(pair.Key) && pair.Value != null)
                    {
                        Profiles[pair.Key] = pair.Value;
                    }
                }

                Plugin.Log.LogInfo("[RecoilTweaker] loaded " + Profiles.Count + " weapon profile(s) from " + FilePath);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("[RecoilTweaker] could not read " + FilePath + ": " + ex.Message);
            }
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
                File.WriteAllText(FilePath, json);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("[RecoilTweaker] could not write " + FilePath + ": " + ex.Message);
            }
        }
    }
}
