using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Studio;
using UnityEngine;
using static KKStudioSocket.Services.TransformResolver;

namespace KKStudioSocket.Commands
{
    internal sealed class IKCommandHandler : SceneEditHandler
    {
        internal IKCommandHandler(Action<string> reply) : base(reply) { }

        internal static MethodInfo FKIK()
        {
            var plugin = Chainloader.PluginInfos.Values.FirstOrDefault(p =>
                p.Instance != null && p.Instance.GetType().FullName == "KK_Plugins.FKIK");
            return plugin?.Instance.GetType().GetMethod("EnableFKIK", BindingFlags.Public | BindingFlags.Static,
                null, new[] { typeof(OCIChar) }, null);
        }

        private static string Mode(OICharInfo info) =>
            info.enableIK ? (info.enableFK ? "fkik" : "ik") : (info.enableFK ? "fk" : "animation");

        private static object State(OCIChar actor)
        {
            var info = actor.oiCharInfo;
            return new { characterId = info.dicKey, mode = Mode(info), info.enableIK, info.enableFK,
                info.activeIK, info.activeFK, solverEnabled = actor.finalIK?.enabled,
                ikAvailable = actor.ikCtrl != null && actor.finalIK != null, hands = info.handPtn };
        }

        internal void Handle(IKCommand cmd) => Run(() =>
        {
            if (cmd.command == "list_hand_poses")
                return Info.Instance.dicHandAnime.SelectMany((poses, index) => poses.OrderBy(p => p.Key)
                    .Select(p => new { side = index == 0 ? "left" : "right", poseId = p.Key, p.Value.name, p.Value.clip })).ToArray();
            var actor = Actor(cmd.characterId, cmd.command != "kinematics_get" && cmd.command != "list_ik_targets");
            switch (cmd.command)
            {
                case "kinematics_get": return State(actor);
                case "kinematics_set": return SetMode(actor, cmd.mode);
                case "list_ik_targets": return Targets(actor).Select(p => Describe(p.Key, p.Value)).ToArray();
                case "set_ik_target": return SetTarget(actor, cmd);
                case "set_hand_pose":
                    int side = cmd.side == "left" ? 0 : cmd.side == "right" ? 1 : -1;
                    if (side < 0 || !cmd.poseId.HasValue || !Info.Instance.dicHandAnime[side].ContainsKey(cmd.poseId.Value))
                        throw Invalid("Choose a left or right pose from list_hand_poses.");
                    Editing = true;
                    actor.ChangeHandAnime(side, cmd.poseId.Value);
                    return State(actor);
                default: throw Invalid("Unknown kinematics command.");
            }
        });

        private object SetMode(OCIChar actor, string mode)
        {
            if (actor.finalIK == null || actor.ikCtrl == null || actor.fkCtrl == null) throw Missing("Character kinematics");
            var enable = mode == "fkik" ? FKIK() : null;
            if (mode == "fkik" && enable == null) throw Missing("KK_FKIK.EnableFKIK(OCIChar)");
            if (mode != "fkik" && mode != "fk" && mode != "ik" && mode != "animation")
                throw Invalid("Expected animation, fk, ik or fkik.");
            Editing = true;
            if (enable != null) enable.Invoke(null, new object[] { actor });
            else
            {
                // Enabling either native mode disables the other. Disable both for animation.
                if (mode != "fk") actor.ActiveKinematicMode(OICharInfo.KinematicMode.FK, false, true);
                if (mode != "ik") actor.ActiveKinematicMode(OICharInfo.KinematicMode.IK, false, true);
                if (mode != "animation")
                    actor.ActiveKinematicMode(mode == "fk" ? OICharInfo.KinematicMode.FK : OICharInfo.KinematicMode.IK, true, true);
            }
            if (Mode(actor.oiCharInfo) != mode) throw new CommandException("MODE_REJECTED", "Studio did not apply " + mode + ".");
            return State(actor);
        }

        // Match by persistent target info. Guide IDs and list order are not enum values.
        internal static Dictionary<string, OCIChar.IKInfo> Targets(OCIChar actor)
        {
            var result = new Dictionary<string, OCIChar.IKInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in actor.oiCharInfo.ikTarget)
            {
                var ik = actor.listIKTarget.FirstOrDefault(t => t.targetInfo == pair.Value);
                if (ik?.guideObject != null && ik.targetObject != null)
                    result[((OICharInfo.IKTargetEN)pair.Key).ToString()] = ik;
            }
            return result;
        }

        private static object Describe(string target, OCIChar.IKInfo ik)
        {
            var t = ik.targetObject;
            return new { target, group = ik.boneGroup.ToString(), enabled = ik.active, rotationSupported = ik.guideObject.enableRot,
                world = new { position = XYZ(t.position), rotation = XYZ(t.eulerAngles) },
                local = new { position = XYZ(ik.targetInfo.changeAmount.pos), rotation = XYZ(ik.targetInfo.changeAmount.rot) } };
        }

        private object SetTarget(OCIChar actor, IKCommand cmd)
        {
            if (!actor.oiCharInfo.enableIK) throw new CommandException("IK_DISABLED", "Select ik or fkik first.");
            if (cmd.target == null || !Targets(actor).TryGetValue(cmd.target, out var ik))
                throw new CommandException("IK_TARGET_NOT_FOUND", "Choose a target from list_ik_targets.");
            if (cmd.position == null && cmd.rotation == null && !cmd.enabled.HasValue) throw Invalid("Supply position, rotation or enabled.");
            if (cmd.rotation != null && !ik.guideObject.enableRot) throw Invalid("This IK target has no rotation channel.");
            if (cmd.space != null && cmd.space != "world" && cmd.space != "local") throw Invalid("Expected world or local.");
            var p = cmd.position == null ? Vector3.zero : Vector(cmd.position, "position");
            var r = cmd.rotation == null ? Vector3.zero : Vector(cmd.rotation, "rotation");
            var parent = ik.targetObject.parent;
            if (cmd.space != "local" && parent != null)
            {
                p = parent.InverseTransformPoint(p);
                r = (Quaternion.Inverse(parent.rotation) * Quaternion.Euler(r)).eulerAngles;
            }
            Editing = true;
            if (cmd.enabled.HasValue) actor.ActiveIK(ik.boneGroup, cmd.enabled.Value);
            if (cmd.position != null) ik.targetInfo.changeAmount.pos = p;
            if (cmd.rotation != null) ik.targetInfo.changeAmount.rot = r;
            return Describe(cmd.target, ik);
        }

        internal void Handle(GazeCommand cmd) => Run(() =>
        {
            var actor = Actor(cmd.characterId);
            if (cmd.command == "look_at_reset")
            {
                Editing = true;
                LookAtService.Release(actor);
                actor.ChangeLookEyesPtn(0);
                actor.ChangeLookNeckPtn(0);
                return new { cmd.characterId, reset = true };
            }
            if (cmd.command != "look_at") throw Invalid("Unknown gaze command.");
            var mode = cmd.mode ?? "both";
            if (mode != "eyes" && mode != "neck" && mode != "both") throw Invalid("Expected eyes, neck or both.");
            if (actor.lookAtInfo?.target == null || (mode != "eyes" && actor.neckLookCtrl == null))
                throw Missing("Character gaze controller");
            var target = Target(cmd.target);
            var offset = cmd.target.offset == null ? Vector3.zero : Vector(cmd.target.offset, "offset");
            bool follow = cmd.follow ?? false;
            Editing = true;
            LookAtService.Set(actor, target, offset, mode, follow);
            return new { cmd.characterId, mode, follow, position = XYZ(target.TransformPoint(offset)) };
        });
    }
}
