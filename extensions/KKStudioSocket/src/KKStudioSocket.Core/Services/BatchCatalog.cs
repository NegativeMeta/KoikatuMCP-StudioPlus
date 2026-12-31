using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;
using Newtonsoft.Json.Linq;

namespace KKStudioSocket.Services
{
    // Explicit MCP allowlist. Never forward arbitrary type/command fields from operation args.
    internal static class BatchCatalog
    {
        private sealed class Route
        {
            internal readonly Type Dto;
            internal readonly string Family, Command;
            internal readonly string[] Fields;

            internal Route(Type dto, string family, string command, string signature)
            {
                Dto = dto;
                Family = family;
                Command = command;
                Fields = signature.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            }

            internal string WireName(string name)
            {
                if (name == "objectId" && (Family == "update" || Family == "tree" || Family == "delete")) return "id";
                if (Family == "camera" || Family == "update")
                {
                    if (name == "position") return "pos";
                    if (name == "rotation") return "rot";
                }
                return name;
            }
        }

        // Bare parameters are required. '?' means optional, '=' supplies the MCP default.
        private static readonly Dictionary<string, Route> Routes = new Dictionary<string, Route>
        {
            { "list_character_cards", new Route(typeof(CharacterCommand), "character", "list_character_cards", "search? folder? sex? offset=0 limit=50") },
            { "character_card_info", new Route(typeof(CharacterCommand), "character", "character_card_info", "path") },
            { "character_card_preview", new Route(typeof(CharacterCommand), "character", "character_card_preview", "path") },
            { "character_replace", new Route(typeof(CharacterCommand), "character", "character_replace", "characterId path preserveTransform=true preservePose=true preserveAnimation=true") },
            { "character_info", new Route(typeof(CharacterCommand), "character", "character_info", "characterId") },
            { "character_height_get", new Route(typeof(CharacterCommand), "character", "character_height_get", "characterId") },
            { "physics_get", new Route(typeof(PhysicsCommand), "physics", "physics_get", "characterId") },
            { "physics_set", new Route(typeof(PhysicsCommand), "physics", "physics_set", "characterId hair? skirt? bustLeft? bustRight?") },
            { "physics_reset", new Route(typeof(PhysicsCommand), "physics", "physics_reset", "characterId") },
            { "physics_settle", new Route(typeof(PhysicsCommand), "physics", "physics_settle", "characterIds? frames=30") },
            { "item_properties_get", new Route(typeof(MaterialCommand), "material", "item_properties_get", "objectId") },
            { "item_material_set", new Route(typeof(MaterialCommand), "material", "item_material_set", "objectId emissionColor? emissionPower? lineColor? lineWidth? texturePath?") },
            { "material_list", new Route(typeof(MaterialCommand), "material", "material_list", "objectId") },
            { "material_properties", new Route(typeof(MaterialCommand), "material", "material_properties", "objectId renderer material") },
            { "material_set", new Route(typeof(MaterialCommand), "material", "material_set", "objectId renderer material property value") },
            { "material_shader_set", new Route(typeof(MaterialCommand), "material", "material_shader_set", "objectId renderer material shader") },
            { "accessory_catalog", new Route(typeof(AccessoryCommand), "accessory", "accessory_catalog", "category? search? offset=0 limit=50") },
            { "accessory_add", new Route(typeof(AccessoryCommand), "accessory", "accessory_add", "characterId category itemId slot? parent?") },
            { "accessory_replace", new Route(typeof(AccessoryCommand), "accessory", "accessory_replace", "characterId slot category itemId") },
            { "accessory_remove", new Route(typeof(AccessoryCommand), "accessory", "accessory_remove", "characterId slot") },
            { "accessory_color_set", new Route(typeof(AccessoryCommand), "accessory", "accessory_color_set", "characterId slot colorIndex color") },
            { "coordinate_load", new Route(typeof(AccessoryCommand), "accessory", "coordinate_load", "characterId path") },
            { "coordinate_save", new Route(typeof(AccessoryCommand), "accessory", "coordinate_save", "characterId fileName") },
            { "history_status", new Route(typeof(HistoryCommand), "history", "history_status", "") },
            { "undo", new Route(typeof(HistoryCommand), "history", "undo", "steps=1") },
            { "redo", new Route(typeof(HistoryCommand), "history", "redo", "steps=1") },
            { "scene_checkpoint", new Route(typeof(HistoryCommand), "history", "scene_checkpoint", "name?") },
            { "import_scene", new Route(typeof(HistoryCommand), "history", "import_scene", "fileName expectedSceneRevision? backupCurrent=true") },
            { "constraint_update", new Route(typeof(ConstraintCommand), "constraint", "constraint_update", "constraintId position? rotation? scale?") },
            { "route_create", new Route(typeof(RouteCommand), "route", "route_create", "name points loop? orient?") },
            { "route_get", new Route(typeof(RouteCommand), "route", "route_get", "routeId") },
            { "route_update_point", new Route(typeof(RouteCommand), "route", "route_update_point", "routeId index position? speed? easing?") },
            { "route_attach", new Route(typeof(RouteCommand), "route", "route_attach", "routeId objectId keepWorld?") },
            { "route_play", new Route(typeof(RouteCommand), "route", "route_play", "routeId") },
            { "route_stop", new Route(typeof(RouteCommand), "route", "route_stop", "routeId") },
            { "character_walk_to", new Route(typeof(MovementCommand), "movement", "character_walk_to", "characterId destination speed? animation? faceDirection? endAnimation?") },
            { "character_follow_path", new Route(typeof(MovementCommand), "movement", "character_follow_path", "characterId points speed? loop?") },
            { "camera_follow", new Route(typeof(FollowCommand), "follow", "camera_follow", "target offset? smoothing? enabled?") },
            { "timeline_status", new Route(typeof(TimelineCommand), "timeline", "timeline_status", "") },
            { "timeline_tracks", new Route(typeof(TimelineCommand), "timeline", "timeline_tracks", "") },
            { "timeline_create_track", new Route(typeof(TimelineCommand), "timeline", "timeline_create_track", "target property") },
            { "timeline_set_keyframe", new Route(typeof(TimelineCommand), "timeline", "timeline_set_keyframe", "trackId time value interpolation?") },
            { "timeline_set_keyframes", new Route(typeof(TimelineCommand), "timeline", "timeline_set_keyframes", "trackId keys") },
            { "timeline_seek", new Route(typeof(TimelineCommand), "timeline", "timeline_seek", "time") },
            { "timeline_pause", new Route(typeof(TimelineCommand), "timeline", "timeline_pause", "") },
            { "timeline_delete_keyframe", new Route(typeof(TimelineCommand), "timeline", "timeline_delete_keyframe", "trackId time") },
            { "mmdd_motion_list", new Route(typeof(MmddCommand), "mmdd", "motion_list", "") },
            { "mmdd_motion_set", new Route(typeof(MmddCommand), "mmdd", "motion_set", "characterId enabled? speed? delay?") },
            { "mmdd_remove_motion", new Route(typeof(MmddCommand), "mmdd", "remove_motion", "characterId") },
            { "mmdd_set_range", new Route(typeof(MmddCommand), "mmdd", "set_range", "startFrame endFrame") },
            { "audio_catalog", new Route(typeof(AudioCommand), "audio", "audio_catalog", "") },
            { "sound_source_create", new Route(typeof(AudioCommand), "audio", "sound_source_create", "name path position?") },
            { "sound_source_set", new Route(typeof(AudioCommand), "audio", "sound_source_set", "objectId volume? loop?") },
            { "studio_status", new Route(typeof(AutomationCommand), "studio", "status", "") },
            { "studio_capabilities", new Route(typeof(AutomationCommand), "studio", "capabilities", "") },
            { "scene_inspect", new Route(typeof(AutomationCommand), "studio", "inspect", "include? depth?") },
            { "camera_setview", new Route(typeof(CameraCommand), "camera", "setview", "position? rotation? fov?") },
            { "camera_get_state", new Route(typeof(CameraCommand), "camera", "get_state", "") },
            { "camera_set_orbit", new Route(typeof(CameraCommand), "camera", "set_orbit", "target rotation distance fov?") },
            { "camera_set_world", new Route(typeof(CameraCommand), "camera", "set_world", "position lookAt? rotation? fov? roll?") },
            { "camera_object_get", new Route(typeof(CameraCommand), "camera", "object_get", "cameraId") },
            { "camera_object_set", new Route(typeof(CameraCommand), "camera", "object_set", "cameraId position? rotation? fov?") },
            { "camera_frame_character", new Route(typeof(CameraCommand), "camera", "frame_character", "characterId framing angle=front fov? margin=0.1") },
            { "camera_over_shoulder", new Route(typeof(CameraCommand), "camera", "over_shoulder", "foregroundId targetId shoulder offset? fov? targetBone?") },
            { "camera_switch", new Route(typeof(CameraCommand), "camera", "switch", "cameraId") },
            { "camera_free", new Route(typeof(CameraCommand), "camera", "free", "") },
            { "camera_getview", new Route(typeof(CameraCommand), "camera", "getview", "") },
            { "character_animation_list", new Route(typeof(CharacterAnimationCommand), "character_animation", "list", "search? group? category? offset=0 limit=50 refresh=false") },
            { "character_animation_get", new Route(typeof(CharacterAnimationCommand), "character_animation", "get", "characterId") },
            { "character_animation_set", new Route(typeof(CharacterAnimationCommand), "character_animation", "set", "characterId group category no speed=1") },
            { "character_animation_control", new Route(typeof(CharacterAnimationCommand), "character_animation", "control", "characterId mode") },
            { "animation_control_status", new Route(typeof(CharacterAnimationCommand), "character_animation", "status", "characterId?") },
            { "character_animation_commit", new Route(typeof(CharacterAnimationCommand), "character_animation", "commit", "characterId mmddPolicy=disable") },
            { "animation_commit_all", new Route(typeof(CharacterAnimationCommand), "character_animation", "commit_all", "characterIds? mmddPolicy=disable") },
            { "character_animation_set_time", new Route(typeof(CharacterAnimationCommand), "character_animation", "set_time", "characterId normalizedTime speed?") },
            { "get_clothing", new Route(typeof(ClothingCommand), "clothing", "get", "objectId includeAccessories=true") },
            { "set_clothing_state", new Route(typeof(ClothingCommand), "clothing", "set", "objectId category state expectedSceneRevision?") },
            { "set_clothing_all", new Route(typeof(ClothingCommand), "clothing", "set_all", "objectId state includeAccessories=false expectedSceneRevision?") },
            { "set_accessory_visibility", new Route(typeof(ClothingCommand), "clothing", "accessory", "objectId slot? all? visible=true expectedSceneRevision?") },
            { "set_clothing_preset", new Route(typeof(ClothingCommand), "clothing", "preset", "objectId preset? states? expectedSceneRevision?") },
            { "list_coordinates", new Route(typeof(ClothingCommand), "clothing", "coordinates", "objectId") },
            { "set_coordinate", new Route(typeof(ClothingCommand), "clothing", "coordinate", "objectId coordinate force=false resetClothes=false expectedSceneRevision?") },
            { "list_accessories", new Route(typeof(ClothingCommand), "clothing", "accessories", "objectId includeEmpty=false") },
            { "set_accessory_parent", new Route(typeof(ClothingCommand), "clothing", "accessory_parent", "objectId slot parentKey expectedSceneRevision?") },
            { "set_accessory_transform", new Route(typeof(ClothingCommand), "clothing", "accessory_transform", "objectId slot move? rotation? scale? expectedSceneRevision?") },
            { "get_expression", new Route(typeof(FaceCommand), "face", "get", "objectId") },
            { "set_expression", new Route(typeof(FaceCommand), "face", "set", "objectId eyes? eyebrow? mouth? eyesOpen? mouthOpen? eyebrowOpen? blink? eyesLook? neckLook? tears? tongue? blush? mouthFixed? eyesYure? hideEyesHighlight? expectedSceneRevision?") },
            { "hierarchy_attach", new Route(typeof(HierarchyCommand), "hierarchy", "attach", "childId parentId") },
            { "hierarchy_detach", new Route(typeof(HierarchyCommand), "hierarchy", "detach", "childId") },
            { "item_list_groups", new Route(typeof(ItemCommand), "item", "list-groups", "") },
            { "item_list_group", new Route(typeof(ItemCommand), "item", "list-group", "groupId") },
            { "item_list_category", new Route(typeof(ItemCommand), "item", "list-category", "groupId categoryId") },
            { "item_catalog", new Route(typeof(ItemCommand), "item", "catalog", "") },
            { "list_maps", new Route(typeof(StudioMapCommand), "map", "list", "") },
            { "set_map", new Route(typeof(StudioMapCommand), "map", "set", "no close=true expectedSceneRevision?") },
            { "mmdd_status", new Route(typeof(MmddCommand), "mmdd", "status", "") },
            { "mmdd_pause", new Route(typeof(MmddCommand), "mmdd", "pause", "") },
            { "mmdd_seek", new Route(typeof(MmddCommand), "mmdd", "seek", "frame") },
            { "mmdd_play", new Route(typeof(MmddCommand), "mmdd", "play", "") },
            { "mmdd_load_camera", new Route(typeof(MmddCommand), "mmdd", "load_camera", "path") },
            { "mmdd_record_camera", new Route(typeof(MmddCommand), "mmdd", "record_camera", "frame cameraIndex?") },
            { "mmdd_export_camera", new Route(typeof(MmddCommand), "mmdd", "export_camera", "path cameraIndex?") },
            { "mmdd_project_status", new Route(typeof(MmddCommand), "mmdd", "project_status", "") },
            { "mmdd_project_save", new Route(typeof(MmddCommand), "mmdd", "project_save", "") },
            { "mmdd_project_load", new Route(typeof(MmddCommand), "mmdd", "project_load", "") },
            { "mmdd_bake_pose", new Route(typeof(MmddCommand), "mmdd", "bake_pose", "characterId frame") },
            { "list_bones", new Route(typeof(PoseCommand), "pose", "bones", "objectId search? group?") },
            { "rotate_bone", new Route(typeof(PoseCommand), "pose", "rotate", "objectId bone rot mode=set expectedSceneRevision?") },
            { "reset_pose", new Route(typeof(PoseCommand), "pose", "reset", "objectId scope=all group? bone? disableFk=true expectedSceneRevision?") },
            { "list_poses", new Route(typeof(PoseCommand), "pose", "list_poses", "search? offset=0 limit=50") },
            { "save_pose", new Route(typeof(PoseCommand), "pose", "save_pose", "objectId name? expectedSceneRevision?") },
            { "load_pose", new Route(typeof(PoseCommand), "pose", "load_pose", "objectId fileName expectedSceneRevision?") },
            { "list_scenes", new Route(typeof(SceneCommand), "scene", "list", "search? offset=0 limit=50 order=modified_desc includeBackups=false") },
            { "save_scene", new Route(typeof(SceneCommand), "scene", "save", "fileName? overwrite=false expectedSceneRevision? ignoreAnimationControl=false animationPolicy=reject") },
            { "load_scene", new Route(typeof(SceneCommand), "scene", "load", "fileName confirmReplace backupCurrent=true expectedSceneRevision? ignoreAnimationControl=false") },
            { "new_scene", new Route(typeof(SceneCommand), "scene", "new", "confirmReplace backupCurrent=true ignoreAnimationControl=false") },
            { "object_get", new Route(typeof(SpatialCommand), "spatial", "object_get", "objectId include?") },
            { "get_world_transform", new Route(typeof(SpatialCommand), "spatial", "get_world_transform", "objectId") },
            { "get_bone_transform", new Route(typeof(SpatialCommand), "spatial", "get_bone_transform", "characterId bone space=world") },
            { "get_character_landmarks", new Route(typeof(SpatialCommand), "spatial", "get_character_landmarks", "characterId landmarks?") },
            { "get_bounds", new Route(typeof(SpatialCommand), "spatial", "get_bounds", "objectId includeChildren=true") },
            { "world_to_screen", new Route(typeof(SpatialCommand), "spatial", "world_to_screen", "positions cameraId?") },
            { "measure_distance", new Route(typeof(SpatialCommand), "spatial", "measure_distance", "from to") },
            { "ping", new Route(typeof(PingCommand), "ping", "", "message=test") },
            { "tree", new Route(typeof(TreeCommand), "tree", "", "depth=1 objectId?") },
            { "add_item", new Route(typeof(AddCommand), "add", "item", "group category itemId") },
            { "add_light", new Route(typeof(AddCommand), "add", "light", "lightId") },
            { "update_transform", new Route(typeof(UpdateCommand), "update", "transform", "objectId position? rotation? scale?") },
            { "add_character", new Route(typeof(AddCommand), "add", "character", "path sex") },
            { "add_folder", new Route(typeof(AddCommand), "add", "folder", "name") },
            { "add_camera", new Route(typeof(AddCommand), "add", "camera", "name") },
            { "update_color", new Route(typeof(UpdateCommand), "update", "color", "objectId color? colorIndex? alpha?") },
            { "update_visibility", new Route(typeof(UpdateCommand), "update", "visibility", "objectId visible") },
            { "update_light", new Route(typeof(UpdateCommand), "update", "light", "objectId intensity? range? spotAngle? enable? color? shadow? drawTarget?") },
            { "list_light_types", new Route(typeof(LightingCommand), "lighting", "list_light_types", "") },
            { "get_light", new Route(typeof(LightingCommand), "lighting", "get_light", "objectId") },
            { "light_aim_at", new Route(typeof(LightingCommand), "lighting", "light_aim_at", "lightId target") },
            { "lighting_get", new Route(typeof(LightingCommand), "lighting", "lighting_get", "") },
            { "character_light_set", new Route(typeof(LightingCommand), "lighting", "character_light_set", "color? intensity? rotation? shadow?") },
            { "map_lighting_set", new Route(typeof(LightingCommand), "lighting", "map_lighting_set", "sunType? mapLightType?") },
            { "list_map_lighting_presets", new Route(typeof(LightingCommand), "lighting", "list_map_lighting_presets", "") },
            { "list_backgrounds", new Route(typeof(LightingCommand), "lighting", "list_backgrounds", "") },
            { "set_background", new Route(typeof(LightingCommand), "lighting", "set_background", "fileName? visible?") },
            { "set_frame", new Route(typeof(LightingCommand), "lighting", "set_frame", "fileName? visible?") },
            { "lighting_apply_preset", new Route(typeof(LightingCommand), "lighting", "lighting_apply_preset", "preset") },
            { "effects_get", new Route(typeof(EffectsCommand), "effects", "effects_get", "") },
            { "effects_set", new Route(typeof(EffectsCommand), "effects", "effects_set", "bloom? fog? dof? ambientOcclusion? vignette? sunShafts? colorCorrection?") },
            { "camera_focus", new Route(typeof(EffectsCommand), "effects", "camera_focus", "target aperture? focalSize? follow=false") },
            { "kinematics_get", new Route(typeof(IKCommand), "ik", "kinematics_get", "characterId") },
            { "kinematics_set", new Route(typeof(IKCommand), "ik", "kinematics_set", "characterId mode") },
            { "list_ik_targets", new Route(typeof(IKCommand), "ik", "list_ik_targets", "characterId") },
            { "set_ik_target", new Route(typeof(IKCommand), "ik", "set_ik_target", "characterId target position? rotation? space=world enabled?") },
            { "list_hand_poses", new Route(typeof(IKCommand), "ik", "list_hand_poses", "") },
            { "set_hand_pose", new Route(typeof(IKCommand), "ik", "set_hand_pose", "characterId side poseId") },
            { "look_at", new Route(typeof(GazeCommand), "gaze", "look_at", "characterId target mode=both follow=false") },
            { "look_at_reset", new Route(typeof(GazeCommand), "gaze", "look_at_reset", "characterId") },
            { "list_attachment_points", new Route(typeof(AttachmentCommand), "attachment", "list_attachment_points", "characterId") },
            { "attach_to_bone", new Route(typeof(AttachmentCommand), "attachment", "attach_to_bone", "objectId characterId bone keepWorld=true localPosition? localRotation?") },
            { "constraint_create", new Route(typeof(ConstraintCommand), "constraint", "constraint_create", "source target position=true rotation=true scale=false keepOffset=true") },
            { "constraint_list", new Route(typeof(ConstraintCommand), "constraint", "constraint_list", "") },
            { "constraint_delete", new Route(typeof(ConstraintCommand), "constraint", "constraint_delete", "constraintId") },
            { "duplicate_object", new Route(typeof(TransferCommand), "transfer", "duplicate_object", "objectId count=1 offset? includeChildren=true") },
            { "rename_object", new Route(typeof(TransferCommand), "transfer", "rename_object", "objectId name") },
            { "copy_transform", new Route(typeof(TransferCommand), "transfer", "copy_transform", "sourceId targetIds position=true rotation=true scale=true space=local") },
            { "copy_pose", new Route(typeof(TransferCommand), "transfer", "copy_pose", "sourceCharacterId targetCharacterIds includeFK=true includeIK=true includeHands=true includeExpression=false") },
            { "mirror_pose", new Route(typeof(TransferCommand), "transfer", "mirror_pose", "characterId direction=swap") },
            { "skybox_get", new Route(typeof(SkyboxCommand), "skybox", "skybox_get", "") },
            { "skybox_set", new Route(typeof(SkyboxCommand), "skybox", "skybox_set", "preset? rotation? exposure?") },
            { "camera_shot_reverse_shot", new Route(typeof(CinemaCommand), "cinema", "camera_shot_reverse_shot", "actorA actorB options?") },
            { "camera_path_create", new Route(typeof(CinemaCommand), "cinema", "camera_path_create", "points duration easing? lookAt? fov? loop? cameraName?") },
            { "camera_path_play", new Route(typeof(CinemaCommand), "cinema", "camera_path_play", "pathId? speed?") },
            { "camera_path_stop", new Route(typeof(CinemaCommand), "cinema", "camera_path_stop", "") },
            { "camera_path_status", new Route(typeof(CinemaCommand), "cinema", "camera_path_status", "") },
            { "camera_path_delete", new Route(typeof(CinemaCommand), "cinema", "camera_path_delete", "pathId?") },
            { "snap_to_ground", new Route(typeof(StagingCommand), "staging", "snap_to_ground", "objectId offset? maxDistance? dryRun? fallbackToPlane? planeY?") },
            { "arrange_characters", new Route(typeof(StagingCommand), "staging", "arrange_characters", "ids layout=line spacing? radius? center? rotation? faceCenter?") },
            { "character_sit", new Route(typeof(StagingCommand), "staging", "character_sit", "characterId seat") },
            { "scene_validate", new Route(typeof(StagingCommand), "staging", "scene_validate", "checks?") },
            { "scene_dependencies", new Route(typeof(StagingCommand), "staging", "scene_dependencies", "fileName") },
            { "character_navigate", new Route(typeof(NavigationCommand), "navigation", "character_navigate", "characterId destination options?") },
            { "delete", new Route(typeof(DeleteCommand), "delete", "", "objectId") },
        };

