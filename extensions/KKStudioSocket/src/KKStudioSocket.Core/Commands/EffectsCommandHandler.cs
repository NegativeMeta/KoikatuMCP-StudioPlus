using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Studio;
using UnityEngine;
using UnityStandardAssets.ImageEffects;
using static KKStudioSocket.Services.TransformResolver;

namespace KKStudioSocket.Commands
{
    internal sealed class EffectsCommandHandler : SceneEditHandler
    {
        internal EffectsCommandHandler(Action<string> reply) : base(reply) { }
        internal static bool Available(string field) => Field<Behaviour>(App.systemButtonCtrl, field) != null;
        private static DepthOfField Depth => Field<DepthOfField>(App.systemButtonCtrl, "depthOfField");

        private static object State()
        {
            var s = Scene;
            var d = Depth;
            return new {
                bloom = new { available = Available("bloomAndFlares"), enabled = s.enableBloom,
                    intensity = s.bloomIntensity, blur = s.bloomBlur, threshold = s.bloomThreshold },
                fog = new { available = Available("globalFog"), enabled = s.enableFog,
                    color = RGB(s.fogColor), height = s.fogHeight, startDistance = s.fogStartDistance },
                dof = new { available = d != null, enabled = s.enableDepth, aperture = s.depthAperture,
                    focalSize = s.depthFocalSize, focalLength = d?.focalLength, follow = tracking != null },
                ambientOcclusion = new { available = Available("amplifyOcclusionEffect"), enabled = s.enableAOE,
                    color = RGB(s.aoeColor), radius = s.aoeRadius },
                vignette = new { available = Available("vignetteAndChromaticAberration"), enabled = s.enableVignette },
                sunShafts = new { available = Available("_sunShafts"), enabled = s.enableSunShafts,
                    color = RGB(s.sunColor), thresholdColor = RGB(s.sunThresholdColor), caster = s.sunCaster,
                    mapControlled = Studio.Map.Instance.isSunLightInfo },
                colorCorrection = new { available = Available("amplifyColorEffect"), no = s.aceNo, blend = s.aceBlend,
                    filters = Info.Instance.dicFilterLoadInfo.Select(x => new { no = x.Key, x.Value.name }).ToArray() }
            };
        }

        // The full refresh also reapplies the map, LUT and sun caster, even for a
        // single DOF change. Bind the same native UpdateInfo methods individually.
        internal static Action Refresh(params string[] names)
        {
            var ctrl = App.systemButtonCtrl;
            if (ctrl == null) throw Missing("SystemButtonCtrl");
            var actions = new List<Action>();
            foreach (string name in names.Where(n => n != null))
            {
                var info = typeof(SystemButtonCtrl).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(ctrl);
                var update = info?.GetType().GetMethod("UpdateInfo", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null);
                if (update == null || update.ReturnType != typeof(void))
                {
                    if (Available("_sunShafts") && Available("amplifyColorEffect")) return ctrl.UpdateInfo;
                    throw Missing(name + ".UpdateInfo");
                }
                actions.Add(() => update.Invoke(info, null));
            }
            return () => { foreach (var action in actions) action(); };
        }

        private static void Check(object settings, string component)
        {
            if (settings == null) return;
            if (!Available(component)) throw Missing(component);
            if (!settings.GetType().GetProperties().Any(p => p.GetValue(settings, null) != null))
                throw Invalid("Supply at least one setting for " + component + ".");
        }

        internal void Handle(EffectsCommand cmd) => Run(() =>
        {
            switch (cmd.command)
            {
                case "effects_get": return State();
                case "effects_set": Apply(cmd); break;
                case "camera_focus": Focus(cmd); break;
                default: throw Invalid("Unknown effects command.");
            }
            return State();
        });

