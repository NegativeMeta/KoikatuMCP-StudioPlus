using System.ComponentModel;
using System.Text.Json;
using KoikatuMCP.Services;
using KKStudioSocket.Models.Requests;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuSceneTools
{
    [McpServerTool, Description("List saved CharaStudio scene files (PNG) in UserData/studio/scene. Returns file names, sizes and modification times. Recovery backups (mcp_recovery_*) are hidden unless includeBackups=true.")]
    public static Task<string> ListScenes(
        WebSocketService webSocketService,
        [Description("Case-insensitive substring filter on the file name")] string? search = null,
        int offset = 0,
        [Description("Page size (1-200, default 50)")] int limit = 50,
        [Description("Sort order: modified_desc (default), modified_asc, name_asc")] string order = "modified_desc",
        [Description("Include mcp_recovery_* backups in the listing (default false)")] bool includeBackups = false) =>
        Send(webSocketService, new SceneCommand
        {
            type = "scene",
            command = "list",
            search = search,
            offset = offset,
            limit = limit,
            order = order,
            includeBackups = includeBackups
        }, 15000);

    [McpServerTool, Description("Save the current Studio scene as a real Studio scene PNG (name goes to UserData/studio/scene). If fileName is omitted a timestamped name is generated. Refuses to overwrite an existing file unless overwrite=true. Returns fileName, sizeBytes, modifiedUtc, overwritten, objectCount, sceneRevision.")]
    public static Task<string> SaveScene(
        WebSocketService webSocketService,
        [Description("Simple file name with or without .png (no path separators). Optional.")] string? fileName = null,
        [Description("Replace an existing scene with the same name (default false)")] bool overwrite = false,
        [Description("Optional: refuse to save if the scene revision differs from this value")] int? expectedSceneRevision = null,
        [Description("Proceed even if VNGE animation control / MMDD controllers are active (default false: refuses with ANIMATION_CONTROL_ACTIVE)")] bool ignoreAnimationControl = false,
        [Description("reject (default), commit_builtin (release temporary native snapshots), restore (wait for originals and stage re-enabled MMDD tracks), preserve_mmdd (stage MMDD extended data), or bake_pose (unsupported until FK conversion is safe). Legacy ignoreAnimationControl bypasses reject only.")] string animationPolicy = "reject") =>
        Send(webSocketService, new SceneCommand
        {
            type = "scene",
            command = "save",
            fileName = fileName,
            overwrite = overwrite,
            expectedSceneRevision = expectedSceneRevision,
            animationPolicy = animationPolicy,
            ignoreAnimationControl = ignoreAnimationControl
        }, 120000);

    [McpServerTool, Description("DESTRUCTIVE: replace the current Studio scene with a saved scene from UserData/studio/scene. Requires confirmReplace=true; ONLY pass true after the user explicitly confirms discarding the current scene. The plugin validates the file (PNG + Studio scene payload before loading) and writes a recovery backup (mcp_recovery_*.png) first unless backupCurrent=false; if the backup fails the load is aborted. May take up to a couple of minutes on heavy scenes. Returns fileName, backupFile, objectCount, characterCount, sceneRevision, refreshTree, elapsedMs and warnings. All objectIds from before the load become invalid; call tree again after loading.")]
    public static Task<string> LoadScene(
        WebSocketService webSocketService,
        [Description("Existing scene file name inside studio/scene, with or without .png")] string fileName,
        [Description("Precondition: must be true, and only after the user confirmed replacing the current scene")] bool confirmReplace,
        [Description("Save a recovery backup of the current scene before loading (default true)")] bool backupCurrent = true,
        [Description("Optional: refuse to load if the scene revision differs from this value")] int? expectedSceneRevision = null,
        [Description("Proceed even if VNGE animation control / MMDD controllers are active (default false: refuses with ANIMATION_CONTROL_ACTIVE)")] bool ignoreAnimationControl = false) =>
        Send(webSocketService, new SceneCommand
        {
            type = "scene",
            command = "load",
            fileName = fileName,
            confirmReplace = confirmReplace,
            backupCurrent = backupCurrent,
            expectedSceneRevision = expectedSceneRevision,
            ignoreAnimationControl = ignoreAnimationControl
        }, 180000);

    [McpServerTool, Description("DESTRUCTIVE: clear Studio to a fresh empty scene (native InitScene(false)). Requires confirmReplace=true; ONLY pass true after the user explicitly confirms discarding the current scene. Writes a recovery backup (mcp_recovery_*.png) first unless backupCurrent=false; if the backup fails the operation is aborted. Returns backupFile, objectCount, sceneRevision, refreshTree. All objectIds from before become invalid.")]
    public static Task<string> NewScene(
        WebSocketService webSocketService,
        [Description("Precondition: must be true, and only after the user confirmed clearing the current scene")] bool confirmReplace,
        [Description("Save a recovery backup of the current scene before clearing (default true)")] bool backupCurrent = true,
        [Description("Proceed even if VNGE animation control / MMDD controllers are active (default false: refuses with ANIMATION_CONTROL_ACTIVE)")] bool ignoreAnimationControl = false) =>
        Send(webSocketService, new SceneCommand
        {
            type = "scene",
            command = "new",
            confirmReplace = confirmReplace,
            backupCurrent = backupCurrent,
            ignoreAnimationControl = ignoreAnimationControl
        }, 60000);

    private static async Task<string> Send(WebSocketService service, SceneCommand request, int timeoutMs)
    {
        try
        {
            return await service.SendRequestAsync<SceneCommand, string>(request, timeoutMs)
                ?? JsonSerializer.Serialize(new { type = "error", message = "Empty scene response." });
        }
        catch (Exception ex)
        {
            return WebSocketService.ErrorJson(ex);
        }
    }
}
