using System;
using System.Linq;
using KKStudioSocket.Integrations;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Studio;
using UnityEngine;
using static KKStudioSocket.Services.TransformResolver;
using static KKStudioSocket.Services.CameraStateService;

namespace KKStudioSocket.Commands
{
    internal sealed class CinemaCommandHandler : SceneEditHandler
    {
        internal CinemaCommandHandler(Action<string> reply) : base(reply) { }

        internal void Handle(CinemaCommand cmd) => Run(() =>
        {
            switch (cmd.command)
            {
                case "camera_shot_reverse_shot": return Shots(cmd);
                case "camera_path_create": return CameraPathService.Create(cmd, AddCamera);
                case "camera_path_play":
                    Range(cmd.speed, "speed", 0.001f, 100);
                    return CameraPathService.Play(cmd.pathId, cmd.speed ?? 1, () => Editing = true);
                case "camera_path_stop": return CameraPathService.Stop();
                case "camera_path_status": return CameraPathService.Status();
                case "camera_path_delete": return CameraPathService.Delete(cmd.pathId, () => Editing = true);
                default: throw Invalid("Unknown cinema command.");
            }
        });

        private OCICamera AddCamera(string name)
        {
            Editing = true;
            var camera = AddObjectCamera.Add();
            camera.name = name;
            App.cameraSelector.Init();
            return camera;
        }

        private static OCICamera Existing(string name)
        {
            var matches = App.dicObjectCtrl.Values.OfType<OCICamera>().Where(c => c.name == name).ToArray();
            if (matches.Length > 1 || (matches.Length == 1 && CameraPathService.Owns(matches[0])))
                throw new CommandException("CAMERA_CONFLICT", "Rename duplicate or path camera " + name + " first.");
            return matches.SingleOrDefault();
        }

        private sealed class Subject
        {
            internal readonly int Id;
            internal readonly Vector3 Left, Right, Head, Target;
            internal float Width => (Right - Left).magnitude;

            internal Subject(int? id, string bone)
            {
                var bones = new CharacterBones(id);
                Id = id.Value;
                Left = bones.Require("leftShoulder").position;
                Right = bones.Require("rightShoulder").position;
                Head = bones.Require("head").position;
                Target = bones.Require(bone).position;
                if (Width < 0.001f) throw Invalid("Cannot infer scale from coincident shoulders.");
            }
        }

        private object Shots(CinemaCommand cmd)
        {
            var settings = cmd.options ?? new ShotSettings();
            string bone = settings.targetBone ?? "head", size = settings.shotSize ?? "bust";
            string shoulder = settings.shoulder ?? "right";
            var a = new Subject(cmd.actorA, bone);
            var b = new Subject(cmd.actorB, bone);
            if (a.Id == b.Id) throw Invalid("Choose two different characters.");
            if (shoulder != "left" && shoulder != "right") throw Invalid("Choose left or right.");
            float span = size == "closeUp" ? 1.1f : size == "bust" ? 2 : size == "medium" ? 3 : size == "wide" ? 6 : 0;
            if (span == 0) throw Invalid("Choose closeUp, bust, medium or wide.");
            Range(settings.height, "height", float.MinValue);
            bool create = settings.createCameras != false;
            if (!create && settings.switchCamera == true) throw Invalid("Switching requires createCameras.");
            if (Controller.mainCmaera.orthographic) throw Invalid("Composition requires perspective.");
            var axis = Vector3.ProjectOnPlane(b.Head - a.Head, Vector3.up).normalized;
            if (axis == Vector3.zero) throw Invalid("The characters need distinct head positions in XZ.");
            var side = Vector3.Cross(Vector3.up, axis);
            if ((Vector3.Dot(b.Right - b.Left, side) >= 0) != (shoulder == "right")) side = -side;
            var first = create ? Existing("SHOT_A") : null;
            var second = create ? Existing("SHOT_B") : null;
            bool store = true;
            try { CameraFovAdapter.RequireStore(); }
            catch (CommandException)
            {
                if (settings.fov.HasValue && create) throw;
                store = false;
            }
            var ids = new int?[2];
            var warnings = new System.Collections.Generic.List<string>();
            if (!store && !settings.fov.HasValue) warnings.Add("Using inherited FOV. Framing may vary.");
            Func<Subject, Subject, int, OCICamera, object> compose = (subject, foreground, index, camera) =>
            {
                // Both offsets use the same signed normal, even when the actors turn.
                bool right = index == 0 ? shoulder == "right" : Vector3.Dot(foreground.Right - foreground.Left, side) >= 0;
                var point = right ? foreground.Right : foreground.Left;
                float gap = Vector3.Dot(b.Head - a.Head, axis);
                float back = Mathf.Max(foreground.Width * 1.3f, Controller.mainCmaera.nearClipPlane * 2);
                float frameHeight = span * subject.Width;
                float fov = Fov(settings.fov ?? (store
                    ? Mathf.Clamp(2 * Mathf.Atan(frameHeight / (2 * (gap + back))) * Mathf.Rad2Deg, 1, 179)
                    : Controller.fieldOfView));
                float slope = Mathf.Tan(fov * Mathf.Deg2Rad * 0.5f);
                back = Mathf.Max(back, frameHeight / (2 * slope) - gap);
                var direction = index == 0 ? axis : -axis;
                float aspect = Controller.mainCmaera.aspect;
                var position = CinemaGeometry.ShoulderCamera(foreground.Head, point, direction, side,
                    foreground.Width, gap, back, slope, aspect);
                var aim = subject.Target - Vector3.up * (subject.Width * (span - 1.1f) * 0.28f);
                position.y = settings.height ?? point.y + Mathf.Clamp((point.y - aim.y) * back / gap + back * slope * 0.6f,
                    -foreground.Width * 0.35f, foreground.Width);
                var rotation = Look(aim - position);
                var local = Quaternion.Inverse(rotation) * (point - position);
                if (local.z <= Controller.mainCmaera.nearClipPlane || Mathf.Abs(local.y) > local.z * slope ||
                    Mathf.Abs(local.x) > local.z * slope * aspect)
                    warnings.Add("Foreground shoulder may be clipped for subject " + subject.Id + ". Adjust height or FOV.");
                if ((position - aim).magnitude * 2 * slope > frameHeight * 1.25f)
                    warnings.Add("Actor spacing or FOV makes shot of " + subject.Id + " wider than requested.");
                if (create)
                {
                    Editing = true;
                    camera = camera ?? AddCamera(index == 0 ? "SHOT_A" : "SHOT_B");
                    ids[index] = camera.objectInfo.dicKey;
                    ObjectView(new CameraCommand { cameraId = ids[index], pos = XYZ(position),
                        rot = XYZ(rotation.eulerAngles), fov = store ? (float?)fov : null }, true);
                }
                return new { cameraId = ids[index], subjectId = subject.Id, foregroundId = foreground.Id,
                    position = XYZ(position), rotation = XYZ(rotation.eulerAngles), fov, aim = XYZ(aim),
                    shoulder = right ? "right" : "left", shoulderPoint = XYZ(point), target = XYZ(subject.Target) };
            };
            var shotA = compose(a, b, 0, first);
            var shotB = compose(b, a, 1, second);
            if (settings.switchCamera == true) Select(CameraObject(ids[0]));
            return new { cameraIds = ids, shotA, shotB, geometry = new { axis = XYZ(axis), side = XYZ(side),
                headA = XYZ(a.Head), headB = XYZ(b.Head), shotSize = size, targetBone = bone },
                warnings };
        }
    }
}
