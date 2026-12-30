using System;
using System.IO;
using System.Linq;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Studio;
using UnityEngine;
using static KKStudioSocket.Services.TransformResolver;

namespace KKStudioSocket.Commands
{
    internal sealed class LightingCommandHandler : SceneEditHandler
    {
        internal LightingCommandHandler(Action<string> reply) : base(reply) { }
        private static BackgroundCtrl Background => Field<BackgroundCtrl>(App, "m_BackgroundCtrl");
        private static SunLightInfo.Info[] Variants => Studio.Map.Instance?.sunLightInfo?.infos ?? new SunLightInfo.Info[0];

        internal void Handle(LightingCommand cmd) => Run(() =>
        {
            switch (cmd.command)
            {
                case "list_light_types":
                    return Info.Instance.dicLightLoadInfo.OrderBy(x => x.Key).Select(x =>
                        new { lightId = x.Key, x.Value.name, target = x.Value.target.ToString() }).ToArray();
                case "get_light": case "light_aim_at": return LightObject(cmd);
                case "lighting_get": return State();
                case "character_light_set":
                    SetCharacter(cmd.color, cmd.intensity, cmd.rotation, cmd.shadow);
                    return State();
                case "lighting_apply_preset": return Preset(cmd.preset);
                case "list_map_lighting_presets":
                    return new { mapLightTypeAvailable = false, presets = Variants.Where(v => v != null)
                        .Select(v => new { sunType = (int)v.type, name = v.type.ToString() }).ToArray() };
                case "map_lighting_set":
                    if (cmd.mapLightType.HasValue) throw Missing("Live mapLightType control (use sunType)");
                    if (!cmd.sunType.HasValue) throw Invalid("Supply sunType.");
                    if (Variants.Length == 0) throw Missing("Map sun variants");
                    if (!Variants.Any(v => v != null && (int)v.type == cmd.sunType))
                        throw Invalid("Choose a sunType from list_map_lighting_presets.");
                    Editing = true;
                    Studio.Map.Instance.sunType = (SunLightInfo.Info.Type)cmd.sunType.Value;
                    return State();
                case "list_backgrounds": return new { backgrounds = Files(false), frames = Files(true) };
                case "set_background": case "set_frame": return Image(cmd);
                default: throw Invalid("Unknown lighting command.");
            }
        });

        private object LightObject(LightingCommand cmd)
        {
            bool aim = cmd.command == "light_aim_at";
            var obj = Find(aim ? cmd.lightId : cmd.objectId) as OCILight;
            if (obj == null) throw new CommandException("NOT_LIGHT", "Expected a light object ID.");
            var t = Root(obj);
            if (aim)
            {
                if (obj.lightType == LightType.Point) throw Invalid("A point light has no aim direction.");
                var direction = Resolve(cmd.target) - t.position;
                if (direction.sqrMagnitude < 1e-10f) throw Invalid("Light and target coincide.");
                var parent = obj.guideObject.nonconnect && obj.guideObject.parent != null ? obj.guideObject.parent : t.parent;
                var q = Quaternion.LookRotation(direction);
                Editing = true;
                obj.guideObject.changeAmount.rot = (parent == null ? q : Quaternion.Inverse(parent.rotation) * q).eulerAngles;
            }
            var l = obj.lightInfo;
            return new { objectId = l.dicKey, lightId = l.no, lightType = obj.lightType.ToString(),
                color = RGB(l.color), l.intensity, l.range, l.spotAngle, l.enable, l.shadow, l.drawTarget,
                position = XYZ(t.position), rotation = XYZ(t.eulerAngles) };
        }

        private static object State()
        {
            var c = Scene.charaLight;
            var frame = Field<UnityEngine.UI.RawImage>(App.frameCtrl, "imageFrame");
            return new {
                character = new { color = RGB(c.color), c.intensity, rotation = c.rot, c.shadow },
                map = new { sunType = Scene.sunLightType, mapLightType = (int)Scene.mapLight.type,
                    sunAvailable = Variants.Length > 0, mapLightTypeAvailable = false },
                Scene.enableShadow, ambientShadow = RGB(Scene.ambientShadow),
                background = new { fileName = Scene.background, visible = Background?.isVisible },
                frame = new { fileName = Scene.frame, visible = frame?.enabled }
            };
        }

        private void SetCharacter(float[] color, float? intensity, float[] rotation, bool? shadow)
        {
            if (color == null && intensity == null && rotation == null && shadow == null)
                throw Invalid("Supply at least one character light setting.");
            if (App.cameraLightCtrl == null) throw Missing("CameraLightCtrl");
            if (rotation != null && (rotation.Length != 2 || !rotation.All(Finite)))
                throw Invalid("Character light rotation requires two finite angles.");
            Range(intensity, "intensity", 0, 2);
            var c = Scene.charaLight;
            var rgb = ColorValue(color, c.color);
            Editing = true;
            c.color = rgb;
            c.intensity = intensity ?? c.intensity;
            if (rotation != null) Array.Copy(rotation, c.rot, 2);
            c.shadow = shadow ?? c.shadow;
            App.cameraLightCtrl.Reflect();
        }

