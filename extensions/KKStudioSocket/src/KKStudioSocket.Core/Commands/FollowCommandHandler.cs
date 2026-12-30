using System;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using UnityEngine;

namespace KKStudioSocket.Commands
{
    internal sealed class FollowCommandHandler : SceneEditHandler
    {
        private static Transform target;
        private static Vector3 localOffset, worldOffset;
        private static float smoothing;

        internal FollowCommandHandler(Action<string> reply) : base(reply) { }

        internal static void Clear() => target = null;

        internal void Handle(FollowCommand cmd) => Run(() =>
        {
            if (cmd.command != "camera_follow") throw Invalid("Unknown follow command.");
            if (cmd.enabled == false) { Clear(); return new { enabled = false }; }
            if (App.ociCamera != null) throw new CommandException("CAMERA_OBJECT_ACTIVE", "Call camera_free first.");
            Range(cmd.smoothing, "smoothing");
            var t = TransformResolver.Target(cmd.target);
            var local = cmd.target.offset == null ? Vector3.zero : TransformResolver.Vector(cmd.target.offset, "target.offset");
            var world = cmd.offset == null ? Vector3.zero : TransformResolver.Vector(cmd.offset, "offset");
            target = t;
            localOffset = local;
            worldOffset = world;
            smoothing = cmd.smoothing ?? 0f;
            return new { enabled = true, cmd.target, smoothing };
        });

        internal static void Tick()
        {
            if (target == null) return;
            try
            {
                if (App.ociCamera != null) { Clear(); return; }
                var ctrl = CameraStateService.Controller;
                var pos = target.TransformPoint(localOffset) + worldOffset;
                if (ctrl.transBase != null) pos = ctrl.transBase.InverseTransformPoint(pos);
                ctrl.targetPos = smoothing == 0 ? pos :
                    Vector3.Lerp(ctrl.targetPos, pos, 1 - Mathf.Exp(-Time.deltaTime / smoothing));
            }
            catch (Exception ex) { Clear(); KKStudioSocketPlugin.Logger.LogWarning(ex); }
        }
    }
}
