using System;
using System.Diagnostics;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Coordinator = KKStudioSocket.Services.StudioOperationCoordinator;

namespace KKStudioSocket.Services
{
    internal static class CommandDispatcher
    {
        internal static string Error(string code, string message) =>
            JsonConvert.SerializeObject(new { type = "error", ok = false, code, message,
                sceneRevision = Coordinator.SceneRevision, mutationRevision = Coordinator.MutationRevision });

        private static bool Mutates(string type, string command, JObject response)
        {
            switch (type)
            {
                case "cinema":
                    return command != "camera_path_status" && (command != "camera_shot_reverse_shot" ||
                        response["data"]?["cameraIds"]?[0]?.Type == JTokenType.Integer);
                case "staging":
                    return command == "character_sit" || command == "arrange_characters" ||
                        (command == "snap_to_ground" && (bool?)response["data"]?["snapped"] == true);
                case "sequence": case "navigation": return true;
                case "character": return command == "character_replace";
                case "physics": return command == "physics_set" || command == "physics_reset";
                case "material": return command == "item_material_set" || command == "material_set" || command == "material_shader_set";
                case "accessory": return command != "accessory_catalog" && command != "coordinate_save";
                case "history": return command == "undo" || command == "redo";
                case "add": case "update": case "delete": case "hierarchy": return true;
                case "camera": return command != "get_state" && command != "getview" && command != "object_get";
                case "clothing": return command != "get" && command != "coordinates" && command != "accessories";
                case "pose": return command == "rotate" || command == "reset" || command == "load_pose";
                case "lighting": case "skybox": case "effects": case "ik":
                case "gaze": case "attachment": case "constraint": case "transfer":
                    return !command.StartsWith("list_", StringComparison.Ordinal) &&
                        !command.EndsWith("_get", StringComparison.Ordinal) &&
                        command != "get_light" && command != "constraint_list";
                case "face": return command == "set";
                case "character_animation": return command != "list" && command != "get" && command != "status";
                case "route": return command != "route_get";
                case "movement": case "follow": case "capture_at_time": return true;
                case "audio": return command != "audio_catalog";
                case "video": return command == "video_export";
                case "timeline": return command != "timeline_status" && command != "timeline_tracks";
                case "mmdd": return command != "motion_list" && command != "status" && command != "project_status" && command != "export_camera";
                // Scene and map changes already bump both revisions in the coordinator.
                default: return false;
            }
        }

