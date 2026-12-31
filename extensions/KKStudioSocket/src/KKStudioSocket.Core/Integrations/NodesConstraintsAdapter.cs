using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;
using Studio;
using UnityEngine;
using static KKStudioSocket.Services.TransformResolver;

namespace KKStudioSocket.Integrations
{
    // Bind only the verified short overload. Never edit the plugin's list directly.
    internal sealed class NodesConstraintsAdapter
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private readonly object plugin;
        private readonly MethodInfo add, remove;
        private readonly IList links;
        private readonly Type linkType;
        private static int nextId;
        internal static void ClearIds() => ids.Clear();
        private static readonly Dictionary<int, WeakReference> ids = new Dictionary<int, WeakReference>();

        private static CommandException Unavailable() => new CommandException("CAPABILITY_UNAVAILABLE",
            "NodesConstraints is not initialized or lacks the compatible AddConstraint/RemoveConstraintAt API.");

        internal NodesConstraintsAdapter()
        {
            plugin = Chainloader.PluginInfos.Values.Select(p => p.Instance).FirstOrDefault(p =>
                p != null && p.GetType().FullName == "NodesConstraints.NodesConstraints");
            if (plugin == null) throw Unavailable();
            var type = plugin.GetType();
            links = type.GetField("_constraints", Flags)?.GetValue(plugin) as IList;
            add = type.GetMethod("AddConstraint", Flags, null, new[] {
                typeof(bool), typeof(Transform), typeof(Transform), typeof(bool), typeof(Vector3),
                typeof(bool), typeof(Quaternion), typeof(bool), typeof(Vector3), typeof(string) }, null);
            remove = type.GetMethod("RemoveConstraintAt", Flags, null, new[] { typeof(int) }, null);
            linkType = type.GetNestedType("Constraint", BindingFlags.NonPublic | BindingFlags.Public);
            if (links == null || linkType == null || add?.ReturnType != linkType || remove?.ReturnType != typeof(void) ||
                new[] { "position", "rotation", "scale", "enabled" }.Any(n => linkType.GetField(n, Flags)?.FieldType != typeof(bool)) ||
                new[] { "parentTransform", "childTransform" }.Any(n => linkType.GetField(n, Flags)?.FieldType != typeof(Transform)))
                throw Unavailable();
            foreach (var id in ids.Where(p => !p.Value.IsAlive || !links.Contains(p.Value.Target)).Select(p => p.Key).ToArray())
                ids.Remove(id);
        }

        private T Read<T>(object link, string name) => (T)linkType.GetField(name, Flags).GetValue(link);

        private static int Id(object link)
        {
            foreach (var pair in ids) if (ReferenceEquals(pair.Value.Target, link)) return pair.Key;
            ids.Add(++nextId, new WeakReference(link));
            return nextId;
        }

        private static object Endpoint(Transform t)
        {
            if (t == null) return null;
            for (var node = t; node != null; node = node.parent)
            {
                var obj = Studio.Studio.Instance.dicObjectCtrl.Values.FirstOrDefault(o => o.guideObject?.transformTarget == node);
                if (obj != null) return new { objectId = obj.objectInfo.dicKey, bone = t == node ? null : t.name };
            }
            return new { transform = t.name };
        }

        private object Describe(object link) => new {
            constraintId = Id(link), enabled = Read<bool>(link, "enabled"),
            source = Endpoint(Read<Transform>(link, "parentTransform")),
            target = Endpoint(Read<Transform>(link, "childTransform")),
            position = Read<bool>(link, "position"), rotation = Read<bool>(link, "rotation"), scale = Read<bool>(link, "scale")
        };

        internal object List() => links.Cast<object>().Select(Describe).ToArray();

        private void CheckCycle(Transform source, Transform target)
        {
            var queue = new Stack<Transform>();
            var seen = new HashSet<Transform>();
            queue.Push(source);
            while (queue.Count > 0)
            {
                var current = queue.Pop();
                if (current == null || !seen.Add(current)) continue;
                if (current == target) throw new CommandException("CONSTRAINT_CYCLE", "Target already drives source.");
                queue.Push(current.parent);
                foreach (var link in links)
                    if (Read<Transform>(link, "childTransform") == current) queue.Push(Read<Transform>(link, "parentTransform"));
            }
        }

