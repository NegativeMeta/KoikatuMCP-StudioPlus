using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Studio;
using UnityEngine;
using static KKStudioSocket.Services.TransformResolver;

namespace KKStudioSocket.Commands
{
    internal sealed class TransferCommandHandler : SceneEditHandler
    {
        internal TransferCommandHandler(Action<string> reply) : base(reply) { }

        internal void Handle(TransferCommand cmd) => Run(() =>
        {
            switch (cmd.command)
            {
                case "duplicate_object": return Duplicate(cmd);
                case "rename_object":
                    var obj = Find(cmd.objectId);
                    if (string.IsNullOrEmpty(cmd.name) || cmd.name.Trim().Length == 0 || cmd.name.Any(char.IsControl))
                        throw Invalid("Supply a non-empty single-line name.");
                    Editing = true;
                    if (obj is OCIFolder folder) folder.name = cmd.name;
                    else if (obj is OCICamera camera) camera.name = cmd.name;
                    else obj.treeNodeObject.textName = cmd.name;
                    return new { cmd.objectId, name = obj.treeNodeObject.textName, persistent = obj is OCIFolder || obj is OCICamera };
                case "copy_transform": return CopyTransform(cmd);
                case "copy_pose":
                    CheckIds(cmd.sourceCharacterId, cmd.targetCharacterIds);
                    var source = Actor(cmd.sourceCharacterId);
                    var targets = cmd.targetCharacterIds.Select(id => Actor(id, true)).ToArray();
                    return PoseTransferService.Copy(cmd, source, targets, () => Editing = true);
                case "mirror_pose":
                    return PoseTransferService.Mirror(Actor(cmd.characterId, true), cmd.direction ?? "swap", () => Editing = true);
                default: throw Invalid("Unknown transfer command.");
            }
        });

        private static void CheckIds(int? source, int[] targets)
        {
            if (targets == null || targets.Length == 0 || targets.Distinct().Count() != targets.Length ||
                targets.Any(id => id == source)) throw Invalid("Use distinct destinations excluding the source.");
        }

        private object Duplicate(TransferCommand cmd)
        {
            int count = cmd.count ?? 1;
            if (count < 1 || count > 20) throw Invalid("count must be 1-20.");
            var source = Find(cmd.objectId);
            var start = source.objectInfo.changeAmount.pos;
            var delta = cmd.offset == null ? Vector3.zero : Vector(cmd.offset, "offset");
            var roots = new List<int>();
            var characters = new List<int>();
            var tree = App.treeNodeCtrl;
            // Duplicate reads selectNodes from this set. Preserve guide selection and avoid
            // the keyboard-dependent parenting and copy actions in set_selectNode.
            var selected = typeof(TreeNodeCtrl).GetField("hashSelectNode",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(tree) as HashSet<TreeNodeObject>;
            if (selected == null || source.treeNodeObject == null) throw Missing("Studio tree selection");
            var before = tree.selectNodes;
            try
            {
                for (int i = 1; i <= count; i++)
                {
                    var existing = new HashSet<int>(App.dicObjectCtrl.Keys);
                    selected.Clear();
                    selected.Add(source.treeNodeObject);
                    Editing = true;
                    App.Duplicate();
                    var created = App.dicObjectCtrl.Where(pair => !existing.Contains(pair.Key)).ToArray();
                    var root = created.Where(pair => Scene.dicChangeKey.TryGetValue(pair.Key, out var old) &&
                        old == cmd.objectId && pair.Value.parentInfo == source.parentInfo).ToArray();
                    if (root.Length != 1) throw new CommandException("DUPLICATE_FAILED", "Could not identify one duplicated root.");
                    var clone = root[0].Value;
                    if (cmd.includeChildren == false)
                    {
                        // Only remove newly imported objects directly parented to this clone.
                        foreach (var child in created.Where(pair => pair.Value.parentInfo == clone))
                        {
                            tree.DeleteNode(child.Value.treeNodeObject);
                            if (App.dicObjectCtrl.ContainsKey(child.Key))
                                throw new CommandException("DUPLICATE_FAILED", "Could not exclude a duplicated child.");
                        }
                        tree.RefreshHierachy();
                    }
                    clone.objectInfo.changeAmount.pos = start + delta * i;
                    roots.Add(root[0].Key);
                    characters.AddRange(created.Where(p => p.Value is OCIChar && App.dicObjectCtrl.ContainsKey(p.Key))
                        .Select(p => p.Key));
                }
            }
            finally
            {
                selected.Clear();
                foreach (var node in before) if (node != null) selected.Add(node);
            }
            return new { objectId = roots[0], objectIds = roots, characterIds = characters };
        }

        private static int Depth(Transform t)
        {
            int depth = 0;
            while (t.parent != null) { depth++; t = t.parent; }
            return depth;
        }

        private object CopyTransform(TransferCommand cmd)
        {
            CheckIds(cmd.sourceId, cmd.targetIds);
            if (cmd.space != null && cmd.space != "world" && cmd.space != "local") throw Invalid("Expected local or world.");
            if (cmd.position == false && cmd.rotation == false && cmd.scale == false) throw Invalid("Select at least one channel.");
            var source = Find(cmd.sourceId);
            bool world = cmd.space == "world";
            var t = Root(source);
            var change = source.objectInfo.changeAmount;
            var position = world ? t.position : change.pos;
            var rotation = world ? t.rotation : Quaternion.Euler(change.rot);
            var scale = world ? t.lossyScale : change.scale;
            var targets = cmd.targetIds.Select(id => Find(id)).OrderBy(o => Depth(Root(o))).ToArray();
            foreach (var target in targets)
            {
                var guide = target.guideObject;
                var parent = guide.nonconnect && guide.parent != null ? guide.parent : Root(target).parent;
                var p = position;
                var r = rotation;
                var s = scale;
                if (world && parent != null)
                {
                    var a = parent.lossyScale;
                    if ((cmd.scale != false || cmd.position != false) &&
                        (Mathf.Abs(a.x) < 1e-6f || Mathf.Abs(a.y) < 1e-6f || Mathf.Abs(a.z) < 1e-6f))
                        throw new CommandException("INVALID_TRANSFORM", "Cannot invert zero parent scale.");
                    if (cmd.position != false) p = parent.InverseTransformPoint(p);
                    r = Quaternion.Inverse(parent.rotation) * r;
                    if (cmd.scale != false && !guide.nonconnect) s = new Vector3(scale.x / a.x, scale.y / a.y, scale.z / a.z);
                }
                Editing = true;
                if (cmd.position != false) guide.changeAmount.pos = p;
                if (cmd.rotation != false) guide.changeAmount.rot = world ? r.eulerAngles : change.rot;
                if (cmd.scale != false) guide.changeAmount.scale = s;
            }
            return new { cmd.sourceId, cmd.targetIds, space = world ? "world" : "local" };
        }
    }
}
