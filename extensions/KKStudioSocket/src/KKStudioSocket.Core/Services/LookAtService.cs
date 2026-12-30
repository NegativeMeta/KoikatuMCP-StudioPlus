using System.Collections.Generic;
using Studio;
using UnityEngine;

namespace KKStudioSocket.Services
{
    internal static class LookAtService
    {
        private sealed class Binding
        {
            internal Transform source, previousNeck, point;
            internal Vector3 offset;
            internal bool neck, follow;
        }

        private static readonly Dictionary<OCIChar, Binding> bindings = new Dictionary<OCIChar, Binding>();
        private static readonly List<OCIChar> expired = new List<OCIChar>();

        internal static void Release(OCIChar actor)
        {
            if (!bindings.TryGetValue(actor, out var b)) return;
            bindings.Remove(actor);
            if (b.neck && actor.neckLookCtrl != null && actor.neckLookCtrl.target == b.point)
                actor.neckLookCtrl.target = b.previousNeck;
        }

        private static void Move(OCIChar actor, Binding b)
        {
            var world = b.source.TransformPoint(b.offset);
            var parent = b.point.parent;
            actor.lookAtInfo.guideObject.changeAmount.pos = parent == null ? world : parent.InverseTransformPoint(world);
        }

        internal static void Set(OCIChar actor, Transform target, Vector3 offset, string mode, bool follow)
        {
            Release(actor);
            var b = new Binding { source = target, offset = offset, point = actor.lookAtInfo.target,
                follow = follow, neck = mode != "eyes" };
            bindings[actor] = b;
            if (mode != "neck") actor.ChangeLookEyesPtn(4, true);
            if (b.neck)
            {
                // Neck pattern 1 tracks the controller's target. Pattern 4 freezes the neck.
                b.previousNeck = actor.neckLookCtrl.target;
                actor.ChangeLookNeckPtn(1);
                actor.neckLookCtrl.target = b.point;
            }
            Move(actor, b);
            if (!follow) b.source = null;
            if (!follow && !b.neck) bindings.Remove(actor);
        }

        internal static void Tick(bool clear)
        {
            if (bindings.Count == 0) return;
            expired.Clear();
            foreach (var pair in bindings)
            {
                var actor = pair.Key;
                var b = pair.Value;
                if (clear || actor.charInfo == null || actor.charFileStatus == null ||
                    b.point == null || actor.lookAtInfo?.target != b.point ||
                    (b.follow && b.source == null) || (b.neck && (actor.neckLookCtrl == null ||
                    actor.neckLookCtrl.target != b.point || actor.charFileStatus.neckLookPtn != 1)) ||
                    (!b.neck && actor.charFileStatus.eyesLookPtn != 4))
                    expired.Add(actor);
                else if (b.follow) Move(actor, b);
            }
            foreach (var actor in expired) Release(actor);
            expired.Clear();
        }
    }
}
