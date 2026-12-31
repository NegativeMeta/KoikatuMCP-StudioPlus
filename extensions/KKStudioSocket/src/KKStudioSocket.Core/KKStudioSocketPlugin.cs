using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using System;
using System.Collections.Generic;
using UnityEngine;
using WebSocketSharp;
using WebSocketSharp.Server;
using KKAPI;
using KKStudioSocket.Services;
using KKStudioSocket.Commands;

namespace KKStudioSocket
{
    [BepInPlugin(GUID, Name, Version)]
    public class KKStudioSocketPlugin : BaseUnityPlugin
    {
        public const string GUID = "KKStudioSocket";
        public const string Name = "KKStudioSocket";
        public const string Version = "1.8.1";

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
            StudioOperationCoordinator.SceneChanged = ClearSceneBindings;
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

        private static void ClearSceneBindings()
        {
            // An optional integration must never prevent scene revision advancement.
            Integrations.NodesConstraintsAdapter.ClearIds();
            CharacterMovementService.Clear();
            CharacterPhysicsService.Clear();
            Integrations.TimelineAdapter.Clear();
            FollowCommandHandler.Clear();
            CameraPathService.Clear();
            try { LookAtService.Tick(true); }
            catch (Exception ex) { Logger.LogWarning(ex); }
            try { EffectsCommandHandler.ResetFocus(); }
            catch (Exception ex) { Logger.LogWarning(ex); }
            try { LightingCommandHandler.RestoreSkybox(); }
            catch (Exception ex) { Logger.LogWarning(ex); }
        }

        private void LateUpdate()
        {
            if (_studio == null || StudioOperationCoordinator.IsBusy) return;
            Integrations.TimelineAdapter.Tick();
            CharacterMovementService.Tick();
            FollowCommandHandler.Tick();
            CameraPathService.Tick();
            LookAtService.Tick(false);
            EffectsCommandHandler.UpdateFocus();
        }

        private void Update()
        {
            VideoCommandHandler.Tick();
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
            StudioOperationCoordinator.SceneChanged = null;
            ClearSceneBindings();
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
        protected override void OnMessage(MessageEventArgs e)
        {
            var payload = e.Data;
            KKStudioSocketPlugin.EnqueueMainThreadAction(() =>
            {
                try
                {
                    CommandDispatcher.Execute(Newtonsoft.Json.Linq.JObject.Parse(payload), Send);
                }
                catch (Exception ex)
                {
                    Send(CommandDispatcher.Error("INVALID_REQUEST", ex.Message));
                }
            });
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
