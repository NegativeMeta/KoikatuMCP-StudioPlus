using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using BepInEx.Bootstrap;
using KKStudioSocket.Integrations;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Studio;

namespace KKStudioSocket.Commands
{
    internal sealed class StudioCommandHandler : BaseCommandHandler
    {
        internal StudioCommandHandler(Action<string> send) : base(send) { }

        internal void Handle(AutomationCommand cmd)
        {
            switch (cmd.command)
            {
                case "status": SendResult(Status(cmd)); break;
                case "inspect": SendResult(Inspect(cmd)); break;
                case "capabilities": SendResult(Capabilities(cmd)); break;
                case "operation_status":
                case "operation_cancel":
                    SendResult(OperationRegistry.Lookup(cmd.operationId, cmd.command == "operation_cancel"));
                    break;
                case "wait_for_idle":
                    int timeout = cmd.timeoutMs ?? 30000;
                    if (timeout < 0 || timeout > 300000)
                        throw new CommandException("INVALID_ARGUMENT", "timeoutMs must be between 0 and 300000.");
                    KKStudioSocketPlugin.Instance.StartCoroutine(Wait(timeout));
                    break;
                default: throw new CommandException("INVALID_COMMAND", "Unknown Studio command.");
            }
        }

        private IEnumerator Wait(int timeout)
        {
            var timer = Stopwatch.StartNew();
            while (OperationRegistry.Busy)
            {
                if (timer.ElapsedMilliseconds >= timeout)
                {
                    Send(CommandDispatcher.Error("TIMEOUT", "Studio is still busy. Check studio_status for the operation ID."));
                    yield break;
                }
                yield return null;
            }
            SendResult(new { idle = true, sceneRevision = StudioOperationCoordinator.SceneRevision });
        }

        private static object Status(AutomationCommand cmd)
        {
            var studio = Studio.Studio.Instance;
            var active = studio.ociCamera;
            var map = Studio.Map.Instance;
            var objects = studio.dicObjectCtrl;
            var busy = OperationRegistry.Busy;
            return new
            {
                pluginVersion = KKStudioSocketPlugin.Version, cmd.mcpVersion,
                sceneRevision = StudioOperationCoordinator.SceneRevision,
                mutationRevision = StudioOperationCoordinator.MutationRevision,
                objectCount = objects?.Count, characterCount = objects?.Values.OfType<OCIChar>().Count(),
                map = new { no = map?.no, sceneInfoMap = studio.sceneInfo?.map, loading = map?.isLoading },
                camera = new { mode = active == null ? "free" : "object", activeCameraId = active?.objectInfo.dicKey },
                animationControl = AnimationControlGuard.Query().Report(),
                busy, idle = !busy, state = busy && !StudioOperationCoordinator.IsBusy ? "RUNNING" : StudioOperationCoordinator.StateName,
                operationId = OperationRegistry.Current?.Id, operation = OperationRegistry.Current?.Report()
            };
        }

