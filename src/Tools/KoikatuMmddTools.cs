using System.ComponentModel;
using System.Text.Json;
using KoikatuMCP.Services;
using KKStudioSocket.Models.Requests;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuMmddTools
{
    [McpServerTool, Description("Read VNGE/MMD Director readiness, playback state, frame and camera tracks. Requires the MMDD-enabled KKStudioSocket plugin.")]
    public static Task<string> MmddStatus(WebSocketService webSocketService) =>
        Send(webSocketService, "status");

    [McpServerTool, Description("Pause MMD Director and return its actual playback state and frame.")]
    public static Task<string> MmddPause(WebSocketService webSocketService) =>
        Send(webSocketService, "pause");

    [McpServerTool, Description("Pause MMD Director, seek to a frame, evaluate its controllers and return the actual frame. This does not guarantee a rendered screenshot has completed.")]
    public static Task<string> MmddSeek(
        WebSocketService webSocketService,
        [Description("Non-negative MMDD frame number")] int frame) =>
        Send(webSocketService, "seek", frame: frame);

    [McpServerTool, Description("Start MMD Director playback from its current position and return the actual playback state.")]
    public static Task<string> MmddPlay(WebSocketService webSocketService) =>
        Send(webSocketService, "play");

    [McpServerTool, Description("Load and activate a camera VMD in MMD Director. Existing camera tracks are retained. The path must be an absolute .vmd path on the game host.")]
    public static Task<string> MmddLoadCamera(
        WebSocketService webSocketService,
        [Description("Absolute camera .vmd path on the game host")] string path) =>
        Send(webSocketService, "load_camera", path: path, timeoutMs: 30000);

    [McpServerTool, Description("Record the current Studio camera as a camera keyframe in MMD Director. An existing keyframe at that frame is replaced. Pause MMDD, then set the desired view before calling.")]
    public static Task<string> MmddRecordCamera(
        WebSocketService webSocketService,
        [Description("Non-negative frame number for the camera keyframe")] int frame,
        [Description("Optional zero-based MMDD camera track index; otherwise use the active main camera track")] int? cameraIndex = null) =>
        Send(webSocketService, "record_camera", frame: frame, cameraIndex: cameraIndex);

    [McpServerTool, Description("Export an MMD Director camera track to a new .vmd file on the game host. Existing files are not overwritten.")]
    public static Task<string> MmddExportCamera(
        WebSocketService webSocketService,
        [Description("Absolute output .vmd path on the game host")] string path,
        [Description("Optional zero-based MMDD camera track index; otherwise use the active main camera track")] int? cameraIndex = null) =>
        Send(webSocketService, "export_camera", path: path, cameraIndex: cameraIndex, timeoutMs: 30000);

    [McpServerTool, Description("Inspect initialized MMD Director, scene persistence support, automatic hooks and motion bindings.")]
    public static Task<string> MmddProjectStatus(WebSocketService webSocketService) =>
        Project(webSocketService, "project_status");

    [McpServerTool, Description("Stage the paused MMDD project in scene extended data (save slot). Use save_scene with preserve_mmdd to write a PNG.")]
    public static Task<string> MmddProjectSave(WebSocketService webSocketService) =>
        Project(webSocketService, "project_save");

    [McpServerTool, Description("Replace the paused MMDD project from the current trusted scene's extended save slot. Unsaved project edits will be lost.")]
    public static Task<string> MmddProjectLoad(WebSocketService webSocketService) =>
        Project(webSocketService, "project_load");

    [McpServerTool, Description("Compatibility probe. MMDD dummy bones and post-IK evaluation have no verified lossless Studio FK conversion. Returns BAKE_POSE_UNSUPPORTED without changing the frame or pose.")]
    public static Task<string> MmddBakePose(WebSocketService webSocketService, int characterId, int frame) =>
        webSocketService.SendJsonAsync(new MmddCommand {
            type = "mmdd", command = "bake_pose", characterId = characterId, frame = frame });

    [McpServerTool, Description("Import a local absolute VMD into paused MMD Director. Replacement is opt-in and removes linked morphs. Enabled by default.")]
    public static Task<string> MmddLoadMotion(WebSocketService webSocketService,
        int characterId, string path, bool? replace = null, bool? enabled = null) =>
        webSocketService.SendJsonAsync(new MmddCommand {
            type = "mmdd", command = "load_motion",
            characterId = characterId, path = path, replace = replace, enabled = enabled }, 120000);

    [McpServerTool, Description("Import or replace facial morphs from a local absolute VMD into paused MMD Director.")]
    public static Task<string> MmddLoadMorph(WebSocketService webSocketService,
        int characterId, string path) =>
        webSocketService.SendJsonAsync(new MmddCommand {
            type = "mmdd", command = "load_morph",
            characterId = characterId, path = path }, 120000);

    [McpServerTool, Description("List MMD Director motion bindings, speed and delay in frames.")]
    public static Task<string> MmddMotionList(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new MmddCommand {
            type = "mmdd", command = "motion_list" });

    [McpServerTool, Description("Edit one paused motion controller. Delay is in nonnegative VMD frames at 30 fps.")]
    public static Task<string> MmddMotionSet(WebSocketService webSocketService,
        int characterId, bool? enabled = null, float? speed = null, int? delay = null) =>
        webSocketService.SendJsonAsync(new MmddCommand {
            type = "mmdd", command = "motion_set",
            characterId = characterId, enabled = enabled, speed = speed, delay = delay });

    [McpServerTool, Description("Remove the paused motion and its linked morph controller.")]
    public static Task<string> MmddRemoveMotion(WebSocketService webSocketService,
        int characterId) =>
        webSocketService.SendJsonAsync(new MmddCommand {
            type = "mmdd", command = "remove_motion",
            characterId = characterId });

    [McpServerTool, Description("Set the paused MMD Director playback interval in VMD frames.")]
    public static Task<string> MmddSetRange(WebSocketService webSocketService,
        int startFrame, int endFrame) =>
        webSocketService.SendJsonAsync(new MmddCommand {
            type = "mmdd", command = "set_range",
            startFrame = startFrame, endFrame = endFrame });

    [McpServerTool, Description("Replace MMD Director audio from an absolute local WAV file while paused.")]
    public static Task<string> MmddLoadAudio(WebSocketService webSocketService,
        string path) =>
        webSocketService.SendJsonAsync(new MmddCommand {
            type = "mmdd", command = "load_audio",
            path = path }, 120000);

    private static Task<string> Project(WebSocketService service, string command) =>
        service.SendJsonAsync(new MmddCommand { type = "mmdd", command = command }, 120000);

    private static async Task<string> Send(
        WebSocketService service, string command, int? frame = null, string? path = null,
        int? cameraIndex = null, int timeoutMs = 5000)
    {
        try
        {
            if (frame < 0)
                throw new ArgumentOutOfRangeException(nameof(frame), "Frame must be non-negative.");
            if (cameraIndex < 0)
                throw new ArgumentOutOfRangeException(nameof(cameraIndex), "Camera index must be non-negative.");
            if (command is "load_camera" or "export_camera")
            {
                if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
                    !string.Equals(Path.GetExtension(path), ".vmd", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Path must be an absolute .vmd path on the game host.", nameof(path));
            }

            var request = new MmddCommand
            {
                type = "mmdd",
                command = command,
                frame = frame,
                path = path,
                cameraIndex = cameraIndex
            };
            return await service.SendRequestAsync<MmddCommand, string>(request, timeoutMs)
                ?? JsonSerializer.Serialize(new { type = "error", message = "Empty MMDD response." });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { type = "error", message = ex.Message });
        }
    }
}
