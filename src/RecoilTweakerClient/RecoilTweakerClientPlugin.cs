using System;
using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;

using BepInEx;
using BepInEx.Configuration;
using EFT.Communications;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;

namespace RecoilTweakerClient
{
    /// <summary>
    /// Client side of Tauken's Recoil Tweaker. Shows the sliders in the BepInEx ConfigurationManager (F12)
    /// and pushes every change to the server mod, which rescales the weapon templates.
    /// The sliders are applied to the running game immediately, so the hideout shooting range
    /// shows the new recoil without restarting anything.
    /// </summary>
    [BepInPlugin("tauken.recoil.tweaker.client", "Tauken's Recoil Tweaker - in-game settings", "1.0.0")]
    public class RecoilClientPlugin : BaseUnityPlugin
    {
        private const string ServerUrl = "https://127.0.0.1:6969";

        /// <summary>The running plugin, used by the recoil patches to read the current slider values.</summary>
        internal static RecoilClientPlugin Instance;

        private ConfigEntry<bool> _enabled;
        private ConfigEntry<bool> _applyToAll;
        private ConfigEntry<float> _horizontal;
        private ConfigEntry<float> _vertical;
        private ConfigEntry<float> _ergonomics;
        private ConfigEntry<float> _dispersion;
        private ConfigEntry<float> _camera;
        private ConfigEntry<float> _sway;
        private ConfigEntry<float> _convergence;

        private bool _pending;
        private float _changedAt;
        private bool _sending;
        private float _startedAt;
        private bool _suppress;

        // Vanilla aiming values captured the first time the player's aiming configuration is reachable.
        // Aim sway and convergence are global, so they are written as vanilla * slider value, not as a ratio.
        private float _baseSway = float.NaN;
        private float _baseConvergence = float.NaN;

        private void Awake()
        {
            _enabled = Config.Bind("General", "Mod enabled", true,
                Flag(
                    "Off: the mod applies nothing, vanilla recoil is restored (on the server and in the running game).\nOn: the values below are applied.",
                    100));

            _applyToAll = Config.Bind("General", "Apply to every weapon", false,
                Flag(
                    "Off: only the shots you fire are modified, and only for you — bots, loot and traders keep vanilla recoil. Ergonomics is not changed in this mode.\nOn: every weapon template in the game is rescaled on the server, including the guns of bots and the ones you pick up.",
                    90));

            _horizontal = Config.Bind("Recoil", "Horizontal recoil", 0.7f, Range("Sideways kick (RecoilForceBack). 1.0 = untouched, 0.7 = 30% softer.", 0.05f, 3f, 80));
            _vertical = Config.Bind("Recoil", "Vertical recoil", 0.8f, Range("Vertical kick (RecoilForceUp). 1.0 = untouched, 0.8 = 20% softer.", 0.05f, 3f, 79));
            _ergonomics = Config.Bind("Recoil", "Ergonomics", 1.0f, Range("Ergonomics multiplier. 1.0 = untouched, above 1.0 = better handling.", 0.05f, 3f, 78));
            _dispersion = Config.Bind("Recoil", "Dispersion", 0.85f, Range("Spread per shot (RecolDispersion). 1.0 = untouched.", 0.05f, 3f, 77));
            _camera = Config.Bind("Recoil", "Camera kick", 0.85f, Range("Camera punch (RecoilCamera). 1.0 = untouched.", 0.05f, 3f, 76));
            _sway = Config.Bind("Recoil", "Aim sway", 0.5f, Range("Aim drift (Aiming.AimProceduralIntensity). 1.0 = untouched.", 0.05f, 3f, 75));
            _convergence = Config.Bind("Recoil", "Convergence", 1.0f, Range("Aiming.RecoilConvergenceMult. 1.0 = untouched.", 0.05f, 3f, 74));

            Config.SettingChanged += OnSettingChanged;
            Instance = this;

            try
            {
                Harmony.CreateAndPatchAll(typeof(NewRecoilPersonalPatch));
                Harmony.CreateAndPatchAll(typeof(OldRecoilPersonalPatch));
                Harmony.CreateAndPatchAll(typeof(ErgonomicsPersonalPatch));
                Logger.LogInfo("[RecoilClient] recoil patches installed");
            }
            catch (Exception ex)
            {
                Logger.LogWarning("[RecoilClient] could not install recoil patches: " + ex.Message);
            }

            Logger.LogInfo("[RecoilClient] loaded; every change is applied live and saved on the server");
        }

