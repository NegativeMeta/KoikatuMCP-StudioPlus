using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Newtonsoft.Json;
using UnityEngine;

namespace KKStudioSocket.Commands
{
    public class SceneCommandHandler : BaseCommandHandler
    {
        private static readonly byte[] SceneMarker = Encoding.UTF8.GetBytes("【KStudio】");

        private static readonly string[] ReservedNames =
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        };

        private const string BackupPrefix = "mcp_recovery_";
        private const string TempPrefix = ".mcp_tmp_";
        private const int LoadTimeoutSeconds = 170;

        public SceneCommandHandler(Action<string> sendCallback) : base(sendCallback) { }

        public void Handle(SceneCommand cmd)
        {
            try
            {
                switch ((cmd.command ?? "").ToLower())
                {
                    case "list":
                        ListScenes(cmd);
                        break;
                    case "save":
                        SaveScene(cmd);
                        break;
                    case "load":
                        LoadScene(cmd);
                        break;
                    case "new":
                        NewScene(cmd);
                        break;
                    default:
                        SendError("INVALID_COMMAND", "Unsupported scene command: " + cmd.command);
                        break;
                }
            }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogError("Scene command error: " + ex);
                StudioOperationCoordinator.End();
                SendError("SCENE_OPERATION_FAILED", ex.Message);
            }
        }

        #region list

        private void ListScenes(SceneCommand cmd)
        {
            var dir = GetSceneDirectory();
            IEnumerable<FileInfo> filtered = new DirectoryInfo(dir).GetFiles("*.png")
                .Where(f => !f.Name.StartsWith(TempPrefix, StringComparison.OrdinalIgnoreCase));

            if (!cmd.includeBackups)
            {
                filtered = filtered.Where(f => !f.Name.StartsWith(BackupPrefix, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrEmpty(cmd.search))
            {
                var needle = cmd.search;
                filtered = filtered.Where(f => f.Name.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0);
            }

            switch ((cmd.order ?? "modified_desc").ToLower())
            {
                case "modified_asc":
                    filtered = filtered.OrderBy(f => f.LastWriteTimeUtc);
                    break;
                case "name_asc":
                    filtered = filtered.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase);
                    break;
                default:
                    filtered = filtered.OrderByDescending(f => f.LastWriteTimeUtc).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase);
                    break;
            }

            var all = filtered.ToList();
            var offset = Math.Max(0, cmd.offset);
            var limit = cmd.limit <= 0 ? 50 : Math.Min(cmd.limit, 200);
            var page = all.Skip(offset).Take(limit).ToList();

            var scenes = page.Select(f => new
            {
                fileName = f.Name,
                sizeBytes = f.Length,
                modifiedUtc = f.LastWriteTimeUtc.ToString("yyyy-MM-ddTHH:mm:ssZ")
            }).ToList();

            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Scenes listed",
                data = new
                {
                    total = all.Count,
                    offset = offset,
                    limit = limit,
                    hasMore = offset + page.Count < all.Count,
                    includeBackups = cmd.includeBackups,
                    scenes = scenes
                }
            }));
        }

        #endregion

        #region save

        private bool _prepared;

        private void SaveScene(SceneCommand cmd)
        {
            var studio = Studio.Studio.Instance;
            if (studio == null || studio.sceneInfo == null)
            {
                SendError("STUDIO_NOT_AVAILABLE", "Studio is not available.");
                return;
            }

            string name, fullPath, errorCode, error;
            if (!TryResolveScenePath(cmd.fileName, true, out name, out fullPath, out errorCode, out error))
            {
                SendError(errorCode, error);
                return;
            }

            if (cmd.expectedSceneRevision > 0 && cmd.expectedSceneRevision != StudioOperationCoordinator.SceneRevision)
            {
                SendStaleScene();
                return;
            }

            var exists = File.Exists(fullPath);
            if (exists && !cmd.overwrite)
            {
                SendError("FILE_EXISTS", "The destination scene already exists. Pass overwrite=true to replace it.", new { fileName = name });
                return;
            }

            var policy = cmd.animationPolicy ?? "reject";
            if (policy == "reject")
            {
                if (!CheckAnimationControl(cmd, "saving")) return;
            }
            else if (!_prepared)
            {
                // Re-enter through Handle to repeat all file/revision checks after deferred restores.
                cmd.fileName = name;
                AnimationSessionService.Prepare(cmd, () => { _prepared = true; Handle(cmd); }, Send);
                return;
            }
            else
            {
                var state = AnimationControlGuard.Query();
                if (state.Error != null || state.Snapshots != 0 || state.MmddPlaying ||
                    (policy == "commit_builtin" && state.EnabledControllers != 0))
                {
                    SendError("ANIMATION_CONTROL_ACTIVE", "Animation control remains active or unknown after preparation.", state.Report());
                    return;
                }
            }

            if (!StudioOperationCoordinator.TryBegin(StudioOperationState.Saving))
            {
                SendBusy();
                return;
            }

            var dir = GetSceneDirectory();
            var tmp = Path.Combine(dir, TempPrefix + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                SaveCurrentScene(studio, tmp, policy != "reject");
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                StudioOperationCoordinator.End();
                KKStudioSocketPlugin.Logger.LogError("Scene save failed: " + ex);
                SendError("SCENE_SAVE_FAILED", ex.Message);
                return;
            }

            string validationCode, validationMessage;
            if (!TryValidateSceneFile(tmp, out validationCode, out validationMessage))
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                StudioOperationCoordinator.End();
                SendError("SCENE_SAVE_FAILED", "The scene written by Studio failed sanity checks: " + validationMessage);
                return;
            }

            try
            {
                if (exists)
                {
                    File.Copy(tmp, fullPath, true);
                }
                else
                {
                    File.Move(tmp, fullPath);
                }
            }
            catch (Exception ex)
            {
                StudioOperationCoordinator.End();
                SendError("SCENE_SAVE_FAILED", "Could not publish the scene file: " + ex.Message);
                return;
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }

            StudioOperationCoordinator.End();

            var fi = new FileInfo(fullPath);
            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Scene saved",
                data = new
                {
                    fileName = fi.Name,
                    sizeBytes = fi.Length,
                    modifiedUtc = fi.LastWriteTimeUtc.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                    animationPolicy = policy,
                    ignoredAnimationControl = policy == "reject" && cmd.ignoreAnimationControl,
                    overwritten = exists,
                    objectCount = studio.dicObjectCtrl != null ? studio.dicObjectCtrl.Count : 0,
                    sceneRevision = StudioOperationCoordinator.SceneRevision
                }
            }));
        }

        #endregion

        #region load

        internal void Import(SceneCommand cmd) => LoadScene(cmd, true);

        private void LoadScene(SceneCommand cmd, bool import = false)
        {
            if (!import && !cmd.confirmReplace)
            {
                SendError("CONFIRMATION_REQUIRED", "load_scene replaces the current Studio scene. Ask the user for confirmation and pass confirmReplace=true.");
                return;
            }

            var studio = Studio.Studio.Instance;
            if (studio == null || studio.sceneInfo == null)
            {
                SendError("STUDIO_NOT_AVAILABLE", "Studio is not available.");
                return;
            }

            string name, fullPath, errorCode, error;
            if (!TryResolveScenePath(cmd.fileName, false, out name, out fullPath, out errorCode, out error))
            {
                SendError(errorCode, error);
                return;
            }

            if (cmd.expectedSceneRevision > 0 && cmd.expectedSceneRevision != StudioOperationCoordinator.SceneRevision)
            {
                SendStaleScene();
                return;
            }

            string validationCode, validationMessage;
            if (!TryValidateSceneFile(fullPath, out validationCode, out validationMessage))
            {
                SendError(validationCode, validationMessage, new { fileName = name });
                return;
            }

            if (!CheckAnimationControl(cmd, import ? "importing into" : "replacing")) return;

            if (!StudioOperationCoordinator.TryBegin(StudioOperationState.Loading))
            {
                SendBusy();
                return;
            }

            string backupFile = null;
            if (cmd.backupCurrent)
            {
                try
                {
                    var backupPath = CreateBackupPath();
                    SaveCurrentScene(studio, backupPath);
                    backupFile = Path.GetFileName(backupPath);
                }
                catch (Exception ex)
                {
                    StudioOperationCoordinator.End();
                    KKStudioSocketPlugin.Logger.LogError("Recovery backup failed: " + ex);
                    SendError("BACKUP_FAILED", "Could not write a recovery backup before loading the scene; the load was aborted: " + ex.Message);
                    return;
                }
            }

            if (import)
            {
                string failure = null;
                int[] added;
                try
                {
                    var previous = new HashSet<int>(studio.dicObjectCtrl.Keys);
                    try
                    {
                        if (!studio.ImportScene(fullPath)) failure = "Studio rejected the import.";
                    }
                    catch (Exception ex) { failure = ex.Message; }
                    // Even a failed native import may have created objects.
                    StudioOperationCoordinator.BumpSceneRevision();
                    added = studio.dicObjectCtrl.Keys.Where(id => !previous.Contains(id)).ToArray();
                }
                finally { StudioOperationCoordinator.End(); }
                if (failure != null)
                    SendError("IMPORT_FAILED", failure, new { backupFile, added });
                else
                    SendResult(new { fileName = name, backupFile, added, refreshTree = true });
                return;
            }

            var plugin = KKStudioSocketPlugin.Instance;
            if (plugin == null)
            {
                StudioOperationCoordinator.End();
                SendError("STUDIO_NOT_AVAILABLE", "Plugin instance is not available.");
                return;
            }

            KKStudioSocketPlugin.Logger.LogInfo("Loading scene '" + name + "' (backup=" + (backupFile ?? "none") + ")");
            plugin.StartCoroutine(LoadSceneRoutine(studio, fullPath, name, backupFile, new Action<string>(Send)));
        }

        private IEnumerator LoadSceneRoutine(Studio.Studio studio, string fullPath, string fileName, string backupFile, Action<string> send)
        {
            var start = Time.realtimeSinceStartup;
            Exception error = null;
            IEnumerator inner = null;
            try
            {
                inner = studio.LoadSceneCoroutine(fullPath);
            }
            catch (Exception ex)
            {
                error = ex;
            }

            if (error == null)
            {
                if (inner == null)
                {
                    error = new InvalidOperationException("LoadSceneCoroutine returned null.");
                }
                else
                {
                    while (true)
                    {
                        bool hasNext = false;
                        try
                        {
                            hasNext = inner.MoveNext();
                        }
                        catch (Exception ex)
                        {
                            error = ex;
                            break;
                        }

                        if (!hasNext) break;

                        if (Time.realtimeSinceStartup - start > LoadTimeoutSeconds)
                        {
                            error = new TimeoutException("Scene load exceeded " + LoadTimeoutSeconds + " seconds.");
                            break;
                        }

                        yield return inner.Current;
                    }
                }
            }

            // let Studio finish creating objects before reporting
            yield return null;
            yield return null;

            var elapsedMs = (int)((Time.realtimeSinceStartup - start) * 1000f);

            if (error != null)
            {
                KKStudioSocketPlugin.Logger.LogError("Scene load failed: " + error);
                StudioOperationCoordinator.End();
                var errorData = new Dictionary<string, object>();
                errorData["fileName"] = fileName;
                if (backupFile != null) errorData["backupFile"] = backupFile;
                errorData["elapsedMs"] = elapsedMs;
                errorData["sceneRevision"] = StudioOperationCoordinator.SceneRevision;
                SafeSend(send, ErrorJson("LOAD_FAILED", "Scene load failed: " + error.Message, errorData));
                yield break;
            }

            var revision = StudioOperationCoordinator.BumpSceneRevision();
            var objectCount = studio.dicObjectCtrl != null ? studio.dicObjectCtrl.Count : 0;
            var characterCount = CountCharacters(studio);
            var warnings = new List<string>();
            if (studio.sceneInfo == null) warnings.Add("sceneInfo is null after loading.");
            if (objectCount == 0) warnings.Add("The scene was loaded but no objects were created. Check the Studio log for errors or missing mods.");

            StudioOperationCoordinator.End();

            SafeSend(send, JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Scene loaded",
                data = new
                {
                    fileName = fileName,
                    backupFile = backupFile,
                    objectCount = objectCount,
                    characterCount = characterCount,
                    sceneRevision = revision,
                    refreshTree = true,
                    elapsedMs = elapsedMs,
                    warnings = warnings
                }
            }));
        }

        #endregion

        #region new

        private void NewScene(SceneCommand cmd)
        {
            if (!cmd.confirmReplace)
            {
                SendError("CONFIRMATION_REQUIRED", "new_scene discards the current Studio scene. Ask the user for confirmation and pass confirmReplace=true.");
                return;
            }

            var studio = Studio.Studio.Instance;
            if (studio == null)
            {
                SendError("STUDIO_NOT_AVAILABLE", "Studio is not available.");
                return;
            }

            if (cmd.expectedSceneRevision > 0 && cmd.expectedSceneRevision != StudioOperationCoordinator.SceneRevision)
            {
                SendStaleScene();
                return;
            }

            if (!CheckAnimationControl(cmd, "replacing")) return;

            if (!StudioOperationCoordinator.TryBegin(StudioOperationState.Clearing))
            {
                SendBusy();
                return;
            }

            string backupFile = null;
            if (cmd.backupCurrent)
            {
                try
                {
                    var backupPath = CreateBackupPath();
                    SaveCurrentScene(studio, backupPath);
                    backupFile = Path.GetFileName(backupPath);
                }
                catch (Exception ex)
                {
                    StudioOperationCoordinator.End();
                    KKStudioSocketPlugin.Logger.LogError("Recovery backup failed: " + ex);
                    SendError("BACKUP_FAILED", "Could not write a recovery backup before clearing the scene; the operation was aborted: " + ex.Message);
                    return;
                }
            }

            try
            {
                studio.InitScene(false);
            }
            catch (Exception ex)
            {
                StudioOperationCoordinator.End();
                KKStudioSocketPlugin.Logger.LogError("InitScene failed: " + ex);
                SendError("SCENE_CLEAR_FAILED", ex.Message, new Dictionary<string, object> { { "backupFile", backupFile } });
                return;
            }

            var revision = StudioOperationCoordinator.BumpSceneRevision();
            var objectCount = studio.dicObjectCtrl != null ? studio.dicObjectCtrl.Count : 0;
            StudioOperationCoordinator.End();

            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "New scene initialized",
                data = new
                {
                    backupFile = backupFile,
                    objectCount = objectCount,
                    characterCount = CountCharacters(studio),
                    sceneRevision = revision,
                    refreshTree = true
                }
            }));
        }

        #endregion

        #region helpers

        /// <summary>
        /// Refuses destructive scene work while VNGE holds an animation-control snapshot or MMDD
        /// motion controllers are enabled: the scene would otherwise store a half-released state.
        /// </summary>
        private bool CheckAnimationControl(SceneCommand cmd, string action)
        {
            if (cmd.ignoreAnimationControl) return true;

            var state = AnimationControlGuard.Query();
            if (!state.IsActive)
            {
                if (state.Error != null)
                    KKStudioSocketPlugin.Logger.LogWarning("Animation guard unknown during " + action + ": " + state.Error);
                return true;
            }

            var ids = state.CharacterIds.Count > 0
                ? " Acquire/restore character_animation_control for characterIds " + string.Join(",", state.CharacterIds.Select(i => i.ToString()).ToArray()) + "."
                : "";
            SendError("ANIMATION_CONTROL_ACTIVE",
                "Commit or restore character animation control before " + action + " the scene." + ids + " (or pass ignoreAnimationControl=true to proceed anyway).",
                new
                {
                    snapshots = state.Snapshots,
                    pendingLoads = state.PendingLoads,
                    enabledMotionControllers = state.EnabledControllers,
                    mmddPlaying = state.MmddPlaying,
                    characterIds = state.CharacterIds,
                    vngeReady = state.VngeReady
                });
            return false;
        }

        private void SendStaleScene()
        {
            SendError("STALE_SCENE_REFERENCE", "The scene has changed since your reference was captured. Refresh the object tree.", new { sceneRevision = StudioOperationCoordinator.SceneRevision });
        }

        private void SendBusy()
        {
            SendError("STUDIO_BUSY", "Studio is busy with " + StudioOperationCoordinator.StateName + ". Retry when it is idle.", new { sceneRevision = StudioOperationCoordinator.SceneRevision });
        }

        private static void SaveCurrentScene(Studio.Studio studio, string targetPath, bool strictAnimation = false)
        {
            if (studio.dicObjectCtrl != null)
            {
                foreach (var pair in studio.dicObjectCtrl)
                {
                    try
                    {
                        if (pair.Value != null) pair.Value.OnSavePreprocessing();
                    }
                    catch (Exception ex)
                    {
                        if (strictAnimation && pair.Value is Studio.OCIChar) throw;
                        KKStudioSocketPlugin.Logger.LogWarning("OnSavePreprocessing failed for object " + pair.Key + ": " + ex.Message);
                    }
                }
            }

            if (studio.cameraCtrl != null)
            {
                studio.sceneInfo.cameraSaveData = studio.cameraCtrl.Export();
            }

            var ok = studio.sceneInfo.Save(targetPath);
            if (!ok || !File.Exists(targetPath) || new FileInfo(targetPath).Length == 0)
            {
                throw new InvalidOperationException("SceneInfo.Save returned false or produced no file.");
            }
        }

        private static string CreateBackupPath()
        {
            var dir = GetSceneDirectory();
            var baseName = BackupPrefix + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            var candidate = Path.Combine(dir, baseName + ".png");
            var i = 1;
            while (File.Exists(candidate))
            {
                candidate = Path.Combine(dir, baseName + "_" + i.ToString() + ".png");
                i++;
            }
            return candidate;
        }

        private static int CountCharacters(Studio.Studio studio)
        {
            if (studio.dicInfo == null) return 0;
            return studio.dicInfo.Values.Count(info => info is Studio.OCIChar);
        }

        private static string GetSceneDirectory()
        {
            var dir = UserData.Create("studio/scene");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return Path.GetFullPath(dir);
        }

        internal static bool TryResolveScenePath(string requested, bool forSave, out string normalizedName, out string fullPath, out string errorCode, out string error)
        {
            normalizedName = null;
            fullPath = null;
            errorCode = null;
            error = null;

            string name;
            if (requested == null || requested.Trim().Length == 0)
            {
                if (!forSave)
                {
                    errorCode = "INVALID_FILE_NAME";
                    error = "fileName is required.";
                    return false;
                }
                name = "mcp_" + DateTime.Now.ToString("yyyy_MMdd_HHmm_ss_fff") + ".png";
            }
            else
            {
                name = requested.Trim();
            }

            if (name.Length > 120)
            {
                errorCode = "INVALID_FILE_NAME";
                error = "File name is too long (max 120 characters).";
                return false;
            }

            if (name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0 || name.IndexOf(':') >= 0)
            {
                errorCode = "INVALID_FILE_NAME";
                error = "File name must be a simple name without path separators or ':'.";
                return false;
            }

            foreach (var ch in name)
            {
                if (char.IsControl(ch) || "<>\"|?*".IndexOf(ch) >= 0)
                {
                    errorCode = "INVALID_FILE_NAME";
                    error = "File name contains invalid characters.";
                    return false;
                }
            }

            if (name.EndsWith(".") || name.EndsWith(" "))
            {
                errorCode = "INVALID_FILE_NAME";
                error = "File name must not end with a dot or space.";
                return false;
            }

            if (name == "." || name == ".." || name.StartsWith("."))
            {
                errorCode = "INVALID_FILE_NAME";
                error = "Hidden or relative names are not allowed.";
                return false;
            }

            var ext = Path.GetExtension(name);
            if (string.IsNullOrEmpty(ext))
            {
                name += ".png";
            }
            else if (!string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase))
            {
                errorCode = "INVALID_FILE_NAME";
                error = "Only .png scene files are supported.";
                return false;
            }

            var stem = Path.GetFileNameWithoutExtension(name);
            if (stem.Length == 0)
            {
                errorCode = "INVALID_FILE_NAME";
                error = "File name is empty.";
                return false;
            }

            if (ReservedNames.Any(r => string.Equals(r, stem, StringComparison.OrdinalIgnoreCase)))
            {
                errorCode = "INVALID_FILE_NAME";
                error = "File name is a reserved Windows device name.";
                return false;
            }

            var dir = GetSceneDirectory();
            var candidate = Path.GetFullPath(Path.Combine(dir, name));
            var parent = Path.GetDirectoryName(candidate);
            if (parent == null || !string.Equals(parent.TrimEnd('\\', '/'), dir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            {
                errorCode = "INVALID_FILE_NAME";
                error = "Resolved path escapes the studio/scene directory.";
                return false;
            }

            if (File.Exists(candidate))
            {
                try
                {
                    var attrs = File.GetAttributes(candidate);
                    if ((attrs & FileAttributes.ReparsePoint) != 0)
                    {
                        errorCode = "INVALID_SCENE_FILE";
                        error = "Destination is a reparse point and is not allowed.";
                        return false;
                    }
                }
                catch (Exception ex)
                {
                    errorCode = "INVALID_SCENE_FILE";
                    error = "Could not inspect the scene file: " + ex.Message;
                    return false;
                }
            }
            else if (!forSave)
            {
                errorCode = "FILE_NOT_FOUND";
                error = "Scene '" + name + "' was not found in studio/scene.";
                return false;
            }

            normalizedName = name;
            fullPath = candidate;
            return true;
        }

        /// <summary>
        /// Structural validation before loading: PNG signature, complete chunk chain up to IEND,
        /// appended Studio payload containing the 【KStudio】 marker.
        /// </summary>
        internal static bool TryValidateSceneFile(string path, out string code, out string message)
        {
            code = null;
            message = null;
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists)
                {
                    code = "FILE_NOT_FOUND";
                    message = "Scene file does not exist.";
                    return false;
                }
                if ((fi.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    code = "INVALID_SCENE_FILE";
                    message = "Reparse points are not allowed.";
                    return false;
                }
                if (fi.Length < 64)
                {
                    code = "INVALID_SCENE_FILE";
                    message = "Scene file is too small to be a valid Studio scene.";
                    return false;
                }

                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    var header = new byte[8];
                    if (!ReadExact(fs, header, 8) || header[0] != 0x89 || header[1] != 0x50 || header[2] != 0x4E || header[3] != 0x47 ||
                        header[4] != 0x0D || header[5] != 0x0A || header[6] != 0x1A || header[7] != 0x0A)
                    {
                        code = "INVALID_SCENE_FILE";
                        message = "File is not a PNG.";
                        return false;
                    }

                    bool sawIEND = false, sawIDAT = false;
                    while (true)
                    {
                        var lenBuf = new byte[4];
                        if (!ReadExact(fs, lenBuf, 4)) break;
                        long length = ((long)lenBuf[0] << 24) | ((long)lenBuf[1] << 16) | ((long)lenBuf[2] << 8) | lenBuf[3];
                        var typeBuf = new byte[4];
                        if (!ReadExact(fs, typeBuf, 4))
                        {
                            code = "INVALID_SCENE_FILE";
                            message = "PNG is truncated (missing chunk type).";
                            return false;
                        }
                        var type = Encoding.ASCII.GetString(typeBuf);
                        if (length < 0 || fs.Position + length + 4 > fs.Length)
                        {
                            code = "INVALID_SCENE_FILE";
                            message = "PNG is truncated inside chunk '" + type + "'.";
                            return false;
                        }
                        if (type == "IDAT") sawIDAT = true;
                        fs.Seek(length + 4, SeekOrigin.Current);
                        if (type == "IEND")
                        {
                            sawIEND = true;
                            break;
                        }
                    }

                    if (!sawIEND || !sawIDAT)
                    {
                        code = "INVALID_SCENE_FILE";
                        message = "PNG has no complete image data (truncated file?).";
                        return false;
                    }

                    var payloadStart = fs.Position;
                    if (fs.Length - payloadStart <= 8)
                    {
                        code = "NOT_A_SCENE";
                        message = "PNG has no Studio scene data appended (it is a plain image, not a scene).";
                        return false;
                    }

                    const int bufSize = 1 << 20;
                    var buf = new byte[bufSize + SceneMarker.Length - 1];
                    var carry = 0;
                    var found = false;
                    fs.Position = payloadStart;
                    while (true)
                    {
                        var read = fs.Read(buf, carry, bufSize);
                        if (read <= 0) break;
                        var total = carry + read;
                        if (IndexOfBytes(buf, total, SceneMarker) >= 0)
                        {
                            found = true;
                            break;
                        }
                        carry = Math.Min(SceneMarker.Length - 1, total);
                        if (carry > 0) Buffer.BlockCopy(buf, total - carry, buf, 0, carry);
                    }

                    if (!found)
                    {
                        code = "NOT_A_SCENE";
                        message = "PNG does not contain Studio scene data (missing 【KStudio】 marker).";
                        return false;
                    }
                }

                return true;
            }
            catch (IOException ex)
            {
                code = "INVALID_SCENE_FILE";
                message = "Could not read the scene file (is Studio using it?): " + ex.Message;
                return false;
            }
            catch (UnauthorizedAccessException ex)
            {
                code = "INVALID_SCENE_FILE";
                message = "No permission to read the scene file: " + ex.Message;
                return false;
            }
            catch (Exception ex)
            {
                code = "INVALID_SCENE_FILE";
                message = "Could not validate the scene file: " + ex.Message;
                return false;
            }
        }

        private static bool ReadExact(Stream s, byte[] buf, int count)
        {
            var off = 0;
            while (off < count)
            {
                var r = s.Read(buf, off, count - off);
                if (r <= 0) return false;
                off += r;
            }
            return true;
        }

        private static int IndexOfBytes(byte[] haystack, int count, byte[] needle)
        {
            var limit = count - needle.Length;
            for (var i = 0; i <= limit; i++)
            {
                if (haystack[i] != needle[0]) continue;
                var ok = true;
                for (var j = 1; j < needle.Length; j++)
                {
                    if (haystack[i + j] != needle[j])
                    {
                        ok = false;
                        break;
                    }
                }
                if (ok) return i;
            }
            return -1;
        }

        private static string ErrorJson(string code, string message, Dictionary<string, object> data)
        {
            var payload = new Dictionary<string, object>();
            payload["type"] = "error";
            payload["code"] = code;
            payload["message"] = message;
            if (data != null) payload["data"] = data;
            return JsonConvert.SerializeObject(payload);
        }

        private static void SafeSend(Action<string> send, string json)
        {
            try
            {
                if (send != null) send(json);
            }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogWarning("Failed to send response: " + ex.Message);
            }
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
