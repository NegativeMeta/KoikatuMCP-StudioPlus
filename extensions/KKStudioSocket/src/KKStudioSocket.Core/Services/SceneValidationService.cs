using System;
using System.Collections.Generic;
using System.Linq;
using KKStudioSocket.Commands;
using Studio;
using UnityEngine;
using static KKStudioSocket.Services.TransformResolver;

namespace KKStudioSocket.Services
{
    internal static class SceneValidationService
    {
        private static readonly string[] All = { "framing", "ground", "overlap", "camera", "visibility" };

        internal static object Inspect(string[] checks)
        {
            checks = checks ?? All;
            if (checks.Except(All).Any())
                throw new CommandException("INVALID_ARGUMENT", "Use framing, ground, overlap, camera or visibility.");
            var issues = new List<object>();
            int errors = 0;
            void issue(string code, bool error, int id, int? other, string message)
            {
                if (error) ++errors;
                issues.Add(new { code, severity = error ? "error" : "warning", objectId = id,
                    objectIds = other.HasValue ? new[] { id, other.Value } : new[] { id }, message });
            }
            var camera = checks.Any(c => c == "framing" || c == "camera" || c == "visibility")
                ? CameraStateService.Controller.mainCmaera : null;
            var scene = Studio.Studio.Instance.dicObjectCtrl;
            var boxes = new Dictionary<int, Bounds>();
            var actors = new List<int>();
            foreach (var pair in scene.OrderBy(p => p.Key))
            {
                int id = pair.Key;
                bool hasGeometry = pair.Value is OCIChar || pair.Value is OCIItem;
                bool lowRoot = checks.Contains("ground") && pair.Value?.guideObject?.transformTarget != null &&
                    Root(pair.Value).position.y < -0.01f;
                if (lowRoot) issue("BELOW_GROUND", false, id, null, "Root below the reference plane Y=0.");
                if (!hasGeometry || checks.Length == 0) continue;
                try
                {
                    var box = BoundsOf(pair.Value, false);
                    boxes.Add(id, box);
                    if (pair.Value is OCIChar) actors.Add(id);
                    if (!lowRoot && checks.Contains("ground") && box.min.y < -0.01f)
                        issue("BELOW_GROUND", false, id, null, "Bounds below the reference plane Y=0.");
                    if (checks.Contains("camera") && box.Contains(camera.transform.position))
                        issue("CAMERA_INSIDE_BOUNDS", false, id, null, "Camera lies inside renderer bounds.");
                }
                catch (CommandException ex) { issue(ex.Code, false, id, null, ex.Message); }
            }
            var planes = camera == null ? null : GeometryUtility.CalculateFrustumPlanes(camera);
            foreach (int id in actors)
            {
                var box = boxes[id];
                if (checks.Contains("overlap"))
                    foreach (int other in actors)
                        if (id < other && box.Intersects(boxes[other]))
                            issue("CHARACTER_OVERLAP", false, id, other, "Character bounds intersect.");
                if (planes == null) continue;
                if (!GeometryUtility.TestPlanesAABB(planes, box))
                {
                    if (checks.Contains("framing")) issue("OUT_OF_FRAME", true, id, null, "Character outside camera frustum.");
                    continue;
                }
                if (checks.Contains("framing"))
                {
                    for (int corner = 0; corner < 8; ++corner)
                    {
                        var p = camera.WorldToViewportPoint(new Vector3((corner & 1) == 0 ? box.min.x : box.max.x,
                            (corner & 2) == 0 ? box.min.y : box.max.y, (corner & 4) == 0 ? box.min.z : box.max.z));
                        if (p.z < camera.nearClipPlane || p.z > camera.farClipPlane ||
                            p.x < 0.03f || p.x > 0.97f || p.y < 0.03f || p.y > 0.97f)
                        {
                            issue("PARTIAL_FRAME", false, id, null, "Character bounds extend outside the 3% safe margin.");
                            break;
                        }
                    }
                }
                if (!checks.Contains("visibility")) continue;
                // Test foreground bounds only up to the first surface of the target.
                var screen = camera.WorldToViewportPoint(box.center);
                if (screen.z <= 0 || screen.x < 0 || screen.y < 0 || screen.x > 1 || screen.y > 1) continue;
                var ray = camera.ViewportPointToRay(screen);
                if (!box.IntersectRay(ray, out float nearest)) continue;
                int? blocker = null;
                foreach (var pair in boxes)
                    if (pair.Key != id && pair.Value.IntersectRay(ray, out float d) && d >= 0 && d < nearest)
                    {
                        nearest = d;
                        blocker = pair.Key;
                    }
                if (blocker.HasValue)
                    issue("POSSIBLE_OCCLUSION", false, id, blocker, "Foreground bounds block the character center.");
            }
            return new { checks, issues, summary = new { ok = issues.Count == 0,
                counts = new { errors, warnings = issues.Count - errors, total = issues.Count, characters = actors.Count, objects = boxes.Count } } };
        }
    }
}
