using System.ComponentModel;
using KKStudioSocket.Models.Requests;
using KoikatuMCP.Services;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuTimelineTools
{
    [McpServerTool, Description("Read playback time and duration in seconds and editing support.")]
    public static Task<string> TimelineStatus(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new TimelineCommand {
            type = "timeline", command = "timeline_status" });

    [McpServerTool, Description("List all Timeline tracks, including disabled tracks, session IDs and key times.")]
    public static Task<string> TimelineTracks(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new TimelineCommand {
            type = "timeline", command = "timeline_tracks" });

    [McpServerTool, Description("Create or reuse a paused native track. Use root objectId for local position or rotation, intensity or color on lights, eyesOpen, mouthOpen or eyebrowsOpen on characters. Use objectId -1 for cameraPosition, cameraRotation, cameraDistance or cameraFov.")]
    public static Task<string> TimelineCreateTrack(WebSocketService webSocketService,
        TargetRef target, string property) =>
        webSocketService.SendJsonAsync(new TimelineCommand {
            type = "timeline", command = "timeline_create_track",
            target = target, property = property });

    [McpServerTool, Description("Set a key in seconds. Use XYZ, Euler degrees, RGB in [0,1] or a scalar. Interpolation is linear (default) or smooth.")]
    public static Task<string> TimelineSetKeyframe(WebSocketService webSocketService,
        string trackId, float time, object value, string? interpolation = null) =>
        webSocketService.SendJsonAsync(new TimelineCommand {
            type = "timeline", command = "timeline_set_keyframe",
            trackId = trackId, time = time, value = value, interpolation = interpolation });

    [McpServerTool, Description("Set multiple time/value keys on a paused native track.")]
    public static Task<string> TimelineSetKeyframes(WebSocketService webSocketService,
        string trackId, TimelineKey[] keys) =>
        webSocketService.SendJsonAsync(new TimelineCommand {
            type = "timeline", command = "timeline_set_keyframes",
            trackId = trackId, keys = keys });

    [McpServerTool, Description("Pause and evaluate Timeline at a time in seconds.")]
    public static Task<string> TimelineSeek(WebSocketService webSocketService,
        float time) =>
        webSocketService.SendJsonAsync(new TimelineCommand {
            type = "timeline", command = "timeline_seek",
            time = time });

    [McpServerTool, Description("Play from the current time or start in seconds. Optional end defaults to duration. Loop defaults to false.")]
    public static Task<string> TimelinePlay(WebSocketService webSocketService,
        float? start = null, float? end = null, bool? loop = null) =>
        webSocketService.SendJsonAsync(new TimelineCommand {
            type = "timeline", command = "timeline_play",
            start = start, end = end, loop = loop });

    [McpServerTool, Description("Pause native Timeline and clear any MCP playback range.")]
    public static Task<string> TimelinePause(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new TimelineCommand {
            type = "timeline", command = "timeline_pause" });

    [McpServerTool, Description("Remove a key by its exact time in seconds.")]
    public static Task<string> TimelineDeleteKeyframe(WebSocketService webSocketService,
        string trackId, float time) =>
        webSocketService.SendJsonAsync(new TimelineCommand {
            type = "timeline", command = "timeline_delete_keyframe",
            trackId = trackId, time = time });
}
