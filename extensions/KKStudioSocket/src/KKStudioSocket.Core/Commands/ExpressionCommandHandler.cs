using System;
using System.Collections.Generic;
using System.Linq;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Newtonsoft.Json;

namespace KKStudioSocket.Commands
{
    public class ExpressionCommandHandler : BaseCommandHandler
    {
        public ExpressionCommandHandler(Action<string> sendCallback) : base(sendCallback) { }

        public void Handle(FaceCommand cmd)
        {
            try
            {
                var command = (cmd.command ?? "").ToLower();
                if (command == "set" && StudioOperationCoordinator.IsBusy)
                {
                    SendError("STUDIO_BUSY", "Studio is busy with " + StudioOperationCoordinator.StateName + ". Retry when it is idle.", new { sceneRevision = StudioOperationCoordinator.SceneRevision });
                    return;
                }

                switch (command)
                {
                    case "get":
                        GetExpression(cmd);
                        break;
                    case "set":
                        SetExpression(cmd);
                        break;
                    default:
                        SendError("INVALID_COMMAND", "Unsupported face command: " + cmd.command);
                        break;
                }
            }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogError("Face command error: " + ex);
                SendError("FACE_OPERATION_FAILED", ex.Message);
            }
        }

        private void GetExpression(FaceCommand cmd)
        {
            var oci = FindCharacter(cmd.objectId, out var errorCode, out var errorMessage);
            if (oci == null)
            {
                SendError(errorCode, errorMessage);
                return;
            }
            if (!EnsureReady(oci, cmd.objectId)) return;

            var cha = oci.charInfo;
            var st = oci.charFileStatus;

            int eyesPtnNum = -1;
            try { eyesPtnNum = cha.GetEyesPtnNum(); } catch { eyesPtnNum = -1; }

            var data = BuildSnapshot(cha, st);
            data["objectId"] = cmd.objectId;
            data["eyesPtnNum"] = eyesPtnNum;
            data["sceneRevision"] = StudioOperationCoordinator.SceneRevision;

            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Expression retrieved",
                data = data
            }));
        }

        private void SetExpression(FaceCommand cmd)
        {
            var oci = FindCharacter(cmd.objectId, out var errorCode, out var errorMessage);
            if (oci == null)
            {
                SendError(errorCode, errorMessage);
                return;
            }
            if (cmd.expectedSceneRevision > 0 && cmd.expectedSceneRevision != StudioOperationCoordinator.SceneRevision)
            {
                SendError("STALE_SCENE_REFERENCE", "The scene has changed since your reference was captured. Refresh the object tree.", new { sceneRevision = StudioOperationCoordinator.SceneRevision });
                return;
            }
            if (!EnsureReady(oci, cmd.objectId)) return;

            var cha = oci.charInfo;
            var st = oci.charFileStatus;
            var applied = new List<string>();
            var warnings = new List<string>();
            var before = new Dictionary<string, object>
            {
                { "eyesPtn", st.eyesPtn },
                { "eyebrowPtn", st.eyebrowPtn },
                { "mouthPtn", st.mouthPtn },
                { "eyesOpenMax", st.eyesOpenMax },
                { "mouthOpenMax", st.mouthOpenMax },
                { "eyebrowOpenMax", st.eyebrowOpenMax },
                { "eyesLookPtn", st.eyesLookPtn },
                { "neckLookPtn", st.neckLookPtn },
                { "tearsLv", (int)st.tearsLv },
                { "tongueState", (int)st.tongueState },
                { "hohoAkaRate", st.hohoAkaRate },
                { "eyesBlink", st.eyesBlink },
                { "eyesYure", st.eyesYure },
                { "hideEyesHighlight", st.hideEyesHighlight }
            };

            if (cmd.eyes.HasValue)
            {
                cha.ChangeEyesPtn(cmd.eyes.Value, false);
                applied.Add("eyesPtn");
            }
            if (cmd.eyebrow.HasValue)
            {
                cha.ChangeEyebrowPtn(cmd.eyebrow.Value, false);
                applied.Add("eyebrowPtn");
            }
            if (cmd.mouth.HasValue)
            {
                cha.ChangeMouthPtn(cmd.mouth.Value, false);
                applied.Add("mouthPtn");
            }
            if (cmd.eyesOpen.HasValue)
            {
                cha.ChangeEyesOpenMax(cmd.eyesOpen.Value);
                applied.Add("eyesOpenMax");
            }
            if (cmd.mouthOpen.HasValue)
            {
                cha.ChangeMouthOpenMax(cmd.mouthOpen.Value);
                applied.Add("mouthOpenMax");
            }
            if (cmd.eyebrowOpen.HasValue)
            {
                cha.ChangeEyebrowOpenMax(cmd.eyebrowOpen.Value);
                applied.Add("eyebrowOpenMax");
            }
            if (cmd.blush.HasValue)
            {
                cha.ChangeHohoAkaRate(cmd.blush.Value);
                applied.Add("hohoAkaRate");
            }
            if (cmd.tears.HasValue)
            {
                var lv = (byte)Math.Max(0, Math.Min(255, cmd.tears.Value));
                oci.SetTearsLv(lv);
                try { cha.tearsLv = lv; } catch (Exception ex) { warnings.Add("tearsLv visual: " + ex.Message); }
                applied.Add("tearsLv");
            }
            if (cmd.tongue.HasValue)
            {
                cha.ChangeTongueState((byte)Math.Max(0, Math.Min(255, cmd.tongue.Value)));
                applied.Add("tongueState");
            }
            if (cmd.blink.HasValue)
            {
                oci.ChangeBlink(cmd.blink.Value);
                applied.Add("eyesBlink");
            }
            if (cmd.eyesLook.HasValue)
            {
                oci.ChangeLookEyesPtn(cmd.eyesLook.Value, false);
                applied.Add("eyesLookPtn");
            }
            if (cmd.neckLook.HasValue)
            {
                oci.ChangeLookNeckPtn(cmd.neckLook.Value);
                applied.Add("neckLookPtn");
            }
            if (cmd.mouthFixed.HasValue)
            {
                cha.ChangeMouthFixed(cmd.mouthFixed.Value);
                applied.Add("mouthFixed");
            }
            if (cmd.eyesYure.HasValue)
            {
                cha.ChangeEyesShaking(cmd.eyesYure.Value);
                applied.Add("eyesYure");
            }
            if (cmd.hideEyesHighlight.HasValue)
            {
                st.hideEyesHighlight = cmd.hideEyesHighlight.Value;
                try { cha.SetForegroundEyesAndEyebrow(); } catch (Exception ex) { warnings.Add("SetForegroundEyesAndEyebrow: " + ex.Message); }
                applied.Add("hideEyesHighlight");
            }

            if (applied.Count == 0)
            {
                SendError("INVALID_ARGUMENTS", "No expression field was provided. Pass at least one of: eyes, eyebrow, mouth, eyesOpen, mouthOpen, eyebrowOpen, blink, eyesLook, neckLook, tears, tongue, blush, mouthFixed, eyesYure, hideEyesHighlight.");
                return;
            }

            var after = BuildSnapshot(cha, oci.charFileStatus);
            var changes = new Dictionary<string, object>();
            foreach (var kv in after)
            {
                object prev;
                if (before.TryGetValue(kv.Key, out prev) && !Equals(prev, kv.Value))
                {
                    changes[kv.Key] = new Dictionary<string, object> { { "from", prev }, { "to", kv.Value } };
                }
            }

            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Expression updated",
                data = new
                {
                    objectId = cmd.objectId,
                    applied = applied,
                    changes = changes,
                    expression = after,
                    warnings = warnings,
                    sceneRevision = StudioOperationCoordinator.SceneRevision
                }
            }));
        }

        private static Dictionary<string, object> BuildSnapshot(ChaControl cha, ChaFileStatus st)
        {
            var snap = new Dictionary<string, object>();
            snap["eyesPtn"] = st.eyesPtn;
            snap["eyebrowPtn"] = st.eyebrowPtn;
            snap["mouthPtn"] = st.mouthPtn;
            snap["eyesOpenMax"] = Round(st.eyesOpenMax);
            snap["mouthOpenMax"] = Round(st.mouthOpenMax);
            snap["eyebrowOpenMax"] = Round(st.eyebrowOpenMax);
            snap["eyesBlink"] = st.eyesBlink;
            snap["eyesYure"] = st.eyesYure;
            snap["eyesLookPtn"] = st.eyesLookPtn;
            snap["neckLookPtn"] = st.neckLookPtn;
            snap["tearsLv"] = (int)st.tearsLv;
            snap["tongueState"] = (int)st.tongueState;
            snap["hohoAkaRate"] = Round(st.hohoAkaRate);
            snap["skinTuyaRate"] = Round(st.skinTuyaRate);
            snap["mouthFixed"] = st.mouthFixed;
            snap["mouthAdjustWidth"] = st.mouthAdjustWidth;
            snap["hideEyesHighlight"] = st.hideEyesHighlight;

            try
            {
                snap["live"] = new Dictionary<string, object>
                {
                    { "eyesPtn", cha.GetEyesPtn() },
                    { "eyebrowPtn", cha.GetEyebrowPtn() },
                    { "mouthPtn", cha.GetMouthPtn() },
                    { "eyesOpenMax", Round(cha.GetEyesOpenMax()) },
                    { "mouthOpenMax", Round(cha.GetMouthOpenMax()) },
                    { "eyebrowOpenMax", Round(cha.GetEyebrowOpenMax()) },
                    { "lookEyesPtn", cha.GetLookEyesPtn() },
                    { "lookNeckPtn", cha.GetLookNeckPtn() }
                };
            }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogWarning("Expression live getters failed: " + ex.Message);
            }

            return snap;
        }

        private static float Round(float v)
        {
            return (float)Math.Round(v, 4);
        }

        private Studio.OCIChar FindCharacter(int objectId, out string errorCode, out string errorMessage)
        {
            errorCode = null;
            errorMessage = null;
            var studio = Studio.Studio.Instance;
            if (studio == null || studio.dicInfo == null)
            {
                errorCode = "STUDIO_NOT_AVAILABLE";
                errorMessage = "Studio is not available.";
                return null;
            }
            var oci = studio.dicInfo.Values.FirstOrDefault(info => info != null && info.objectInfo != null && info.objectInfo.dicKey == objectId) as Studio.OCIChar;
            if (oci == null)
            {
                errorCode = "OBJECT_NOT_FOUND";
                errorMessage = "Character with objectId " + objectId + " was not found.";
                return null;
            }
            return oci;
        }

        private bool EnsureReady(Studio.OCIChar oci, int objectId)
        {
            var cha = oci.charInfo;
            if (cha == null || oci.charFileStatus == null || !cha.loadEnd)
            {
                SendError("CHARACTER_NOT_READY", "Character " + objectId + " is still loading or not accessible yet. Retry shortly.", new { objectId = objectId });
                return false;
            }
            return true;
        }

        private void SendError(string code, string message)
        {
            SendError(code, message, null);
        }

        private void SendError(string code, string message, object data)
        {
            var payload = new Dictionary<string, object>();
            payload["type"] = "error";
            payload["code"] = code;
            payload["message"] = message;
            if (data != null) payload["data"] = data;
            Send(JsonConvert.SerializeObject(payload));
        }
    }
}