        private object Preset(string name)
        {
            float bloom;
            if (!EffectsCommandHandler.Available("bloomAndFlares")) throw Missing("Bloom");
            var refresh = EffectsCommandHandler.Refresh("bloomInfo");
            switch (name)
            {
                case "portrait": SetCharacter(new[] { 1f, .91f, .83f }, 1.1f, new[] { 20f, -30f }, true); bloom = .35f; break;
                case "studio": SetCharacter(new[] { 1f, 1f, 1f }, 1f, new[] { 15f, 15f }, false); bloom = .2f; break;
                case "sunset": SetCharacter(new[] { 1f, .62f, .38f }, 1.3f, new[] { 10f, -65f }, true); bloom = .55f; break;
                case "night": SetCharacter(new[] { .48f, .62f, 1f }, .55f, new[] { 35f, 45f }, true); bloom = .15f; break;
                default: throw Invalid("Expected portrait, studio, sunset or night.");
            }
            Scene.enableBloom = true;
            Scene.bloomIntensity = bloom;
            refresh();
            return new { preset = name, lighting = State(), bloomIntensity = Scene.bloomIntensity };
        }

        private static string[] Files(bool frame)
        {
            var dir = Path.Combine(UserData.Path, frame ? "frame" : "bg");
            return !Directory.Exists(dir) ? new string[0] : Directory.GetFiles(dir)
                .Where(p => string.Equals(Path.GetExtension(p), ".png", StringComparison.OrdinalIgnoreCase))
                .Select(Path.GetFileName).OrderBy(n => n).ToArray();
        }

        private object Image(LightingCommand cmd)
        {
            bool frame = cmd.command == "set_frame";
            var bg = Background;
            var overlay = App.frameCtrl;
            if (frame ? overlay == null : bg == null) throw Missing("Image controller");
            if (cmd.fileName == null && !cmd.visible.HasValue) throw Invalid("Supply fileName or visible.");
            var file = cmd.fileName ?? (frame ? Scene.frame : Scene.background);
            bool show = cmd.visible ?? true;
            if ((cmd.fileName != null || show) && !Files(frame).Contains(file, StringComparer.OrdinalIgnoreCase))
                throw new CommandException("FILE_NOT_FOUND", "Choose a PNG name from list_backgrounds.");
            Editing = true;
            if (frame)
            {
                if (show && !overlay.Load(file)) throw new CommandException("IMAGE_LOAD_FAILED", "Frame load failed.");
                if (!show) { overlay.Release(); Scene.frame = file; }
            }
            else
            {
                if ((cmd.fileName != null || show) && !bg.Load(file))
                    throw new CommandException("IMAGE_LOAD_FAILED", "Background load failed.");
                bg.isVisible = show;
            }
            return State();
        }

        private static Material original, copy;
        internal static void RestoreSkybox()
        {
            if (copy == null) return;
            if (RenderSettings.skybox == copy) RenderSettings.skybox = original;
            UnityEngine.Object.Destroy(copy);
            copy = original = null;
        }

        internal void Handle(SkyboxCommand cmd) => Run(() =>
        {
            var sky = RenderSettings.skybox;
            bool rotation = sky != null && sky.HasProperty("_Rotation");
            bool exposure = sky != null && sky.HasProperty("_Exposure");
            if (cmd.command == "skybox_set")
            {
                if (cmd.preset != null) throw Missing("Skybox preset loading");
                if (cmd.rotation == null && cmd.exposure == null) throw Invalid("Supply rotation or exposure.");
                if (cmd.rotation.HasValue && !rotation || cmd.exposure.HasValue && !exposure)
                    throw Missing("Requested skybox shader property");
                Range(cmd.rotation, "rotation", float.MinValue);
                Range(cmd.exposure, "exposure", 0, 8);
                Editing = true;
                if (sky != copy)
                {
                    RestoreSkybox();
                    original = sky;
                    RenderSettings.skybox = sky = copy = new Material(sky);
                }
                if (cmd.rotation.HasValue) sky.SetFloat("_Rotation", cmd.rotation.Value);
                if (cmd.exposure.HasValue) sky.SetFloat("_Exposure", cmd.exposure.Value);
            }
            else if (cmd.command != "skybox_get") throw Invalid("Unknown skybox command.");
            return new { available = sky != null, material = sky?.name, presetAvailable = false,
                cameraUsesSkybox = App.cameraCtrl.mainCmaera.clearFlags == CameraClearFlags.Skybox,
                rotation = rotation ? (float?)sky.GetFloat("_Rotation") : null,
                exposure = exposure ? (float?)sky.GetFloat("_Exposure") : null };
        });
    }
}
