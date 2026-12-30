using System;
using System.Collections.Generic;
using System.Linq;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;
using Studio;
using UnityEngine;

namespace KKStudioSocket.Services
{
    internal static class PoseTransferService
    {
        private static CommandException Invalid(string message) => new CommandException("INVALID_ARGUMENT", message);

        private static void SetBone(OCIChar.BoneInfo bone, Vector3 angles)
        {
            bone.guideObject.changeAmount.rot = angles;
            if (bone.boneInfo.changeAmount != bone.guideObject.changeAmount)
                bone.boneInfo.changeAmount.rot = angles;
        }

        private static void Expression(OCIChar source, OCIChar target)
        {
            var status = source.charFileStatus;
            var cha = target.charInfo;
            cha.ChangeEyesPtn(status.eyesPtn, false);
            cha.ChangeEyebrowPtn(status.eyebrowPtn, false);
            cha.ChangeMouthPtn(status.mouthPtn, false);
            cha.ChangeEyesOpenMax(status.eyesOpenMax);
            cha.ChangeEyebrowOpenMax(status.eyebrowOpenMax);
            cha.ChangeMouthOpenMax(status.mouthOpenMax);
            cha.ChangeHohoAkaRate(status.hohoAkaRate);
            target.ChangeBlink(status.eyesBlink);
            target.SetTearsLv(status.tearsLv);
            cha.tearsLv = status.tearsLv;
            cha.ChangeTongueState(status.tongueState);
            cha.ChangeEyesShaking(status.eyesYure);
            target.charFileStatus.hideEyesHighlight = status.hideEyesHighlight;
            cha.SetForegroundEyesAndEyebrow();
        }

        internal static object Copy(TransferCommand cmd, OCIChar source, OCIChar[] targets, Action editing)
        {
            if (cmd.includeFK == false && cmd.includeIK == false && cmd.includeHands == false && cmd.includeExpression != true)
                throw Invalid("Select at least one pose channel.");
            var result = new List<object>();
            var sourceBones = source.listBones.ToDictionary(b => b.boneID);
            var sourceIK = IKCommandHandler.Targets(source);
            foreach (var actor in targets)
            {
                int fk = 0, ik = 0;
                if (cmd.includeFK != false)
                {
                    foreach (var dest in actor.listBones)
                    {
                        if (!sourceBones.TryGetValue(dest.boneID, out var src)) continue;
                        editing();
                        SetBone(dest, src.guideObject.changeAmount.rot);
                        fk++;
                    }
                }
                if (cmd.includeIK != false)
                {
                    foreach (var pair in IKCommandHandler.Targets(actor))
                    {
                        if (!sourceIK.TryGetValue(pair.Key, out var src)) continue;
                        var dest = pair.Value;
                        editing();
                        dest.targetInfo.changeAmount.pos = src.targetInfo.changeAmount.pos;
                        if (dest.guideObject.enableRot && src.guideObject.enableRot)
                            dest.targetInfo.changeAmount.rot = src.targetInfo.changeAmount.rot;
                        ik++;
                    }
                }
                if (cmd.includeHands != false)
                {
                    editing();
                    for (int i = 0; i < 2; i++) actor.ChangeHandAnime(i, source.oiCharInfo.handPtn[i]);
                }
                if (cmd.includeExpression == true) { editing(); Expression(source, actor); }
                result.Add(new { characterId = actor.objectInfo.dicKey, fk, ik,
                    hands = cmd.includeHands != false, expression = cmd.includeExpression == true,
                    actor.oiCharInfo.enableFK, actor.oiCharInfo.enableIK });
            }
            return new { cmd.sourceCharacterId, targets = result };
        }

        // Reflection across the local YZ plane: S * R * S with S = diag(-1, 1, 1).
        private static Vector3 Reflected(Vector3 angles)
        {
            var q = Quaternion.Euler(angles);
            return new Quaternion(q.x, -q.y, -q.z, q.w).eulerAngles;
        }

        internal static object Mirror(OCIChar actor, string direction, Action editing)
        {
            bool right = direction == "swap" || direction == "left_to_right";
            bool left = direction == "swap" || direction == "right_to_left";
            if (!right && !left) throw Invalid("Expected swap, left_to_right or right_to_left.");
            var hands = (int[])actor.oiCharInfo.handPtn.Clone();
            var catalog = Info.Instance.dicHandAnime;
            if ((right && !catalog[1].ContainsKey(hands[0])) || (left && !catalog[0].ContainsKey(hands[1])))
                throw Invalid("No corresponding hand pose on the opposite side.");
            var bones = new Dictionary<string, OCIChar.BoneInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var b in actor.listBones)
            {
                var name = b.guideObject.transformTarget.name;
                if (!bones.ContainsKey(name)) bones.Add(name, b);
            }
            int fkPairs = 0, ikPairs = 0;
            foreach (var pair in bones)
            {
                var name = pair.Key;
                int index = name.LastIndexOf("_L", StringComparison.OrdinalIgnoreCase);
                if (index < 0 || (index + 2 < name.Length && name[index + 2] != '_')) continue;
                if (!bones.TryGetValue(name.Substring(0, index) + "_R" + name.Substring(index + 2), out var dest)) continue;
                var l = pair.Value.guideObject.changeAmount.rot;
                var r = dest.guideObject.changeAmount.rot;
                editing();
                if (right) SetBone(dest, Reflected(l));
                if (left) SetBone(pair.Value, Reflected(r));
                fkPairs++;
            }
            var ik = IKCommandHandler.Targets(actor);
            foreach (var pair in ik)
            {
                if (!pair.Key.StartsWith("Left", StringComparison.Ordinal) ||
                    !ik.TryGetValue("Right" + pair.Key.Substring(4), out var dest)) continue;
                var a = pair.Value.targetInfo.changeAmount;
                var b = dest.targetInfo.changeAmount;
                var pos = a.pos;
                var rot = a.rot;
                editing();
                if (left)
                {
                    a.pos = new Vector3(-b.pos.x, b.pos.y, b.pos.z);
                    if (pair.Value.guideObject.enableRot) a.rot = Reflected(b.rot);
                }
                if (right)
                {
                    b.pos = new Vector3(-pos.x, pos.y, pos.z);
                    if (dest.guideObject.enableRot) b.rot = Reflected(rot);
                }
                ikPairs++;
            }
            editing();
            if (left) actor.ChangeHandAnime(0, hands[1]);
            if (right) actor.ChangeHandAnime(1, hands[0]);
            return new { characterId = actor.objectInfo.dicKey, direction, fkPairs, ikPairs, hands = actor.oiCharInfo.handPtn };
        }
    }
}
