using System.ComponentModel;
using KKStudioSocket.Models.Requests;
using KoikatuMCP.Services;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuLightingTools
{
    [McpServerTool, Description("List add_light catalog IDs, names and rendering targets.")]
    public static Task<string> ListLightTypes(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new LightingCommand {
            type = "lighting", command = "list_light_types" });

    [McpServerTool, Description("Read a light object, shadow, draw target and effective Studio settings.")]
    public static Task<string> GetLight(WebSocketService webSocketService, int objectId) =>
        webSocketService.SendJsonAsync(new LightingCommand {
            type = "lighting", command = "get_light", objectId = objectId });

    [McpServerTool, Description("Aim a spot or directional light object at a world target once. Use the object ID, not the catalog ID.")]
    public static Task<string> LightAimAt(WebSocketService webSocketService, int lightId, TargetRef target) =>
        webSocketService.SendJsonAsync(new LightingCommand {
            type = "lighting", command = "light_aim_at", lightId = lightId, target = target });

    [McpServerTool, Description("Inspect character lighting, map lighting, shadows, background and frame.")]
    public static Task<string> LightingGet(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new LightingCommand {
            type = "lighting", command = "lighting_get" });

    [McpServerTool, Description("Set character RGB [0,1], intensity [0,2], two-axis rotation in degrees or shadows.")]
    public static Task<string> CharacterLightSet(WebSocketService webSocketService, float[]? color = null, float? intensity = null,
        float[]? rotation = null, bool? shadow = null) =>
        webSocketService.SendJsonAsync(new LightingCommand {
            type = "lighting", command = "character_light_set", color = color, intensity = intensity,
            rotation = rotation, shadow = shadow });

    [McpServerTool, Description("Apply a sunType from list_map_lighting_presets. mapLightType has no live controller in HF4.2.")]
    public static Task<string> MapLightingSet(WebSocketService webSocketService, int? sunType = null, int? mapLightType = null) =>
        webSocketService.SendJsonAsync(new LightingCommand {
            type = "lighting", command = "map_lighting_set", sunType = sunType, mapLightType = mapLightType });

    [McpServerTool, Description("List sun variants actually present on the current map.")]
    public static Task<string> ListMapLightingPresets(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new LightingCommand {
            type = "lighting", command = "list_map_lighting_presets" });

    [McpServerTool, Description("List PNG file names in UserData/bg and UserData/frame.")]
    public static Task<string> ListBackgrounds(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new LightingCommand {
            type = "lighting", command = "list_backgrounds" });

    [McpServerTool, Description("Load a catalog background PNG or change its visibility.")]
    public static Task<string> SetBackground(WebSocketService webSocketService, string? fileName = null, bool? visible = null) =>
        webSocketService.SendJsonAsync(new LightingCommand {
            type = "lighting", command = "set_background", fileName = fileName, visible = visible });

    [McpServerTool, Description("Load a catalog frame PNG or change its visibility.")]
    public static Task<string> SetFrame(WebSocketService webSocketService, string? fileName = null, bool? visible = null) =>
        webSocketService.SendJsonAsync(new LightingCommand {
            type = "lighting", command = "set_frame", fileName = fileName, visible = visible });

    [McpServerTool, Description("Apply portrait, studio, sunset or night to character light and bloom. Does not create light objects.")]
    public static Task<string> LightingApplyPreset(WebSocketService webSocketService, string preset) =>
        webSocketService.SendJsonAsync(new LightingCommand {
            type = "lighting", command = "lighting_apply_preset", preset = preset });

    [McpServerTool, Description("Inspect Unity skybox material and supported shader properties.")]
    public static Task<string> SkyboxGet(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new SkyboxCommand {
            type = "skybox", command = "skybox_get" });

    [McpServerTool, Description("Adjust runtime skybox rotation in degrees or exposure on a private material instance. Preset loading is unavailable.")]
    public static Task<string> SkyboxSet(WebSocketService webSocketService, string? preset = null, float? rotation = null, float? exposure = null) =>
        webSocketService.SendJsonAsync(new SkyboxCommand {
            type = "skybox", command = "skybox_set", preset = preset, rotation = rotation, exposure = exposure });
}
