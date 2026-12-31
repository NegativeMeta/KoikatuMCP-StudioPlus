// Offline contract check. No host, sockets, Studio or tool invocations.
extern alias plugin;
using System.Reflection;
using System.Text.Json;
using KKStudioSocket.Models.Requests;
using KoikatuMCP.Services;
using KoikatuMCP.Tools;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

using var services = new ServiceCollection().AddTransient<WebSocketService>().BuildServiceProvider();
var options = new McpServerToolCreateOptions { Services = services };
var tools = typeof(KoikatuCameraTools).Assembly.GetTypes()
    .Where(t => t.IsDefined(typeof(McpServerToolTypeAttribute)))
    .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
    .Where(m => m.IsDefined(typeof(McpServerToolAttribute)))
    .Select(m => McpServerTool.Create(m, (object?)null, options).ProtocolTool)
    .ToDictionary(tool => tool.Name, tool => tool.InputSchema);

// Baseline from the 1.2.2 inventory. A count alone would miss a rename.
var legacy = """
    ping tree add_item add_light update_transform add_character add_folder add_camera update_color update_visibility update_light delete
    camera_setview camera_switch camera_free camera_getview
    list_scenes save_scene load_scene new_scene
    hierarchy_attach hierarchy_detach
    item_list_groups item_list_group item_list_category item_catalog
    list_maps set_map
    get_clothing set_clothing_state set_clothing_all set_accessory_visibility set_clothing_preset list_coordinates set_coordinate list_accessories set_accessory_parent set_accessory_transform
    get_expression set_expression
    list_bones rotate_bone reset_pose list_poses save_pose load_pose
    character_animation_list character_animation_get character_animation_set character_animation_control
    mmdd_status mmdd_pause mmdd_seek mmdd_play mmdd_load_camera mmdd_record_camera mmdd_export_camera
    screenshot
    """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
var missing = legacy.Except(tools.Keys).ToArray();
if (missing.Length != 0 || tools.Count != 201)
    throw new Exception($"Expected 201 tools, got {tools.Count}. Missing legacy tools: {string.Join(", ", missing)}");

void Check(string tool, string parameters, string required = "")
{
    var mandatory = tools[tool].TryGetProperty("required", out var fields)
        ? string.Join(" ", fields.EnumerateArray().Select(f => f.GetString())) : "";
    if (mandatory != required) throw new Exception($"Unexpected required fields for {tool}: {mandatory}");
    var names = tools[tool].GetProperty("properties").EnumerateObject().Select(p => p.Name);
    var actual = string.Join(" ", names);
    if (actual != parameters) throw new Exception($"Unexpected parameters for {tool}: {actual}");
}

Check("list_character_cards", "search folder sex offset limit", "");
Check("character_card_info", "path", "path");
Check("character_card_preview", "path", "path");
Check("character_replace", "characterId path preserveTransform preservePose preserveAnimation", "characterId path");
Check("character_info", "characterId", "characterId");
Check("character_height_get", "characterId", "characterId");
Check("physics_get", "characterId", "characterId");
Check("physics_set", "characterId hair skirt bustLeft bustRight", "characterId");
Check("physics_reset", "characterId", "characterId");
Check("physics_settle", "characterIds frames", "");
Check("item_properties_get", "objectId", "objectId");
Check("item_material_set", "objectId emissionColor emissionPower lineColor lineWidth texturePath", "objectId");
Check("material_list", "objectId", "objectId");
Check("material_properties", "objectId renderer material", "objectId renderer material");
Check("material_set", "objectId renderer material property value", "objectId renderer material property value");
Check("material_shader_set", "objectId renderer material shader", "objectId renderer material shader");
Check("accessory_catalog", "category search offset limit", "");
Check("accessory_add", "characterId category itemId slot parent", "characterId category itemId");
Check("accessory_replace", "characterId slot category itemId", "characterId slot category itemId");
Check("accessory_remove", "characterId slot", "characterId slot");
Check("accessory_color_set", "characterId slot colorIndex color", "characterId slot colorIndex color");
Check("coordinate_load", "characterId path", "characterId path");
Check("coordinate_save", "characterId fileName", "characterId fileName");
Check("history_status", "", "");
Check("undo", "steps", "");
Check("redo", "steps", "");
Check("scene_checkpoint", "name", "");
Check("scene_restore_checkpoint", "checkpointId", "checkpointId");
Check("import_scene", "fileName expectedSceneRevision backupCurrent", "fileName");
Check("scene_template_list", "", "");
Check("scene_template_save", "name operations", "name operations");
Check("scene_template_apply", "template bindings", "template bindings");
Check("constraint_update", "constraintId position rotation scale", "constraintId");

