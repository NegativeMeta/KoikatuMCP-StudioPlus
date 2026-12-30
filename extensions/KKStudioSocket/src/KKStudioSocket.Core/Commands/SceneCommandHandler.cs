using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KKStudioSocket.Models.Requests;
using Newtonsoft.Json;

namespace KKStudioSocket.Commands
{
    public class SceneCommandHandler : BaseCommandHandler
    {
        private static readonly string[] ReservedNames =
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        };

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
                    default:
                        SendError("INVALID_COMMAND", "Unsupported scene command: " + cmd.command);
                        break;
                }
            }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogError("Scene command error: " + ex);
                SendError("SCENE_OPERATION_FAILED", ex.Message);
            }
        }

        private void ListScenes(SceneCommand cmd)
        {
            var dir = GetSceneDirectory();
            var files = new DirectoryInfo(dir).GetFiles("*.png");

            IEnumerable<FileInfo> filtered = files;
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
                    filtered = filtered.OrderByDescending(f => f.LastWriteTimeUtc);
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
                    scenes = scenes
                }
            }));
        }

        private void SaveScene(SceneCommand cmd)
        {
            var studio = Studio.Studio.Instance;
            if (studio == null || studio.sceneInfo == null)
            {
                SendError("STUDIO_NOT_AVAILABLE", "Studio is not available.");
                return;
            }

            string name, fullPath, error;
            if (!TryResolveScenePath(cmd.fileName, out name, out fullPath, out error))
            {
                SendError("INVALID_FILE_NAME", error);
                return;
            }

            var exists = File.Exists(fullPath);
            if (exists && !cmd.overwrite)
            {
                SendError("FILE_EXISTS", "The destination scene already exists. Pass overwrite=true to replace it.", new { fileName = name });
                return;
            }

            var dir = GetSceneDirectory();
            var tmp = Path.Combine(dir, ".mcp_tmp_" + Guid.NewGuid().ToString("N") + ".png");
            try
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
                            KKStudioSocketPlugin.Logger.LogWarning("OnSavePreprocessing failed for object " + pair.Key + ": " + ex.Message);
                        }
                    }
                }

                if (studio.cameraCtrl != null)
                {
                    studio.sceneInfo.cameraSaveData = studio.cameraCtrl.Export();
                }

                var ok = studio.sceneInfo.Save(tmp);
                if (!ok || !File.Exists(tmp) || new FileInfo(tmp).Length == 0)
                {
                    throw new InvalidOperationException("SceneInfo.Save returned false or produced no file.");
                }
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                KKStudioSocketPlugin.Logger.LogError("Scene save failed: " + ex);
                SendError("SCENE_SAVE_FAILED", ex.Message);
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
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                SendError("SCENE_SAVE_FAILED", "Could not publish the scene file: " + ex.Message);
                return;
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }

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
                    overwritten = exists,
                    objectCount = studio.dicObjectCtrl != null ? studio.dicObjectCtrl.Count : 0
                }
            }));
        }

        private static string GetSceneDirectory()
        {
            var dir = UserData.Create("studio/scene");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return Path.GetFullPath(dir);
        }

        private static bool TryResolveScenePath(string requested, out string normalizedName, out string fullPath, out string error)
        {
            normalizedName = null;
            fullPath = null;
            error = null;

            var name = (requested == null || requested.Trim().Length == 0)
                ? "mcp_" + DateTime.Now.ToString("yyyy_MMdd_HHmm_ss_fff") + ".png"
                : requested.Trim();

            if (name.Length > 120)
            {
                error = "File name is too long (max 120 characters).";
                return false;
            }

            if (name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0 || name.IndexOf(':') >= 0)
            {
                error = "File name must be a simple name without path separators or ':'.";
                return false;
            }

            foreach (var ch in name)
            {
                if (char.IsControl(ch) || "<>\"|?*".IndexOf(ch) >= 0)
                {
                    error = "File name contains invalid characters.";
                    return false;
                }
            }

            if (name.EndsWith(".") || name.EndsWith(" "))
            {
                error = "File name must not end with a dot or space.";
                return false;
            }

            if (name == "." || name == ".." || name.StartsWith("."))
            {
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
                error = "Only .png scene files are supported.";
                return false;
            }

            var stem = Path.GetFileNameWithoutExtension(name);
            if (string.IsNullOrEmpty(stem) || stem.Length == 0)
            {
                error = "File name is empty.";
                return false;
            }

            if (ReservedNames.Any(r => string.Equals(r, stem, StringComparison.OrdinalIgnoreCase)))
            {
                error = "File name is a reserved Windows device name.";
                return false;
            }

            var dir = GetSceneDirectory();
            var candidate = Path.GetFullPath(Path.Combine(dir, name));
            var parent = Path.GetDirectoryName(candidate);
            if (parent == null || !string.Equals(parent.TrimEnd('\\', '/'), dir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            {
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
                        error = "Destination is a reparse point and is not allowed.";
                        return false;
                    }
                }
                catch (Exception ex)
                {
                    error = "Could not inspect destination file: " + ex.Message;
                    return false;
                }
            }

            normalizedName = name;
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
    }
}
