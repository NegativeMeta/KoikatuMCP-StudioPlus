using System;
using System.Linq;
using KKStudioSocket.Integrations;
using KKStudioSocket.Models.Requests;
using Studio;
using UnityEngine;
using static KKStudioSocket.Services.TransformResolver;

namespace KKStudioSocket.Commands
{
    internal sealed class AttachmentCommandHandler : SceneEditHandler
    {
        internal AttachmentCommandHandler(Action<string> reply) : base(reply) { }

        internal void Handle(AttachmentCommand cmd) => Run(() =>
        {
            var actor = Actor(cmd.characterId);
            var catalog = Info.Instance.dicAccessoryPointInfo;
            var points = (from access in actor.dicAccessPoint.Values
                          from node in access.child.Values
                          where node != null && actor.dicAccessoryPoint.ContainsKey(node)
                          let id = actor.dicAccessoryPoint[node]
                          where catalog.ContainsKey(id)
                          let entry = catalog[id]
                          where Enum.IsDefined(typeof(ChaReference.RefObjKey), entry.key)
                          let key = (ChaReference.RefObjKey)Enum.Parse(typeof(ChaReference.RefObjKey), entry.key)
                          let anchor = actor.charReference.GetReferenceInfo(key)
                          where anchor != null
                          select new { node, anchor, id, entry.key, entry.name, entry.@group }).ToArray();
            if (cmd.command == "list_attachment_points")
                return points.Select(p => new { p.id, p.key, p.name, p.group, transform = p.anchor.name }).ToArray();
            if (cmd.command != "attach_to_bone") throw Invalid("Unknown attachment command.");
            var matches = points.Where(p => p.id.ToString() == cmd.bone ||
                string.Equals(p.key, cmd.bone, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.name, cmd.bone, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1) throw new CommandException("ATTACHMENT_POINT_NOT_FOUND",
                "Use a unique key or ID from list_attachment_points. For arbitrary bones use constraint_create.");
            var point = matches[0];
            var child = Find(cmd.objectId);
            var t = Root(child);
            if (child == actor || point.anchor.transform.IsChildOf(t)) throw Invalid("Attachment would create a cycle.");
            for (var ancestor = (ObjectCtrlInfo)actor; ancestor != null; ancestor = ancestor.parentInfo)
                if (ancestor == child) throw Invalid("Attachment would create a hierarchy cycle.");
            var pos = cmd.localPosition == null ? Vector3.zero : Vector(cmd.localPosition, "localPosition");
            var rot = cmd.localRotation == null ? Vector3.zero : Vector(cmd.localRotation, "localRotation");
            var world = t.position;
            var orientation = t.rotation;
            Editing = true;
            // The native parentage callback invokes OCIChar.OnAttach for the selected access node.
            if (child.treeNodeObject.parent != point.node)
                App.treeNodeCtrl.SetParent(child.treeNodeObject, point.node);
            if (child.parentInfo != actor || child.treeNodeObject.parent != point.node || t.parent != point.anchor.transform)
                throw new CommandException("ATTACHMENT_REJECTED", "Studio rejected this object or access point.");
            var change = child.objectInfo.changeAmount;
            change.pos = cmd.keepWorld != false && cmd.localPosition == null ? t.parent.InverseTransformPoint(world) : pos;
            change.rot = cmd.keepWorld != false && cmd.localRotation == null
                ? (Quaternion.Inverse(t.parent.rotation) * orientation).eulerAngles : rot;
            return new { cmd.objectId, cmd.characterId, bone = point.key, localPosition = XYZ(change.pos), localRotation = XYZ(change.rot) };
        });

        internal void Handle(ConstraintCommand cmd) => Run(() =>
        {
            var adapter = new NodesConstraintsAdapter();
            switch (cmd.command)
            {
                case "constraint_list": return adapter.List();
                case "constraint_create": return adapter.Create(cmd, () => Editing = true);
                case "constraint_update": return adapter.Update(cmd, () => Editing = true);
                case "constraint_delete": return adapter.Delete(cmd.constraintId, () => Editing = true);
                default: throw Invalid("Unknown constraint command.");
            }
        });
    }
}