        internal static bool Supports(string tool) => tool != null && Routes.ContainsKey(tool);

        private static readonly Regex Identifier = new Regex("^[a-zA-Z_][a-zA-Z0-9_]*$");

        internal static JObject Build(BatchOperation op, IDictionary<string, JObject> refs, bool dryRun, string version)
        {
            if (op?.tool == null || !Routes.TryGetValue(op.tool, out var route))
                throw new CommandException("INVALID_COMMAND", "Unknown or unsupported batch tool: " + op?.tool);
            if (op.@ref != null && (!Identifier.IsMatch(op.@ref) || refs.ContainsKey(op.@ref)))
                throw new CommandException("INVALID_REFERENCE", "Expected a unique identifier: " + op.@ref);
            var args = op.args == null ? new JObject() : (JObject)op.args.DeepClone();
            // The architecture example uses characterId, while set_expression takes objectId.
            if (route.Family == "face" && args["characterId"] != null && args["objectId"] == null)
            {
                args["objectId"] = args["characterId"];
                args.Remove("characterId");
            }
            var result = new JObject { ["type"] = route.Family };
            if (route.Command != "") result["command"] = route.Command;
            if (route.Family == "studio") result["mcpVersion"] = version;
            if ((op.tool == "new_scene" || op.tool == "load_scene") &&
                (args["confirmReplace"]?.Type != JTokenType.Boolean || !(bool)args["confirmReplace"]))
                throw new CommandException("CONFIRMATION_REQUIRED", "Scene replacement requires literal confirmReplace=true.");
            var extra = new HashSet<string>(args.Properties().Select(p => p.Name));
            foreach (var field in route.Fields)
            {
                var parts = field.Split('=');
                var name = parts[0].TrimEnd('?');
                extra.Remove(name);
                var wire = route.WireName(name);
                var expected = route.Dto.GetField(wire).FieldType;
                var value = args[name];
                if (value == null || value.Type == JTokenType.Null)
                {
                    if (field.EndsWith("?")) continue;
                    if (parts.Length == 1) throw new CommandException("INVALID_ARGUMENT", "Missing " + name);
                    value = expected == typeof(string) ? new JValue(parts[1]) : JToken.Parse(parts[1]);
                }
                result[wire] = Resolve(value, expected, name, refs, dryRun,
                    op.tool == "character_light_set" && name == "rotation" ? 2 : 3);
            }
            if (extra.Count != 0) throw new CommandException("INVALID_ARGUMENT", "Unknown argument: " + extra.First());
            if (op.tool == "update_transform" && result["pos"] == null && result["rot"] == null && result["scale"] == null)
                throw new CommandException("INVALID_ARGUMENT", "Supply position, rotation or scale.");
            Validate(op.tool, result, dryRun);
            return result;
        }

