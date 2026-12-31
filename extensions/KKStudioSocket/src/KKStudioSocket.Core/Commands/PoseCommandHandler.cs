using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Newtonsoft.Json;
using UnityEngine;

namespace KKStudioSocket.Commands
{
    public class PoseCommandHandler : BaseCommandHandler
    {
        private const string PoseExtension = ".dat";
        private const string PoseMarker = "【pose】";

        public PoseCommandHandler(Action<string> sendCallback) : base(sendCallback) { }

        public void Handle(PoseCommand cmd)
        {
            try
            {
                var command = (cmd.command ?? "").ToLower();
                if (command != "bones" && command != "list_poses" && StudioOperationCoordinator.IsBusy)
                {
                    SendError("STUDIO_BUSY", "Studio is busy with " + StudioOperationCoordinator.StateName + ". Retry when it is idle.", new { sceneRevision = StudioOperationCoordinator.SceneRevision });
                    return;
                }

                switch (command)
                {
                    case "bones":
                        ListBones(cmd);
                        break;
                    case "rotate":
                        RotateBone(cmd);
                        break;
                    case "reset":
                        ResetPose(cmd);
                        break;
                    case "list_poses":
                        ListPoses(cmd);
                        break;
                    case "save_pose":
                        SavePose(cmd);
                        break;
                    case "load_pose":
                        LoadPose(cmd);
                        break;
                    default:
                        SendError("INVALID_COMMAND", "Unsupported pose command: " + cmd.command);
                        break;
                }
            }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogError("Pose command error: " + ex);
                SendError("POSE_OPERATION_FAILED", ex.Message);
            }
        }

        #region bones

