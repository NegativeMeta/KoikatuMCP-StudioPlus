using System;
using System.Collections.Generic;
using System.Linq;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;
using Studio;
using UnityEngine;

namespace KKStudioSocket.Services
{
    internal static class TransformResolver
    {
        internal static float[] XYZ(Vector3 value) => new[] { value.x, value.y, value.z };

        internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        internal static Vector3 Vector(float[] value, string name)
        {
            if (value == null || value.Length != 3 || !value.All(Finite))
                throw new CommandException("INVALID_ARGUMENT", name + " must contain three finite numbers.");
            return new Vector3(value[0], value[1], value[2]);
        }

        internal static ObjectCtrlInfo Find(int? id)
        {
            if (!id.HasValue || id < 0)
                throw new CommandException("INVALID_ARGUMENT", "A non-negative object ID is required.");
            var studio = Studio.Studio.Instance;
            if (studio == null || studio.dicObjectCtrl == null)
                throw new CommandException("STUDIO_NOT_AVAILABLE", "Studio is not ready.");
            if (!studio.dicObjectCtrl.TryGetValue(id.Value, out var obj) || obj == null)
                throw new CommandException("OBJECT_NOT_FOUND", "No object with ID " + id + ".");
            return obj;
        }

        internal static Transform Root(ObjectCtrlInfo obj)
        {
            var root = obj.guideObject?.transformTarget;
            if (root == null)
                throw new CommandException("TRANSFORM_NOT_FOUND", "Object " + obj.objectInfo.dicKey + " has no transform.");
            return root;
        }

        internal static Transform Target(TargetRef target)
        {
            if (target == null)
                throw new CommandException("INVALID_ARGUMENT", "A target reference is required.");
            return target.bone == null ? Root(Find(target.objectId))
                : new CharacterBones(target.objectId).Require(target.bone);
        }

        internal static Vector3 Resolve(TargetRef target)
        {
            var transform = Target(target);
            return target.offset == null ? transform.position : transform.TransformPoint(Vector(target.offset, "offset"));
        }

        // A mesh often lives several Unity levels below its Studio object. Exclude
        // only subtrees owned by distinct Studio objects when children are omitted.
        internal static Bounds BoundsOf(ObjectCtrlInfo obj, bool includeChildren)
        {
            var root = Root(obj);
            var children = new HashSet<Transform>();
            if (!includeChildren)
            {
                foreach (var other in Studio.Studio.Instance.dicObjectCtrl.Values)
                {
                    var t = other.guideObject?.transformTarget;
                    if (t != null && t != root && t.IsChildOf(root)) children.Add(t);
                }
            }

            Bounds? combined = null;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || children.Any(child => renderer.transform.IsChildOf(child))) continue;
                var bounds = renderer.bounds;
                if (combined.HasValue) bounds.Encapsulate(combined.Value);
                combined = bounds;
            }
            if (!combined.HasValue)
                throw new CommandException("NO_BOUNDS", "Object has no enabled renderers in the requested hierarchy.");
            return combined.Value;
        }
    }

    // Per-query index. Never retain Unity transforms across card or scene changes.
    internal sealed class CharacterBones
    {
        internal readonly OCIChar Character;
        private readonly Dictionary<string, Transform> bones =
            new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);

        internal static readonly Dictionary<string, string[]> Landmarks =
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                { "head", new[] { "cf_j_head", "HeadParent", "a_n_head" } },
                { "headTop", new[] { "a_n_headtop" } },
                { "eyes", new[] { "N_EyeBase", "a_n_megane" } },
                { "leftEye", new[] { "cf_J_Eye_t_L", "ObjEyeL" } },
                { "rightEye", new[] { "cf_J_Eye_t_R", "ObjEyeR" } },
                { "neck", new[] { "cf_j_neck", "a_n_neck" } },
                { "leftShoulder", new[] { "cf_j_arm00_L", "cf_j_shoulder_L", "a_n_shoulder_L", "cf_d_shoulder_L" } },
                { "rightShoulder", new[] { "cf_j_arm00_R", "cf_j_shoulder_R", "a_n_shoulder_R", "cf_d_shoulder_R" } },
                { "chest", new[] { "cf_j_spine03", "a_n_bust" } },
                { "waist", new[] { "cf_j_spine01", "a_n_waist" } },
                { "hips", new[] { "cf_j_hips", "a_n_waist" } },
                { "leftHand", new[] { "cf_j_hand_L", "a_n_hand_L" } },
                { "rightHand", new[] { "cf_j_hand_R", "a_n_hand_R" } },
                { "leftFoot", new[] { "cf_j_foot_L", "a_n_ankle_L" } },
                { "rightFoot", new[] { "cf_j_foot_R", "a_n_ankle_R" } }
            };

        internal CharacterBones(int? id)
        {
            Character = TransformResolver.Find(id) as OCIChar;
            if (Character == null)
                throw new CommandException("NOT_CHARACTER", "Object " + id + " is not a character.");
            if (Character.charInfo == null || !Character.charInfo.loadEnd)
                throw new CommandException("CHARACTER_NOT_READY", "Character " + id + " is still loading.");

            if (Character.listBones != null)
                foreach (var bone in Character.listBones)
                    Add(bone?.guideObject?.transformTarget);

            if (Character.charReference != null)
            {
                foreach (ChaReference.RefObjKey key in Enum.GetValues(typeof(ChaReference.RefObjKey)))
                {
                    var obj = Character.charReference.GetReferenceInfo(key);
                    if (obj != null && !bones.ContainsKey(key.ToString())) bones.Add(key.ToString(), obj.transform);
                }
            }
            // Include non-FK bones and modded skeletons, without overriding Studio references.
            foreach (var t in Character.charInfo.GetComponentsInChildren<Transform>(true)) Add(t);
        }

        private void Add(Transform t)
        {
            if (t != null && !bones.ContainsKey(t.name)) bones.Add(t.name, t);
        }

        internal Transform Lookup(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (bones.TryGetValue(name, out var result)) return result;
            if (Landmarks.TryGetValue(name, out var candidates))
                foreach (var candidate in candidates)
                    if (bones.TryGetValue(candidate, out result)) return result;
            return null;
        }

        internal Transform Require(string name)
        {
            var t = Lookup(name);
            if (t == null)
                throw new CommandException("BONE_NOT_FOUND", "Cannot resolve '" + name + "' on character " + Character.objectInfo.dicKey + ".");
            return t;
        }
    }
}