        private static void Validate(string tool, JObject request, bool dryRun)
        {
            Action<string, string[]> choice = (name, options) =>
            {
                var value = request.Value<string>(name);
                if (value != null && !(dryRun && value.StartsWith("$")) && !options.Contains(value))
                    throw new CommandException("INVALID_ARGUMENT", "Invalid " + name + " for " + tool);
            };
            Action<string, int, int> range = (field, min, max) =>
            {
                if (request[field]?.Type == JTokenType.Integer && ((int)request[field] < min || (int)request[field] > max))
                    throw new CommandException("INVALID_ARGUMENT", field + " must be " + min + "-" + max + ".");
            };
            if (tool == "list_character_cards" || tool == "accessory_catalog")
            {
                range("limit", 1, 200);
                range("offset", 0, int.MaxValue);
            }
            if (tool == "camera_path_create")
            {
                choice("easing", new[] { "linear", "cubic", "easeInOut" });
                if ((request["points"] is JArray points && (points.Count < 2 || points.Count > 256)) ||
                    (request["duration"].Type != JTokenType.String && (float)request["duration"] <= 0))
                    throw new CommandException("INVALID_ARGUMENT", "Use 2-256 path points and a positive duration.");
            }
            if (tool == "character_sit" && request["seat"] is JObject seat &&
                (seat["position"] != null) == (seat["objectId"] != null))
                throw new CommandException("INVALID_ARGUMENT", "Choose a seat object or position.");
            if (tool == "arrange_characters") choice("layout", new[] { "line", "arc", "semicircle", "circle", "triangle", "grid" });
            if (tool == "physics_settle") range("frames", 1, 300);
            if (tool == "undo" || tool == "redo") range("steps", 1, 100);
            if (tool.StartsWith("accessory_", StringComparison.Ordinal))
            {
                range("slot", 0, int.MaxValue);
                range("colorIndex", 0, int.MaxValue);
                range("itemId", 0, int.MaxValue);
            }
            if ((tool == "physics_set" && request["hair"] == null && request["skirt"] == null &&
                request["bustLeft"] == null && request["bustRight"] == null) ||
                (tool == "constraint_update" && request["position"] == null && request["rotation"] == null && request["scale"] == null) ||
                (tool == "item_material_set" && request["emissionColor"] == null && request["emissionPower"] == null &&
                    request["lineColor"] == null && request["lineWidth"] == null && request["texturePath"] == null))
                throw new CommandException("INVALID_ARGUMENT", "Supply a channel for " + tool + ".");
            if (tool == "duplicate_object" && request["count"].Type == JTokenType.Integer &&
                ((int)request["count"] < 1 || (int)request["count"] > 20))
                throw new CommandException("INVALID_ARGUMENT", "count must be 1-20.");
            if (tool == "kinematics_set") choice("mode", new[] { "animation", "fk", "ik", "fkik" });
            if (tool == "set_hand_pose") choice("side", new[] { "left", "right" });
            if (tool == "look_at") choice("mode", new[] { "eyes", "neck", "both" });
            if (tool == "lighting_apply_preset") choice("preset", new[] { "portrait", "studio", "sunset", "night" });
            if (tool == "mirror_pose") choice("direction", new[] { "left_to_right", "right_to_left", "swap" });
            if (tool == "copy_transform" || tool == "set_ik_target") choice("space", new[] { "world", "local" });
            if (tool == "save_scene")
                choice("animationPolicy", new[] { "reject", "commit_builtin", "restore", "preserve_mmdd", "bake_pose" });
            if (tool == "character_animation_control") choice("mode", new[] { "builtin", "restore" });
            if (request["mmddPolicy"] != null) choice("mmddPolicy", new[] { "disable", "detach", "reject" });
            if (tool == "add_character")
            {
                var sex = request.Value<string>("sex");
                if (!(dryRun && sex.StartsWith("$")) && sex.ToLowerInvariant() != "male" && sex.ToLowerInvariant() != "female")
                    throw new CommandException("INVALID_ARGUMENT", "Expected male or female.");
                var path = request.Value<string>("path");
                if (!(dryRun && path.StartsWith("$")) && !System.IO.File.Exists(path))
                    throw new CommandException("FILE_NOT_FOUND", "Character card not found.");
            }
            foreach (var field in new[] { "id", "objectId", "characterId", "depth", "frame", "normalizedTime", "speed" })
            {
                var value = request[field];
                if (value == null || value.Type == JTokenType.String) continue;
                if ((float)value < 0 || (field == "speed" && tool.StartsWith("character_animation_") && (float)value > 3))
                    throw new CommandException("INVALID_ARGUMENT", "Invalid " + field + " for " + tool);
            }
            if (dryRun && tool == "update_transform" && request["id"].Type == JTokenType.Integer)
                TransformResolver.Find((int)request["id"]);
        }

