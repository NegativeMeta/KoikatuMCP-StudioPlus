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
            internal readonly Vector3 Target;
            internal readonly CinemaGeometry.Landmarks Points;

            internal Subject(int? id, string bone)
            {
                var bones = new CharacterBones(id);
                Id = id.Value;
                var left = bones.Require("leftShoulder").position;
                var right = bones.Require("rightShoulder").position;
                var head = bones.Require("head").position;
                Target = bones.Require(bone).position;
                float width = (right - left).magnitude;
                if (width < 0.001f) throw Invalid("Cannot infer scale from coincident shoulders.");
                var crown = bones.Lookup("headTop");
                var neck = bones.Lookup("neck");
                var top = crown != null && crown.position.y > head.y ? crown.position : head + Vector3.up * (0.8f * width);
                top.y += 0.08f * width;
                float chin = neck != null ? neck.position.y : head.y - 0.15f * width;
                Points = new CinemaGeometry.Landmarks {
                    Head = head, Left = left, Right = right, Top = top, Width = width,
                    HeadHeight = Mathf.Clamp(top.y - chin, 0.85f * width, 1.5f * width)
                };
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
            if (size != "closeUp" && size != "bust" && size != "medium" && size != "wide")
                throw Invalid("Choose closeUp, bust, medium or wide.");
            Range(settings.height, "height", float.MinValue);
            bool create = settings.createCameras != false;
            if (!create && settings.switchCamera == true) throw Invalid("Switching requires createCameras.");
            var render = Controller.mainCmaera;
            if (render.orthographic) throw Invalid("Composition requires perspective.");
            var axis = Vector3.ProjectOnPlane(b.Points.Head - a.Points.Head, Vector3.up).normalized;
            if (axis == Vector3.zero) throw Invalid("The characters need distinct head positions in XZ.");
            var side = Vector3.Cross(Vector3.up, axis);
            if ((Vector3.Dot(b.Points.Right - b.Points.Left, side) >= 0) != (shoulder == "right")) side = -side;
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
            float? forcedFov = settings.fov;
            if (!store && create)
            {
                forcedFov = Controller.fieldOfView;
                warnings.Add("Using inherited FOV. Framing may vary.");
            }
            if (forcedFov.HasValue) Fov(forcedFov);
            Func<Subject, Subject, int, OCICamera, object> compose = (subject, foreground, index, camera) =>
            {
                // Both offsets use the same signed normal, even when the actors turn.
                var front = foreground.Points;
                bool right = index == 0 ? shoulder == "right" : Vector3.Dot(front.Right - front.Left, side) >= 0;
                var point = right ? front.Right : front.Left;
                var frame = CinemaGeometry.ShoulderCamera(subject.Points, front, point, index == 0 ? axis : -axis,
                    side, subject.Target - subject.Points.Head, size, render.aspect, render.nearClipPlane, forcedFov, settings.height);
                var position = frame.Position;
                var aim = frame.Aim;
                float fov = frame.Fov;
                var rotation = Look(aim - position);
                if (frame.Clipped || frame.ShoulderHeight <= 0 || frame.ForegroundCoverage < 0.03f)
                    warnings.Add("Check head or shoulder clipping for subject " + subject.Id + ".");
                if (frame.Overlap || frame.ForegroundCoverage > 0.35f || frame.ShoulderHeight > 0.35f)
                    warnings.Add("Foreground may obscure subject " + subject.Id + ". Adjust height, FOV or shoulder.");
                if (frame.Headroom > 0.20f || frame.Headroom < 0.10f)
                    warnings.Add("Headroom outside 10-20% for subject " + subject.Id + ".");
                if (frame.TooWide)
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
                    shoulder = right ? "right" : "left", shoulderPoint = XYZ(point), target = XYZ(subject.Target),
                    headroom = frame.Headroom, subjectHeadCoverage = frame.HeadCoverage,
                    foregroundCoverage = frame.ForegroundCoverage, shoulderHeight = frame.ShoulderHeight };
            };
            var shotA = compose(a, b, 0, first);
            var shotB = compose(b, a, 1, second);
            if (settings.switchCamera == true) Select(CameraObject(ids[0]));
            return new { cameraIds = ids, shotA, shotB, geometry = new { axis = XYZ(axis), side = XYZ(side),
                headA = XYZ(a.Points.Head), headB = XYZ(b.Points.Head), shotSize = size, targetBone = bone },
                warnings };
        }
    }
}
