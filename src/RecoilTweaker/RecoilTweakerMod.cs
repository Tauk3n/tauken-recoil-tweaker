using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Models.Utils;
using SPTarkov.Server.Core.Utils;

namespace RecoilTweaker
{
    /// <summary>Mod metadata (required by SPT 4.x ModLoader).</summary>
    public record RecoilTweakerMetadata : IModMetadata
    {
        public string ModGuid { get; init; } = "tauken.recoil.tweaker";
        public string Name { get; init; } = "Tauken's Recoil Tweaker";
        public string Author { get; init; } = "Tauken";
        public List<string> Contributors { get; init; } = new List<string> { "watsy & son (original Recoil Standalone for SPT 3.11)" };
        public SemanticVersioning.Version Version { get; init; } = new SemanticVersioning.Version("1.0.0");
        public SemanticVersioning.Range SptVersion { get; init; } = new SemanticVersioning.Range("~4.1.6");
        public bool HasPrepatcher { get; init; } = false;
        public List<string> Incompatibilities { get; init; } = new List<string>();
        public Dictionary<string, SemanticVersioning.Range> ModDependencies { get; init; } =
            new Dictionary<string, SemanticVersioning.Range>();
        public string Url { get; init; } = "";
        public string License { get; init; } = "MIT";
    }

    /// <summary>
    /// Multiplier set. Same keys as the original 3.11 TypeScript mod, plus applyToAllWeapons.
    /// Used both for config.jsonc and for the live request body coming from the client plugin.
    /// </summary>
    public class RecoilConfig : IRequestData
    {
        [JsonPropertyName("enabled")]
        public bool Enabled { get; set; } = true;

        [JsonPropertyName("applyToAllWeapons")]
        public bool ApplyToAllWeapons { get; set; } = false;

        [JsonPropertyName("verticalMultiplier")]
        public double VerticalMultiplier { get; set; } = 0.8;

        [JsonPropertyName("horizontalMultiplier")]
        public double HorizontalMultiplier { get; set; } = 0.7;

        [JsonPropertyName("dispersionMultiplier")]
        public double DispersionMultiplier { get; set; } = 0.85;

        [JsonPropertyName("cameraMultiplier")]
        public double CameraMultiplier { get; set; } = 0.85;

        [JsonPropertyName("convergenceMultiplier")]
        public double ConvergenceMultiplier { get; set; } = 1.0;

        [JsonPropertyName("swayIntensity")]
        public double SwayIntensity { get; set; } = 0.5;

        [JsonPropertyName("ergonomicsMultiplier")]
        public double ErgonomicsMultiplier { get; set; } = 1.0;
    }

    /// <summary>Result returned to the client plugin (and logged on the server).</summary>
    public class RecoilApplyResult
    {
        public bool Ok { get; set; }
        public int Matched { get; set; }
        public int Modified { get; set; }
        public string Message { get; set; } = "";
        public RecoilConfig Config { get; set; }
    }

    /// <summary>
    /// Keeps the pristine (pre-mod) recoil values of every template and recomputes the
    /// scaled values from that baseline on every apply, so values never drift when the
    /// player moves the sliders in game.
    /// </summary>
    [Injectable]
    public class RecoilService
    {
        private sealed class Baseline
        {
            public double? Up;
            public double? Back;
            public double? Dispersion;
            public double? Ergonomics;
            public double? Camera;
        }

        private readonly TemplateTable _templateTable;
        private readonly GlobalTable _globalTable;
        private readonly ProfileHelper _profileHelper;
        private readonly ModHelper _modHelper;
        private readonly ISptLogger<RecoilService> _logger;

        private readonly Dictionary<MongoId, Baseline> _baseline = new Dictionary<MongoId, Baseline>();
        private double _baseAimProceduralIntensity;
        private double _baseRecoilConvergenceMult;
        private bool _aimingCaptured;

        private bool _initialized;

        public RecoilConfig CurrentConfig { get; private set; } = new RecoilConfig();

        public RecoilService(
            TemplateTable templateTable,
            GlobalTable globalTable,
            ProfileHelper profileHelper,
            ModHelper modHelper,
            ISptLogger<RecoilService> logger)
        {
            _templateTable = templateTable;
            _globalTable = globalTable;
            _profileHelper = profileHelper;
            _modHelper = modHelper;
            _logger = logger;
        }

        public void Initialize()
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;

