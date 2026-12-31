using System;
using System.Collections.Generic;
using System.Linq;
using KKStudioSocket.Commands;
using KKStudioSocket.Integrations;
using KKStudioSocket.Models.Requests;
using Newtonsoft.Json.Linq;
using Studio;
using UnityEngine;
using static KKStudioSocket.Services.TransformResolver;
using static KKStudioSocket.Services.CameraStateService;

namespace KKStudioSocket.Services
{
    // Session handles own only cameras created by this service. Never follow a recycled Studio ID.
    internal sealed class CameraPathService
    {
        private static readonly Dictionary<string, CameraPathService> Paths = new Dictionary<string, CameraPathService>();
        private static CameraPathService current;
        private readonly string id = Guid.NewGuid().ToString("N");
        private Vector3[] points;
        private Transform target;
        private Vector3 offset;
        private OCICamera camera;
        private int cameraId;
        private float duration, time, speed = 1;
        private string easing, error;
        private bool loop, tracking, playing;

        internal static bool Owns(OCICamera camera) => Paths.Values.Any(p => p.camera == camera);
        internal static void Clear() { current = null; Paths.Clear(); }

        private static CommandException Invalid(string message) => new CommandException("INVALID_ARGUMENT", message);

        private static Vector3 Point(object item)
        {
            var token = item is JObject obj && obj.Count == 1 ? obj["position"] : item as JToken;
            if (!(token is JArray array) || array.Any(t => t.Type != JTokenType.Float && t.Type != JTokenType.Integer))
                throw Invalid("Supply [x,y,z] or {position:[x,y,z]}.");
            return Vector(array.ToObject<float[]>(), "position");
        }

        internal static object Create(CinemaCommand cmd, Func<string, OCICamera> add)
        {
            if (cmd.points == null || cmd.points.Length < 2 || cmd.points.Length > 256 ||
                !cmd.duration.HasValue || !Finite(cmd.duration.Value) || cmd.duration <= 0)
                throw Invalid("Use 2-256 world points and a positive duration in seconds.");
            var path = new CameraPathService { points = cmd.points.Select(Point).ToArray(),
                duration = cmd.duration.Value, loop = cmd.loop == true, easing = cmd.easing ?? "linear" };
            if (path.easing != "linear" && path.easing != "cubic" && path.easing != "easeInOut")
                throw Invalid("Choose linear, cubic or easeInOut.");
            if (path.points.All(p => p == path.points[0])) throw Invalid("Supply distinct positions.");
            if (cmd.fov.HasValue) { Fov(cmd.fov); CameraFovAdapter.RequireStore(); }
            if (cmd.lookAt != null)
            {
                path.tracking = true;
                path.target = Target(cmd.lookAt);
                if (cmd.lookAt.offset != null) path.offset = Vector(cmd.lookAt.offset, "lookAt.offset");
                Look(path.target.TransformPoint(path.offset) - path.points[0]);
            }
            path.camera = add(cmd.cameraName ?? "PATH_" + path.id.Substring(0, 8));
            path.cameraId = path.camera.objectInfo.dicKey;
            if (cmd.fov.HasValue) CameraFovAdapter.Set(path.camera, cmd.fov.Value);
            path.Apply();
            Paths.Add(path.id, path);
            if (current == null || !current.playing) current = path;
            return new { pathId = path.id, path.cameraId, path.duration, path.loop, path.easing };
        }

        private static CameraPathService Get(string id)
        {
            if (id == null && current != null) return current;
            if (id != null && Paths.TryGetValue(id, out var path)) return path;
            throw new CommandException("PATH_NOT_FOUND", "Create a camera path or supply an existing pathId.");
        }

        internal static object Play(string id, float speed, Action edit)
        {
            var path = Get(id);
            path.Check();
            edit();
            path.time = 0;
            path.Apply();
            Select(path.camera);
            if (current != null) current.playing = false;
            current = path;
            path.error = null;
            path.speed = speed;
            path.playing = true;
            return Status();
        }

        internal static object Stop()
        {
            if (current != null) current.playing = false;
            return Status();
        }

        internal static object Status() => new { pathId = current?.id, cameraId = current?.cameraId,
            playing = current?.playing == true, time = current?.time, duration = current?.duration,
            speed = current?.speed, loop = current?.loop, error = current?.error, pathIds = Paths.Keys.ToArray() };

        internal static object Delete(string id, Action edit)
        {
            var path = Get(id);
            var studio = Studio.Studio.Instance;
            bool exists = studio.dicObjectCtrl.TryGetValue(path.cameraId, out var obj) && obj == path.camera;
            if (exists)
            {
                if (path.camera.treeNodeObject.child.Count > 0)
                    throw new CommandException("CAMERA_HAS_CHILDREN", "Detach child objects before deleting this path.");
                edit();
                if (studio.ociCamera == path.camera) Select(null);
                studio.treeNodeCtrl.DeleteNode(path.camera.treeNodeObject);
                studio.cameraSelector.Init();
            }
            Paths.Remove(path.id);
            if (current == path) current = Paths.Values.FirstOrDefault();
            return new { pathId = path.id, path.cameraId, cameraDeleted = exists };
        }

        private Vector3 Position(float u) => CinemaGeometry.Spline(points, loop, u);

        private void Check()
        {
            if (CameraObject(cameraId) != camera || (tracking && target == null))
                throw new CommandException("PATH_TARGET_LOST", "The camera or lookAt reference was replaced.");
        }

        private void Apply()
        {
            Check();
            float u = time / duration;
            if (easing == "cubic") u = u * u * u;
            else if (easing == "easeInOut") u = u * u * (3 - 2 * u);
            var pos = Position(u);
            var direction = tracking ? target.TransformPoint(offset) - pos :
                Position(Mathf.Min(1, u + 0.001f)) - Position(Mathf.Max(0, u - 0.001f));
            var t = camera.objectItem.transform;
            var rot = direction.sqrMagnitude < 1e-10f ? t.rotation : Look(direction);
            CharacterMovementService.Place(camera, pos, rot);
            t.SetPositionAndRotation(pos, rot);
            // Studio also copies this pose in EveryLateUpdate. Its callback may have run already.
            if (Studio.Studio.Instance.ociCamera == camera) Controller.transform.SetPositionAndRotation(pos, rot);
        }

        // A synchronized seek owns the clock until its final end-of-frame capture.
        internal static void Sample(double seconds)
        {
            if (current == null || !current.playing) return;
            current.SetTime(seconds * current.speed);
            current.Apply();
        }

        private void SetTime(double seconds) =>
            time = (float)(loop ? seconds % duration : Math.Min(duration, seconds));

        internal static void Tick()
        {
            if (current == null || !current.playing) return;
            try
            {
                var job = OperationRegistry.Current?.Name;
                bool sampling = job == "video_export" || job == "capture_at_time" || job == "render_sequence";
                if (!sampling) current.SetTime(current.time + Time.deltaTime * current.speed);
                current.Apply();
                if (!sampling && !current.loop && current.time >= current.duration) current.playing = false;
            }
            catch (Exception ex)
            {
                current.error = ex.Message;
                current.playing = false;
                KKStudioSocketPlugin.Logger.LogWarning(ex);
            }
        }
    }
}
