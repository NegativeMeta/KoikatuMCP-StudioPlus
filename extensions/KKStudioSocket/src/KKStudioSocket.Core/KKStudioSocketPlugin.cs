using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using WebSocketSharp;
using WebSocketSharp.Server;
using Newtonsoft.Json;
using KKAPI;
using Studio;
using System.Linq;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Models.Responses;
using KKStudioSocket.Services;

namespace KKStudioSocket
{
    [BepInPlugin(GUID, Name, Version)]
    public class KKStudioSocketPlugin : BaseUnityPlugin
    {
        public const string GUID = "KKStudioSocket";
        public const string Name = "KKStudioSocket";
        public const string Version = "1.3.0";

        public static KKStudioSocketPlugin Instance { get; private set; }

        private const int DefaultPort = 8765;
        private const string DefaultPath = "/ws";
        private const string DefaultBindAddress = "127.0.0.1";

        internal static new ManualLogSource Logger;
        private static readonly Queue<Action> _actionQueue = new Queue<Action>();

        private ConfigEntry<int> _serverPort;
        private ConfigEntry<string> _serverBindAddress;
        private ConfigEntry<bool> _enableServer;
        private WebSocketServer _webSocketServer;
        private Studio.Studio _studio = null;

        private void Awake()
        {
            Instance = this;
            Logger = base.Logger;
            Logger.LogInfo($"Awaking {Name} v{Version}");

            try
            {
                KKAPI.Studio.SaveLoad.StudioSaveLoadApi.SceneLoad += OnExternalSceneLoad;
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"Could not subscribe to KKAPI SceneLoad: {ex.Message}");
            }
        }

