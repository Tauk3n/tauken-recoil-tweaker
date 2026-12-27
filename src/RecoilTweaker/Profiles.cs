using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RecoilTweaker
{
    /// <summary>
    /// Named starting points for the whole recoil feel: every preset writes all ten
    /// multipliers, the profile itself stays plain numbers.
    /// </summary>
    public enum Preset
    {
        Vanilla = 0,
        Soft = 1,
        Balanced = 2,
        Sharp = 3,
        Laser = 4,
        Custom = 5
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

        // Pattern shape. These are read by the game only when it rebuilds the recoil
        // parameters (on weapon setup), so they are applied by the same borrow-and-restore
        // patch that scales the kick strengths.
        public float ClimbLength { get; set; } = 1f;
        public float ReturnCurve { get; set; } = 1f;
        public float Burst { get; set; } = 1f;

        // Same ten multipliers, used while the weapon is NOT aimed (hipfire). They are complete
        // values, not extra factors: 1.0 means vanilla here as well. Profiles written before this
        // split get the aiming set copied into these fields, so nothing changes for the player.
        public float HipVertical { get; set; } = 1f;
        public float HipHorizontal { get; set; } = 1f;
        public float HipDispersion { get; set; } = 1f;
        public float HipCamera { get; set; } = 1f;
        public float HipSway { get; set; } = 1f;
        public float HipConvergence { get; set; } = 1f;
        public float HipErgonomics { get; set; } = 1f;
        public float HipClimbLength { get; set; } = 1f;
        public float HipReturnCurve { get; set; } = 1f;
        public float HipBurst { get; set; } = 1f;
        /// <summary>
        /// Layout version of this record. Files written before presets covered the whole
        /// weapon carry no value here and are migrated on load.
        /// </summary>
        public int Schema { get; set; }

        [JsonIgnore]
        public bool IsVanilla
        {
            get
            {
                return Near(Vertical, 1f) && Near(Horizontal, 1f) && Near(Dispersion, 1f) &&
                       Near(Camera, 1f) && Near(Sway, 1f) && Near(Convergence, 1f) && Near(Ergonomics, 1f) &&
                       Near(ClimbLength, 1f) &&
                       Near(ReturnCurve, 1f) && Near(Burst, 1f) &&
                       Near(HipVertical, 1f) && Near(HipHorizontal, 1f) && Near(HipDispersion, 1f) &&
                       Near(HipCamera, 1f) && Near(HipSway, 1f) && Near(HipConvergence, 1f) &&
                       Near(HipErgonomics, 1f) && Near(HipClimbLength, 1f) &&
                       Near(HipReturnCurve, 1f) && Near(HipBurst, 1f);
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
                Ergonomics = Ergonomics,
                ClimbLength = ClimbLength,
                ReturnCurve = ReturnCurve,
                Burst = Burst,
                HipVertical = HipVertical,
                HipHorizontal = HipHorizontal,
                HipDispersion = HipDispersion,
                HipCamera = HipCamera,
                HipSway = HipSway,
                HipConvergence = HipConvergence,
                HipErgonomics = HipErgonomics,
                HipClimbLength = HipClimbLength,
                HipReturnCurve = HipReturnCurve,
                HipBurst = HipBurst,
                Schema = Schema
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
        /// <summary>Layout version written into every profile this build saves.</summary>
        public const int CurrentSchema = 4;

        /// <summary>Preset equal to vanilla values.</summary>
        public static WeaponProfile Vanilla()
        {
            return new WeaponProfile { Preset = Preset.Vanilla, Schema = CurrentSchema };
        }

        /// <summary>
        /// Preset that reproduces the classic Recoil Standalone feel. It is also the profile a
        /// weapon gets the first time it is taken in hands, so no manual switch from Vanilla is
        /// needed.
        /// </summary>
        public static WeaponProfile Soft()
        {
            WeaponProfile profile;

            TryPreset(Preset.Soft, out profile);

            return profile;
        }

        /// <summary>
        /// The ten multipliers behind a named preset. Custom is not a preset: it means "the
        /// player moved a slider", so it returns false and the sliders stay where they are.
        /// </summary>
        public static bool TryPreset(Preset preset, out WeaponProfile profile)
        {
            profile = new WeaponProfile { Preset = preset, Schema = CurrentSchema };

            switch (preset)
            {
                case Preset.Vanilla:
                    CopyToHip(profile);
                    return true;

                case Preset.Soft:
                    profile.Vertical = 0.8f;
                    profile.Horizontal = 0.7f;
                    profile.Dispersion = 0.85f;
                    profile.Camera = 0.85f;
                    profile.Sway = 0.75f;
                    profile.Convergence = 1.1f;
                    profile.Ergonomics = 1.2f;
                    profile.ClimbLength = 0.6f;
                    profile.Burst = 0.7f;
                    profile.ReturnCurve = 1f;
                    CopyToHip(profile);
                    return true;

                case Preset.Balanced:
                    profile.Vertical = 0.85f;
                    profile.Horizontal = 0.8f;
                    profile.Dispersion = 0.9f;
                    profile.Camera = 0.85f;
                    profile.Sway = 0.8f;
                    profile.Convergence = 1.15f;
                    profile.Ergonomics = 1.15f;
                    profile.ClimbLength = 0.85f;
                    profile.Burst = 0.85f;
                    profile.ReturnCurve = 1f;
                    CopyToHip(profile);
                    return true;

                case Preset.Sharp:
                    profile.Vertical = 1.15f;
                    profile.Horizontal = 1.05f;
                    profile.Dispersion = 0.95f;
                    profile.Camera = 1f;
                    profile.Sway = 1f;
                    profile.Convergence = 1f;
                    profile.Ergonomics = 1f;
                    profile.ClimbLength = 1.4f;
                    profile.Burst = 1.3f;
                    profile.ReturnCurve = 1f;
                    CopyToHip(profile);
                    return true;

                case Preset.Laser:
                    profile.Vertical = 0.65f;
                    profile.Horizontal = 0.55f;
                    profile.Dispersion = 0.8f;
                    profile.Camera = 0.7f;
                    profile.Sway = 0.6f;
                    profile.Convergence = 1.25f;
                    profile.Ergonomics = 1.3f;
                    profile.ClimbLength = 0.5f;
                    profile.Burst = 0.6f;
                    profile.ReturnCurve = 1f;
                    CopyToHip(profile);
                    return true;

                default:
                    profile = null;
                    return false;
            }
        }

        /// <summary>Presets fill both stances with the same numbers; the player splits them later.</summary>
        private static void CopyToHip(WeaponProfile profile)
        {
            profile.HipVertical = profile.Vertical;
            profile.HipHorizontal = profile.Horizontal;
            profile.HipDispersion = profile.Dispersion;
            profile.HipCamera = profile.Camera;
            profile.HipSway = profile.Sway;
            profile.HipConvergence = profile.Convergence;
            profile.HipErgonomics = profile.Ergonomics;
            profile.HipClimbLength = profile.ClimbLength;
            profile.HipReturnCurve = profile.ReturnCurve;
            profile.HipBurst = profile.Burst;
        }

        private static readonly Dictionary<string, WeaponProfile> Profiles =
            new Dictionary<string, WeaponProfile>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Same limits as the F12 sliders (AcceptableValueRange).</summary>
        private const float MinMultiplier = 0.05f;
        private const float MaxMultiplier = 3f;

        private const float MinBurst = 0.3f;
        private const float MaxBurst = 1.7f;

        private static bool _loaded;

        private static readonly JsonSerializerOptions ReadOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        private static readonly JsonSerializerOptions WriteOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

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
                    file = JsonSerializer.Deserialize<ProfileFile>(json, ReadOptions);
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

                    // Older builds stored the raw localization key ("<id> ShortName"); drop it so
                    // the readable name can be filled in the next time the weapon is in hands.
                    if (IsPlaceholderName(profile.Name, pair.Key))
                    {
                        profile.Name = string.Empty;
                        repaired++;
                    }

                    // Files from before presets covered the whole weapon store the preset as a
                    // bare number (0 vanilla, 1 soft, 2 custom) which now means something else.
                    if (MigrateSchema(profile))
                    {
                        migrated++;
                    }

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
                                       " profile(s) migrated to the current preset layout");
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
        /// Brings a record written before schema 2 onto the current preset numbering. The old
        /// stored values were 0 = Vanilla, 1 = Soft, 2 = Custom; the same numbers mean Vanilla,
        /// Soft and Balanced today, so Custom has to be moved explicitly.
        /// </summary>
        private static bool MigrateSchema(WeaponProfile profile)
        {
            if (profile.Schema >= CurrentSchema)
            {
                return false;
            }

            int legacy = (int)profile.Preset;

            profile.Preset = legacy == 0 ? Preset.Vanilla : legacy == 1 ? Preset.Soft : Preset.Custom;

            // Schema 3 split the multipliers into aiming and hipfire sets. A file written before
            // that split keeps exactly the old behaviour when the aiming set is copied over.
            CopyToHip(profile);

            // 2.1.0 copied the hipfire block from an ADS block that still had the old preset
            // numbers, so those profiles ended up with the vanilla burst shape at the hip. Bring
            // the shape along once - base multipliers are left alone.
            bool hipShapeVanilla = Near(profile.HipClimbLength, 1f) && Near(profile.HipBurst, 1f) &&
                                   Near(profile.HipReturnCurve, 1f);
            bool adsShapeVanilla = Near(profile.ClimbLength, 1f) && Near(profile.Burst, 1f) &&
                                   Near(profile.ReturnCurve, 1f);

            if (hipShapeVanilla && !adsShapeVanilla)
            {
                profile.HipClimbLength = profile.ClimbLength;
                profile.HipBurst = profile.Burst;
                profile.HipReturnCurve = profile.ReturnCurve;
            }

            profile.Schema = CurrentSchema;

            return true;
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

            // Presets used to cover the weapon sliders only; profiles written then still carry
            // the vanilla burst shape. A whole-weapon preset has to bring it along as well.
            bool noShape = Near(profile.ClimbLength, 1f) && Near(profile.Burst, 1f) &&
                           Near(profile.ReturnCurve, 1f);

            if (!isOldSoft && !noShape)
            {
                return false;
            }

            // A profile written by an older build has its hipfire block copied from the ADS block of
            // that time: vanilla burst shape and possibly the old Soft numbers. Bring the hipfire
            // block along as well, otherwise hipfire keeps the vanilla values the user never chose.
            bool hipOldSoft = Near(profile.HipVertical, 0.8f) && Near(profile.HipHorizontal, 0.7f) &&
                              Near(profile.HipDispersion, 0.85f) && Near(profile.HipCamera, 0.85f) &&
                              Near(profile.HipSway, 0.75f) && Near(profile.HipConvergence, 1f) &&
                              Near(profile.HipErgonomics, 1f);

            bool hipNoShape = Near(profile.HipClimbLength, 1f) && Near(profile.HipBurst, 1f) &&
                              Near(profile.HipReturnCurve, 1f);

            WeaponProfile current = Soft();

            profile.Vertical = current.Vertical;
            profile.Horizontal = current.Horizontal;
            profile.Dispersion = current.Dispersion;
            profile.Camera = current.Camera;
            profile.Sway = current.Sway;
            profile.Convergence = current.Convergence;
            profile.Ergonomics = current.Ergonomics;
            profile.ClimbLength = current.ClimbLength;
            profile.Burst = current.Burst;
            profile.ReturnCurve = current.ReturnCurve;

            if (hipOldSoft)
            {
                profile.HipVertical = current.HipVertical;
                profile.HipHorizontal = current.HipHorizontal;
                profile.HipDispersion = current.HipDispersion;
                profile.HipCamera = current.HipCamera;
                profile.HipSway = current.HipSway;
                profile.HipConvergence = current.HipConvergence;
                profile.HipErgonomics = current.HipErgonomics;
            }

            if (hipNoShape)
            {
                profile.HipClimbLength = current.HipClimbLength;
                profile.HipBurst = current.HipBurst;
                profile.HipReturnCurve = current.HipReturnCurve;
            }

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

            profile.ClimbLength = ClampMultiplier(profile.ClimbLength, 0.25f, MaxMultiplier, ref changed);
            profile.ReturnCurve = ClampMultiplier(profile.ReturnCurve, 0.1f, 5f, ref changed);
            profile.Burst = ClampMultiplier(profile.Burst, MinBurst, MaxBurst, ref changed);

            profile.HipVertical = ClampMultiplier(profile.HipVertical, ref changed);
            profile.HipHorizontal = ClampMultiplier(profile.HipHorizontal, ref changed);
            profile.HipDispersion = ClampMultiplier(profile.HipDispersion, ref changed);
            profile.HipCamera = ClampMultiplier(profile.HipCamera, ref changed);
            profile.HipSway = ClampMultiplier(profile.HipSway, ref changed);
            profile.HipConvergence = ClampMultiplier(profile.HipConvergence, ref changed);
            profile.HipErgonomics = ClampMultiplier(profile.HipErgonomics, ref changed);
            profile.HipClimbLength = ClampMultiplier(profile.HipClimbLength, 0.25f, MaxMultiplier, ref changed);
            profile.HipReturnCurve = ClampMultiplier(profile.HipReturnCurve, 0.1f, 5f, ref changed);
            profile.HipBurst = ClampMultiplier(profile.HipBurst, MinBurst, MaxBurst, ref changed);

            if (changed)
            {
                repaired++;
            }

            return profile;
        }

        private static float ClampMultiplier(float value, ref bool changed)
        {
            return ClampMultiplier(value, MinMultiplier, MaxMultiplier, ref changed);
        }

        private static float ClampMultiplier(float value, float min, float max, ref bool changed)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
            {
                changed = true;

                return 1f;
            }

            float clamped = Math.Min(max, Math.Max(min, value));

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

        /// <summary>
        /// True for the raw localization keys older builds wrote into the file (for example
        /// "5c0e533786f7746adf06eaa2 ShortName"). Such a name is dropped so it can be filled
        /// again from the localized item name.
        /// </summary>
        public static bool IsPlaceholderName(string name, string templateId)
        {
            if (string.IsNullOrEmpty(name))
            {
                return true;
            }

            if (name == templateId)
            {
                return true;
            }

            int cut = name.LastIndexOf(' ');

            if (cut <= 0)
            {
                return false;
            }

            string tail = name.Substring(cut + 1);
            string head = name.Substring(0, cut);

            return (tail == "Name" || tail == "ShortName") && head.Length == 24;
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

                string json = JsonSerializer.Serialize(file, WriteOptions);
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
