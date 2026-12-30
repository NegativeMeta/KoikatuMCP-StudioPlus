using System.Collections.Generic;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;
using UnityEngine;
using static KKStudioSocket.Services.TransformResolver;
using static KKStudioSocket.Services.CameraStateService;

namespace KKStudioSocket.Services
{
    internal static class CameraFramingService
    {
        // Infer the posed torso direction from anatomical left/right, independent of root yaw.
        private static Quaternion Torso(CharacterBones bones, out float width)
        {
            var right = bones.Require("rightShoulder").position - bones.Require("leftShoulder").position;
            width = right.magnitude;
            var forward = Vector3.Cross(right, Vector3.up);
            if (forward.sqrMagnitude < 1e-8f)
                throw new CommandException("DEGENERATE_POSE", "Cannot determine facing from the shoulders.");
            return Quaternion.LookRotation(forward);
        }

        internal static object Frame(CameraCommand cmd)
        {
            var render = Controller.mainCmaera;
            if (render.orthographic)
                throw new CommandException("PERSPECTIVE_REQUIRED", "Automatic framing requires a perspective camera.");
            float fov = Fov(cmd.fov);
            float margin = cmd.margin ?? 0.1f;
            if (!Finite(margin) || margin < 0 || margin >= 0.5f)
                throw new CommandException("INVALID_ARGUMENT", "Margin per edge must be in [0, 0.5).");

            var bones = new CharacterBones(cmd.characterId);
            var torso = Torso(bones, out float width);
            Vector3 view;
            switch (cmd.angle ?? "front")
            {
                case "front": view = Vector3.back; break;
                case "side": view = Vector3.left; break;
                case "back": view = Vector3.forward; break;
                default: throw new CommandException("INVALID_ARGUMENT", "Use front, side or back.");
            }
            var rotation = Look(torso * view);
            var points = new List<Vector3>();
            var framing = cmd.framing;
            if (framing == "full")
            {
                var bounds = BoundsOf(bones.Character, false);
                for (int i = 0; i < 8; i++)
                    points.Add(new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x,
                        (i & 2) == 0 ? bounds.min.y : bounds.max.y, (i & 4) == 0 ? bounds.min.z : bounds.max.z));
            }
            else
            {
                var head = bones.Require("head").position;
                var neck = bones.Require("neck").position;
                var top = bones.Lookup("headTop");
                var eyes = bones.Lookup("eyes");
                points.Add(top != null ? top.position : head + Vector3.up * Mathf.Max((head - neck).magnitude, width * 0.5f));
                points.Add(head);
                points.Add(neck);
                var center = eyes == null ? head : eyes.position;
                points.Add(center + rotation * Vector3.right * (width * 0.35f));
                points.Add(center - rotation * Vector3.right * (width * 0.35f));
                if (framing == "bust" || framing == "waist")
                {
                    points.Add(bones.Require("leftShoulder").position);
                    points.Add(bones.Require("rightShoulder").position);
                    points.Add(framing == "waist" ? bones.Require("waist").position
                        : bones.Require("chest").position - Vector3.up * (width * 0.35f));
                }
                else if (framing != "face")
                    throw new CommandException("INVALID_ARGUMENT", "Use face, bust, waist or full.");
            }

            // Fit each point at its own depth in the camera-aligned coordinate system.
            var inverse = Quaternion.Inverse(rotation);
            var box = new Bounds(inverse * points[0], Vector3.zero);
            foreach (var point in points) box.Encapsulate(inverse * point);
            float slope = Mathf.Tan(fov * Mathf.Deg2Rad * 0.5f) * (1f - 2f * margin);
            float distance = 0;
            foreach (var point in points)
            {
                var p = inverse * point - box.center;
                var depth = Mathf.Max(Mathf.Abs(p.y), Mathf.Abs(p.x) / render.aspect) / slope;
                distance = Mathf.Max(distance, Mathf.Max(depth, render.nearClipPlane + 0.001f) - p.z);
            }
            return Orbit(rotation * box.center, rotation, distance, fov);
        }

        internal static object OverShoulder(CameraCommand cmd)
        {
            var side = cmd.shoulder;
            if (side != "left" && side != "right")
                throw new CommandException("INVALID_ARGUMENT", "Use left or right.");
            var bones = new CharacterBones(cmd.foregroundId);
            var torso = Torso(bones, out float width);
            var shoulder = bones.Require(side + "Shoulder").position;
            var head = bones.Require("head").position;
            var offset = cmd.offset == null
                ? new Vector3((side == "left" ? -1 : 1) * width * 0.25f, (head.y - shoulder.y) * 0.6f, -width * 1.5f)
                : Vector(cmd.offset, "offset");
            var position = shoulder + torso * offset;
            var target = new CharacterBones(cmd.targetId).Require(cmd.targetBone ?? "head").position;
            return Orbit(target, Look(target - position), Vector3.Distance(position, target), cmd.fov);
        }
    }
}
