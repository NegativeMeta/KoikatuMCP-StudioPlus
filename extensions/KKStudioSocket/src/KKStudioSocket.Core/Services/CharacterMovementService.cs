using System;
using System.Collections.Generic;
using System.Linq;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;
using Studio;
using UnityEngine;

namespace KKStudioSocket.Services
{
    internal sealed class CharacterMovementService
    {
        private static readonly Dictionary<int, CharacterMovementService> Active = new Dictionary<int, CharacterMovementService>();
        private OCIChar actor;
        private Vector3[] path;
        private MovementCommand options;
        private int next;

        internal static void Clear() => Active.Clear();
        internal static bool Cancel(int id) => Active.Remove(id);

        internal static void Place(ObjectCtrlInfo obj, Vector3 world, Quaternion? rotation)
        {
            var guide = obj.guideObject;
            var parent = guide.nonconnect && guide.parent != null ? guide.parent : TransformResolver.Root(obj).parent;
            if (parent != null)
            {
                var s = parent.lossyScale;
                if (Mathf.Abs(s.x) < 1e-6f || Mathf.Abs(s.y) < 1e-6f || Mathf.Abs(s.z) < 1e-6f)
                    throw new CommandException("INVALID_TRANSFORM", "Cannot invert zero parent scale.");
                world = parent.InverseTransformPoint(world);
                if (rotation.HasValue) rotation = Quaternion.Inverse(parent.rotation) * rotation.Value;
            }
            obj.objectInfo.changeAmount.pos = world;
            if (rotation.HasValue) obj.objectInfo.changeAmount.rot = rotation.Value.eulerAngles;
        }

        private static void Validate(AnimationRef clip)
        {
            if (clip == null) return;
            if (!clip.group.HasValue || !clip.category.HasValue || !clip.no.HasValue ||
                !Info.Instance.dicAnimeLoadInfo.TryGetValue(clip.group.Value, out var categories) ||
                !categories.TryGetValue(clip.category.Value, out var slots) || !slots.ContainsKey(clip.no.Value))
                throw new CommandException("INVALID_ARGUMENT", "Use an installed animation group, category and no.");
        }

        private static void Play(OCIChar actor, AnimationRef clip)
        {
            if (clip == null) return;
            if (AnimationControlGuard.Query(actor.objectInfo.dicKey).IsActive ||
                actor.oiCharInfo.enableFK || actor.oiCharInfo.enableIK)
                throw new CommandException("CONTROL_CONFLICT", "Release animation snapshots, MMDD, FK and IK before loading a walking clip.");
            actor.LoadAnime(clip.group.Value, clip.category.Value, clip.no.Value, 0f);
        }

        internal static object Begin(OCIChar actor, Vector3[] points, MovementCommand cmd, Action editing)
        {
            var characterId = actor.objectInfo.dicKey;
            if (points.Length == 0) return new { characterId, cancelled = Cancel(characterId) };
            TransformResolver.Root(actor);
            Validate(cmd.animation);
            Validate(cmd.endAnimation);
            if (cmd.loop == true && points.All(p => p == points[0]))
                throw new CommandException("INVALID_ARGUMENT", "A loop needs distinct waypoints.");
            Play(actor, cmd.animation);
            editing();
            Active[characterId] = new CharacterMovementService { actor = actor, path = points, options = cmd };
            return new { characterId, moving = true, speed = cmd.speed ?? 1f, loop = cmd.loop == true, points = points.Length };
        }

        internal static void Tick()
        {
            if (Active.Count == 0) return;
            foreach (var pair in Active.ToArray())
            {
                try
                {
                    if (TransformResolver.Find(pair.Key) == pair.Value.actor && pair.Value.Step()) continue;
                }
                catch (Exception ex) { KKStudioSocketPlugin.Logger.LogWarning(ex); }
                Cancel(pair.Key);
            }
        }

        private bool Step()
        {
            var remaining = (options.speed ?? 1f) * Time.deltaTime;
            var pos = TransformResolver.Root(actor).position;
            Quaternion? facing = null;
            // Bound work even for duplicate waypoints and extremely short loops.
            for (int i = 0; i <= path.Length && remaining > 0; ++i)
            {
                var delta = path[next] - pos;
                var distance = delta.magnitude;
                delta.y = 0;
                if (options.faceDirection != false && delta.sqrMagnitude > 1e-12f)
                    facing = Quaternion.LookRotation(delta);
                pos = Vector3.MoveTowards(pos, path[next], remaining);
                if (remaining < distance) break;
                remaining -= distance;
                if (++next == path.Length)
                {
                    if (options.loop != true) break;
                    next = 0;
                }
            }
            Place(actor, pos, facing);
            if (next < path.Length) return true;
            Play(actor, options.endAnimation);
            return false;
        }
    }
}