Check("route_create", "name points loop orient", "name points");
Check("route_get", "routeId", "routeId");
Check("route_update_point", "routeId index position speed easing", "routeId index");
Check("route_attach", "routeId objectId keepWorld", "routeId objectId");
Check("route_play", "routeId", "routeId");
Check("route_stop", "routeId", "routeId");
Check("character_walk_to", "characterId destination speed animation faceDirection endAnimation", "characterId destination");
Check("character_follow_path", "characterId points speed loop", "characterId points");
Check("camera_follow", "target offset smoothing enabled", "target");
Check("timeline_status", "");
Check("timeline_tracks", "");
Check("timeline_create_track", "target property", "target property");
Check("timeline_set_keyframe", "trackId time value interpolation", "trackId time value");
Check("timeline_set_keyframes", "trackId keys", "trackId keys");
Check("timeline_seek", "time", "time");
Check("timeline_play", "start end loop");
Check("timeline_pause", "");
Check("timeline_delete_keyframe", "trackId time", "trackId time");
Check("mmdd_load_motion", "characterId path replace enabled", "characterId path");
Check("mmdd_load_morph", "characterId path", "characterId path");
Check("mmdd_motion_list", "");
Check("mmdd_motion_set", "characterId enabled speed delay", "characterId");
Check("mmdd_remove_motion", "characterId", "characterId");
Check("mmdd_set_range", "startFrame endFrame", "startFrame endFrame");
Check("mmdd_load_audio", "path", "path");
Check("video_export", "outputPath source start end fps width height", "outputPath source start end fps width height");
Check("camera_shot_reverse_shot", "actorA actorB options", "actorA actorB");
Check("camera_path_create", "points duration easing lookAt fov loop cameraName", "points duration");
Check("camera_path_play", "pathId speed");
Check("camera_path_stop", "");
Check("camera_path_status", "");
Check("camera_path_delete", "pathId");
Check("snap_to_ground", "objectId offset maxDistance dryRun fallbackToPlane planeY", "objectId");
Check("arrange_characters", "ids layout spacing radius center rotation faceCenter", "ids");
Check("character_sit", "characterId seat", "characterId seat");
Check("scene_validate", "checks");
Check("render_sequence", "outputDir start end fps width height source prefix expectedSceneRevision", "outputDir start end fps");
Check("scene_dependencies", "fileName", "fileName");
Check("character_navigate", "characterId destination options", "characterId destination");
Check("video_status", "");
Check("video_cancel", "");
Check("audio_catalog", "");
Check("sound_source_create", "name path position", "name path");
Check("sound_source_set", "objectId volume loop", "objectId");
Check("audio_play", "objectId", "objectId");
Check("capture_at_time", "source time frame width height", "source");
Check("camera_get_state", "");
Check("camera_set_orbit", "target rotation distance fov", "target rotation distance");
Check("camera_set_world", "position lookAt rotation fov roll", "position");
Check("camera_object_get", "cameraId", "cameraId");
Check("camera_object_set", "cameraId position rotation fov", "cameraId");
Check("camera_frame_character", "characterId framing angle fov margin", "characterId framing");
Check("camera_over_shoulder", "foregroundId targetId shoulder offset fov targetBone", "foregroundId targetId shoulder");
Check("object_get", "objectId include", "objectId");
Check("get_world_transform", "objectId", "objectId");
Check("get_bone_transform", "characterId bone space", "characterId bone");
Check("get_character_landmarks", "characterId landmarks", "characterId");
Check("get_bounds", "objectId includeChildren", "objectId");
Check("world_to_screen", "positions cameraId", "positions");
Check("measure_distance", "from to", "from to");
Check("capture_frame", "width height waitFrames hideUI mark");
Check("update_color", "objectId color colorIndex alpha", "objectId");
Check("update_light", "objectId intensity range spotAngle enable color shadow drawTarget", "objectId");
Check("list_light_types", "");
Check("get_light", "objectId", "objectId");
Check("light_aim_at", "lightId target", "lightId target");
Check("lighting_get", "");
Check("character_light_set", "color intensity rotation shadow");
Check("map_lighting_set", "sunType mapLightType");
Check("list_map_lighting_presets", "");
Check("list_backgrounds", "");
Check("set_background", "fileName visible");
Check("set_frame", "fileName visible");
Check("lighting_apply_preset", "preset", "preset");
Check("effects_get", "");
Check("effects_set", "bloom fog dof ambientOcclusion vignette sunShafts colorCorrection");
Check("camera_focus", "target aperture focalSize follow", "target");
Check("kinematics_get", "characterId", "characterId");
Check("kinematics_set", "characterId mode", "characterId mode");
Check("list_ik_targets", "characterId", "characterId");
Check("set_ik_target", "characterId target position rotation space enabled", "characterId target");
Check("list_hand_poses", "");
Check("set_hand_pose", "characterId side poseId", "characterId side poseId");
Check("look_at", "characterId target mode follow", "characterId target");
Check("look_at_reset", "characterId", "characterId");
Check("list_attachment_points", "characterId", "characterId");
Check("attach_to_bone", "objectId characterId bone keepWorld localPosition localRotation", "objectId characterId bone");
Check("constraint_create", "source target position rotation scale keepOffset", "source target");
Check("constraint_list", "");
Check("constraint_delete", "constraintId", "constraintId");
Check("duplicate_object", "objectId count offset includeChildren", "objectId");
Check("rename_object", "objectId name", "objectId name");
Check("copy_transform", "sourceId targetIds position rotation scale space", "sourceId targetIds");
Check("copy_pose", "sourceCharacterId targetCharacterIds includeFK includeIK includeHands includeExpression", "sourceCharacterId targetCharacterIds");
Check("mirror_pose", "characterId direction", "characterId");
Check("skybox_get", "");
Check("skybox_set", "preset rotation exposure");
Check("screenshot", "width height transparency mark");
Check("camera_setview", "position rotation fov");
Check("camera_getview", "");
Check("camera_switch", "cameraId", "cameraId");
Check("camera_free", "");

