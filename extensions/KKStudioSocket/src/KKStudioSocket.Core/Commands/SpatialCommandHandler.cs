using System;
using System.Collections.Generic;
using System.Linq;
using KKStudioSocket.Integrations;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Studio;
using UnityEngine;
using static KKStudioSocket.Services.TransformResolver;

namespace KKStudioSocket.Commands
{
    public class SpatialCommandHandler : BaseCommandHandler
    {
        public SpatialCommandHandler(Action<string> sendCallback) : base(sendCallback) { }

        public void Handle(SpatialCommand cmd)
        {
            try
            {
                switch (cmd.command)
                {
                    case "object_get":
                        SendResult(ObjectInfo(Find(cmd.objectId), cmd.include));
                        break;
                    case "get_world_transform":
                        SendResult(Pose(Root(Find(cmd.objectId)), "world"));
                        break;
                    case "get_bone_transform":
                        SendResult(Pose(new CharacterBones(cmd.characterId).Require(cmd.bone), cmd.space ?? "world"));
                        break;
                    case "get_character_landmarks":
                        SendResult(Landmarks(cmd));
                        break;
                    case "get_bounds":
                        SendResult(Box(BoundsOf(Find(cmd.objectId), cmd.includeChildren ?? true)));
                        break;
                    case "world_to_screen":
                        SendResult(Project(cmd));
                        break;
                    case "measure_distance":
                        var a = Resolve(cmd.from);
                        var b = Resolve(cmd.to);
                        SendResult(new { from = XYZ(a), to = XYZ(b), distance = Vector3.Distance(a, b) });
                        break;
                    default:
                        throw new CommandException("INVALID_COMMAND", "Unsupported spatial command: " + cmd.command);
                }
            }
            catch (Exception ex) { SendFailure(ex); }
        }

        private static object Pose(Transform t, string space)
        {
            if (space != "local" && space != "world")
                throw new CommandException("INVALID_ARGUMENT", "Space must be world or local.");
            var local = space == "local";
            var rotation = local ? t.localRotation : t.rotation;
            return new
            {
                name = t.name, space, position = XYZ(local ? t.localPosition : t.position),
                rotation = XYZ(rotation.eulerAngles), scale = XYZ(local ? t.localScale : t.lossyScale),
                forward = XYZ(rotation * Vector3.forward), up = XYZ(rotation * Vector3.up)
            };
        }

        private static object Box(Bounds b) => new
        {
            min = XYZ(b.min), max = XYZ(b.max), center = XYZ(b.center), size = XYZ(b.size)
        };

        private static object ObjectInfo(ObjectCtrlInfo obj, string[] include)
        {
            var node = obj.treeNodeObject;
            var result = new Dictionary<string, object>
            {
                { "objectId", obj.objectInfo.dicKey }, { "type", obj.GetType().Name },
                { "name", node.textName }, { "visible", node.visible },
                { "parentId", obj.parentInfo?.objectInfo.dicKey }
            };
            foreach (var field in include ?? new[] { "world" })
            {
                switch (field)
                {
                    case "local":
                    case "world":
                        result[field] = Pose(Root(obj), field);
                        break;
                    case "bounds":
                        result[field] = Box(BoundsOf(obj, true));
                        break;
                    case "children":
                        var objects = Studio.Studio.Instance.dicInfo;
                        result[field] = node.child.Where(objects.ContainsKey).Select(n => objects[n].objectInfo.dicKey).ToArray();
                        break;
                    default:
                        throw new CommandException("INVALID_ARGUMENT", "Include accepts local, world, bounds and children.");
                }
            }
            return result;
        }

        private static object Landmarks(SpatialCommand cmd)
        {
            var bones = new CharacterBones(cmd.characterId);
            var points = new Dictionary<string, object>();
            var missing = new List<string>();
            foreach (var name in cmd.landmarks ?? CharacterBones.Landmarks.Keys.ToArray())
            {
                if (string.IsNullOrEmpty(name)) throw new CommandException("INVALID_ARGUMENT", "Empty landmark name.");
                var t = bones.Lookup(name);
                if (t == null) missing.Add(name);
                else points[name] = new { bone = t.name, position = XYZ(t.position) };
            }
            return new { characterId = cmd.characterId, landmarks = points, missing };
        }

        private static object Project(SpatialCommand cmd)
        {
            if (cmd.positions == null || cmd.positions.Length == 0)
                throw new CommandException("INVALID_ARGUMENT", "Supply one or more world positions.");
            var render = CameraStateService.Controller.mainCmaera;
            var camera = cmd.cameraId.HasValue ? CameraStateService.CameraObject(cmd.cameraId) : null;
            bool alternate = camera != null && camera != Studio.Studio.Instance.ociCamera;
            float factor = 1f;
            if (alternate && !render.orthographic)
            {
                float fov = CameraStateService.Fov(CameraFovAdapter.Read(camera, out _));
                factor = Mathf.Tan(render.fieldOfView * Mathf.Deg2Rad * 0.5f) / Mathf.Tan(fov * Mathf.Deg2Rad * 0.5f);
            }
            var points = new List<object>();
            foreach (var input in cmd.positions)
            {
                var world = Vector(input, "position");
                if (alternate)
                {
                    // OCICamera is a transform, not a second Camera. Map its view into the
                    // render camera, compensating for vertical FOV without switching views.
                    var t = camera.objectItem.transform;
                    var local = Quaternion.Inverse(t.rotation) * (world - t.position);
                    local.x *= factor;
                    local.y *= factor;
                    world = render.transform.position + render.transform.rotation * local;
                }
                var pixel = render.WorldToScreenPoint(world);
                bool inFrame = pixel.z >= render.nearClipPlane && pixel.z <= render.farClipPlane
                    && render.pixelRect.Contains(new Vector2(pixel.x, pixel.y));
                points.Add(new { screen = XYZ(pixel), inFrame });
            }
            return new { width = render.pixelWidth, height = render.pixelHeight, points };
        }
    }
}
