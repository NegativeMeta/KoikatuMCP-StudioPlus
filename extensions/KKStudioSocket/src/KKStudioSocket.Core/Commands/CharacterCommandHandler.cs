using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using KKStudioSocket.Integrations;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Studio;

namespace KKStudioSocket.Commands
{
    internal sealed class CharacterCommandHandler : SceneEditHandler
    {
        internal CharacterCommandHandler(Action<string> reply) : base(reply) { }

        internal void Handle(CharacterCommand cmd)
        {
            var root = Path.Combine(UserData.Path, "chara");
            if (cmd.command == "list_character_cards")
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        var page = CharacterCardCatalog.List(root, cmd);
                        EnqueueAction(() => SendResult(page));
                    }
                    catch (Exception ex) { EnqueueAction(() => SendFailure(ex)); }
                });
                return;
            }
            Run(() =>
            {
                if (cmd.command == "character_info") return Describe(Actor(cmd.characterId));
                if (cmd.command == "character_height_get")
                {
                    var actor = Actor(cmd.characterId);
                    float? worldBoundsHeight = null;
                    try { worldBoundsHeight = TransformResolver.BoundsOf(actor, false).size.y; }
                    catch (CommandException ex) when (ex.Code == "NO_BOUNDS") { }
                    return new { cmd.characterId, heightSlider = actor.charInfo.GetShapeBodyValue(0),
                        heightCategory = actor.charInfo.GetHeightCategory(), worldBoundsHeight };
                }
                var path = UserFiles.Resolve(root, cmd.path);
                var preview = CharacterCardCatalog.Preview(path);
                if (cmd.command == "character_card_preview") return preview;
                if (cmd.command != "character_card_info" && cmd.command != "character_replace")
                    throw Invalid("Unknown character command.");
                var card = new ChaFileControl();
                if (!card.LoadCharaFile(path, byte.MaxValue, true, true))
                    throw new CommandException("INVALID_CARD", "Studio could not load this card.");
                if (cmd.command == "character_card_info")
                    return new { path, preview, identity = Identity(card), heightSlider = card.custom.body.shapeValueBody[0] };
                return Replace(cmd, Actor(cmd.characterId, true), path, card);
            });
        }

        private static object Identity(ChaFile file) => new {
            name = file.parameter.fullname, file.parameter.nickname, file.parameter.personality,
            sex = file.parameter.sex == 0 ? "male" : "female", file.charaFileName
        };

        private static object Describe(OCIChar actor)
        {
            var info = actor.oiCharInfo;
            var clip = info.animeInfo;
            return new { characterId = info.dicKey, identity = Identity(actor.charInfo.chaFile),
                actor.charFileStatus.coordinateType, info.enableFK, info.enableIK,
                animation = new { clip.group, clip.category, clip.no, info.animeSpeed,
                    normalizedTime = actor.charAnimeCtrl?.normalizedTime } };
        }

        private object Replace(CharacterCommand cmd, OCIChar actor, string path, ChaFile card)
        {
            if (actor.charInfo.chaFile.parameter.sex != card.parameter.sex)
                throw new CommandException("SEX_MISMATCH", "ChangeChara requires a card of the same sex.");
            var info = actor.oiCharInfo;
            var pos = info.changeAmount.pos;
            var rot = info.changeAmount.rot;
            var scale = info.changeAmount.scale;
            var clip = new { info.animeInfo.group, info.animeInfo.category, info.animeInfo.no,
                time = actor.charAnimeCtrl?.normalizedTime ?? 0, info.animeSpeed, actor.animePattern };
            bool enableFK = info.enableFK, enableIK = info.enableIK;
            if (cmd.preservePose != false && enableFK && enableIK && !FKIKAdapter.Available())
                throw Missing("KK_FKIK for preserving simultaneous FK and IK");
            var activeFK = (bool[])info.activeFK.Clone();
            var activeIK = (bool[])info.activeIK.Clone();
            var hands = (int[])info.handPtn.Clone();
            var fk = actor.listBones.Where(b => b.guideObject != null).GroupBy(b => b.boneID)
                .ToDictionary(g => g.Key, g => g.First().guideObject.changeAmount.rot);
            var ik = IKCommandHandler.Targets(actor).ToDictionary(p => p.Key, p =>
                new { p.Value.targetInfo.changeAmount.pos, p.Value.targetInfo.changeAmount.rot });
            var warnings = new List<string>();
            Editing = true;
            CharacterPhysicsService.Forget(actor);
            actor.ChangeChara(path);
            if (!actor.charInfo.loadEnd || actor.charInfo.chaFile.parameter.fullname != card.parameter.fullname)
                throw new CommandException("REPLACE_FAILED", "Studio did not finish loading the requested card.");
            if (cmd.preserveAnimation != false && actor.charAnimeCtrl == null)
                warnings.Add("No native animation controller was available after replacement.");
            if (cmd.preserveAnimation != false && actor.charAnimeCtrl != null)
            {
                if (Info.Instance.dicAnimeLoadInfo.TryGetValue(clip.group, out var categories) &&
                    categories.TryGetValue(clip.category, out var slots) && slots.ContainsKey(clip.no))
                {
                    actor.LoadAnime(clip.group, clip.category, clip.no, clip.time);
                    actor.animeSpeed = clip.animeSpeed;
                    actor.animePattern = clip.animePattern;
                }
                else warnings.Add("No installed native clip matched the previous animation.");
            }
            int restoredFK = 0, restoredIK = 0;
            if (cmd.preservePose != false)
            {
                // Native ChangeChara reinitializes FK, which can disable an active IK solver.
                Array.Copy(activeFK, info.activeFK, activeFK.Length);
                Array.Copy(activeIK, info.activeIK, activeIK.Length);
                if (enableFK && enableIK) FKIKAdapter.Enable(actor);
                else if (enableFK) actor.ActiveKinematicMode(OICharInfo.KinematicMode.FK, true, true);
                else if (enableIK) actor.ActiveKinematicMode(OICharInfo.KinematicMode.IK, true, true);
                if (info.enableFK != enableFK || info.enableIK != enableIK)
                    warnings.Add("Studio could not restore the original FK/IK mode.");
                // ChangeChara rebuilds guides. Match saved Studio IDs, never old Unity references.
                foreach (var bone in actor.listBones)
                    if (bone.guideObject != null && fk.TryGetValue(bone.boneID, out var angles))
                    {
                        bone.guideObject.changeAmount.rot = angles;
                        bone.boneInfo.changeAmount.rot = angles;
                        restoredFK++;
                    }
                foreach (var target in IKCommandHandler.Targets(actor))
                    if (ik.TryGetValue(target.Key, out var old))
                    {
                        target.Value.targetInfo.changeAmount.pos = old.pos;
                        if (target.Value.guideObject.enableRot) target.Value.targetInfo.changeAmount.rot = old.rot;
                        restoredIK++;
                    }
                for (int i = 0; i < hands.Length; i++) actor.ChangeHandAnime(i, hands[i]);
                if (restoredFK < fk.Count || restoredIK < ik.Count) warnings.Add("Some former guides are absent on this card.");
            }
            if (cmd.preserveTransform != false)
            {
                info.changeAmount.pos = pos;
                info.changeAmount.rot = rot;
                info.changeAmount.scale = scale;
            }
            return new { cmd.characterId, path, character = Describe(actor), restoredFK, restoredIK, warnings };
        }
    }
}