        private void ListBones(PoseCommand cmd)
        {
            var oci = FindCharacter(cmd.objectId, out var errorCode, out var errorMessage);
            if (oci == null)
            {
                SendError(errorCode, errorMessage);
                return;
            }
            if (!EnsureReady(oci, cmd.objectId)) return;

            var info = Studio.Info.Instance;
            var oi = oci.oiCharInfo;
            if (info == null || info.dicBoneInfo == null || oi == null)
            {
                SendError("BONE_DATA_UNAVAILABLE", "Bone metadata is not available in this Studio session.");
                return;
            }

            var search = string.IsNullOrEmpty(cmd.search) ? null : cmd.search;
            var groupFilter = string.IsNullOrEmpty(cmd.group) ? null : cmd.group;
            var targets = GetFkTargets(oci);

            var bones = new List<object>();
            foreach (var kv in info.dicBoneInfo)
            {
                var b = kv.Value;
                if (b == null) continue;
                if (search != null
                    && (b.bone ?? "").IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0
                    && (b.name ?? "").IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;

                FkBoneRef fkTarget = null;
                if (b.bone != null) targets.TryGetValue(b.bone, out fkTarget);
                var groupName = fkTarget != null ? fkTarget.group.ToString() : "Unknown";
                if (groupFilter != null && groupName.IndexOf(groupFilter, StringComparison.OrdinalIgnoreCase) < 0) continue;

                Studio.OIBoneInfo boneObj = null;
                var hasEntry = oi.bones != null && oi.bones.TryGetValue(kv.Key, out boneObj) && boneObj != null;
                var rot = fkTarget != null ? fkTarget.changeAmount.rot : (hasEntry ? boneObj.changeAmount.rot : Vector3.zero);

                bool groupActive = false;
                if (fkTarget != null)
                {
                    try { groupActive = oi.enableFK && oci.IsFKGroup(fkTarget.group); } catch { groupActive = false; }
                }

                bones.Add(new
                {
                    id = kv.Key,
                    bone = b.bone,
                    name = b.name,
                    no = b.no,
                    group = fkTarget != null ? (int)fkTarget.group : -1,
                    groupName = groupName,
                    level = fkTarget != null ? fkTarget.level : b.level,
                    hasEntry = hasEntry,
                    fkTarget = fkTarget != null,
                    fkActive = groupActive,
                    rot = new[] { Round(rot.x), Round(rot.y), Round(rot.z) },
                    overridden = fkTarget != null && (Math.Abs(rot.x) > 0.001f || Math.Abs(rot.y) > 0.001f || Math.Abs(rot.z) > 0.001f)
                });
            }

            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Bones listed",
                data = new
                {
                    objectId = cmd.objectId,
                    fkEnabled = oi.enableFK,
                    sceneRevision = StudioOperationCoordinator.SceneRevision,
                    count = bones.Count,
                    bones = bones
                }
            }));
        }

        #endregion

        #region rotate

        private void RotateBone(PoseCommand cmd)
        {
            var oci = FindCharacter(cmd.objectId, out var errorCode, out var errorMessage);
            if (oci == null)
            {
                SendError(errorCode, errorMessage);
                return;
            }
            if (CheckStaleScene(cmd)) return;
            if (!EnsureReady(oci, cmd.objectId)) return;

            if (cmd.rot == null || cmd.rot.Length != 3)
            {
                SendError("INVALID_ARGUMENTS", "rot must be an array of 3 euler angles [x,y,z] in degrees.");
                return;
            }

            Studio.Info.BoneInfo info;
            int key;
            string error;
            if (!TryResolveBone(cmd.bone, out key, out info, out error))
            {
                SendError("BONE_NOT_FOUND", error);
                return;
            }

            var oi = oci.oiCharInfo;
            if (oi == null || oi.bones == null)
            {
                SendError("BONE_DATA_UNAVAILABLE", "Character bone data is not available.");
                return;
            }

            var targets = GetFkTargets(oci);
            FkBoneRef fkTarget = null;
            if (info.bone == null || !targets.TryGetValue(info.bone, out fkTarget) || fkTarget == null)
            {
                SendError("BONE_NOT_APPLICABLE", "Bone '" + info.bone + "' has no FK target on this character (the bone does not exist on this body).");
                return;
            }

            var group = fkTarget.group;

            if (!oi.enableFK)
            {
                oci.ActiveKinematicMode(Studio.OICharInfo.KinematicMode.FK, true, true);
            }
            oci.ActiveFK(group, true, false);

            var fkAmount = fkTarget.changeAmount;
            var warnings = new List<string>();
            Studio.OIBoneInfo boneObj = null;
            if (!oi.bones.TryGetValue(key, out boneObj) || boneObj == null)
            {
                boneObj = new Studio.OIBoneInfo(key);
                boneObj.group = group;
                boneObj.level = fkTarget.level;
                oi.bones.Add(key, boneObj);
                warnings.Add("The FK bone entry was missing on this character; a new entry was created for scene persistence.");
            }

            var previous = fkAmount.rot;
            var requested = new Vector3(cmd.rot[0], cmd.rot[1], cmd.rot[2]);
            var target = string.Equals(cmd.mode, "add", StringComparison.OrdinalIgnoreCase) ? previous + requested : requested;
            fkAmount.rot = target;
            if (!object.ReferenceEquals(boneObj.changeAmount, fkAmount))
            {
                boneObj.changeAmount.rot = target;
            }

            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Bone rotated",
                data = new
                {
                    objectId = cmd.objectId,
                    bone = new
                    {
                        id = key,
                        bone = info.bone,
                        name = info.name,
                        group = (int)group,
                        groupName = group.ToString()
                    },
                    mode = string.Equals(cmd.mode, "add", StringComparison.OrdinalIgnoreCase) ? "add" : "set",
                    previousRot = new[] { Round(previous.x), Round(previous.y), Round(previous.z) },
                    rot = new[] { Round(target.x), Round(target.y), Round(target.z) },
                    fkEnabled = oi.enableFK,
                    warnings = warnings
                }
            }));
        }

        #endregion

        #region reset

        private void ResetPose(PoseCommand cmd)
        {
            var oci = FindCharacter(cmd.objectId, out var errorCode, out var errorMessage);
            if (oci == null)
            {
                SendError(errorCode, errorMessage);
                return;
            }
            if (CheckStaleScene(cmd)) return;
            if (!EnsureReady(oci, cmd.objectId)) return;

            var oi = oci.oiCharInfo;
            if (oi == null || oi.bones == null)
            {
                SendError("BONE_DATA_UNAVAILABLE", "Character bone data is not available.");
                return;
            }

            var scope = (cmd.scope ?? "all").ToLower();
            var actions = new List<string>();
            var warnings = new List<string>();

            if (scope == "bone")
            {
                Studio.Info.BoneInfo info;
                int key;
                string error;
                if (!TryResolveBone(cmd.bone, out key, out info, out error))
                {
                    SendError("BONE_NOT_FOUND", error);
                    return;
                }
                Studio.OIBoneInfo boneObj = null;
                if (oi.bones.TryGetValue(key, out boneObj) && boneObj != null)
                {
                    boneObj.changeAmount.rot = Vector3.zero;
                    actions.Add("zeroed " + info.bone);
                }
                else
                {
                    warnings.Add("Bone entry was not present; nothing to reset.");
                }
            }
            else if (scope == "group")
            {
                Studio.OIBoneInfo.BoneGroup group;
                if (!TryResolveGroup(cmd.group, out group))
                {
                    SendError("INVALID_GROUP", "Unknown bone group '" + cmd.group + "'. Valid: Body, RightLeg, LeftLeg, RightArm, LeftArm, RightHand, LeftHand, Hair, Neck, Breast, Skirt (or an integer value).");
                    return;
                }
                oci.InitFKBone(group);
                actions.Add("reset rotations for " + group);
                if (cmd.disableFk)
                {
                    oci.ActiveFK(group, false, false);
                    actions.Add("FK disabled for " + group + " (animation controls it again)");
                }
            }
            else
            {
                foreach (Studio.OIBoneInfo.BoneGroup g in Enum.GetValues(typeof(Studio.OIBoneInfo.BoneGroup)))
                {
                    try
                    {
                        oci.InitFKBone(g);
                        oci.ActiveFK(g, false, false);
                    }
                    catch (Exception ex)
                    {
                        warnings.Add(g + ": " + ex.Message);
                    }
                }
                oci.ActiveKinematicMode(Studio.OICharInfo.KinematicMode.FK, false, false);
                actions.Add("all FK rotations reset and FK mode disabled");
            }

            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Pose reset",
                data = new
                {
                    objectId = cmd.objectId,
                    scope = scope,
                    fkEnabled = oi.enableFK,
                    sceneRevision = StudioOperationCoordinator.SceneRevision,
                    actions = actions,
                    warnings = warnings
                }
            }));
        }

        #endregion

        #region poses

        private void ListPoses(PoseCommand cmd)
        {
            var dir = GetPoseDirectory();
            var dirInfo = new DirectoryInfo(dir);
            var files = dirInfo.GetFiles("*" + PoseExtension).Concat(dirInfo.GetFiles("*.png"))
                .OrderByDescending(f => f.LastWriteTimeUtc).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            IEnumerable<FileInfo> filtered = files;
            if (!string.IsNullOrEmpty(cmd.search))
            {
                var needle = cmd.search;
                filtered = filtered.Where(f => f.Name.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0);
            }

            var all = filtered.ToList();
            var offset = Math.Max(0, cmd.offset);
            var limit = cmd.limit <= 0 ? 50 : Math.Min(cmd.limit, 200);
            var page = all.Skip(offset).Take(limit).ToList();

            var poses = page.Select(f =>
            {
                string poseName = null;
                try { poseName = Studio.PauseCtrl.LoadName(f.FullName); } catch { poseName = null; }
                return (object)new
                {
                    fileName = f.Name,
                    name = poseName,
                    sizeBytes = f.Length,
                    modifiedUtc = f.LastWriteTimeUtc.ToString("yyyy-MM-ddTHH:mm:ssZ")
                };
            }).ToList();

            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Poses listed",
                data = new
                {
                    total = all.Count,
                    offset = offset,
                    limit = limit,
                    hasMore = offset + page.Count < all.Count,
                    poses = poses
                }
            }));
        }

        private void SavePose(PoseCommand cmd)
        {
            var oci = FindCharacter(cmd.objectId, out var errorCode, out var errorMessage);
            if (oci == null)
            {
                SendError(errorCode, errorMessage);
                return;
            }
            if (CheckStaleScene(cmd)) return;
            if (!EnsureReady(oci, cmd.objectId)) return;

            var name = (cmd.name ?? "").Trim();
            if (name.Length == 0)
            {
                name = "pose " + DateTime.Now.ToString("yyyy-MM-dd HHmmss");
            }
            if (name.Length > 80)
            {
                SendError("INVALID_ARGUMENTS", "Pose name is too long (max 80 characters).");
                return;
            }

            var dir = GetPoseDirectory();
            var before = new HashSet<string>(Directory.GetFiles(dir).Select(Path.GetFileName), StringComparer.OrdinalIgnoreCase);
            string[] added;
            try
            {
                Studio.PauseCtrl.Save(oci, name);
                added = Directory.GetFiles(dir).Select(Path.GetFileName).Where(f => !before.Contains(f)).ToArray();
            }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogError("Pose save failed: " + ex);
                SendError("POSE_SAVE_FAILED", ex.Message);
                return;
            }

            if (added.Length == 0)
            {
                SendError("POSE_SAVE_FAILED", "PauseCtrl.Save did not create a pose file.");
                return;
            }

            var fileName = added.OrderByDescending(f => File.GetLastWriteTimeUtc(Path.Combine(dir, f))).First();
            var fi = new FileInfo(Path.Combine(dir, fileName));
            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Pose saved",
                data = new
                {
                    objectId = cmd.objectId,
                    name = name,
                    fileName = fi.Name,
                    sizeBytes = fi.Length,
                    modifiedUtc = fi.LastWriteTimeUtc.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                    fkEnabled = oci.oiCharInfo != null && oci.oiCharInfo.enableFK
                }
            }));
        }

        private void LoadPose(PoseCommand cmd)
        {
            var oci = FindCharacter(cmd.objectId, out var errorCode, out var errorMessage);
            if (oci == null)
            {
                SendError(errorCode, errorMessage);
                return;
            }
            if (CheckStaleScene(cmd)) return;
            if (!EnsureReady(oci, cmd.objectId)) return;

            string fullPath, error;
            if (!TryResolvePosePath(cmd.fileName, out fullPath, out error))
            {
                SendError("INVALID_FILE_NAME", error);
                return;
            }
            if (!File.Exists(fullPath))
            {
                SendError("FILE_NOT_FOUND", "Pose file '" + Path.GetFileName(fullPath) + "' was not found in studio/pose.");
                return;
            }

            // PauseCtrl.Load itself validates the file (and HF Patch's KK_PoseTools hooks it to
            // support PNG pose files). CheckIdentifyingCode is only used for diagnostics because
            // KK_PoseTools' patch for it does not match this game build's signature.
            bool ok;
            try
            {
                ok = Studio.PauseCtrl.Load(oci, fullPath);
            }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogError("Pose load failed: " + ex);
                SendError("POSE_LOAD_FAILED", ex.Message);
                return;
            }
            if (!ok)
            {
                bool compatible = false;
                try { compatible = Studio.PauseCtrl.CheckIdentifyingCode(fullPath, oci.sex); } catch { compatible = false; }
                if (!compatible)
                {
                    SendError("POSE_SEX_MISMATCH", "This pose file could not be applied: it is not a valid Studio pose for this character's body sex.", new { sex = oci.sex });
                }
                else
                {
                    SendError("POSE_LOAD_FAILED", "PauseCtrl.Load returned false.");
                }
                return;
            }

            string poseName = null;
            try { poseName = Studio.PauseCtrl.LoadName(fullPath); } catch { poseName = null; }

            var oi = oci.oiCharInfo;
            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Pose loaded",
                data = new
                {
                    objectId = cmd.objectId,
                    fileName = Path.GetFileName(fullPath),
                    name = poseName,
                    fkEnabled = oi != null && oi.enableFK,
                    sceneRevision = StudioOperationCoordinator.SceneRevision
                }
            }));
        }

        #endregion

        #region helpers

        internal class FkBoneRef
        {
            public Transform transform;
            public Studio.ChangeAmount changeAmount;
            public Studio.OIBoneInfo.BoneGroup group;
            public int level;
            public object target;
        }

        private static System.Reflection.FieldInfo _fkListField;
        private static bool _fkListFieldResolved;

        internal static Dictionary<string, FkBoneRef> GetFkTargets(Studio.OCIChar oci)
        {
            var map = new Dictionary<string, FkBoneRef>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (oci.fkCtrl == null) return map;
                if (!_fkListFieldResolved)
                {
                    _fkListFieldResolved = true;
                    _fkListField = typeof(Studio.FKCtrl).GetField("listBones", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                }
                var list = _fkListField != null ? _fkListField.GetValue(oci.fkCtrl) as System.Collections.IList : null;
                if (list == null) return map;

                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                foreach (var item in list)
                {
                    if (item == null) continue;
                    var t = item.GetType();
                    var trProp = t.GetProperty("transform", flags);
                    var tr = (trProp != null ? trProp.GetValue(item, null) : null) as Transform;
                    if (tr == null) continue;

                    var refInfo = new FkBoneRef();
                    refInfo.target = item;
                    refInfo.transform = tr;

                    var caField = t.GetField("changeAmount", flags);
                    refInfo.changeAmount = caField != null ? caField.GetValue(item) as Studio.ChangeAmount : null;

                    var grpProp = t.GetProperty("group", flags);
                    if (grpProp != null)
                    {
                        var g = grpProp.GetValue(item, null);
                        if (g is Studio.OIBoneInfo.BoneGroup) refInfo.group = (Studio.OIBoneInfo.BoneGroup)g;
                    }

                    var lvlProp = t.GetProperty("level", flags);
                    if (lvlProp != null)
                    {
                        var lv = lvlProp.GetValue(item, null);
                        if (lv is int) refInfo.level = (int)lv;
                    }

                    map[tr.name] = refInfo;
                }
            }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogWarning("GetFkTargets failed: " + ex.Message);
            }
            return map;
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
            var oci = studio.dicInfo.Values.FirstOrDefault(info => info != null && info.objectInfo != null && info.objectInfo.dicKey == objectId);
            var ch = oci as Studio.OCIChar;
            if (ch == null)
            {
                errorCode = "OBJECT_NOT_FOUND";
                errorMessage = "Character with objectId " + objectId + " was not found.";
                return null;
            }
            return ch;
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

        private bool CheckStaleScene(PoseCommand cmd)
        {
            if (cmd.expectedSceneRevision > 0 && cmd.expectedSceneRevision != StudioOperationCoordinator.SceneRevision)
            {
                SendError("STALE_SCENE_REFERENCE", "The scene has changed since your reference was captured. Refresh the object tree.", new { sceneRevision = StudioOperationCoordinator.SceneRevision });
                return true;
            }
            return false;
        }

        private static bool TryResolveBone(string query, out int key, out Studio.Info.BoneInfo info, out string error)
        {
            key = -1;
            info = null;
            error = null;

            if (string.IsNullOrEmpty(query))
            {
                error = "bone is required: pass a numeric bone id or a bone name (see pose 'bones').";
                return false;
            }

            var q = query.Trim();
            var dict = Studio.Info.Instance != null ? Studio.Info.Instance.dicBoneInfo : null;
            if (dict == null)
            {
                error = "Bone metadata is not available.";
                return false;
            }

            int numeric;
            if (int.TryParse(q, out numeric) && dict.TryGetValue(numeric, out info))
            {
                key = numeric;
                return true;
            }

            var matches = dict.Where(kv => kv.Value != null
                && (string.Equals(kv.Value.bone, q, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(kv.Value.name, q, StringComparison.OrdinalIgnoreCase))).ToList();

            if (matches.Count == 1)
            {
                key = matches[0].Key;
                info = matches[0].Value;
                return true;
            }
            if (matches.Count > 1)
            {
                error = "Bone name '" + q + "' matches " + matches.Count + " bones (" + string.Join(", ", matches.Take(8).Select(m => m.Key + ":" + m.Value.bone).ToArray()) + "). Pass the numeric id instead.";
                return false;
            }

            var partial = dict.Where(kv => kv.Value != null
                && (kv.Value.bone ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).Take(8).ToList();
            error = "Bone '" + q + "' was not found."
                + (partial.Count > 0 ? " Suggestions: " + string.Join(", ", partial.Select(p => p.Key + ":" + p.Value.bone).ToArray()) : "");
            return false;
        }

        private static bool TryResolveGroup(string name, out Studio.OIBoneInfo.BoneGroup group)
        {
            group = default(Studio.OIBoneInfo.BoneGroup);
            if (string.IsNullOrEmpty(name)) return false;
            int numeric;
            if (int.TryParse(name.Trim(), out numeric))
            {
                group = (Studio.OIBoneInfo.BoneGroup)numeric;
                return Enum.IsDefined(typeof(Studio.OIBoneInfo.BoneGroup), group);
            }
            try
            {
                group = (Studio.OIBoneInfo.BoneGroup)Enum.Parse(typeof(Studio.OIBoneInfo.BoneGroup), name.Trim(), true);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static float Round(float v)
        {
            return (float)Math.Round(v, 3);
        }

        internal static string GetPoseDirectory()
        {
            var dir = UserData.Create("studio/pose");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return Path.GetFullPath(dir);
        }

        private static bool TryResolvePosePath(string fileName, out string fullPath, out string error)
        {
            fullPath = null;
            error = null;
            var name = (fileName ?? "").Trim();
            if (name.Length == 0)
            {
                error = "fileName is required.";
                return false;
            }
            if (name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0 || name.IndexOf(':') >= 0)
            {
                error = "fileName must be a simple name without path separators or ':'.";
                return false;
            }
            foreach (var ch in name)
            {
                if (char.IsControl(ch) || "<>\"|?*".IndexOf(ch) >= 0)
                {
                    error = "fileName contains invalid characters.";
                    return false;
                }
            }
            if (name.StartsWith("."))
            {
                error = "Hidden or relative names are not allowed.";
                return false;
            }

            var ext = Path.GetExtension(name);
            if (!string.IsNullOrEmpty(ext) && !string.Equals(ext, PoseExtension, StringComparison.OrdinalIgnoreCase) && !string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase))
            {
                error = "Only Studio pose files (.dat or .png) are supported.";
                return false;
            }

            var dir = GetPoseDirectory();
            string candidate;
            if (!string.IsNullOrEmpty(ext))
            {
                candidate = Path.GetFullPath(Path.Combine(dir, name));
            }
            else
            {
                var datPath = Path.GetFullPath(Path.Combine(dir, name + PoseExtension));
                var pngPath = Path.GetFullPath(Path.Combine(dir, name + ".png"));
                candidate = File.Exists(datPath) ? datPath : (File.Exists(pngPath) ? pngPath : datPath);
            }

            var parent = Path.GetDirectoryName(candidate);
            if (parent == null || !string.Equals(parent.TrimEnd('\\', '/'), dir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            {
                error = "Resolved path escapes the studio/pose directory.";
                return false;
            }
            fullPath = candidate;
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

        #endregion
    }
}