Check("animation_control_status", "characterId");
Check("character_animation_commit", "characterId mmddPolicy", "characterId");
Check("character_animation_set_time", "characterId normalizedTime speed", "characterId normalizedTime");
Check("animation_commit_all", "characterIds mmddPolicy");
Check("save_scene", "fileName overwrite expectedSceneRevision ignoreAnimationControl animationPolicy");
Check("load_scene", "fileName confirmReplace backupCurrent expectedSceneRevision ignoreAnimationControl", "fileName confirmReplace");
Check("new_scene", "confirmReplace backupCurrent ignoreAnimationControl", "confirmReplace");
foreach (var name in new[] { "mmdd_project_save", "mmdd_project_load", "mmdd_project_status", "studio_status", "studio_capabilities" })
    Check(name, "");
Check("mmdd_bake_pose", "characterId frame", "characterId frame");
Check("scene_inspect", "include depth");
Check("batch_execute", "operations expectedSceneRevision mode dryRun expectedMutationRevision", "operations");
Check("operation_status", "operationId", "operationId");
Check("operation_cancel", "operationId", "operationId");
Check("wait_for_idle", "timeoutMs");

JsonElement Default(string tool, string field) => tools[tool].GetProperty("properties").GetProperty(field).GetProperty("default");
if (Default("arrange_characters", "layout").GetString() != "line" ||
    Default("render_sequence", "source").GetString() != "timeline")
    throw new Exception("Unexpected staging defaults.");
