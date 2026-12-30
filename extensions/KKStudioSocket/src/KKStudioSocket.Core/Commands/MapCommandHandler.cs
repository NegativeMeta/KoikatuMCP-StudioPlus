using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Newtonsoft.Json;
using UnityEngine;

namespace KKStudioSocket.Commands
{
    public class MapCommandHandler : BaseCommandHandler
    {
        private const float MapTimeoutSeconds = 120f;

        public MapCommandHandler(Action<string> sendCallback) : base(sendCallback) { }

        public void Handle(StudioMapCommand cmd)
        {
            try
            {
                var command = (cmd.command ?? "").ToLower();
                switch (command)
                {
                    case "list":
                        ListMaps(cmd);
                        break;
                    case "set":
                    case "add":
                        SetMap(cmd);
                        break;
                    default:
                        SendError("INVALID_COMMAND", "Unsupported map command: " + cmd.command);
                        break;
                }
            }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogError("Map command error: " + ex);
                SendError("MAP_OPERATION_FAILED", ex.Message);
            }
        }

        private void ListMaps(StudioMapCommand cmd)
        {
            var studio = Studio.Studio.Instance;
            var info = Studio.Info.Instance;
            if (studio == null || info == null || info.dicMapLoadInfo == null)
            {
                SendError("STUDIO_NOT_AVAILABLE", "Studio map list is not available.");
                return;
            }

            var dict = info.dicMapLoadInfo;
            var maps = new List<object>();
            foreach (var kv in dict.OrderBy(k => k.Key))
            {
                maps.Add(new
                {
                    no = kv.Key,
                    name = kv.Value != null ? kv.Value.name : null
                });
            }

            var mapInstance = Studio.Map.Instance;
            var currentNo = mapInstance != null ? mapInstance.no : -1;
            var sceneInfoMap = studio.sceneInfo != null ? studio.sceneInfo.map : -1;

            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Maps listed",
                data = new
                {
                    mapCount = dict.Count,
                    currentNo = currentNo,
                    currentName = MapName(dict, currentNo),
                    sceneInfoMap = sceneInfoMap,
                    isLoading = mapInstance != null && mapInstance.isLoading,
                    hasMapRoot = mapInstance != null && mapInstance.mapRoot != null,
                    sceneRevision = StudioOperationCoordinator.SceneRevision,
                    maps = maps
                }
            }));
        }

        private static string MapName(Dictionary<int, Studio.Info.MapLoadInfo> dict, int no)
        {
            if (dict == null || no < 0) return null;
            if (no == 0) return "None";
            Studio.Info.MapLoadInfo entry;
            return dict.TryGetValue(no, out entry) && entry != null ? entry.name : null;
        }

        private void SetMap(StudioMapCommand cmd)
        {
            var studio = Studio.Studio.Instance;
            var info = Studio.Info.Instance;
            if (studio == null || info == null || info.dicMapLoadInfo == null)
            {
                SendError("STUDIO_NOT_AVAILABLE", "Studio map list is not available.");
                return;
            }

            var dict = info.dicMapLoadInfo;
            var no = cmd.no;
            var removing = no < 0;
            if (!removing && !dict.ContainsKey(no))
            {
                SendError("MAP_NOT_FOUND", "Map " + no + " is not installed. Use list_maps to see the " + dict.Count + " available maps, or no=-1 to remove the current map.", new { mapCount = dict.Count });
                return;
            }
            if (cmd.expectedSceneRevision > 0 && cmd.expectedSceneRevision != StudioOperationCoordinator.SceneRevision)
            {
                SendError("STALE_SCENE_REFERENCE", "The scene has changed since your reference was captured. Refresh the object tree.", new { sceneRevision = StudioOperationCoordinator.SceneRevision });
                return;
            }
            if (!StudioOperationCoordinator.TryBegin(StudioOperationState.Loading))
            {
                SendError("STUDIO_BUSY", "Studio is busy with " + StudioOperationCoordinator.StateName + ". Retry when it is idle.", new { sceneRevision = StudioOperationCoordinator.SceneRevision });
                return;
            }
            var plugin = KKStudioSocketPlugin.Instance;
            if (plugin == null)
            {
                StudioOperationCoordinator.End();
                SendError("STUDIO_NOT_AVAILABLE", "Plugin instance is not available.");
                return;
            }

            var mapInstance = Studio.Map.Instance;
            var previousNo = mapInstance != null ? mapInstance.no : -1;
            var close = cmd.close ?? true;
            if (removing)
            {
                // Studio's own "no map" path: AddMap(-1, ...) -> LoadMap(-1) -> ReleaseMap() + SetupMap(-1)
                try
                {
                    studio.AddMap(no, close, true, false);
                }
                catch (Exception ex)
                {
                    StudioOperationCoordinator.End();
                    SendError("MAP_CHANGE_FAILED", "Removing the map failed: " + ex.Message);
                    return;
                }
                var afterRemove = studio.sceneInfo != null ? studio.sceneInfo.map : -1;
                var removeWarnings = new List<string>();
                var stillHasRoot = Studio.Map.Instance != null && Studio.Map.Instance.mapRoot != null;
                if (stillHasRoot) removeWarnings.Add("sceneInfo.map was reset but the map root object still exists.");
                var removeRevision = StudioOperationCoordinator.BumpSceneRevision();
                StudioOperationCoordinator.End();
                Send(JsonConvert.SerializeObject(new
                {
                    type = "success",
                    message = "Map removed",
                    data = new
                    {
                        no = -1,
                        previousNo = previousNo,
                        name = (string)null,
                        applied = afterRemove < 0 && !stillHasRoot,
                        hasMapRoot = stillHasRoot,
                        sceneInfoMap = afterRemove,
                        sceneRevision = removeRevision,
                        elapsedMs = 0,
                        warnings = removeWarnings
                    }
                }));
                return;
            }

            KKStudioSocketPlugin.Logger.LogInfo("Setting Studio map to " + no + " (previous " + previousNo + ", close=" + close + ")");
            plugin.StartCoroutine(SetMapRoutine(studio, no, close, previousNo, new Action<string>(Send)));
        }

        private IEnumerator SetMapRoutine(Studio.Studio studio, int no, bool close, int previousNo, Action<string> send)
        {
            var start = Time.realtimeSinceStartup;
            Exception error = null;
            try
            {
                // Same call Studio's map list UI makes (MapList.OnClick): coroutine path, waits internally.
                studio.AddMap(no, close, true, true);
            }
            catch (Exception ex)
            {
                error = ex;
            }

            if (error == null)
            {
                while (true)
                {
                    var m = Studio.Map.Instance;
                    var loaded = m != null && m.no == no && !m.isLoading && m.mapRoot != null;
                    if (loaded) break;
                    if (Time.realtimeSinceStartup - start > MapTimeoutSeconds)
                    {
                        error = new TimeoutException("Map change exceeded " + MapTimeoutSeconds + " seconds.");
                        break;
                    }
                    yield return null;
                }
            }

            yield return null;
            yield return null;

            var elapsedMs = (int)((Time.realtimeSinceStartup - start) * 1000f);
            var mapInstance = Studio.Map.Instance;
            var dict = Studio.Info.Instance != null ? Studio.Info.Instance.dicMapLoadInfo : null;

            if (error != null)
            {
                KKStudioSocketPlugin.Logger.LogError("Map change failed: " + error);
                StudioOperationCoordinator.End();
                var errorData = new Dictionary<string, object>();
                errorData["requestedNo"] = no;
                errorData["previousNo"] = previousNo;
                errorData["elapsedMs"] = elapsedMs;
                errorData["sceneRevision"] = StudioOperationCoordinator.SceneRevision;
                SafeSend(send, ErrorJson("MAP_CHANGE_FAILED", "Map change failed: " + error.Message, errorData));
                yield break;
            }

            var currentNo = mapInstance != null ? mapInstance.no : -1;
            var sceneMap = studio.sceneInfo != null ? studio.sceneInfo.map : -1;
            var warnings = new List<string>();
            var applied = currentNo == no;
            if (!applied)
            {
                warnings.Add("Requested map " + no + " but Studio reports map " + currentNo + ".");
            }
            if (studio.sceneInfo != null && studio.sceneInfo.map != currentNo)
            {
                try
                {
                    studio.sceneInfo.map = currentNo;
                }
                catch (Exception ex)
                {
                    warnings.Add("sceneInfo.map could not be synced: " + ex.Message);
                }
            }

            var revision = StudioOperationCoordinator.BumpSceneRevision();
            StudioOperationCoordinator.End();

            SafeSend(send, JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Map changed",
                data = new
                {
                    no = currentNo,
                    previousNo = previousNo,
                    name = MapName(dict, currentNo),
                    applied = applied,
                    hasMapRoot = mapInstance != null && mapInstance.mapRoot != null,
                    sceneInfoMap = sceneMap,
                    sceneRevision = revision,
                    elapsedMs = elapsedMs,
                    warnings = warnings
                }
            }));
        }

        private static void SafeSend(Action<string> send, string json)
        {
            try
            {
                if (send != null) send(json);
            }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogError("Failed to send map response: " + ex);
            }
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