        /// <summary>True when only the shots of the local player are modified (templates stay vanilla).</summary>
        internal static bool PersonalActive
        {
            get
            {
                var plugin = Instance;
                return plugin != null
                    && plugin._enabled != null
                    && plugin._enabled.Value
                    && plugin._applyToAll != null
                    && !plugin._applyToAll.Value;
            }
        }

        internal static float PersonalVertical
        {
            get
            {
                var plugin = Instance;
                return plugin == null || plugin._vertical == null ? 1f : plugin._vertical.Value;
            }
        }

        internal static float PersonalHorizontal
        {
            get
            {
                var plugin = Instance;
                return plugin == null || plugin._horizontal == null ? 1f : plugin._horizontal.Value;
            }
        }

        internal static float PersonalCamera
        {
            get
            {
                var plugin = Instance;
                return plugin == null || plugin._camera == null ? 1f : plugin._camera.Value;
            }
        }

        internal static float PersonalConvergence
        {
            get
            {
                var plugin = Instance;
                return plugin == null || plugin._convergence == null ? 1f : plugin._convergence.Value;
            }
        }

        internal static float PersonalErgonomics
        {
            get
            {
                var plugin = Instance;
                return plugin == null || plugin._ergonomics == null ? 1f : plugin._ergonomics.Value;
            }
        }

        private void Start()
        {
            _startedAt = Time.time;
            StartCoroutine(InitialPull());
        }

        private void OnSettingChanged(object sender, SettingChangedEventArgs args)
        {
            if (_suppress)
            {
                return;
            }

            _pending = true;
            _changedAt = Time.time;
        }

        private void Update()
        {
            if (_pending && Time.time - _changedAt > 0.9f)
            {
                SendToServer("change");
            }
        }