        private static JToken Resolve(JToken value, Type expected, string name, IDictionary<string, JObject> refs, bool dryRun, int length = 3)
        {
            if (value.Type == JTokenType.String && ((string)value).StartsWith("$"))
            {
                var path = ((string)value).Substring(1).Split('.');
                if (path.Length < 2 || path.Any(p => p.Length == 0) || !refs.TryGetValue(path[0], out var source))
                    throw new CommandException("INVALID_REFERENCE", "Unresolved reference: " + value);
                if (dryRun) return value.DeepClone();
                JToken current = source;
                if (source[path[1]] == null && source["data"] is JObject data) current = data;
                foreach (var part in path.Skip(1))
                {
                    if (current is JObject obj) current = obj[part];
                    else if (current is JArray array && int.TryParse(part, out int i) && i >= 0 && i < array.Count) current = array[i];
                    else current = null;
                    if (current == null) throw new CommandException("INVALID_REFERENCE", "Missing result field: " + value);
                }
                value = current;
            }
            expected = Nullable.GetUnderlyingType(expected) ?? expected;
            if (expected.IsArray && value is JArray items)
            {
                if (expected == typeof(float[]) && items.Count != length &&
                    !((name == "color" || name == "thresholdColor" || name == "emissionColor" || name == "lineColor") && items.Count == 4))
                    throw new CommandException("INVALID_ARGUMENT", "Invalid vector length for " + name);
                return new JArray(items.Select(item => Resolve(item, expected.GetElementType(), name, refs, dryRun)));
            }
            if (expected == typeof(object) && name == "points")
            {
                if (value is JObject point && point.Count == 1 && point["position"] != null)
                    return new JObject { ["position"] = Resolve(point["position"], typeof(float[]), "position", refs, dryRun) };
                return Resolve(value, typeof(float[]), "points", refs, dryRun);
            }
            if (expected == typeof(object) && name == "value")
                return Resolve(value, value is JArray ? typeof(float[]) : typeof(float), name, refs, dryRun, value is JArray v && v.Count == 4 ? 4 : 3);
            if (value is JObject target && ((expected == typeof(TargetRef) && target["objectId"] != null) ||
                (expected == typeof(RoutePoint) && target["position"] != null) ||
                (expected == typeof(AnimationRef) && target["group"] != null && target["category"] != null && target["no"] != null) ||
                (expected == typeof(TimelineKey) && target["time"] != null && target["value"] != null) ||
                (expected.Namespace == typeof(EffectsCommand).Namespace && expected.Name.EndsWith("Settings", StringComparison.Ordinal))))
            {
                var resolved = new JObject();
                foreach (var property in target.Properties())
                {
                    var type = expected.GetProperty(property.Name)?.PropertyType;
                    if (type == null) throw new CommandException("INVALID_ARGUMENT", "Unknown " + name + " field: " + property.Name);
                    resolved[property.Name] = Resolve(property.Value, type, property.Name, refs, dryRun);
                }
                return resolved;
            }
            if (expected == typeof(Dictionary<string, string>) && value is JObject states)
            {
                var resolved = new JObject();
                foreach (var property in states.Properties())
                    resolved[property.Name] = Resolve(property.Value, typeof(string), property.Name, refs, dryRun);
                return resolved;
            }
            if ((expected == typeof(bool) && value.Type == JTokenType.Boolean) ||
                (expected == typeof(string) && value.Type == JTokenType.String) ||
                (expected == typeof(int) && value.Type == JTokenType.Integer && int.TryParse(value.ToString(), out _)) ||
                (expected == typeof(float) && (value.Type == JTokenType.Float || value.Type == JTokenType.Integer) &&
                 !float.IsNaN((float)value) && !float.IsInfinity((float)value)))
                return value.DeepClone();
            throw new CommandException("INVALID_ARGUMENT", "Invalid value for " + name);
        }
    }
}
