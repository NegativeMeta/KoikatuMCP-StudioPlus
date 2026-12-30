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
if (missing.Length != 0 || tools.Count != 88)
    throw new Exception($"Expected 88 tools, got {tools.Count}. Missing legacy tools: {string.Join(", ", missing)}");

void Check(string tool, string parameters, string required = "")
{
    var mandatory = tools[tool].TryGetProperty("required", out var fields)
        ? string.Join(" ", fields.EnumerateArray().Select(f => f.GetString())) : "";
    if (mandatory != required) throw new Exception($"Unexpected required fields for {tool}: {mandatory}");
    var names = tools[tool].GetProperty("properties").EnumerateObject().Select(p => p.Name);
    var actual = string.Join(" ", names);
    if (actual != parameters) throw new Exception($"Unexpected parameters for {tool}: {actual}");
}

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
Check("update_light", "objectId intensity range spotAngle enable color", "objectId");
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
plugin::BatchChecks.Check(tools.Keys.ToArray());
Console.WriteLine($"Found {tools.Count} unique tools. Camera, spatial, capture, update, persistence and automation contracts passed.");