            foreach (var pair in _templateTable.Items)
            {
                var props = pair.Value == null ? null : pair.Value.Properties;
                if (props == null)
                {
                    continue;
                }

                if (!props.RecoilForceUp.HasValue && !props.RecoilForceBack.HasValue && !props.RecolDispersion.HasValue &&
                    !props.Ergonomics.HasValue && !props.RecoilCamera.HasValue)
                {
                    continue;
                }

                _baseline[pair.Key] = new Baseline
                {
                    Up = props.RecoilForceUp,
                    Back = props.RecoilForceBack,
                    Dispersion = props.RecolDispersion,
                    Ergonomics = props.Ergonomics,
                    Camera = props.RecoilCamera
                };
            }

            var aiming = _globalTable == null ? null : _globalTable.Configuration == null ? null : _globalTable.Configuration.Aiming;
            if (aiming != null)
            {
                _baseAimProceduralIntensity = aiming.AimProceduralIntensity;
                _baseRecoilConvergenceMult = aiming.RecoilConvergenceMult;
                _aimingCaptured = true;
            }

            _logger.Info("[RecoilTweaker] baseline captured for " + _baseline.Count.ToString(CultureInfo.InvariantCulture) + " templates");
        }

        public RecoilApplyResult Apply(RecoilConfig config) => Apply(config, true);

        /// <summary>
        /// Rescales every template from the captured baseline. <paramref name="persist"/> is false
        /// for the initial load, so a hand-edited config.jsonc keeps its comments.
        /// </summary>
        public RecoilApplyResult Apply(RecoilConfig config, bool persist)
        {
            Initialize();

            var result = new RecoilApplyResult { Ok = true, Config = config };

            try
            {
                var sanitized = Sanitize(config, new RecoilConfig());

                if (!sanitized.Enabled)
                {
                    var restoredCount = RestoreBaseline();
                    CurrentConfig = sanitized;
                    result.Matched = restoredCount;
                    result.Modified = 0;
                    result.Message = "mod disabled, vanilla values restored for "
                        + restoredCount.ToString(CultureInfo.InvariantCulture) + " templates";
                    _logger.Info("[RecoilTweaker] " + result.Message);

                    if (persist)
                    {
                        SaveConfig(sanitized);
                    }

                    return result;
                }

                if (!sanitized.ApplyToAllWeapons)
                {
                    // Personal mode: the templates stay vanilla on purpose. The client plugin applies the
                    // multipliers to the shots fired by the local player only, so bots, loot and traders
                    // keep their stock recoil and nothing in the database is rewritten.
                    var restoredCount = RestoreBaseline();
                    CurrentConfig = sanitized;
                    result.Matched = restoredCount;
                    result.Modified = 0;
                    result.Message = "personal mode: templates left vanilla ("
                        + restoredCount.ToString(CultureInfo.InvariantCulture)
                        + " captured), only your own shots are modified by the client";
                    _logger.Info("[RecoilTweaker] " + result.Message);

                    if (persist)
                    {
                        SaveConfig(sanitized);
                    }

                    return result;
                }

                var owned = CollectPmcTemplateIds();
                var applyToAll = sanitized.ApplyToAllWeapons || owned.Count == 0;

                var matched = 0;
                var modified = 0;

                foreach (var pair in _templateTable.Items)
                {
                    Baseline baseline;
                    if (!_baseline.TryGetValue(pair.Key, out baseline))
                    {
                        continue;
                    }

                    if (!applyToAll && !owned.Contains(pair.Key))
                    {
                        continue;
                    }

                    matched++;

                    var props = pair.Value.Properties;
                    if (ApplyToItem(props, baseline, sanitized))
                    {
                        modified++;
                    }
                }

                var aimingNote = ApplyToGlobals(sanitized);

                CurrentConfig = sanitized;
                result.Matched = matched;
                result.Modified = modified;
                result.Message = string.Format(
                    CultureInfo.InvariantCulture,
                    "matched {0}, modified {1}{2}{3}",
                    matched,
                    modified,
                    aimingNote,
                    applyToAll ? ", all templates" : ", pmc inventory only");

                _logger.Info("[RecoilTweaker] " + result.Message);

                if (persist)
                {
                    SaveConfig(sanitized);
                }
            }
            catch (Exception ex)
            {
                result.Ok = false;
                result.Message = ex.Message;
                _logger.Error("[RecoilTweaker] live apply failed", ex);
            }

            return result;
        }

