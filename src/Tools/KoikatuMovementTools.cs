using System.ComponentModel;
using KKStudioSocket.Models.Requests;
using KoikatuMCP.Services;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuMovementTools
{
    [McpServerTool, Description("Create a persistent Studio route from world positions. Points accept positive speed and Studio easing names such as linear or easeInOutSine. Orient uses yaw.")]
    public static Task<string> RouteCreate(WebSocketService webSocketService,
        string name, RoutePoint[] points, bool? loop = null, bool? orient = null) =>
        webSocketService.SendJsonAsync(new RouteCommand {
            type = "route", command = "route_create",
            name = name, points = points, loop = loop, orient = orient });

    [McpServerTool, Description("Read native points, playback and route options by Studio ID.")]
    public static Task<string> RouteGet(WebSocketService webSocketService,
        int routeId) =>
        webSocketService.SendJsonAsync(new RouteCommand {
            type = "route", command = "route_get",
            routeId = routeId });

    [McpServerTool, Description("Edit a stopped route by zero-based index. Positions are world XYZ.")]
    public static Task<string> RouteUpdatePoint(WebSocketService webSocketService,
        int routeId, int index, float[]? position = null, float? speed = null, string? easing = null) =>
        webSocketService.SendJsonAsync(new RouteCommand {
            type = "route", command = "route_update_point",
            routeId = routeId, index = index, position = position, speed = speed, easing = easing });

    [McpServerTool, Description("Parent to the moving node. Preserve world pose by default, or snap to the route.")]
    public static Task<string> RouteAttach(WebSocketService webSocketService,
        int routeId, int objectId, bool? keepWorld = null) =>
        webSocketService.SendJsonAsync(new RouteCommand {
            type = "route", command = "route_attach",
            routeId = routeId, objectId = objectId, keepWorld = keepWorld });

    [McpServerTool, Description("Restart the native route from its first point.")]
    public static Task<string> RoutePlay(WebSocketService webSocketService,
        int routeId) =>
        webSocketService.SendJsonAsync(new RouteCommand {
            type = "route", command = "route_play",
            routeId = routeId });

    [McpServerTool, Description("Stop native playback and reset to the first point.")]
    public static Task<string> RouteStop(WebSocketService webSocketService,
        int routeId) =>
        webSocketService.SendJsonAsync(new RouteCommand {
            type = "route", command = "route_stop",
            routeId = routeId });

    [McpServerTool, Description("Move the root to world XYZ at units/s (default 1), facing travel by default. Optional native group/category/no clips. Replaces current movement.")]
    public static Task<string> CharacterWalkTo(WebSocketService webSocketService,
        int characterId, float[] destination, float? speed = null, AnimationRef? animation = null, bool? faceDirection = null, AnimationRef? endAnimation = null) =>
        webSocketService.SendJsonAsync(new MovementCommand {
            type = "movement", command = "character_walk_to",
            characterId = characterId, destination = destination, speed = speed, animation = animation, faceDirection = faceDirection, endAnimation = endAnimation });

    [McpServerTool, Description("Follow world XYZ waypoints at units/s (default 1). An empty array cancels immediately without playing an end clip.")]
    public static Task<string> CharacterFollowPath(WebSocketService webSocketService,
        int characterId, float[][] points, float? speed = null, bool? loop = null) =>
        webSocketService.SendJsonAsync(new MovementCommand {
            type = "movement", command = "character_follow_path",
            characterId = characterId, points = points, speed = speed, loop = loop });

    [McpServerTool, Description("Follow a root or bone with the free camera pivot. Offset is world XYZ, smoothing is a time constant in seconds (default 0). Disable to release.")]
    public static Task<string> CameraFollow(WebSocketService webSocketService,
        TargetRef target, float[]? offset = null, float? smoothing = null, bool? enabled = null) =>
        webSocketService.SendJsonAsync(new FollowCommand {
            type = "follow", command = "camera_follow",
            target = target, offset = offset, smoothing = smoothing, enabled = enabled });
}
