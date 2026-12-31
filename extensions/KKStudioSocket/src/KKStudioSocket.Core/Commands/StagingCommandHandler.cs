using System;
using System.Collections.Generic;
using System.Linq;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Studio;
using UnityEngine;
using static KKStudioSocket.Services.TransformResolver;

namespace KKStudioSocket.Commands
{
    internal sealed class StagingCommandHandler : SceneEditHandler
    {
        internal StagingCommandHandler(Action<string> reply) : base(reply) { }

        internal void Handle(StagingCommand cmd) => Run(() =>
        {
            switch (cmd.command)
            {
                case "snap_to_ground": return Snap(cmd);
                case "arrange_characters": return Arrange(cmd);
                case "character_sit": return SeatingService.Sit(Actor(cmd.characterId), cmd.seat, () => Editing = true);
                case "scene_validate": return SceneValidationService.Inspect(cmd.checks);
                case "scene_dependencies": return SceneDependencyService.Inspect(cmd.fileName);
                default: throw Invalid("Unknown staging command.");
            }
        });

        internal static RaycastHit? Ground(Transform root, Vector3 origin, float distance, Transform exclude = null)
        {
            foreach (var hit in Physics.RaycastAll(origin, Vector3.down, distance, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
            {
                var t = hit.collider.transform;
                if (t.IsChildOf(root) || (exclude != null && t.IsChildOf(exclude))) continue;
                // Studio parents selection handles under GuideObjectManager's workplace,
                // separate from transformTarget. Never treat a guide as scenery.
                if (t.GetComponentInParent<GuideObject>() != null || t.GetComponentInParent<GuideBase>() != null ||
                    t.GetComponentInParent<ChaControl>() != null)
                    continue;
                if (App.dicObjectCtrl.Values.OfType<OCIChar>().Any(actor =>
                    actor.guideObject != null && actor.guideObject.transformTarget != null &&
                    t.IsChildOf(actor.guideObject.transformTarget))) continue;
                return hit;
            }
            return null;
        }

        private object Snap(StagingCommand cmd)
        {
            Range(cmd.offset, "offset", float.MinValue);
            Range(cmd.maxDistance, "maxDistance", 0.001f);
            Range(cmd.planeY, "planeY", float.MinValue);
            var obj = Find(cmd.objectId);
            var root = Root(obj);
            var bounds = BoundsOf(obj, true);
            var from = root.position;
            var to = from;
            var contact = Ground(root, bounds.center, bounds.extents.y + (cmd.maxDistance ?? 100));
            var plan = new GroundPlacement(cmd, from.y, bounds.min.y, contact?.point.y);
            to.y = plan.ToY;
            if (plan.Snapped)
            {
                Editing = true;
                CharacterMovementService.Place(obj, to, null);
                CharacterMovementService.Cancel(cmd.objectId.Value);
            }
            return new { cmd.objectId, snapped = plan.Snapped, dryRun = cmd.dryRun == true, from = XYZ(from), to = XYZ(to),
                hit = contact.HasValue ? XYZ(contact.Value.point) : null, collider = contact?.collider.name,
                distance = contact?.distance, normal = contact.HasValue ? XYZ(contact.Value.normal) : null,
                fallbackUsed = plan.UsePlane && plan.Snapped, wouldUseFallback = plan.UsePlane && !plan.Snapped,
                reason = plan.Reason, warnings = plan.UsePlane ? new[] { plan.Reason } : new string[0] };
        }

        internal static float Footprint(ObjectCtrlInfo actor)
        {
            var b = BoundsOf(actor, false);
            var delta = b.center - Root(actor).position;
            return new Vector2(Mathf.Abs(delta.x) + b.extents.x, Mathf.Abs(delta.z) + b.extents.z).magnitude;
        }

        private static Vector3[] Layout(string layout, int count, float step, float? radius)
        {
            var offsets = new Vector3[count];
            int columns = Mathf.CeilToInt(Mathf.Sqrt(count));
            int row = 0, first = 0;
            for (int i = 0; i < count; ++i)
            {
                switch (layout)
                {
                    case "line": offsets[i] = Vector3.right * (step * i); break;
                    case "grid": offsets[i] = new Vector3(i % columns, 0, i / columns) * step; break;
                    case "triangle":
                        if (i - first > row) { ++row; first = i; }
                        offsets[i] = new Vector3(i - first - row * 0.5f, 0, -row * 0.866026f) * step;
                        break;
                    case "arc": case "semicircle": case "circle":
                        if (count == 1) break;
                        float sweep = layout == "circle" ? 360 : layout == "arc" ? 90 : 180;
                        float angle = sweep / (layout == "circle" ? count : count - 1);
                        float r = radius ?? step / (2 * Mathf.Sin(angle * Mathf.Deg2Rad * 0.5f));
                        offsets[i] = Quaternion.Euler(0, i * angle - sweep / 2, 0) * Vector3.forward * r;
                        break;
                    default: throw Invalid("Unknown layout. Use line, grid, triangle, circle, arc or semicircle.");
                }
            }
            if (layout == "line" || layout == "grid" || layout == "triangle")
            {
                var box = new Bounds(offsets[0], Vector3.zero);
                foreach (var p in offsets) box.Encapsulate(p);
                for (int i = 0; i < count; ++i) offsets[i] -= box.center;
            }
            return offsets;
        }

        private object Arrange(StagingCommand cmd)
        {
            if (cmd.ids == null || cmd.ids.Length < 1 || cmd.ids.Length > 128 || cmd.ids.Distinct().Count() != cmd.ids.Length)
                throw Invalid("Supply 1-128 distinct character IDs.");
            Range(cmd.spacing, "spacing", 0.001f);
            Range(cmd.radius, "radius", 0.001f);
            Range(cmd.rotation, "rotation", float.MinValue);
            var actors = cmd.ids.Select(id => Actor(id)).ToArray();
            var roots = actors.Select(a => Root(a)).ToArray();
            if (roots.Any(t => roots.Any(other => other != t && t.IsChildOf(other))))
                throw Invalid("Detach nested characters before arranging them.");
            var radii = actors.Select(a => Footprint(a)).ToArray();
            float step = Mathf.Max(cmd.spacing ?? 0, 2 * radii.Max() + 0.05f);
            var layout = cmd.layout ?? "line";
            var offsets = Layout(layout, actors.Length, step, cmd.radius);
            var center = cmd.center == null ? Vector3.zero : Vector(cmd.center, "center");
            var yaw = Quaternion.Euler(0, cmd.rotation ?? 0, 0);
            var warnings = new List<string>();
            var placements = new List<object>();
            for (int i = 0; i < actors.Length; ++i)
            {
                var delta = yaw * offsets[i];
                var position = center + delta;
                var rotation = cmd.faceCenter == true && delta.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(-delta) : yaw;
                for (int j = 0; j < i; ++j)
                    if (Vector3.Distance(offsets[i], offsets[j]) < radii[i] + radii[j])
                        warnings.Add("Possible overlap between " + cmd.ids[j] + " and " + cmd.ids[i] + ". Increase radius.");
                Editing = true;
                CharacterMovementService.Place(actors[i], position, rotation);
                CharacterMovementService.Cancel(cmd.ids[i]);
                placements.Add(new { characterId = cmd.ids[i], position = XYZ(position), rotation = XYZ(rotation.eulerAngles) });
            }
            return new { layout, spacing = step, placements, warnings };
        }
    }
}