        private static bool Singular(Vector3 a) =>
            Mathf.Abs(a.x) < 1e-6f || Mathf.Abs(a.y) < 1e-6f || Mathf.Abs(a.z) < 1e-6f;

        internal object Create(ConstraintCommand cmd, Action editing)
        {
            var source = Target(cmd.source);
            var target = Target(cmd.target);
            if (cmd.source.offset != null || cmd.target.offset != null)
                throw new CommandException("INVALID_ARGUMENT", "Use keepOffset instead of TargetRef.offset for constraints.");
            bool p = cmd.position ?? true, r = cmd.rotation ?? true, s = cmd.scale ?? false;
            if (!p && !r && !s) throw new CommandException("INVALID_ARGUMENT", "Select at least one channel.");
            // The installed UpdateScale divides by childTransform.parent.lossyScale.
            if (s && (target.parent == null || Singular(target.parent.lossyScale) || Singular(source.lossyScale)))
                throw new CommandException("INVALID_TRANSFORM", "Scale links require a parented target and invertible scales.");
            CheckCycle(source, target);
            var scale = Vector3.one;
            var pos = Vector3.zero;
            var rot = Quaternion.identity;
            if (cmd.keepOffset != false)
            {
                var a = source.lossyScale;
                if (p && Singular(a))
                    throw new CommandException("INVALID_TRANSFORM", "Cannot invert zero source scale.");
                if (p) pos = source.InverseTransformPoint(target.position);
                if (r) rot = Quaternion.Inverse(source.rotation) * target.rotation;
                var b = target.lossyScale;
                if (s) scale = new Vector3(b.x / a.x, b.y / a.y, b.z / a.z);
            }
            editing();
            var created = add.Invoke(plugin, new object[] { true, source, target, p, pos, r, rot, s, scale, "StudioPlus" });
            if (created == null || !links.Contains(created))
                throw new CommandException("CONSTRAINT_REJECTED", "NodesConstraints rejected this pair. Check existing links.");
            return Describe(created);
        }

        internal object Update(ConstraintCommand cmd, Action editing)
        {
            if (!cmd.constraintId.HasValue || !ids.TryGetValue(cmd.constraintId.Value, out var weak) ||
                weak.Target == null || !links.Contains(weak.Target))
                throw new CommandException("CONSTRAINT_NOT_FOUND", "Refresh IDs using constraint_list.");
            if (!cmd.position.HasValue && !cmd.rotation.HasValue && !cmd.scale.HasValue)
                throw new CommandException("INVALID_ARGUMENT", "Select a channel to update.");
            var link = weak.Target;
            bool p = cmd.position ?? Read<bool>(link, "position");
            bool r = cmd.rotation ?? Read<bool>(link, "rotation");
            bool s = cmd.scale ?? Read<bool>(link, "scale");
            if (!p && !r && !s) throw new CommandException("INVALID_ARGUMENT", "Keep at least one active channel.");
            var source = Read<Transform>(link, "parentTransform");
            var target = Read<Transform>(link, "childTransform");
            if (source == null || target == null ||
                (s && (target.parent == null || Singular(target.parent.lossyScale) || Singular(source.lossyScale))))
                throw new CommandException("INVALID_TRANSFORM", "Missing endpoint or non-invertible parent scale.");
            CheckCycle(source, target);
            editing();
            linkType.GetField("position", Flags).SetValue(link, p);
            linkType.GetField("rotation", Flags).SetValue(link, r);
            linkType.GetField("scale", Flags).SetValue(link, s);
            return Describe(link);
        }

        internal object Delete(int? id, Action editing)
        {
            if (!id.HasValue || !ids.TryGetValue(id.Value, out var weak) || weak.Target == null)
                throw new CommandException("CONSTRAINT_NOT_FOUND", "Refresh IDs using constraint_list.");
            var link = weak.Target;
            var index = links.IndexOf(link);
            if (index < 0) throw new CommandException("CONSTRAINT_NOT_FOUND", "Constraint no longer exists.");
            editing();
            remove.Invoke(plugin, new object[] { index });
            if (links.Contains(link)) throw new CommandException("CONSTRAINT_REJECTED", "Constraint was not removed.");
            ids.Remove(id.Value);
            return new { constraintId = id, deleted = true };
        }
    }
}
