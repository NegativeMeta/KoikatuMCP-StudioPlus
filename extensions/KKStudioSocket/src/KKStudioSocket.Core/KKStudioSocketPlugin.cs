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

            _quitting = false;
            try
            {
                KKAPI.KoikatuAPI.Quitting += OnGameQuitting;
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"Could not subscribe to KKAPI Quitting: {ex.Message}");
            }
        }

        private void OnExternalSceneLoad(object sender, KKAPI.Studio.SaveLoad.SceneLoadEventArgs args)
        {
            try
            {
                if (_quitting) return;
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
            // An optional integration must never prevent scene revision advancement or shutdown:
            // this also runs from OnDestroy, when the scene graph may already be partially torn down.
            SafeClear("NodesConstraints", Integrations.NodesConstraintsAdapter.ClearIds);
            SafeClear("CharacterMovement", CharacterMovementService.Clear);
            SafeClear("CharacterPhysics", CharacterPhysicsService.Clear);
            SafeClear("Timeline", Integrations.TimelineAdapter.Clear);
            SafeClear("Follow", FollowCommandHandler.Clear);
            SafeClear("CameraPath", CameraPathService.Clear);
            SafeClear("LookAt", () => LookAtService.Tick(true));
            SafeClear("Focus", EffectsCommandHandler.ResetFocus);
            SafeClear("Skybox", LightingCommandHandler.RestoreSkybox);
        }

        private static void SafeClear(string name, Action action)
        {
            try
            {
                action?.Invoke();
            }
            catch (Exception ex)
            {
                try { Logger?.LogWarning($"ClearSceneBindings/{name} failed: {ex.GetType().Name}: {ex.Message}"); }
                catch { }
            }
        }

        private void LateUpdate()
        {
            if (_quitting || _studio == null || StudioOperationCoordinator.IsBusy) return;
            Integrations.TimelineAdapter.Tick();
            CharacterMovementService.Tick();
            FollowCommandHandler.Tick();
            CameraPathService.Tick();
            LookAtService.Tick(false);
            EffectsCommandHandler.UpdateFocus();
        }

        private void Update()
        {
            if (_quitting) return;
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

        private void OnGameQuitting(object sender, EventArgs args)
        {
            // KKAPI fires this only once the game is really leaving (Manager.Scene.GameExit),
            // not on the "cancel quit" that CharaStudio uses to show its exit confirmation.
            BeginShutdown();
        }

        private void BeginShutdown()
        {
            lock (_actionQueue)
            {
                if (_quitting) return;
                _quitting = true;
                _actionQueue.Clear();
            }

            var server = _webSocketServer;
            _webSocketServer = null;
            if (server == null) return;

            // Do not call WebSocketServer.Stop() on the main thread while quitting: it joins its
            // receive thread (bounded at 5 s) and tears down TcpListener + services, and a worker
            // stuck inside a service callback can stall that teardown. A thread-pool item is a
            // background thread, so an unfinished stop can never block process exit.
            try
            {
                if (!System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { server.Stop(); }
                    catch (Exception ex) { try { System.Diagnostics.Debug.WriteLine(ex); } catch { } }
                }))
                {
                    _webSocketServer = server;
                    try { Logger?.LogWarning("WebSocket shutdown could not be queued."); } catch { }
                }
                else
                {
                    try { Logger?.LogInfo("WebSocket server shutdown queued"); } catch { }
                }
            }
            catch (Exception ex)
            {
                _webSocketServer = server;
                try { Logger?.LogWarning("WebSocket shutdown failed to start: " + ex.Message); } catch { }
            }
        }

        private void OnDestroy()
        {
            bool gameQuitting = _quitting || KKAPI.KoikatuAPI.IsQuitting;

            BeginShutdown();

            try { KKAPI.KoikatuAPI.Quitting -= OnGameQuitting; } catch { }
            try { KKAPI.Studio.SaveLoad.StudioSaveLoadApi.SceneLoad -= OnExternalSceneLoad; } catch { }

            try { StudioOperationCoordinator.SceneChanged = null; } catch { }

            // During final application exit the scene graph is already being torn down: touching
            // lighting/skybox/focus/character services there is pointless and only risks blocking.
            if (!gameQuitting)
            {
                try { ClearSceneBindings(); } catch { }
            }

            _studio = null;
            Instance = null;
        }

        private static volatile bool _quitting;

        internal static bool IsShuttingDown => _quitting;

        internal static void EnqueueMainThreadAction(Action action)
        {
            if (action == null) return;
            lock (_actionQueue)
            {
                if (_quitting) return;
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
            if (KKStudioSocketPlugin.IsShuttingDown) return;
            KKStudioSocketPlugin.Logger.LogInfo("Client connected");
        }

        protected override void OnClose(CloseEventArgs e)
        {
            if (KKStudioSocketPlugin.IsShuttingDown) return;
            KKStudioSocketPlugin.Logger.LogInfo($"Client disconnected (Code: {e.Code}, Reason: {e.Reason})");
        }

        protected override void OnError(ErrorEventArgs e)
        {
            if (KKStudioSocketPlugin.IsShuttingDown) return;
            KKStudioSocketPlugin.Logger.LogError($"WebSocket error: {e.Message}");
        }
    }

}