var cinema = JsonSerializer.SerializeToElement(new CinemaCommand {
    type = "cinema", command = "camera_path_create", duration = 1,
    points = [new[] { 0, 1, 2 }, new { position = new[] { 4, 5, 6 } }],
    lookAt = new TargetRef { objectId = 0, bone = "head" }
}, new JsonSerializerOptions { IncludeFields = true });
if (cinema.GetProperty("points")[1].GetProperty("position")[2].GetInt32() != 6 ||
    cinema.GetProperty("lookAt").GetProperty("objectId").GetInt32() != 0)
    throw new Exception("Lost a mixed path point or zero object ID.");
if (Default("list_character_cards", "limit").GetInt32() != 50 ||
    Default("accessory_catalog", "offset").GetInt32() != 0 ||
    !Default("character_replace", "preserveTransform").GetBoolean() ||
    !Default("character_replace", "preservePose").GetBoolean() ||
    !Default("character_replace", "preserveAnimation").GetBoolean() ||
    Default("physics_settle", "frames").GetInt32() != 30 ||
    Default("undo", "steps").GetInt32() != 1 || Default("redo", "steps").GetInt32() != 1 ||
    !Default("import_scene", "backupCurrent").GetBoolean())
    throw new Exception("Unexpected finishing tool defaults.");
if (Default("character_animation_commit", "mmddPolicy").GetString() != "disable" ||
    Default("animation_commit_all", "mmddPolicy").GetString() != "disable" ||
    Default("save_scene", "animationPolicy").GetString() != "reject" ||
    Default("save_scene", "ignoreAnimationControl").GetBoolean() ||
    Default("batch_execute", "mode").GetString() != "stop_on_error" ||
    Default("batch_execute", "dryRun").GetBoolean() ||
    Default("wait_for_idle", "timeoutMs").GetInt32() != 30000)
    throw new Exception("Unexpected automation defaults.");

var operation = tools["batch_execute"].GetProperty("properties").GetProperty("operations").GetProperty("items");
if (operation.GetProperty("required")[0].GetString() != "tool") throw new Exception("BatchOperation requires tool.");
foreach (var name in new[] { "tool", "ref", "args" }) operation.GetProperty("properties").GetProperty(name);
var batch = JsonSerializer.Deserialize<BatchOperation[]>("""
    [{"tool":"add_folder","ref":"root","args":{"name":"Folder"}},
     {"tool":"update_transform","args":{"objectId":"$root.objectId","position":[1,2,3]}}]
    """)!;
var wire = JsonSerializer.SerializeToElement(new BatchCommand {
    type = "batch", operations = batch, expectedMutationRevision = 0
}, new JsonSerializerOptions { IncludeFields = true });
if (wire.GetProperty("operations")[0].GetProperty("ref").GetString() != "root" ||
    wire.GetProperty("operations")[1].GetProperty("args").GetProperty("objectId").GetString() != "$root.objectId" ||
    wire.GetProperty("expectedMutationRevision").GetInt32() != 0)
    throw new Exception("Batch wire format lost an ID, revision or reference.");

var capture = tools["capture_frame"].GetProperty("properties");
if (capture.GetProperty("width").GetProperty("default").GetInt32() != 854 ||
    capture.GetProperty("height").GetProperty("default").GetInt32() != 480 ||
    capture.GetProperty("waitFrames").GetProperty("default").GetInt32() != 1 ||
    !capture.GetProperty("hideUI").GetProperty("default").GetBoolean() ||
    capture.GetProperty("mark").GetProperty("default").GetBoolean())
    throw new Exception("Unexpected capture defaults.");

var reference = tools["measure_distance"].GetProperty("properties").GetProperty("from");
if (reference.GetProperty("required")[0].GetString() != "objectId")
    throw new Exception("TargetRef requires objectId.");
foreach (var name in new[] { "objectId", "bone", "offset" })
    reference.GetProperty("properties").GetProperty(name);
