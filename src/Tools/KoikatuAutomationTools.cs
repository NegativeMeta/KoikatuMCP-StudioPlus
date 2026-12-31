using System.ComponentModel;
using KKStudioSocket.Models.Requests;
using KoikatuMCP.Services;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuAutomationTools
{
    [McpServerTool, Description("Compose SHOT_A and SHOT_B on one side of the action axis. Returns estimated headroom, head and foreground coverage. Options include shotSize (closeUp, bust by default, medium, wide), shoulder (left/right on B), fov (auto unless forced), absolute height, targetBone, createCameras (default true), switchCamera (default false).")]
    public static Task<string> CameraShotReverseShot(WebSocketService webSocketService,
        int actorA, int actorB, ShotSettings? options = null) =>
        webSocketService.SendJsonAsync(new CinemaCommand {
            type = "cinema", command = "camera_shot_reverse_shot",
            actorA = actorA, actorB = actorB, options = options });

    [McpServerTool, Description("Create a stopped Catmull-Rom camera. Supply 2-256 world points as [x,y,z] or {position:[x,y,z]}, seconds and linear, cubic or easeInOut easing. Looks along travel unless lookAt is given.")]
    public static Task<string> CameraPathCreate(WebSocketService webSocketService,
        object[] points, float duration, string? easing = null, TargetRef? lookAt = null, float? fov = null, bool? loop = null, string? cameraName = null) =>
        webSocketService.SendJsonAsync(new CinemaCommand {
            type = "cinema", command = "camera_path_create",
            points = points, duration = duration, easing = easing, lookAt = lookAt, fov = fov, loop = loop, cameraName = cameraName });

    [McpServerTool, Description("Restart and select a path camera. Defaults to the current path and 1x speed. Only one plays at a time.")]
    public static Task<string> CameraPathPlay(WebSocketService webSocketService,
        string? pathId = null, float? speed = null) =>
        webSocketService.SendJsonAsync(new CinemaCommand {
            type = "cinema", command = "camera_path_play",
            pathId = pathId, speed = speed });

    [McpServerTool, Description("Stop camera travel and keep the last view.")]
    public static Task<string> CameraPathStop(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new CinemaCommand {
            type = "cinema", command = "camera_path_stop" });

    [McpServerTool, Description("Read the current camera path, playback state, time and available path IDs.")]
    public static Task<string> CameraPathStatus(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new CinemaCommand {
            type = "cinema", command = "camera_path_status" });

    [McpServerTool, Description("Delete a session path and its generated camera. Defaults to the current path.")]
    public static Task<string> CameraPathDelete(WebSocketService webSocketService,
        string? pathId = null) =>
        webSocketService.SendJsonAsync(new CinemaCommand {
            type = "cinema", command = "camera_path_delete",
            pathId = pathId });

    [McpServerTool, Description("Align renderer bounds to the first external solid below, ignoring characters and guides. On a miss use planeY (default 0) unless fallbackToPlane is false. Offset is clearance. Dry run previews without moving.")]
    public static Task<string> SnapToGround(WebSocketService webSocketService,
        int objectId, float? offset = null, float? maxDistance = null, bool? dryRun = null,
        bool? fallbackToPlane = null, float? planeY = null) =>
        webSocketService.SendJsonAsync(new StagingCommand {
            type = "staging", command = "snap_to_ground",
            objectId = objectId, offset = offset, maxDistance = maxDistance, dryRun = dryRun,
            fallbackToPlane = fallbackToPlane, planeY = planeY });

    [McpServerTool, Description("Place character roots in a line, arc, semicircle, circle, triangle or grid. World XYZ center, yaw in degrees, minimum spacing and optional radius.")]
    public static Task<string> ArrangeCharacters(WebSocketService webSocketService,
        int[] ids, string layout = "line", float? spacing = null, float? radius = null, float[]? center = null, float? rotation = null, bool? faceCenter = null) =>
        webSocketService.SendJsonAsync(new StagingCommand {
            type = "staging", command = "arrange_characters",
            ids = ids, layout = layout, spacing = spacing, radius = radius, center = center, rotation = rotation, faceCenter = faceCenter });

    [McpServerTool, Description("Approximate seating using {objectId} or {position:[x,y,z], rotation?:[x,y,z], height?:worldY}. Optional leftHand and rightHand specify world IK targets. May load an installed sitting pose and change FK/IK. Inspect warnings and fine-tune.")]
    public static Task<string> CharacterSit(WebSocketService webSocketService,
        int characterId, SeatSettings seat) =>
        webSocketService.SendJsonAsync(new StagingCommand {
            type = "staging", command = "character_sit",
            characterId = characterId, seat = seat });

    [McpServerTool, Description("Read-only visual estimates. Choose framing, ground, overlap, camera and visibility (default all).")]
    public static Task<string> SceneValidate(WebSocketService webSocketService,
        string[]? checks = null) =>
        webSocketService.SendJsonAsync(new StagingCommand {
            type = "staging", command = "scene_validate",
            checks = checks });

    [McpServerTool, Description("Start numbered PNG capture to an absolute directory, sampling timeline or mmdd in seconds [start,end). Use operation_status or operation_cancel with the returned operationId.")]
    public static Task<string> RenderSequence(WebSocketService webSocketService,
        string outputDir, float start, float end, int fps, int? width = null, int? height = null, string source = "timeline", string? prefix = null, int? expectedSceneRevision = null) =>
        webSocketService.SendJsonAsync(new SequenceCommand {
            type = "sequence", command = "render_sequence",
            outputDir = outputDir, start = start, end = end, fps = fps, width = width, height = height, source = source, prefix = prefix, expectedSceneRevision = expectedSceneRevision });

    [McpServerTool, Description("Inspect a Studio scene PNG for readable extended data keys without loading it. Reports unknown ownership separately.")]
    public static Task<string> SceneDependencies(WebSocketService webSocketService,
        string fileName) =>
        webSocketService.SendJsonAsync(new StagingCommand {
            type = "staging", command = "scene_dependencies",
            fileName = fileName });

    [McpServerTool, Description("Plan a level XZ walk around static item and character bounds. Destination is world XYZ. Options include speed, clearance, cellSize, faceDirection and stepHeight (0..2, default 0.2 above the actor's bounds base). PATH_BLOCKED identifies endpoint obstacles.")]
    public static Task<string> CharacterNavigate(WebSocketService webSocketService,
        int characterId, float[] destination, NavigationSettings? options = null) =>
        webSocketService.SendJsonAsync(new NavigationCommand {
            type = "navigation", command = "character_navigate",
            characterId = characterId, destination = destination, options = options });
}
