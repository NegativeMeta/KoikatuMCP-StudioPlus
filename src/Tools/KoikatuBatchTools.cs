using System.ComponentModel;
using KoikatuMCP.Services;
using KKStudioSocket.Models.Requests;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuBatchTools
{
    private static string? Version => typeof(KoikatuBatchTools).Assembly.GetName().Version?.ToString(3);

    [McpServerTool, Description("Inspect Studio revisions, counts, map, active camera, animation guard and running operation ID.")]
    public static Task<string> StudioStatus(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new AutomationCommand { type = "studio", command = "status", mcpVersion = Version });

    [McpServerTool, Description("Probe native features, loaded optional plugins, adapter compatibility and VNGE/MMDD readiness.")]
    public static Task<string> StudioCapabilities(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new AutomationCommand { type = "studio", command = "capabilities", mcpVersion = Version });

    [McpServerTool, Description("Read a structured scene snapshot. Select objects, characters, camera and animations (default all). Depth limits hierarchy traversal, roots are at 0.")]
    public static Task<string> SceneInspect(WebSocketService webSocketService, string[]? include = null, int? depth = null) =>
        webSocketService.SendJsonAsync(new AutomationCommand {
            type = "studio", command = "inspect", include = include, depth = depth, mcpVersion = Version }, 15000);

    [McpServerTool, Description("Run 1-100 Studio tools in order. Only confirm scene replacement after explicit user confirmation. Excludes captures, render_sequence, nested batches, waits, operation management, video, Timeline play, MMDD motion/morph/audio imports, audio play, checkpoint restoration and template commands. Movement steps return on start. Check studio_status for a running ID.")]
    public static Task<string> BatchExecute(WebSocketService webSocketService,
        [Description("Each entry has tool, optional args and optional unique ref. Use $actorA.objectId in later args to read an earlier result.")] BatchOperation[] operations,
        int? expectedSceneRevision = null,
        [Description("stop_on_error, continue, or atomic (update_transform only, restores original transforms on failure).")] string mode = "stop_on_error",
        [Description("Validate argument shapes and reference order without invoking tools. Runtime checks are deferred.")] bool dryRun = false,
        int? expectedMutationRevision = null) =>
        webSocketService.SendJsonAsync(new BatchCommand {
            type = "batch", operations = operations, expectedSceneRevision = expectedSceneRevision, mode = mode,
            dryRun = dryRun, expectedMutationRevision = expectedMutationRevision, mcpVersion = Version }, 600000);

    [McpServerTool, Description("Read an active or recent Studio operation by ID.")]
    public static Task<string> OperationStatus(WebSocketService webSocketService, string operationId) =>
        webSocketService.SendJsonAsync(new AutomationCommand { type = "studio", command = "operation_status", operationId = operationId });

    [McpServerTool, Description("Request cancellation between batch steps or stop an MCP video export or PNG sequence. Native loads and saves already started cannot be interrupted safely.")]
    public static Task<string> OperationCancel(WebSocketService webSocketService, string operationId) =>
        webSocketService.SendJsonAsync(new AutomationCommand { type = "studio", command = "operation_cancel", operationId = operationId });

    [McpServerTool, Description("Wait without blocking Unity for the dispatcher and map loader to become idle. Timeout 0-300000 ms.")]
    public static Task<string> WaitForIdle(WebSocketService webSocketService, int timeoutMs = 30000) =>
        webSocketService.SendJsonAsync(new AutomationCommand { type = "studio", command = "wait_for_idle", timeoutMs = timeoutMs },
            Math.Clamp(timeoutMs, 0, 300000) + 5000);
}
