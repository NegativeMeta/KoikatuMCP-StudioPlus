using System.ComponentModel;
using KKStudioSocket.Models.Requests;
using KoikatuMCP.Services;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuFinishingTools
{
    [McpServerTool, Description("Page through UserData/chara PNGs. Search matches relative paths. Folder is relative, sex filters the top directory (female, male, other). Limit 1-200.")]
    public static Task<string> ListCharacterCards(WebSocketService webSocketService,
        string? search = null, string? folder = null, string? sex = null, int offset = 0, int limit = 50) =>
        webSocketService.SendJsonAsync(new CharacterCommand {
            type = "character", command = "list_character_cards",
            search = search, folder = folder, sex = sex, offset = offset, limit = limit }, 60000);

    [McpServerTool, Description("Read a card under UserData/chara by relative or absolute PNG path.")]
    public static Task<string> CharacterCardInfo(WebSocketService webSocketService,
        string path) =>
        webSocketService.SendJsonAsync(new CharacterCommand {
            type = "character", command = "character_card_info",
            path = path }, 60000);

    [McpServerTool, Description("Return card path and PNG metadata only, without image bytes.")]
    public static Task<string> CharacterCardPreview(WebSocketService webSocketService,
        string path) =>
        webSocketService.SendJsonAsync(new CharacterCommand {
            type = "character", command = "character_card_preview",
            path = path }, 60000);

    [McpServerTool, Description("Replace with a same-sex card. True reapplies local transform, FK/IK and hands, or native animation. False leaves Studio defaults. Release motion control first.")]
    public static Task<string> CharacterReplace(WebSocketService webSocketService,
        int characterId, string path, bool preserveTransform = true, bool preservePose = true, bool preserveAnimation = true) =>
        webSocketService.SendJsonAsync(new CharacterCommand {
            type = "character", command = "character_replace",
            characterId = characterId, path = path, preserveTransform = preserveTransform, preservePose = preservePose, preserveAnimation = preserveAnimation }, 60000);

    [McpServerTool, Description("Read the loaded character identity, coordinate, animation and kinematics.")]
    public static Task<string> CharacterInfo(WebSocketService webSocketService,
        int characterId) =>
        webSocketService.SendJsonAsync(new CharacterCommand {
            type = "character", command = "character_info",
            characterId = characterId }, 60000);

    [McpServerTool, Description("Read height slider, native height category and current world renderer bounds height (including clothing).")]
    public static Task<string> CharacterHeightGet(WebSocketService webSocketService,
        int characterId) =>
        webSocketService.SendJsonAsync(new CharacterCommand {
            type = "character", command = "character_height_get",
            characterId = characterId }, 60000);

    [McpServerTool, Description("Inspect actual hair, skirt and left/right bust dynamics, FK ownership and saved reset state.")]
    public static Task<string> PhysicsGet(WebSocketService webSocketService,
        int characterId) =>
        webSocketService.SendJsonAsync(new PhysicsCommand {
            type = "physics", command = "physics_get",
            characterId = characterId }, 60000);

    [McpServerTool, Description("Toggle selected character dynamics. Enabling an FK-controlled group is rejected. Pose or animation changes can override switches.")]
    public static Task<string> PhysicsSet(WebSocketService webSocketService,
        int characterId, bool? hair = null, bool? skirt = null, bool? bustLeft = null, bool? bustRight = null) =>
        webSocketService.SendJsonAsync(new PhysicsCommand {
            type = "physics", command = "physics_set",
            characterId = characterId, hair = hair, skirt = skirt, bustLeft = bustLeft, bustRight = bustRight }, 60000);

    [McpServerTool, Description("Restore saved group switches where FK permits and reset particle positions.")]
    public static Task<string> PhysicsReset(WebSocketService webSocketService,
        int characterId) =>
        webSocketService.SendJsonAsync(new PhysicsCommand {
            type = "physics", command = "physics_reset",
            characterId = characterId }, 60000);

    [McpServerTool, Description("Wait 1-300 Unity frames for simulation, then recheck selected characters (default all). Does not advance paused physics.")]
    public static Task<string> PhysicsSettle(WebSocketService webSocketService,
        int[]? characterIds = null, int frames = 30) =>
        webSocketService.SendJsonAsync(new PhysicsCommand {
            type = "physics", command = "physics_settle",
            characterIds = characterIds, frames = frames }, 200000);

    [McpServerTool, Description("Read Studio item colors, opacity, emission, lines, panel texture and supported channels.")]
    public static Task<string> ItemPropertiesGet(WebSocketService webSocketService,
        int objectId) =>
        webSocketService.SendJsonAsync(new MaterialCommand {
            type = "material", command = "item_properties_get",
            objectId = objectId }, 60000);

    [McpServerTool, Description("Set supported OCIItem channels using RGB(A) in [0,1] and a PNG under UserData/bg.")]
    public static Task<string> ItemMaterialSet(WebSocketService webSocketService,
        int objectId, float[]? emissionColor = null, float? emissionPower = null, float[]? lineColor = null, float? lineWidth = null, string? texturePath = null) =>
        webSocketService.SendJsonAsync(new MaterialCommand {
            type = "material", command = "item_material_set",
            objectId = objectId, emissionColor = emissionColor, emissionPower = emissionPower, lineColor = lineColor, lineWidth = lineWidth, texturePath = texturePath }, 60000);

    [McpServerTool, Description("List owned renderer and material names and shaders. MaterialEditor writes support items and characters.")]
    public static Task<string> MaterialList(WebSocketService webSocketService,
        int objectId) =>
        webSocketService.SendJsonAsync(new MaterialCommand {
            type = "material", command = "material_list",
            objectId = objectId }, 60000);

    [McpServerTool, Description("Inspect shader properties using MaterialEditor metadata. Use exact names from material_list.")]
    public static Task<string> MaterialProperties(WebSocketService webSocketService,
        int objectId, string renderer, string material) =>
        webSocketService.SendJsonAsync(new MaterialCommand {
            type = "material", command = "material_properties",
            objectId = objectId, renderer = renderer, material = material }, 60000);

    [McpServerTool, Description("Set a MaterialEditor Float, RGB(A) Color or four-component Vector on a uniquely named material. Use a number or array.")]
    public static Task<string> MaterialSet(WebSocketService webSocketService,
        int objectId, string renderer, string material, string property, object value) =>
        webSocketService.SendJsonAsync(new MaterialCommand {
            type = "material", command = "material_set",
            objectId = objectId, renderer = renderer, material = material, property = property, value = value }, 60000);

    [McpServerTool, Description("Assign a loaded MaterialEditor shader on a uniquely named material.")]
    public static Task<string> MaterialShaderSet(WebSocketService webSocketService,
        int objectId, string renderer, string material, string shader) =>
        webSocketService.SendJsonAsync(new MaterialCommand {
            type = "material", command = "material_shader_set",
            objectId = objectId, renderer = renderer, material = material, shader = shader }, 60000);

    [McpServerTool, Description("Page through native accessory category and item IDs by name. Limit 1-200.")]
    public static Task<string> AccessoryCatalog(WebSocketService webSocketService,
        int? category = null, string? search = null, int offset = 0, int limit = 50) =>
        webSocketService.SendJsonAsync(new AccessoryCommand {
            type = "accessory", command = "accessory_catalog",
            category = category, search = search, offset = offset, limit = limit }, 60000);

    [McpServerTool, Description("Add to an empty zero-based slot (default first free). Use catalog IDs and an optional parent key. Extra slots require MoreAccessories.")]
    public static Task<string> AccessoryAdd(WebSocketService webSocketService,
        int characterId, int category, int itemId, int? slot = null, string? parent = null) =>
        webSocketService.SendJsonAsync(new AccessoryCommand {
            type = "accessory", command = "accessory_add",
            characterId = characterId, category = category, itemId = itemId, slot = slot, parent = parent }, 60000);

    [McpServerTool, Description("Replace a populated accessory slot using catalog IDs and the new default parent.")]
    public static Task<string> AccessoryReplace(WebSocketService webSocketService,
        int characterId, int slot, int category, int itemId) =>
        webSocketService.SendJsonAsync(new AccessoryCommand {
            type = "accessory", command = "accessory_replace",
            characterId = characterId, slot = slot, category = category, itemId = itemId }, 60000);

    [McpServerTool, Description("Clear a populated zero-based accessory slot.")]
    public static Task<string> AccessoryRemove(WebSocketService webSocketService,
        int characterId, int slot) =>
        webSocketService.SendJsonAsync(new AccessoryCommand {
            type = "accessory", command = "accessory_remove",
            characterId = characterId, slot = slot }, 60000);

    [McpServerTool, Description("Set one zero-based accessory color channel using RGB(A) in [0,1].")]
    public static Task<string> AccessoryColorSet(WebSocketService webSocketService,
        int characterId, int slot, int colorIndex, float[] color) =>
        webSocketService.SendJsonAsync(new AccessoryCommand {
            type = "accessory", command = "accessory_color_set",
            characterId = characterId, slot = slot, colorIndex = colorIndex, color = color }, 60000);

    [McpServerTool, Description("Replace the current outfit from a PNG under UserData/coordinate.")]
    public static Task<string> CoordinateLoad(WebSocketService webSocketService,
        int characterId, string path) =>
        webSocketService.SendJsonAsync(new AccessoryCommand {
            type = "accessory", command = "coordinate_load",
            characterId = characterId, path = path }, 60000);

    [McpServerTool, Description("Save the current outfit as a new PNG in UserData/coordinate. No overwrite.")]
    public static Task<string> CoordinateSave(WebSocketService webSocketService,
        int characterId, string fileName) =>
        webSocketService.SendJsonAsync(new AccessoryCommand {
            type = "accessory", command = "coordinate_save",
            characterId = characterId, fileName = fileName }, 60000);

    [McpServerTool, Description("Inspect native Studio undo and redo availability. Direct edits may bypass these stacks.")]
    public static Task<string> HistoryStatus(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new HistoryCommand {
            type = "history", command = "history_status" }, 200000);

    [McpServerTool, Description("Undo up to 1-100 native Studio history entries, possibly including manual edits.")]
    public static Task<string> Undo(WebSocketService webSocketService,
        int steps = 1) =>
        webSocketService.SendJsonAsync(new HistoryCommand {
            type = "history", command = "undo",
            steps = steps }, 200000);

    [McpServerTool, Description("Redo up to 1-100 native Studio history entries.")]
    public static Task<string> Redo(WebSocketService webSocketService,
        int steps = 1) =>
        webSocketService.SendJsonAsync(new HistoryCommand {
            type = "history", command = "redo",
            steps = steps }, 200000);

    [McpServerTool, Description("Save a uniquely named Studio scene snapshot. Returns checkpointId for restoration.")]
    public static Task<string> SceneCheckpoint(WebSocketService webSocketService,
        string? name = null) =>
        webSocketService.SendJsonAsync(new HistoryCommand {
            type = "history", command = "scene_checkpoint",
            name = name }, 200000);

    [McpServerTool, Description("Replace the scene from a checkpoint, backing up first. Obtain user confirmation before calling.")]
    public static Task<string> SceneRestoreCheckpoint(WebSocketService webSocketService,
        string checkpointId) =>
        webSocketService.SendJsonAsync(new HistoryCommand {
            type = "history", command = "scene_restore_checkpoint",
            checkpointId = checkpointId }, 200000);

    [McpServerTool, Description("Merge a Studio scene by leaf file name after revision and animation checks. Backup defaults to true.")]
    public static Task<string> ImportScene(WebSocketService webSocketService,
        string fileName, int? expectedSceneRevision = null, bool backupCurrent = true) =>
        webSocketService.SendJsonAsync(new HistoryCommand {
            type = "history", command = "import_scene",
            fileName = fileName, expectedSceneRevision = expectedSceneRevision, backupCurrent = backupCurrent }, 200000);

    [McpServerTool, Description("List batch templates saved in this plugin session.")]
    public static Task<string> SceneTemplateList(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new TemplateCommand {
            type = "template", command = "scene_template_list" }, 600000);

    [McpServerTool, Description("Store 1-100 batch steps under a unique session name. Use {{key}} as a whole argument value for bindings and $ref.field for previous results.")]
    public static Task<string> SceneTemplateSave(WebSocketService webSocketService,
        string name, BatchOperation[] operations) =>
        webSocketService.SendJsonAsync(new TemplateCommand {
            type = "template", command = "scene_template_save",
            name = name, operations = operations }, 600000);

    [McpServerTool, Description("Apply a session template as a stop-on-error batch. Supply an object mapping each {{key}} to its typed value.")]
    public static Task<string> SceneTemplateApply(WebSocketService webSocketService,
        string template, Dictionary<string, System.Text.Json.JsonElement> bindings) =>
        webSocketService.SendJsonAsync(new TemplateCommand {
            type = "template", command = "scene_template_apply",
            template = template, bindings = bindings }, 600000);

    [McpServerTool, Description("Change active channels in place, retaining the existing offsets. At least one channel must remain enabled.")]
    public static Task<string> ConstraintUpdate(WebSocketService webSocketService,
        int constraintId, bool? position = null, bool? rotation = null, bool? scale = null) =>
        webSocketService.SendJsonAsync(new ConstraintCommand {
            type = "constraint", command = "constraint_update",
            constraintId = constraintId, position = position, rotation = rotation, scale = scale }, 60000);
}