var target = JsonSerializer.Deserialize<TargetRef>("""{"objectId":12,"bone":"cf_j_head","offset":[0,0.05,0]}""");
if (target?.objectId != 12 || target.bone != "cf_j_head" || target.offset?[1] != 0.05f)
    throw new Exception("TargetRef did not deserialize correctly.");
if (Default("look_at", "mode").GetString() != "both" || Default("camera_focus", "follow").GetBoolean() ||
    Default("set_ik_target", "space").GetString() != "world" || !Default("attach_to_bone", "keepWorld").GetBoolean() ||
    Default("constraint_create", "scale").GetBoolean() || !Default("constraint_create", "keepOffset").GetBoolean() ||
    Default("duplicate_object", "count").GetInt32() != 1 || !Default("duplicate_object", "includeChildren").GetBoolean() ||
    Default("copy_transform", "space").GetString() != "local" || Default("copy_pose", "includeExpression").GetBoolean() ||
    Default("mirror_pose", "direction").GetString() != "swap")
    throw new Exception("Unexpected lighting or direction defaults.");

var wireOptions = new JsonSerializerOptions { IncludeFields = true };
var routeJson = JsonSerializer.Serialize(new RouteCommand {
    type = "route", command = "route_create", name = "A", loop = false, orient = true,
    points = [new() { position = [1, 2, 3], speed = 4, easing = "linear" }, new() { position = [4, 5, 6] }]
}, wireOptions);
var routeDto = JsonSerializer.Deserialize<plugin::KKStudioSocket.Models.Requests.RouteCommand>(routeJson, wireOptions)!;
if (routeDto.points[1].position[2] != 6 || routeDto.points[0].easing != "linear" || routeDto.loop != false ||
    Default("capture_at_time", "width").GetInt32() != 854 || Default("capture_at_time", "height").GetInt32() != 480)
    throw new Exception("Route or capture contract mismatch.");
foreach (var (tool, field, keys) in new[] {
    ("route_create", "points", "position speed easing"), ("timeline_set_keyframes", "keys", "time value interpolation") })
{
    var nested = tools[tool].GetProperty("properties").GetProperty(field).GetProperty("items");
    if (string.Join(" ", nested.GetProperty("properties").EnumerateObject().Select(p => p.Name)) != keys)
        throw new Exception("Missing nested schema for " + tool);
}

// Compare public schema with the actual serialized nested fields on both sides.
var fx = tools["effects_set"].GetProperty("properties");
foreach (var (name, keys) in new Dictionary<string, string> {
    ["bloom"] = "enabled intensity blur threshold", ["fog"] = "enabled color height startDistance",
    ["dof"] = "enabled aperture focalSize", ["ambientOcclusion"] = "enabled color radius",
    ["vignette"] = "enabled", ["sunShafts"] = "enabled color thresholdColor caster", ["colorCorrection"] = "no blend"
})
{
    var fields = fx.GetProperty(name).GetProperty("properties").EnumerateObject().Select(p => p.Name);
    var settings = typeof(plugin::KKStudioSocket.Models.Requests.EffectsCommand).GetField(name)!.FieldType;
    if (string.Join(" ", fields) != keys || !settings.GetProperties().Select(p => p.Name).SequenceEqual(keys.Split(' ')))
        throw new Exception("Unexpected settings for " + name);
}
var json = JsonSerializer.Serialize(new EffectsCommand {
    type = "effects", command = "effects_set", bloom = new() { enabled = false, intensity = 0 },
    fog = new() { color = [0, .5f, 1] }, sunShafts = new() { caster = -1 }
}, new JsonSerializerOptions { IncludeFields = true });
var patch = JsonSerializer.Deserialize<plugin::KKStudioSocket.Models.Requests.EffectsCommand>(json,
    new JsonSerializerOptions { IncludeFields = true })!;
if (patch.bloom.enabled != false || patch.bloom.intensity != 0 || patch.fog.color[1] != .5f || patch.sunShafts.caster != -1)
    throw new Exception("Effect DTO mismatch.");
plugin::BatchChecks.Check(tools.Keys.ToArray());
Console.WriteLine($"Found {tools.Count} unique tools. All MCP contract checks passed.");