        internal static void Execute(JObject input, Action<string> send, bool inBatch = false)
        {
            var type = (input.Value<string>("type") ?? "").ToLowerInvariant();
            var cmd = (input.Value<string>("command") ?? "").ToLowerInvariant();
            var key = cmd.Length == 0 ? type : type + "/" + cmd;
            var timer = Stopwatch.StartNew();
            if (type.Length == 0)
            {
                send(Error("INVALID_REQUEST", "Command type is required."));
                return;
            }
            var monitoring = key == "cinema/camera_path_status" || key == "video/video_status" || key == "video/video_cancel" ||
                type == "studio" || type == "ping" || key == "character_animation/status" ||
                key == "scene/list" || key == "clothing/get" || key == "clothing/accessories" || key == "clothing/coordinates";
            if (OperationRegistry.Current?.Name == "capture_frame" && (type == "capture_frame" || type == "screenshot"))
            {
                send(Error("CAPTURE_BUSY", "A synchronized capture is already pending."));
                return;
            }
            if (!monitoring && (Coordinator.IsBusy || (!inBatch && OperationRegistry.Current != null)))
            {
                send(JsonConvert.SerializeObject(new { type = "error", ok = false, code = "STUDIO_BUSY",
                    message = "Studio is busy. Use wait_for_idle.", operationId = OperationRegistry.Current?.Id,
                    sceneRevision = Coordinator.SceneRevision, mutationRevision = Coordinator.MutationRevision }));
                return;
            }

            bool tracked = key == "template/scene_template_apply" || key == "physics/physics_settle" ||
                type == "history" || type == "batch" || type == "capture_frame" || key == "map/set" || key == "map/add"
                || type == "capture_at_time" || key == "mmdd/load_motion" || key == "mmdd/load_morph" || key == "mmdd/load_audio"
                || (type == "scene" && cmd != "list") || key == "character_animation/set"
                || key == "character_animation/control" || key == "mmdd/project_load" || key == "mmdd/project_save";
            var operation = !inBatch && tracked
                ? new OperationRegistry(key == "template/scene_template_apply" ? "batch" : key) : null;
            var done = false;
            Action<string> reply = json =>
            {
                if (done) return;
                JObject response;
                try { response = JObject.Parse(json); }
                catch (Exception ex) { response = JObject.Parse(Error("INVALID_RESPONSE", ex.Message)); }
                done = true;
                bool ok = response.Value<string>("type") != "error";
                // Native loads and third-party imports can fail after changing live state.
                var code = response.Value<string>("code");
                if ((ok && Mutates(type, cmd, response)) || response.Value<bool?>("partialMutation") == true ||
                    code == "LOAD_FAILED" || code == "SCENE_CLEAR_FAILED" || code == "MAP_CHANGE_FAILED" ||
                    code == "ANIMATION_TIMEOUT")
                    Coordinator.Mutated();
                if (!ok && response["code"] == null) response["code"] = "COMMAND_FAILED";
                response["ok"] = ok;
                response["sceneRevision"] = Coordinator.SceneRevision;
                response["mutationRevision"] = Coordinator.MutationRevision;
                if (response["data"] is JObject data && data["sceneRevision"] != null)
                    data["mutationRevision"] = Coordinator.MutationRevision;
                if (response["elapsedMs"] == null) response["elapsedMs"] = timer.ElapsedMilliseconds;
                if (ok && response["warnings"] == null)
                    response["warnings"] = (response["data"] as JObject)?["warnings"] ?? new JArray();
                if (operation != null)
                {
                    operation.Complete(ok, response.Value<string>("code"));
                    response["operationId"] = operation.Id;
                }
                send(response.ToString(Formatting.None));
            };

            try
            {
                switch (type)
                {
                    case "cinema": new CinemaCommandHandler(reply).Handle(input.ToObject<CinemaCommand>()); break;
                    case "staging": new StagingCommandHandler(reply).Handle(input.ToObject<StagingCommand>()); break;
                    case "navigation": new NavigationCommandHandler(reply).Handle(input.ToObject<NavigationCommand>()); break;
                    case "sequence": new SequenceCommandHandler(reply).Handle(input.ToObject<SequenceCommand>()); break;
                    case "character": new CharacterCommandHandler(reply).Handle(input.ToObject<CharacterCommand>()); break;
                    case "physics": new PhysicsCommandHandler(reply).Handle(input.ToObject<PhysicsCommand>()); break;
                    case "material": new MaterialCommandHandler(reply).Handle(input.ToObject<MaterialCommand>()); break;
                    case "accessory": new AccessoryCommandHandler(reply).Handle(input.ToObject<AccessoryCommand>()); break;
                    case "history": new HistoryCommandHandler(reply).Handle(input.ToObject<HistoryCommand>()); break;
                    case "template": new TemplateCommandHandler(reply).Handle(input.ToObject<TemplateCommand>(), operation); break;
                    case "route": new RouteCommandHandler(reply).Handle(input.ToObject<RouteCommand>()); break;
                    case "movement": new RouteCommandHandler(reply).Handle(input.ToObject<MovementCommand>()); break;
                    case "follow": new FollowCommandHandler(reply).Handle(input.ToObject<FollowCommand>()); break;
                    case "timeline": new TimelineCommandHandler(reply).Handle(input.ToObject<TimelineCommand>()); break;
                    case "audio": new AudioCommandHandler(reply).Handle(input.ToObject<AudioCommand>()); break;
                    case "video": new VideoCommandHandler(reply).Handle(input.ToObject<VideoCommand>()); break;
                    case "ping": new PingCommandHandler(reply).Handle(input.ToObject<PingCommand>()); break;
                    case "tree": new TreeCommandHandler(reply).Handle(input.ToObject<TreeCommand>()); break;
                    case "item": new ItemCommandHandler(reply).Handle(input.ToObject<ItemCommand>()); break;
                    case "update": new UpdateCommandHandler(reply, !inBatch).Handle(input.ToObject<UpdateCommand>()); break;
                    case "add": new AddCommandHandler(reply).Handle(input.ToObject<AddCommand>()); break;
                    case "hierarchy": new HierarchyCommandHandler(reply, !inBatch).Handle(input.ToObject<HierarchyCommand>()); break;
                    case "delete": new DeleteCommandHandler(reply).Handle(input.ToObject<DeleteCommand>()); break;
                    case "camera": new CameraCommandHandler(reply).Handle(input.ToObject<CameraCommand>()); break;
                    case "spatial": new SpatialCommandHandler(reply).Handle(input.ToObject<SpatialCommand>()); break;
                    case "capture_at_time":
                    case "capture_frame":
                    case "screenshot":
                        var capture = input.ToObject<ScreenshotCommand>();
                        capture.type = type;
                        new ScreenshotCommandHandler(reply).Handle(capture);
                        break;
                    case "scene": new SceneCommandHandler(reply).Handle(input.ToObject<SceneCommand>()); break;
                    case "clothing": new ClothingCommandHandler(reply).Handle(input.ToObject<ClothingCommand>()); break;
                    case "pose": new PoseCommandHandler(reply).Handle(input.ToObject<PoseCommand>()); break;
                    case "face": new ExpressionCommandHandler(reply).Handle(input.ToObject<FaceCommand>()); break;
                    case "map": new MapCommandHandler(reply).Handle(input.ToObject<StudioMapCommand>()); break;
                    case "character_animation":
                        if (cmd == "status")
                        {
                            var id = input.ToObject<CharacterAnimationCommand>().characterId;
                            if (id < 0) throw new CommandException("INVALID_ARGUMENT", "characterId must be non-negative.");
                            reply(JsonConvert.SerializeObject(new { type = "success", data = AnimationControlGuard.Query(id).Report() }));
                        }
                        else new MmddCommandHandler(reply).Handle(input.ToString(Formatting.None), "character_animation_mcp_bridge.py");
                        break;
                    case "mmdd": new MmddCommandHandler(reply).Handle(input.ToString(Formatting.None)); break;
                    case "studio": new StudioCommandHandler(reply).Handle(input.ToObject<AutomationCommand>()); break;
                    case "lighting": new LightingCommandHandler(reply).Handle(input.ToObject<LightingCommand>()); break;
                    case "effects": new EffectsCommandHandler(reply).Handle(input.ToObject<EffectsCommand>()); break;
                    case "ik": new IKCommandHandler(reply).Handle(input.ToObject<IKCommand>()); break;
                    case "gaze": new IKCommandHandler(reply).Handle(input.ToObject<GazeCommand>()); break;
                    case "attachment": new AttachmentCommandHandler(reply).Handle(input.ToObject<AttachmentCommand>()); break;
                    case "constraint": new AttachmentCommandHandler(reply).Handle(input.ToObject<ConstraintCommand>()); break;
                    case "transfer": new TransferCommandHandler(reply).Handle(input.ToObject<TransferCommand>()); break;
                    case "skybox": new LightingCommandHandler(reply).Handle(input.ToObject<SkyboxCommand>()); break;
                    case "batch":
                        if (inBatch) throw new CommandException("INVALID_COMMAND", "Nested batches are not supported.");
                        new BatchCommandHandler(reply).Handle(input.ToObject<BatchCommand>(), operation);
                        break;
                    default: reply(Error("INVALID_COMMAND", "Unsupported command type: " + type)); break;
                }
            }
            catch (Exception ex)
            {
                reply(Error((ex as CommandException)?.Code ?? "INVALID_REQUEST", ex.Message));
            }
        }
    }
}
