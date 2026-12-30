using System.ComponentModel;
using KKStudioSocket.Models.Requests;
using KoikatuMCP.Services;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuSpatialTools
{
    [McpServerTool, Description("Read an object by scene tree ID. Include may contain world (default), local, bounds and children. An empty list returns metadata only.")]
    public static Task<string> ObjectGet(WebSocketService webSocketService, int objectId, string[]? include = null) =>
        webSocketService.SendJsonAsync(new SpatialCommand {
            type = "spatial", command = "object_get", objectId = objectId, include = include });

    [McpServerTool, Description("Read the evaluated world position, Euler rotation, scale and axes of a Studio object.")]
    public static Task<string> GetWorldTransform(WebSocketService webSocketService, int objectId) =>
        webSocketService.SendJsonAsync(new SpatialCommand {
            type = "spatial", command = "get_world_transform", objectId = objectId });

    [McpServerTool, Description("Read a live character bone by name (e.g. cf_j_head) or landmark, in world or parent-local space.")]
    public static Task<string> GetBoneTransform(WebSocketService webSocketService,
        int characterId, string bone, string space = "world") =>
        webSocketService.SendJsonAsync(new SpatialCommand {
            type = "spatial", command = "get_bone_transform", characterId = characterId, bone = bone, space = space });

    [McpServerTool, Description("Resolve world positions by landmark or bone name. Defaults include head, headTop, eyes, leftEye, rightEye, neck, chest, waist, hips and left/right Shoulder, Hand and Foot (e.g. leftShoulder). Reports missing names.")]
    public static Task<string> GetCharacterLandmarks(WebSocketService webSocketService,
        int characterId, string[]? landmarks = null) =>
        webSocketService.SendJsonAsync(new SpatialCommand {
            type = "spatial", command = "get_character_landmarks", characterId = characterId, landmarks = landmarks });

    [McpServerTool, Description("Read world axis-aligned bounds of enabled renderers. Set includeChildren=false to exclude nested Studio objects.")]
    public static Task<string> GetBounds(WebSocketService webSocketService, int objectId, bool includeChildren = true) =>
        webSocketService.SendJsonAsync(new SpatialCommand {
            type = "spatial", command = "get_bounds", objectId = objectId, includeChildren = includeChildren });

    [McpServerTool, Description("Project world XYZ points to [pixelX,pixelY,depth], origin bottom left. Optional cameraId previews another camera without switching. Previewing an inactive perspective camera requires KK_SaveCameraObjectFov. inFrame ignores occlusion.")]
    public static Task<string> WorldToScreen(WebSocketService webSocketService, float[][] positions, int? cameraId = null) =>
        webSocketService.SendJsonAsync(new SpatialCommand {
            type = "spatial", command = "world_to_screen", positions = positions, cameraId = cameraId });

    [McpServerTool, Description("Measure world distance between two references. Each requires objectId and accepts a character bone or landmark and a local XYZ offset.")]
    public static Task<string> MeasureDistance(WebSocketService webSocketService, TargetRef from, TargetRef to) =>
        webSocketService.SendJsonAsync(new SpatialCommand {
            type = "spatial", command = "measure_distance", from = from, to = to });
}