        /// <summary>Persists the live config so the same values come back after a server restart.</summary>
        public void SaveConfig(RecoilConfig config)
        {
            try
            {
                var modPath = _modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
                var path = System.IO.Path.Combine(modPath, "config.jsonc");

                var existing = File.Exists(path) ? File.ReadAllText(path) : null;
                var content = existing == null ? null : MergeValues(existing, config);

                if (content == null)
                {
                    var json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
                    content = "// Saved by Tauken's Recoil Tweaker from the in-game settings.\n" + json;
                }

                if (existing == content)
                {
                    return;
                }

                File.WriteAllText(path, content);
                _logger.Info("[RecoilTweaker] config.jsonc updated from live settings");
            }
            catch (Exception ex)
            {
                _logger.Warning("[RecoilTweaker] could not save config.jsonc: " + ex.Message);
            }
        }

        /// <summary>
        /// Replaces the numbers in an existing config.jsonc without touching the comments around them,
        /// so the harmless-by-default documented file stays readable after an in-game tweak.
        /// Returns null when the file does not contain every key (then it is rewritten from scratch).
        /// </summary>
        private static string MergeValues(string content, RecoilConfig config)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "enabled", config.Enabled ? "true" : "false" },
                { "applyToAllWeapons", config.ApplyToAllWeapons ? "true" : "false" },
                { "verticalMultiplier", Format(config.VerticalMultiplier) },
                { "horizontalMultiplier", Format(config.HorizontalMultiplier) },
                { "dispersionMultiplier", Format(config.DispersionMultiplier) },
                { "cameraMultiplier", Format(config.CameraMultiplier) },
                { "convergenceMultiplier", Format(config.ConvergenceMultiplier) },
                { "swayIntensity", Format(config.SwayIntensity) },
                { "ergonomicsMultiplier", Format(config.ErgonomicsMultiplier) },
            };

            var merged = content;
            foreach (var pair in values)
            {
                var pattern = "(\"" + pair.Key + "\"\\s*:\\s*)(-?[0-9]+(?:\\.[0-9]+)?|true|false)";
                if (!Regex.IsMatch(merged, pattern, RegexOptions.IgnoreCase))
                {
                    return null;
                }

                merged = Regex.Replace(merged, pattern, match => match.Groups[1].Value + pair.Value, RegexOptions.IgnoreCase);
            }

            return merged;
        }

        private static string Format(double value)
        {
            return value.ToString("0.####", CultureInfo.InvariantCulture);
        }

        /// <summary>Writes the captured vanilla values back into every template and the aiming globals.</summary>
        private int RestoreBaseline()
        {
            var restored = 0;

            foreach (var pair in _baseline)
            {
                TemplateItem item;
                if (!_templateTable.Items.TryGetValue(pair.Key, out item) || item == null || item.Properties == null)
                {
                    continue;
                }

                var props = item.Properties;
                props.RecoilForceUp = pair.Value.Up;
                props.RecoilForceBack = pair.Value.Back;
                props.RecolDispersion = pair.Value.Dispersion;
                props.Ergonomics = pair.Value.Ergonomics;
                props.RecoilCamera = pair.Value.Camera;
                restored++;
            }

            var aiming = _globalTable == null ? null : _globalTable.Configuration == null ? null : _globalTable.Configuration.Aiming;
            if (aiming != null && _aimingCaptured)
            {
                aiming.AimProceduralIntensity = _baseAimProceduralIntensity;
                aiming.RecoilConvergenceMult = _baseRecoilConvergenceMult;
            }

            return restored;
        }

        public RecoilApplyResult Reset()
        {
            Initialize();

            var result = new RecoilApplyResult { Ok = true };
            var restored = 0;

            try
            {
                restored = RestoreBaseline();
                CurrentConfig = new RecoilConfig();
                result.Matched = restored;
                result.Config = CurrentConfig;
                result.Message = "restored " + restored.ToString(CultureInfo.InvariantCulture) + " templates";
                _logger.Info("[RecoilTweaker] " + result.Message);
                SaveConfig(CurrentConfig);
            }
            catch (Exception ex)
            {
                result.Ok = false;
                result.Message = ex.Message;
                _logger.Error("[RecoilTweaker] reset failed", ex);
            }

            return result;
        }

        public HashSet<MongoId> CollectPmcTemplateIds()
        {
            var result = new HashSet<MongoId>();

            try
            {
                foreach (var profile in _profileHelper.GetProfiles().Values)
                {
                    var items = profile == null || profile.CharacterData == null || profile.CharacterData.PmcData == null
                        ? null
                        : profile.CharacterData.PmcData.Inventory == null ? null : profile.CharacterData.PmcData.Inventory.Items;

                    if (items == null)
                    {
                        continue;
                    }

                    foreach (var item in items)
                    {
                        if (item == null || item.Template.IsEmpty)
                        {
                            continue;
                        }

                        result.Add(item.Template);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Warning("[RecoilTweaker] could not read profile inventories: " + ex.Message);
            }

            return result;
        }

        private static bool ApplyToItem(TemplateItemProperties props, Baseline baseline, RecoilConfig config)
        {
            var changed = false;

            if (baseline.Up.HasValue && config.VerticalMultiplier != 1.0)
            {
                props.RecoilForceUp = baseline.Up.Value * config.VerticalMultiplier;
                changed = true;
            }
            else if (baseline.Up.HasValue)
            {
                props.RecoilForceUp = baseline.Up;
            }

            if (baseline.Back.HasValue && config.HorizontalMultiplier != 1.0)
            {
                props.RecoilForceBack = baseline.Back.Value * config.HorizontalMultiplier;
                changed = true;
            }
            else if (baseline.Back.HasValue)
            {
                props.RecoilForceBack = baseline.Back;
            }

            if (baseline.Dispersion.HasValue && config.DispersionMultiplier != 1.0)
            {
                props.RecolDispersion = baseline.Dispersion.Value * config.DispersionMultiplier;
                changed = true;
            }
            else if (baseline.Dispersion.HasValue)
            {
                props.RecolDispersion = baseline.Dispersion;
            }

            if (baseline.Ergonomics.HasValue && config.ErgonomicsMultiplier != 1.0)
            {
                props.Ergonomics = baseline.Ergonomics.Value * config.ErgonomicsMultiplier;
                changed = true;
            }
            else if (baseline.Ergonomics.HasValue)
            {
                props.Ergonomics = baseline.Ergonomics;
            }

            // CameraRecoil (3.11) maps to RecoilCamera (4.x); only scaled when it is a positive value.
            if (baseline.Camera.HasValue && baseline.Camera.Value > 0.0)
            {
                props.RecoilCamera = config.CameraMultiplier != 1.0
                    ? baseline.Camera.Value * config.CameraMultiplier
                    : baseline.Camera;
                if (config.CameraMultiplier != 1.0)
                {
                    changed = true;
                }
            }

            return changed;
        }

        private string ApplyToGlobals(RecoilConfig config)
        {
            var aiming = _globalTable == null ? null : _globalTable.Configuration == null ? null : _globalTable.Configuration.Aiming;
            if (aiming == null || !_aimingCaptured)
            {
                return ", aiming globals not found";
            }

            var note = "";

            aiming.RecoilConvergenceMult = _baseRecoilConvergenceMult * config.ConvergenceMultiplier;
            if (config.ConvergenceMultiplier != 1.0)
            {
                note += ", convergence x" + config.ConvergenceMultiplier.ToString(CultureInfo.InvariantCulture);
            }

            aiming.AimProceduralIntensity = _baseAimProceduralIntensity * config.SwayIntensity;
            if (config.SwayIntensity != 1.0)
            {
                note += ", sway x" + config.SwayIntensity.ToString(CultureInfo.InvariantCulture);
            }

            return note;
        }

        private RecoilConfig Sanitize(RecoilConfig config, RecoilConfig defaults)
        {
            if (config == null)
            {
                return defaults;
            }

            config.VerticalMultiplier = Clamp(config.VerticalMultiplier, defaults.VerticalMultiplier, "verticalMultiplier");
            config.HorizontalMultiplier = Clamp(config.HorizontalMultiplier, defaults.HorizontalMultiplier, "horizontalMultiplier");
            config.DispersionMultiplier = Clamp(config.DispersionMultiplier, defaults.DispersionMultiplier, "dispersionMultiplier");
            config.CameraMultiplier = Clamp(config.CameraMultiplier, defaults.CameraMultiplier, "cameraMultiplier");
            config.ConvergenceMultiplier = Clamp(config.ConvergenceMultiplier, defaults.ConvergenceMultiplier, "convergenceMultiplier");
            config.SwayIntensity = Clamp(config.SwayIntensity, defaults.SwayIntensity, "swayIntensity");
            config.ErgonomicsMultiplier = Clamp(config.ErgonomicsMultiplier, defaults.ErgonomicsMultiplier, "ergonomicsMultiplier");

            return config;
        }

        private double Clamp(double value, double fallback, string key)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0.0)
            {
                _logger.Warning("[RecoilTweaker] " + key + " must be greater than 0, falling back to default");
                return fallback;
            }

            if (value < 0.05)
            {
                return 0.05;
            }

            if (value > 5.0)
            {
                return 5.0;
            }

            return value;
        }
    }

    /// <summary>
    /// Live endpoints used by the client plugin (F12 ConfigurationManager):
    ///   POST /recoil/apply  - body is RecoilConfig, returns RecoilApplyResult
    ///   GET  /recoil/state  - returns current RecoilApplyResult/current config
    ///   POST /recoil/reset  - restores pristine values
    /// </summary>
    [Injectable]
    public class RecoilRouter : StaticRouter
    {
        public RecoilRouter(JsonUtil jsonUtil, RecoilService service, ISptLogger<RecoilRouter> logger)
            : base(jsonUtil, BuildRoutes(service, logger))
        {
        }

        private static IEnumerable<RouteAction> BuildRoutes(RecoilService service, ISptLogger<RecoilRouter> logger)
        {
            return new List<RouteAction>
            {
                new RouteAction<RecoilConfig>("/recoil/apply", (url, config, sessionId, body, cancellationToken) =>
                {
                    logger.Info("[RecoilTweaker] live request /recoil/apply");
                    return new ValueTask<string>(Serialize(service.Apply(config)));
                }),

                new RouteAction<EmptyRequestData>("/recoil/state", (url, info, sessionId, body, cancellationToken) =>
                {
                    var current = new RecoilApplyResult { Ok = true, Config = service.CurrentConfig, Message = "current" };
                    return new ValueTask<string>(Serialize(current));
                }),

                new RouteAction<EmptyRequestData>("/recoil/reset", (url, info, sessionId, body, cancellationToken) =>
                {
                    logger.Info("[RecoilTweaker] live request /recoil/reset");
                    return new ValueTask<string>(Serialize(service.Reset()));
                })
            };
        }

        private static string Serialize(RecoilApplyResult result)
        {
            return JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = false });
        }
    }

    /// <summary>Loads config.jsonc on server start and applies it once.</summary>
    [Injectable]
    public class RecoilTweakerMod : IOnLoad
    {
        private const string ConfigFileName = "config.jsonc";

        private readonly RecoilService _service;
        private readonly ModHelper _modHelper;
        private readonly ISptLogger<RecoilTweakerMod> _logger;

        public RecoilTweakerMod(RecoilService service, ModHelper modHelper, ISptLogger<RecoilTweakerMod> logger)
        {
            _service = service;
            _modHelper = modHelper;
            _logger = logger;
        }

        public Task OnLoadAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                var modPath = _modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
                var config = LoadConfig(modPath);
                _service.Apply(config, false);
            }
            catch (Exception ex)
            {
                _logger.Error("[RecoilTweaker] failed to apply recoil changes", ex);
            }

            return Task.CompletedTask;
        }

        private RecoilConfig LoadConfig(string modPath)
        {
            var configPath = System.IO.Path.Combine(modPath, ConfigFileName);
            var defaults = new RecoilConfig();

            if (!File.Exists(configPath))
            {
                try
                {
                    File.WriteAllText(configPath, JsonSerializer.Serialize(defaults, JsonOptions()));
                    _logger.Info("[RecoilTweaker] config.jsonc was missing, default config written");
                }
                catch (Exception ex)
                {
                    _logger.Warning("[RecoilTweaker] could not write default config: " + ex.Message);
                }

                return defaults;
            }

            try
            {
                var json = File.ReadAllText(configPath);
                var config = JsonSerializer.Deserialize<RecoilConfig>(json, JsonOptions());
                return config ?? defaults;
            }
            catch (Exception ex)
            {
                _logger.Error("[RecoilTweaker] config.jsonc is invalid, using defaults", ex);
                return defaults;
            }
        }

        private static JsonSerializerOptions JsonOptions()
        {
            return new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                AllowTrailingCommas = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                WriteIndented = true
            };
        }
    }
}