        private static object Inspect(AutomationCommand cmd)
        {
            if (cmd.depth < 0) throw new CommandException("INVALID_ARGUMENT", "depth must be non-negative.");
            var fields = new[] { "objects", "characters", "animations", "camera" };
            var include = cmd.include ?? fields;
            if (include.Except(fields).Any())
                throw new CommandException("INVALID_ARGUMENT", "Include accepts objects, characters, animations and camera.");
            var studio = Studio.Studio.Instance;
            var result = new Dictionary<string, object> {
                { "sceneRevision", StudioOperationCoordinator.SceneRevision },
                { "map", studio.sceneInfo?.map }, { "objectCount", studio.dicObjectCtrl.Count }
            };
            var objects = new List<object>();
            var characters = new List<object>();
            var animations = new List<object>();
            foreach (var pair in studio.dicObjectCtrl.OrderBy(p => p.Key))
            {
                var obj = pair.Value;
                if (obj == null) continue;
                var node = obj.treeNodeObject;
                int depth = 0;
                for (var parent = node?.parent; parent != null; parent = parent.parent)
                    if (++depth > studio.dicObjectCtrl.Count) throw new CommandException("INVALID_TREE", "Cycle in scene tree.");
                if (depth > cmd.depth) continue;
                var change = obj.objectInfo.changeAmount;
                if (include.Contains("objects"))
                    objects.Add(new { objectId = pair.Key, name = node?.textName, type = obj.GetType().Name,
                        parentId = obj.parentInfo?.objectInfo.dicKey, visible = node?.visible, depth,
                        position = TransformResolver.XYZ(change.pos), rotation = TransformResolver.XYZ(change.rot),
                        scale = TransformResolver.XYZ(change.scale) });
                if (!(obj is OCIChar actor)) continue;
                if (include.Contains("characters"))
                    characters.Add(new { characterId = pair.Key, name = node?.textName, ready = actor.charInfo?.loadEnd });
                if (include.Contains("animations"))
                {
                    var info = actor.oiCharInfo;
                    var clip = info.animeInfo;
                    animations.Add(new { characterId = pair.Key, clip.group, clip.category, clip.no,
                        speed = info.animeSpeed, info.enableFK, info.enableIK,
                        normalizedTime = actor.charInfo != null && actor.charInfo.loadEnd ? actor.charAnimeCtrl?.normalizedTime : null });
                }
            }
            if (include.Contains("objects")) result["objects"] = objects;
            if (include.Contains("characters")) result["characters"] = characters;
            if (include.Contains("animations"))
            {
                result["animations"] = animations;
                result["animationControl"] = AnimationControlGuard.Query().Report();
            }
            if (include.Contains("camera")) result["camera"] = CameraStateService.State();
            return result;
        }