        private void OnExternalSceneLoad(object sender, KKAPI.Studio.SaveLoad.SceneLoadEventArgs args)
        {
            try
            {
                if (StudioOperationCoordinator.IsBusy) return;
                var revision = StudioOperationCoordinator.BumpSceneRevision();
                Logger.LogInfo($"Studio scene changed outside MCP ({(args != null ? args.Operation.ToString() : "unknown")}); sceneRevision -> {revision}");
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"OnExternalSceneLoad failed: {ex.Message}");
            }
        }

        private void Update()
        {
            if (KKAPI.KoikatuAPI.GetCurrentGameMode() == GameMode.Studio)
            {
                if (this._studio == null && Studio.Studio.Instance != null)
                {
                    this._studio = Studio.Studio.Instance;
                    Logger.LogInfo("Studio instance seems to be initialized. Starting WebSocket Server.");

                    _serverBindAddress = Config.Bind("Server", "BindAddress", DefaultBindAddress, "IP address for the WebSocket server to bind to");
                    _serverPort = Config.Bind("Server", "Port", DefaultPort, "WebSocket server port number");
                    _enableServer = Config.Bind("Server", "Enable", true, "Enable WebSocket server");

                    if (_enableServer.Value)
                    {
                        StartWebSocketServer();
                    }
                }

                while (true)
                {
                    Action action = null;
                    lock (_actionQueue)
                    {
                        if (_actionQueue.Count > 0) action = _actionQueue.Dequeue();
                    }

                    if (action == null) break;

                    try
                    {
                        action();
                    }
                    catch (Exception ex)
                    {
                        Logger.LogError($"Queued main-thread action failed: {ex}");
                    }
                }
            }
        }

        private void StartWebSocketServer()
        {
            try
            {
                _webSocketServer = new WebSocketServer($"ws://{_serverBindAddress.Value}:{_serverPort.Value}");
                _webSocketServer.AddWebSocketService<StudioWsBehavior>(DefaultPath);
                _webSocketServer.Start();
                Logger.LogInfo($"WebSocket server started → ws://{_serverBindAddress.Value}:{_serverPort.Value}{DefaultPath}");
            }
            catch (Exception e)
            {
                Logger.LogFatal($"Failed to start WebSocket server: {e.Message}");
                Logger.LogFatal("KKStudioSocket plugin will be disabled due to critical startup failure.");
                this.enabled = false;
            }
        }

        private void OnDestroy()
        {
            Instance = null;
            if (KKAPI.KoikatuAPI.GetCurrentGameMode() == GameMode.Studio && this._studio != null)
            {
                _webSocketServer?.Stop();
                Logger.LogInfo("WebSocket server stopped");
            }
        }

        internal static void EnqueueMainThreadAction(Action action)
        {
            lock (_actionQueue)
            {
                _actionQueue.Enqueue(action);
            }
        }

    }

    internal class StudioWsBehavior : WebSocketBehavior
    {
        private void EnqueueAction(Action action)
        {
            KKStudioSocketPlugin.EnqueueMainThreadAction(action);
        }

        protected override void OnMessage(MessageEventArgs e)
        {
            try
            {
                KKStudioSocketPlugin.Logger.LogDebug($"Received WebSocket message: {e.Data}");

                // Determine command type
                var baseCommand = JsonConvert.DeserializeObject<BaseCommand>(e.Data);
                if (baseCommand?.type == null)
                {
                    KKStudioSocketPlugin.Logger.LogWarning("Command type not specified.");
                    Send(JsonConvert.SerializeObject(new { type = "error", code = "INVALID_REQUEST", message = "Command type is required." }));
                    return;
                }

                KKStudioSocketPlugin.Logger.LogDebug($"Processing command type: {baseCommand.type}");

                var commandType = baseCommand.type.ToLowerInvariant();
                if (StudioOperationCoordinator.IsBusy && commandType != "ping" && commandType != "scene" && commandType != "clothing")
                {
                    Send(JsonConvert.SerializeObject(new
                    {
                        type = "error",
                        code = "STUDIO_BUSY",
                        message = "Studio is busy with " + StudioOperationCoordinator.StateName + ". Retry when it is idle."
                    }));
                    return;
                }

                switch (commandType)
                {
                    case "ping":
                        KKStudioSocketPlugin.Logger.LogDebug("Handling ping command");
                        var pingCmd = JsonConvert.DeserializeObject<PingCommand>(e.Data);
                        if (pingCmd != null)
                        {
                            KKStudioSocketPlugin.Logger.LogDebug($"Ping command parsed: message={pingCmd.message}");
                            var pingHandler = new PingCommandHandler(Send);
                            pingHandler.Handle(pingCmd);
                            KKStudioSocketPlugin.Logger.LogDebug("Ping handler executed");
                        }
                        else
                        {
                            KKStudioSocketPlugin.Logger.LogWarning("Failed to parse ping command");
                        }
                        break;

                    case "tree":
                        KKStudioSocketPlugin.Logger.LogDebug("Handling tree command");
                        var treeCmd = JsonConvert.DeserializeObject<TreeCommand>(e.Data);
                        if (treeCmd != null)
                        {
                            var treeHandler = new TreeCommandHandler(Send);
                            treeHandler.Handle(treeCmd);
                        }
                        else
                        {
                            // Fallback for backward compatibility
                            var treeHandler = new TreeCommandHandler(Send);
                            treeHandler.Handle();
                        }
                        KKStudioSocketPlugin.Logger.LogDebug("Tree handler executed");
                        break;

                    case "item":
                        KKStudioSocketPlugin.Logger.LogDebug("Handling item command");
                        var itemCmd = JsonConvert.DeserializeObject<Models.Requests.ItemCommand>(e.Data);
                        if (itemCmd != null)
                        {
                            var itemHandler = new ItemCommandHandler(Send);
                            itemHandler.Handle(itemCmd);
                        }
                        else
                        {
                            KKStudioSocketPlugin.Logger.LogWarning("Failed to parse item command");
                        }
                        KKStudioSocketPlugin.Logger.LogDebug("Item handler executed");
                        break;

                    case "update":
                        var updateCmd = JsonConvert.DeserializeObject<UpdateCommand>(e.Data);
                        if (updateCmd != null)
                        {
                            EnqueueAction(() =>
                            {
                                var updateHandler = new UpdateCommandHandler(Send);
                                updateHandler.Handle(updateCmd);
                            });
                        }
                        break;

                    case "add":
                        var addCmd = JsonConvert.DeserializeObject<AddCommand>(e.Data);
                        if (addCmd != null)
                        {
                            EnqueueAction(() =>
                            {
                                var addHandler = new AddCommandHandler(Send);
                                addHandler.Handle(addCmd);
                            });
                        }
                        break;

                    case "hierarchy":
                        var hierarchyCmd = JsonConvert.DeserializeObject<HierarchyCommand>(e.Data);
                        if (hierarchyCmd != null)
                        {
                            EnqueueAction(() =>
                            {
                                var hierarchyHandler = new HierarchyCommandHandler(Send);
                                hierarchyHandler.Handle(hierarchyCmd);
                            });
                        }
                        break;

                    case "delete":
                        var deleteCmd = JsonConvert.DeserializeObject<DeleteCommand>(e.Data);
                        if (deleteCmd != null)
                        {
                            EnqueueAction(() =>
                            {
                                var deleteHandler = new DeleteCommandHandler(Send);
                                deleteHandler.Handle(deleteCmd);
                            });
                        }
                        break;

                    case "character_animation":
                        var animationJson = e.Data;
                        EnqueueAction(() => new MmddCommandHandler(Send).Handle(animationJson, "character_animation_mcp_bridge.py"));
                        break;

                    case "mmdd":
                        var requestJson = e.Data;
                        EnqueueAction(() => new MmddCommandHandler(Send).Handle(requestJson));
                        break;

                    case "camera":
                        var cameraCmd = JsonConvert.DeserializeObject<CameraCommand>(e.Data);
                        if (cameraCmd != null)
                        {
                            EnqueueAction(() =>
                            {
                                var cameraHandler = new CameraCommandHandler(Send);
                                cameraHandler.Handle(cameraCmd);
                            });
                        }
                        break;

                    case "spatial":
                        var spatialCmd = JsonConvert.DeserializeObject<SpatialCommand>(e.Data);
                        EnqueueAction(() => new SpatialCommandHandler(Send).Handle(spatialCmd));
                        break;

                    case "capture_frame":
                    case "screenshot":
                        var screenshotCmd = JsonConvert.DeserializeObject<ScreenshotCommand>(e.Data);
                        screenshotCmd.type = commandType;
                        if (screenshotCmd != null)
                        {
                            EnqueueAction(() =>
                            {
                                var screenshotHandler = new ScreenshotCommandHandler(Send);
                                screenshotHandler.Handle(screenshotCmd);
                            });
                        }
                        break;

                    case "scene":
                        var sceneCmd = JsonConvert.DeserializeObject<SceneCommand>(e.Data);
                        if (sceneCmd != null)
                        {
                            EnqueueAction(() =>
                            {
                                var sceneHandler = new SceneCommandHandler(Send);
                                sceneHandler.Handle(sceneCmd);
                            });
                        }
                        break;

                    case "clothing":
                        var clothingCmd = JsonConvert.DeserializeObject<ClothingCommand>(e.Data);
                        if (clothingCmd != null)
                        {
                            EnqueueAction(() =>
                            {
                                var clothingHandler = new ClothingCommandHandler(Send);
                                clothingHandler.Handle(clothingCmd);
                            });
                        }
                        break;

                    case "pose":
                        var poseCmd = JsonConvert.DeserializeObject<PoseCommand>(e.Data);
                        if (poseCmd != null)
                        {
                            EnqueueAction(() =>
                            {
                                var poseHandler = new PoseCommandHandler(Send);
                                poseHandler.Handle(poseCmd);
                            });
                        }
                        break;

                    case "face":
                        var faceCmd = JsonConvert.DeserializeObject<FaceCommand>(e.Data);
                        if (faceCmd != null)
                        {
                            EnqueueAction(() =>
                            {
                                var faceHandler = new ExpressionCommandHandler(Send);
                                faceHandler.Handle(faceCmd);
                            });
                        }
                        break;

                    case "map":
                        var mapCmd = JsonConvert.DeserializeObject<StudioMapCommand>(e.Data);
                        if (mapCmd != null)
                        {
                            EnqueueAction(() =>
                            {
                                var mapHandler = new MapCommandHandler(Send);
                                mapHandler.Handle(mapCmd);
                            });
                        }
                        break;

                    default:
                        KKStudioSocketPlugin.Logger.LogWarning($"Unsupported command type: {baseCommand.type}");
                        Send(JsonConvert.SerializeObject(new { type = "error", code = "INVALID_COMMAND", message = "Unsupported command type: " + baseCommand.type }));
                        break;
                }
            }
            catch (Exception ex)
            {
                Send(JsonConvert.SerializeObject(new { type = "error", code = "INVALID_REQUEST", message = ex.Message }));
                KKStudioSocketPlugin.Logger.LogError($"WebSocket message processing error: {ex.Message}");
                KKStudioSocketPlugin.Logger.LogDebug($"Received data: {e.Data}");
            }
        }


        protected override void OnOpen()
        {
            KKStudioSocketPlugin.Logger.LogInfo("Client connected");
        }

        protected override void OnClose(CloseEventArgs e)
        {
            KKStudioSocketPlugin.Logger.LogInfo($"Client disconnected (Code: {e.Code}, Reason: {e.Reason})");
        }

        protected override void OnError(ErrorEventArgs e)
        {
            KKStudioSocketPlugin.Logger.LogError($"WebSocket error: {e.Message}");
        }
    }

}