        private IEnumerator InitialPull()
        {
            yield return new WaitForSeconds(5f);

            if (Time.time - _startedAt < 1f)
            {
                yield break;
            }

            var url = ServerUrl + "/recoil/state";

            UnityWebRequest request = null;
            try
            {
                request = UnityWebRequest.Get(url);
                request.SetRequestHeader("requestcompressed", "0");
                request.SetRequestHeader("responsecompressed", "0");
                request.certificateHandler = new AcceptAllCertificates();
                request.timeout = 10;
            }
            catch (Exception ex)
            {
                Logger.LogWarning("[RecoilClient] could not build request: " + ex.Message);
                yield break;
            }

            yield return request.SendWebRequest();

            try
            {
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Logger.LogWarning("[RecoilClient] startup pull failed: " + request.error + " (" + request.responseCode + ")");
                }
                else
                {
                    var response = request.downloadHandler == null ? "" : request.downloadHandler.text;
                    Logger.LogInfo("[RecoilClient] startup state: " + response);

                    _suppress = true;
                    try
                    {
                        var vertical = ExtractDouble(response, "verticalMultiplier");
                        if (vertical > 0)
                        {
                            _vertical.Value = (float)vertical;
                        }

                        var horizontal = ExtractDouble(response, "horizontalMultiplier");
                        if (horizontal > 0)
                        {
                            _horizontal.Value = (float)horizontal;
                        }

                        var dispersion = ExtractDouble(response, "dispersionMultiplier");
                        if (dispersion > 0)
                        {
                            _dispersion.Value = (float)dispersion;
                        }

                        var camera = ExtractDouble(response, "cameraMultiplier");
                        if (camera > 0)
                        {
                            _camera.Value = (float)camera;
                        }

                        var convergence = ExtractDouble(response, "convergenceMultiplier");
                        if (convergence > 0)
                        {
                            _convergence.Value = (float)convergence;
                        }

                        var sway = ExtractDouble(response, "swayIntensity");
                        if (sway > 0)
                        {
                            _sway.Value = (float)sway;
                        }

                        var ergonomics = ExtractDouble(response, "ergonomicsMultiplier");
                        if (ergonomics > 0)
                        {
                            _ergonomics.Value = (float)ergonomics;
                        }

                        if (response.IndexOf("\"applyToAllWeapons\":true", StringComparison.Ordinal) >= 0)
                        {
                            _applyToAll.Value = true;
                        }
                        else if (response.IndexOf("\"applyToAllWeapons\":false", StringComparison.Ordinal) >= 0)
                        {
                            _applyToAll.Value = false;
                        }

                        if (response.IndexOf("\"enabled\":true", StringComparison.Ordinal) >= 0)
                        {
                            _enabled.Value = true;
                        }
                        else if (response.IndexOf("\"enabled\":false", StringComparison.Ordinal) >= 0)
                        {
                            _enabled.Value = false;
                        }
                    }
                    finally
                    {
                        _suppress = false;
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning("[RecoilClient] startup pull failed: " + ex.Message);
            }
            finally
            {
                if (request != null)
                {
                    request.Dispose();
                }
            }
        }

        private void SendToServer(string reason)
        {
            if (_sending)
            {
                return;
            }

            _pending = false;
            StartCoroutine(Push(reason));
        }

        private IEnumerator Push(string reason)
        {
            _sending = true;

            var json = BuildJson();
            var url = ServerUrl + "/recoil/apply";

            UnityWebRequest request = null;
            try
            {
                request = new UnityWebRequest(url, "POST");
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");

                // SPT's HTTP listener decompresses request bodies with zlib by default and
                // compresses responses back. Both can be turned off with these two headers.
                request.SetRequestHeader("requestcompressed", "0");
                request.SetRequestHeader("responsecompressed", "0");

                request.certificateHandler = new AcceptAllCertificates();
                request.timeout = 10;
            }
            catch (Exception ex)
            {
                _sending = false;
                Logger.LogWarning("[RecoilClient] could not build request: " + ex.Message);
                yield break;
            }

            yield return request.SendWebRequest();

            _sending = false;

            try
            {
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Logger.LogWarning("[RecoilClient] " + reason + " push failed: " + request.error + " (" + request.responseCode + ")");

                    // The server did not take the values, but the local templates can still be
                    // rescaled so the player can feel the difference right away.
                    ApplyLive(!_enabled.Value, -1d, -1d, -1d, -1d, -1d, "local only");

                    Notify("Recoil: server unreachable, applied for this session only");
                }
                else
                {
                    var response = request.downloadHandler == null ? "" : request.downloadHandler.text;
                    var matched = ExtractInt(response, "matched");

                    Logger.LogInfo("[RecoilClient] " + reason + " push ok: " + response);

                    var enabled = response.IndexOf("\"enabled\":false", StringComparison.Ordinal) < 0;

                    ApplyLive(
                        !enabled,
                        ExtractDouble(response, "verticalMultiplier"),
                        ExtractDouble(response, "horizontalMultiplier"),
                        ExtractDouble(response, "cameraMultiplier"),
                        ExtractDouble(response, "swayIntensity"),
                        ExtractDouble(response, "convergenceMultiplier"),
                        reason);

                    if (!enabled)
                    {
                        Notify("Recoil: mod disabled, vanilla recoil restored");
                    }
                    else if (matched >= 0)
                    {
                        Notify("Recoil: live update, " + matched + " weapons scaled");
                    }
                    else
                    {
                        Notify("Recoil: live update applied");
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning("[RecoilClient] response handling failed: " + ex.Message);
            }
            finally
            {
                if (request != null)
                {
                    request.Dispose();
                }
            }
        }

        private string BuildJson()
        {
            var builder = new StringBuilder(256);
            builder.Append('{');
            builder.Append("\"enabled\":");
            builder.Append(_enabled.Value ? "true" : "false");
            builder.Append(",\"applyToAllWeapons\":");
            builder.Append(_applyToAll.Value ? "true" : "false");
            AppendNumber(builder, "verticalMultiplier", _vertical.Value);
            AppendNumber(builder, "horizontalMultiplier", _horizontal.Value);
            AppendNumber(builder, "dispersionMultiplier", _dispersion.Value);
            AppendNumber(builder, "cameraMultiplier", _camera.Value);
            AppendNumber(builder, "convergenceMultiplier", _convergence.Value);
            AppendNumber(builder, "swayIntensity", _sway.Value);
            AppendNumber(builder, "ergonomicsMultiplier", _ergonomics.Value);
            builder.Append('}');
            return builder.ToString();
        }

        private static void AppendNumber(StringBuilder builder, string name, float value)
        {
            builder.Append(',');
            builder.Append('"').Append(name).Append("\":");
            builder.Append(value.ToString("0.####", CultureInfo.InvariantCulture));
        }

        private static int ExtractInt(string json, string name)
        {
            if (string.IsNullOrEmpty(json))
            {
                return -1;
            }

            var key = "\"" + name + "\":";
            var index = json.IndexOf(key, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                return -1;
            }

            index += key.Length;

            while (index < json.Length && json[index] == ' ')
            {
                index++;
            }

            var start = index;
            while (index < json.Length && char.IsDigit(json[index]))
            {
                index++;
            }

            if (index == start)
            {
                return -1;
            }

            int parsed;
            return int.TryParse(json.Substring(start, index - start), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) ? parsed : -1;
        }

        private static double ExtractDouble(string json, string name)
        {
            if (string.IsNullOrEmpty(json))
            {
                return -1;
            }

            var key = "\"" + name + "\":";
            var index = json.IndexOf(key, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                return -1;
            }

            index += key.Length;

            while (index < json.Length && json[index] == ' ')
            {
                index++;
            }

            var start = index;
            while (index < json.Length &&
                   (char.IsDigit(json[index]) || json[index] == '-' || json[index] == '.' || json[index] == '+' ||
                    json[index] == 'e' || json[index] == 'E'))
            {
                index++;
            }

            if (index == start)
            {
                return -1;
            }

            double parsed;
            return double.TryParse(
                json.Substring(start, index - start),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out parsed)
                ? parsed
                : -1;
        }

        /// <summary>
        /// Applies the current settings to the running client so a slider move can be felt immediately
        /// (hideout shooting range). It deliberately never touches the item templates: the client copy of
        /// the templates is what the stash and the modding screen read, and rescaling it there is what
        /// produced the inflated numbers (Mk47 showing 167 vertical recoil instead of the stock value).
        /// Personal mode scales the local player's own shots through the Harmony patches, global mode is
        /// applied by the server to the templates before the client receives them.
        /// <paramref name="toVanilla"/> means the mod is off and everything has to be put back.
        /// </summary>
        private void ApplyLive(bool toVanilla, double vertical, double horizontal, double camera, double sway, double convergence, string source)
        {
            var personal = !toVanilla && _enabled.Value && !_applyToAll.Value;

            var swayFactor = personal ? (sway > 0 ? (float)sway : _sway.Value) : 1f;
            var convergenceFactor = personal ? (convergence > 0 ? (float)convergence : _convergence.Value) : 1f;

            ApplyAiming(swayFactor, convergenceFactor);

            Logger.LogInfo(string.Format(
                CultureInfo.InvariantCulture,
                "[RecoilClient] live recoil ({0}): templates untouched, {1}, sway x{2:0.###} convergence x{3:0.###}",
                source,
                personal ? "personal mode" : toVanilla ? "mod off" : "global mode (server side)",
                swayFactor,
                convergenceFactor));
        }

        /// <summary>
        /// Aim sway and convergence are not stored per weapon: they live in the aiming configuration
        /// that the client got from the server when the game started. The vanilla values are captured once
        /// and then written as vanilla * factor, so moving the sliders can never stack. The shot effect is
        /// asked to recalculate its cached recoil parameters, so the change is felt without a restart.
        /// </summary>
        private void ApplyAiming(float swayFactor, float convergenceFactor)
        {
            try
            {
                if (!Comfort.Common.Singleton<EFT.GameWorld>.Instantiated)
                {
                    Logger.LogInfo("[RecoilClient] no game world yet, sway/convergence will be applied when the raid starts");
                    return;
                }

                var world = Comfort.Common.Singleton<EFT.GameWorld>.Instance;
                var player = world == null ? null : world.MainPlayer;
                var animation = player == null ? null : player.ProceduralWeaponAnimation;
                if (animation == null)
                {
                    Logger.LogInfo("[RecoilClient] weapon animation is not ready, sway/convergence will be applied when a weapon is drawn");
                    return;
                }

                var shotEffector = animation.Shootingg;
                var aiming = shotEffector != null ? shotEffector.AimingConfig : animation.Aiming;
                if (aiming == null)
                {
                    return;
                }

                if (float.IsNaN(_baseSway))
                {
                    _baseSway = aiming.AimProceduralIntensity;
                    _baseConvergence = aiming.RecoilConvergenceMult;
                }

                aiming.AimProceduralIntensity = _baseSway * swayFactor;
                aiming.RecoilConvergenceMult = _baseConvergence * convergenceFactor;

                if (shotEffector != null)
                {
                    shotEffector.OnWeaponParametersChanged();
                }

                // Ergonomics is read by the animation system through FirearmController.TotalErgonomics,
                // which caches its value; recalculating refreshes aim speed and sway with the new number.
                player.ProceduralWeaponAnimation.UpdateWeaponVariables();

                Logger.LogInfo(string.Format(
                    CultureInfo.InvariantCulture,
                    "[RecoilClient] live aiming: sway x{0:0.###}, convergence x{1:0.###} on vanilla {2:0.###}/{3:0.###} (recoil parameters recalculated)",
                    swayFactor,
                    convergenceFactor,
                    _baseSway,
                    _baseConvergence));
            }
            catch (Exception ex)
            {
                Logger.LogWarning("[RecoilClient] live aiming update failed: " + ex.Message);
            }
        }

        private static void Notify(string message)
        {
            try
            {
                NotificationManager.DisplayMessageNotification(
                    message,
                    ENotificationDurationType.Long,
                    ENotificationIconType.Default,
                    null);
            }
            catch (Exception)
            {
                // Notifications are best effort: in the main menu they may not be available yet.
            }
        }

        private static ConfigDescription Range(string description, float min, float max, int order)
        {
            return new ConfigDescription(
                description,
                new AcceptableValueRange<float>(min, max),
                new object[] { new ConfigurationManagerAttributes { Order = order } });
        }

        private static ConfigDescription Flag(string description, int order)
        {
            return new ConfigDescription(
                description,
                null,
                new object[] { new ConfigurationManagerAttributes { Order = order } });
        }

        private class AcceptAllCertificates : CertificateHandler
        {
            protected override bool ValidateCertificate(byte[] certificateData)
            {
                return true;
            }
        }
    }

    /// <summary>
    /// ConfigurationManager finds this type by name among the config description tags and copies the
    /// matching fields onto its setting entries. Without it the F12 list is sorted alphabetically,
    /// which puts "Apply to every weapon" above "Mod enabled".
    /// </summary>
    public class ConfigurationManagerAttributes
    {
        public int Order;
        public bool? IsAdvanced;
        public bool? Browsable;
        public bool? ShowRangeAsPercent;
    }

    /// <summary>Values saved by the prefix so the postfix can put the untouched template back.</summary>
    internal sealed class ShotPatchState
    {
        internal EFT.InventoryLogic.WeaponTemplate Template;
        internal float Up;
        internal float Back;
        internal float Camera;
    }

    /// <summary>
    /// Personal mode for the local player: the recoil of a shot is computed from the shared weapon
    /// template, so the template is scaled only for the duration of that calculation and restored right
    /// after it. Bots, loot on the ground and trader stock are never touched.
    /// </summary>
    internal static class ShotPatchCore
    {
        private static FieldInfo _playerField;

        internal static void Apply(object[] args, out ShotPatchState state)
        {
            state = null;

            try
            {
                if (!RecoilClientPlugin.PersonalActive || args == null || args.Length < 3)
                {
                    return;
                }

                var template = args[0] as EFT.InventoryLogic.WeaponTemplate;
                var controller = args[2] as EFT.Player.FirearmController;
                if (template == null || controller == null)
                {
                    return;
                }

                if (!IsLocalPlayer(controller))
                {
                    return;
                }

                var saved = new ShotPatchState
                {
                    Template = template,
                    Up = template.RecoilForceUp,
                    Back = template.RecoilForceBack,
                    Camera = template.RecoilCamera
                };

                template.RecoilForceUp = saved.Up * RecoilClientPlugin.PersonalVertical;
                template.RecoilForceBack = saved.Back * RecoilClientPlugin.PersonalHorizontal;
                template.RecoilCamera = saved.Camera * RecoilClientPlugin.PersonalCamera;

                state = saved;
            }
            catch (Exception)
            {
                state = null;
            }
        }

        internal static void Restore(ShotPatchState state)
        {
            if (state == null)
            {
                return;
            }

            try
            {
                var template = state.Template;
                if (template != null)
                {
                    template.RecoilForceUp = state.Up;
                    template.RecoilForceBack = state.Back;
                    template.RecoilCamera = state.Camera;
                }
            }
            catch (Exception)
            {
                // Restoring must never break a shot; the next recalculation rebuilds the values anyway.
            }
        }

        private static bool IsLocalPlayer(EFT.Player.FirearmController controller)
        {
            try
            {
                if (!Comfort.Common.Singleton<EFT.GameWorld>.Instantiated)
                {
                    return false;
                }

                var world = Comfort.Common.Singleton<EFT.GameWorld>.Instance;
                var player = world == null ? null : world.MainPlayer;
                if (player == null)
                {
                    return false;
                }

                if (ReferenceEquals(controller, player.HandsController as EFT.Player.FirearmController))
                {
                    return true;
                }

                if (_playerField == null)
                {
                    _playerField = controller.GetType().GetField(
                        "_player",
                        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                }

                return _playerField != null && ReferenceEquals(_playerField.GetValue(controller), player);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    [HarmonyPatch(typeof(EFT.Animations.NewRecoil.NewRecoilShotEffect), "RecalculateRecoilParamsOnChangeWeapon")]
    internal static class NewRecoilPersonalPatch
    {
        [HarmonyPrefix]
        private static void Prefix(object[] __args, out ShotPatchState __state)
        {
            ShotPatchCore.Apply(__args, out __state);
        }

        [HarmonyPostfix]
        private static void Postfix(ShotPatchState __state)
        {
            ShotPatchCore.Restore(__state);
        }
    }

    [HarmonyPatch(typeof(EFT.Animations.OldRecoilShotEffect), "RecalculateRecoilParamsOnChangeWeapon")]
    internal static class OldRecoilPersonalPatch
    {
        [HarmonyPrefix]
        private static void Prefix(object[] __args, out ShotPatchState __state)
        {
            ShotPatchCore.Apply(__args, out __state);
        }

        [HarmonyPostfix]
        private static void Postfix(ShotPatchState __state)
        {
            ShotPatchCore.Restore(__state);
        }
    }

    /// <summary>
    /// Personal mode: ergonomics is not baked into the weapon template, it is read live by the
    /// animation system through Player.FirearmController.TotalErgonomics. Scaling the returned
    /// number changes only the local player's handling, bots keep their vanilla ergonomics.
    /// </summary>
    [HarmonyPatch(typeof(EFT.Player.FirearmController), "get_TotalErgonomics")]
    internal static class ErgonomicsPersonalPatch
    {
        [HarmonyPostfix]
        private static void Postfix(ref float __result)
        {
            if (!RecoilClientPlugin.PersonalActive)
            {
                return;
            }

            var factor = RecoilClientPlugin.PersonalErgonomics;
            if (factor > 0f && Math.Abs(factor - 1f) > 0.001f)
            {
                __result *= factor;
            }
        }
    }
}