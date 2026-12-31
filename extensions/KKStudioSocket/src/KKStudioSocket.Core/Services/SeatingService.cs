using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using KKStudioSocket.Commands;
using KKStudioSocket.Integrations;
using KKStudioSocket.Models.Requests;
using Studio;
using UnityEngine;
using static KKStudioSocket.Services.TransformResolver;

namespace KKStudioSocket.Services
{
    internal static class SeatingService
    {
        private static string FindPose()
        {
            // Match the filename catalog searched by list_poses, avoiding e.g. "standing_position".
            return Directory.GetFiles(PoseCommandHandler.GetPoseDirectory())
                .Where(f => Regex.IsMatch(Path.GetExtension(f), @"(?i)^\.(dat|png)$") &&
                    Regex.IsMatch(Path.GetFileNameWithoutExtension(f), @"(?i)(?:^|[^a-z])sit(?:ting)?(?:[^a-z]|$)"))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        }

        internal static object Sit(OCIChar actor, SeatSettings seat, Action edit)
        {
            int id = actor.objectInfo.dicKey;
            if (seat == null || seat.objectId.HasValue == (seat.position != null) || seat.objectId == id ||
                (seat.height.HasValue && !Finite(seat.height.Value)))
                throw new CommandException("INVALID_ARGUMENT", "Supply either a seat object or a world position and optional finite height.");
            if (seat.leftHand != null) Vector(seat.leftHand, "seat.leftHand");
            if (seat.rightHand != null) Vector(seat.rightHand, "seat.rightHand");
            var guard = AnimationControlGuard.Query(id);
            if (guard.IsActive || guard.MmddPlaying || guard.Error != null)
                throw new CommandException("CONTROL_CONFLICT", guard.Error ?? "Release animation control and pause MMDD before seating.");
            var root = Root(actor);
            var bones = new CharacterBones(id);
            var hips = bones.Require("hips");
            var bounds = BoundsOf(actor, false);
            float scale = bounds.size.y;
            var origin = seat.objectId.HasValue ? Find(seat.objectId) : null;
            var chair = origin == null ? null : Root(origin);
            Vector3 point;
            if (origin != null)
            {
                var box = BoundsOf(origin, true);
                point = box.center;
                point.y = box.max.y;
            }
            else point = Vector(seat.position, "seat.position");
            point.y = seat.height ?? point.y;
            float yaw = seat.rotation == null ? (chair ?? root).eulerAngles.y : Vector(seat.rotation, "seat.rotation").y;
            var rotation = Quaternion.Euler(0, yaw, 0);
            var warnings = new List<string>();
            var applied = new List<string>();
            var skipped = new List<string>();
            var ik = new IKCommandHandler(null);
            var targets = IKCommandHandler.Targets(actor);
            bool canIk = actor.ikCtrl != null && actor.finalIK != null && actor.fkCtrl != null &&
                targets.ContainsKey("LeftFoot") && targets.ContainsKey("RightFoot");
            if (origin != null && !seat.height.HasValue)
                warnings.Add("Seat height uses the top of all bounds. Override seat.height for chairs with backs.");
            string pose = FindPose();
            edit();
            if (CharacterMovementService.Cancel(id)) applied.Add("movementStopped");
            bool loaded = pose != null && PauseCtrl.Load(actor, pose);
            if (loaded) applied.Add("pose:" + Path.GetFileName(pose));
            else
            {
                skipped.Add("catalogPose");
                warnings.Add(pose == null ? "No sit pose found." : "Studio rejected " + Path.GetFileName(pose));
                if (actor.fkCtrl != null && actor.ikCtrl != null && actor.finalIK != null)
                {
                    ik.SetMode(actor, "fk");
                    var fk = PoseCommandHandler.GetFkTargets(actor);
                    foreach (var side in new[] { "L", "R" })
                    foreach (var joint in new[] { "thigh00", "leg01" })
                    {
                        string name = "cf_j_" + joint + "_" + side;
                        if (!fk.TryGetValue(name, out var bone) || bone.changeAmount == null)
                        {
                            skipped.Add(name);
                            warnings.Add("No FK channel for " + name);
                            continue;
                        }
                        actor.ActiveFK(bone.group, true, false);
                        bone.changeAmount.rot = new Vector3(joint == "thigh00" ? -85 : 90, 0, 0);
                        applied.Add("fkSeed:" + name);
                    }
                }
                else skipped.Add("fkSeed");
            }

            // Account for the lateral offset of the pelvis in the posed, rotated skeleton.
            var position = point - rotation * Quaternion.Inverse(root.rotation) * (hips.position - root.position);
            CharacterMovementService.Place(actor, position, rotation);
            root.SetPositionAndRotation(position, rotation);
            applied.Add("root");
            var feet = new List<object>();
            if (canIk)
            {
                if (!actor.oiCharInfo.enableIK)
                {
                    bool combine = actor.oiCharInfo.enableFK && FKIKAdapter.Available();
                    ik.SetMode(actor, combine ? "fkik" : "ik");
                    applied.Add(combine ? "fkik" : "ik");
                    if (!combine) warnings.Add("Native IK supersedes FK. Verify the knee bend.");
                }
                foreach (var side in new[] { "Left", "Right" })
                {
                    var foot = point + rotation * new Vector3(side == "Left" ? -0.08f : 0.08f, 0, 0.26f) * scale;
                    var hit = StagingCommandHandler.Ground(root, foot + Vector3.up * 0.01f, scale, chair);
                    foot.y = hit.HasValue ? hit.Value.point.y : 0;
                    if (!hit.HasValue) warnings.Add(side + " foot uses world Y=0 because no floor collider was found.");
                    string name = side + "Foot";
                    ik.SetTarget(actor, new IKCommand { target = name, position = XYZ(foot), enabled = true, space = "world" });
                    applied.Add(name);
                    feet.Add(new { target = name, position = XYZ(foot), collider = hit?.collider.name });
                }
            }
            else
            {
                skipped.Add("footIK");
                warnings.Add("Both foot IK targets are required for ground placement.");
            }
            foreach (var name in new[] { "LeftHand", "RightHand" })
            {
                var hand = name == "LeftHand" ? seat.leftHand : seat.rightHand;
                if (hand == null || !canIk || !targets.ContainsKey(name))
                {
                    skipped.Add(name);
                    if (hand != null) warnings.Add(name + " IK unavailable.");
                    continue;
                }
                ik.SetTarget(actor, new IKCommand { target = name, position = hand, enabled = true, space = "world" });
                applied.Add(name);
            }
            warnings.Add("Approximate placement. Check pelvis, knees and feet after IK settles.");
            return new { characterId = id, position = XYZ(position), yaw, pelvisTarget = XYZ(point),
                actor.oiCharInfo.enableFK, actor.oiCharInfo.enableIK, feet, applied, skipped, warnings };
        }
    }
}