        private void Apply(EffectsCommand cmd)
        {
            var b = cmd.bloom;
            var f = cmd.fog;
            var d = cmd.dof;
            var a = cmd.ambientOcclusion;
            var v = cmd.vignette;
            var sun = cmd.sunShafts;
            var filter = cmd.colorCorrection;
            if (b == null && f == null && d == null && a == null && v == null && sun == null && filter == null)
                throw Invalid("Supply at least one effect.");
            Check(b, "bloomAndFlares");
            Check(f, "globalFog");
            Check(d, "depthOfField");
            Check(a, "amplifyOcclusionEffect");
            Check(v, "vignetteAndChromaticAberration");
            Check(sun, "_sunShafts");
            Check(filter, "amplifyColorEffect");
            Range(b?.intensity, "intensity");
            Range(b?.blur, "blur");
            Range(b?.threshold, "threshold");
            Range(f?.height, "height", float.MinValue);
            Range(f?.startDistance, "startDistance");
            Range(d?.focalSize, "focalSize", 0, 2);
            Range(d?.aperture, "aperture");
            Range(a?.radius, "radius");
            Range(filter?.blend, "blend", 0, 1);
            if (filter?.no != null && !Info.Instance.dicFilterLoadInfo.ContainsKey(filter.no.Value))
                throw Invalid("Unknown filter. See effects_get.");
            if (sun?.caster != null)
            {
                if (Studio.Map.Instance.isSunLightInfo) throw Missing("Custom sun caster on a map-controlled sun");
                if (sun.caster != -1 && !(Find(sun.caster) is OCIItem)) throw Invalid("caster must be an item ID or -1.");
            }
            var s = Scene;
            var refresh = Refresh(b == null ? null : "bloomInfo", f == null ? null : "fogInfo",
                d == null ? null : "dofInfo", a == null ? null : "amplifyOcculusionEffectInfo",
                v == null ? null : "vignetteInfo", sun == null ? null : "sunShaftsInfo",
                filter == null ? null : "amplifyColorEffectInfo");
            var fog = ColorValue(f?.color, s.fogColor);
            var ao = ColorValue(a?.color, s.aoeColor);
            var rays = ColorValue(sun?.color, s.sunColor);
            var threshold = ColorValue(sun?.thresholdColor, s.sunThresholdColor);
            Editing = true;
            s.enableBloom = b?.enabled ?? s.enableBloom;
            s.bloomIntensity = b?.intensity ?? s.bloomIntensity;
            s.bloomThreshold = b?.threshold ?? s.bloomThreshold;
            s.bloomBlur = b?.blur ?? s.bloomBlur;
            s.enableFog = f?.enabled ?? s.enableFog;
            s.fogHeight = f?.height ?? s.fogHeight;
            s.fogStartDistance = f?.startDistance ?? s.fogStartDistance;
            s.fogColor = fog;
            s.enableDepth = d?.enabled ?? s.enableDepth;
            s.depthAperture = d?.aperture ?? s.depthAperture;
            s.depthFocalSize = d?.focalSize ?? s.depthFocalSize;
            s.enableAOE = a?.enabled ?? s.enableAOE;
            s.aoeColor = ao;
            s.aoeRadius = a?.radius ?? s.aoeRadius;
            s.enableVignette = v?.enabled ?? s.enableVignette;
            s.enableSunShafts = sun?.enabled ?? s.enableSunShafts;
            s.sunColor = rays;
            s.sunThresholdColor = threshold;
            s.sunCaster = sun?.caster ?? s.sunCaster;
            s.aceNo = filter?.no ?? s.aceNo;
            s.aceBlend = filter?.blend ?? s.aceBlend;
            refresh();
            if (d?.enabled == false) ResetFocus();
        }

        // Preserve Studio's original focus controller when leaving the scene.
        private static DepthOfField owned;
        private static Transform previous, tracking;
        private static float previousLength;
        private static Vector3 offset;

        internal static void ResetFocus()
        {
            if (owned != null && owned.focalTransform == null)
            {
                owned.focalTransform = previous;
                owned.focalLength = previousLength;
            }
            owned = null;
            tracking = previous = null;
        }

        private static float Distance(DepthOfField effect, Vector3 point)
        {
            var camera = effect.GetComponent<Camera>();
            if (camera == null) throw Missing("DOF camera");
            var z = camera.WorldToViewportPoint(point).z;
            if (!Finite(z) || z <= camera.nearClipPlane || z > camera.farClipPlane)
                throw Invalid("Focus target is outside the camera depth range.");
            return z;
        }

        private void Focus(EffectsCommand cmd)
        {
            var d = Depth;
            if (d == null) throw Missing("DepthOfField");
            var target = Target(cmd.target);
            var local = cmd.target.offset == null ? Vector3.zero : Vector(cmd.target.offset, "offset");
            float distance = Distance(d, target.TransformPoint(local));
            Apply(new EffectsCommand { dof = new DofSettings { enabled = true, aperture = cmd.aperture, focalSize = cmd.focalSize } });
            if (owned != d)
            {
                ResetFocus();
                owned = d;
                previous = d.focalTransform;
                previousLength = d.focalLength;
            }
            d.focalTransform = null;
            d.focalLength = distance;
            tracking = cmd.follow == true ? target : null;
            offset = local;
        }

        internal static void UpdateFocus()
        {
            if (owned == null || tracking == null) return;
            if (!owned.enabled || owned.focalTransform != null) { ResetFocus(); return; }
            try { owned.focalLength = Distance(owned, tracking.TransformPoint(offset)); }
            catch (CommandException) { tracking = null; }
        }
    }
}