        private static object Capabilities(AutomationCommand cmd)
        {
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            var integrations = new Dictionary<string, object>();
            var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string scanError = null;
            try
            {
                foreach (var path in Directory.GetFiles(BepInEx.Paths.PluginPath, "*", SearchOption.AllDirectories))
                    installed.Add(Path.GetFileName(path));
            }
            catch (Exception ex) { scanError = ex.Message; }
            var names = new Dictionary<string, string[]> {
                { "MoreAccessories", new[] { "MoreAccessories", "KK_MoreAccessories" } },
                { "Timeline", new[] { "Timeline", "KK_Timeline" } },
                { "VideoExport", new[] { "VideoExport", "KK_VideoExport" } },
                { "KK_SaveCameraObjectFov", new[] { "KK_SaveCameraObjectFov" } },
                { "KK_FKIK", new[] { "KK_FKIK" } },
                { "NodesConstraints", new[] { "NodesConstraints", "KK_NodesConstraints" } },
                { "KKPE", new[] { "KKPE" } },
                { "MaterialEditor", new[] { "KK_MaterialEditor", "MaterialEditor" } },
                { "PostProcessing", new[] { "PostProcessingEffect", "PostProcessingRuntime", "KK_PostProcessing" } }
            };
            foreach (var pair in names)
            {
                var asm = assemblies.FirstOrDefault(a => pair.Value.Contains(a.GetName().Name, StringComparer.OrdinalIgnoreCase));
                var plugin = asm == null ? null : Chainloader.PluginInfos.Values.FirstOrDefault(p =>
                    p.Instance != null && p.Instance.GetType().Assembly == asm);
                bool? compatible = null;
                if (pair.Key == "KK_SaveCameraObjectFov")
                {
                    try { CameraFovAdapter.RequireStore(); compatible = true; }
                    catch (Exception) { compatible = false; }
                }
                if (pair.Key == "KK_FKIK") compatible = FKIKAdapter.Available();
                if (pair.Key == "MoreAccessories") compatible = MoreAccessoriesAdapter.Available();
                if (pair.Key == "MaterialEditor") compatible = MaterialEditorAdapter.Available();
                if (pair.Key == "Timeline") compatible = TimelineAdapter.Available();
                if (pair.Key == "VideoExport") compatible = VideoExportAdapter.Available();
                if (pair.Key == "NodesConstraints")
                {
                    try { new NodesConstraintsAdapter(); compatible = true; }
                    catch (Exception) { compatible = false; }
                }
                integrations[pair.Key] = new
                {
                    installed = asm != null || pair.Value.Any(name => installed.Contains(name + ".dll")),
                    loaded = asm != null, initialized = plugin != null, adapterCompatible = compatible,
                    version = plugin?.Metadata.Version.ToString() ?? asm?.GetName().Version.ToString()
                };
            }
            var guard = AnimationControlGuard.Query();
            integrations["VNGE"] = new { installed = guard.Available || installed.Contains("vngameengine.py"),
                loaded = guard.Available, initialized = guard.VngeReady, version = guard.VngeVersion,
                adapterCompatible = guard.VngeVersion == "42.9", error = guard.Error };
            integrations["MMDD"] = new { installed = guard.MmddInitialized || installed.Contains("mmddirector.py"),
                loaded = guard.MmddLoaded || guard.MmddInitialized, initialized = guard.MmddInitialized,
                adapterCompatible = guard.MmddCompatible && guard.Error == null };
            return new
            {
                pluginVersion = KKStudioSocketPlugin.Version, cmd.mcpVersion, integrations, scanError,
                native = new {
                    cameraFollow = Studio.Studio.Instance.cameraCtrl != null, soundSourceCreate = false,
                    cameraPaths = Studio.Studio.Instance.cameraCtrl != null && Studio.Studio.Instance.cameraSelector != null,
                    pngCapture = Studio.Studio.Instance.gameScreenShot != null,
                    sceneMetadata = "KKEx v3",
                    itemAudio = typeof(OCIItem).GetField("seComponent") != null,
                    characterLight = Studio.Studio.Instance.cameraLightCtrl != null,
                    sunVariants = Studio.Map.Instance?.isSunLightInfo == true,
                    mapLightType = false, skyboxPresets = false,
                    skybox = UnityEngine.RenderSettings.skybox != null,
                    effects = new {
                        bloom = EffectsCommandHandler.Available("bloomAndFlares"),
                        dof = EffectsCommandHandler.Available("depthOfField"),
                        fog = EffectsCommandHandler.Available("globalFog"),
                        ambientOcclusion = EffectsCommandHandler.Available("amplifyOcclusionEffect"),
                        vignette = EffectsCommandHandler.Available("vignetteAndChromaticAberration"),
                        sunShafts = EffectsCommandHandler.Available("_sunShafts"),
                        colorCorrection = EffectsCommandHandler.Available("amplifyColorEffect")
                    },
                    cameraOrbit = Studio.Studio.Instance.cameraCtrl != null,
                    animations = Studio.Info.Instance?.dicAnimeLoadInfo != null,
                    characterCards = Directory.Exists(Path.Combine(UserData.Path, "chara")),
                    characterReplace = typeof(OCIChar).GetMethod("ChangeChara", new[] { typeof(string) }) != null,
                    characterPhysics = typeof(OCIChar).GetField("dynamicBust") != null,
                    itemMaterials = typeof(OCIItem).GetMethod("SetEmissionPower") != null,
                    coordinates = typeof(OCIChar).GetMethod("LoadClothesFile") != null,
                    history = UndoRedoManager.Instance != null,
                    importScene = typeof(Studio.Studio).GetMethod("ImportScene", new[] { typeof(string) }) != null,
                    routes = typeof(OCIChar).Assembly.GetType("Studio.OCIRoute") != null,
                    fk = typeof(OCIChar).GetMethods().Any(m => m.Name == "ActiveFK"),
                    ik = typeof(OCIChar).GetMethods().Any(m => m.Name == "ActiveIK")
                }
            };
        }
    }
}
