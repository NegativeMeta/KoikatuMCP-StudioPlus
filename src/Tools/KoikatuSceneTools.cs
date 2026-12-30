using System.ComponentModel;
using System.Text.Json;
using KoikatuMCP.Services;
using KKStudioSocket.Models.Requests;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuSceneTools
{
    [McpServerTool, Description("List saved CharaStudio scene files (PNG) in UserData/studio/scene. Returns file names, sizes and modification times.")]
    public static Task<string> ListScenes(
        WebSocketService webSocketService,
        [Description("Case-insensitive substring filter on the file name")] string? search = null,
        int offset = 0,
        [Description("Page size (1-200, default 50)")] int limit = 50,
        [Description("Sort order: modified_desc (default), modified_asc, name_asc")] string order = "modified_desc") =>
        Send(webSocketService, new SceneCommand
        {
            type = "scene",
            command = "list",
            search = search,
            offset = offset,
            limit = limit,
            order = order
        }, 15000);

    [McpServerTool, Description("Save the current Studio scene as a real Studio scene PNG (name goes to UserData/studio/scene). If fileName is omitted a timestamped name is generated. Refuses to overwrite an existing file unless overwrite=true.")]
    public static Task<string> SaveScene(
        WebSocketService webSocketService,
        [Description("Simple file name with or without .png (no path separators). Optional.")] string? fileName = null,
        [Description("Replace an existing scene with the same name (default false)")] bool overwrite = false) =>
        Send(webSocketService, new SceneCommand
        {
            type = "scene",
            command = "save",
            fileName = fileName,
            overwrite = overwrite
        }, 120000);

    private static async Task<string> Send(WebSocketService service, SceneCommand request, int timeoutMs)
    {
        try
        {
            return await service.SendRequestAsync<SceneCommand, string>(request, timeoutMs)
                ?? JsonSerializer.Serialize(new { type = "error", message = "Empty scene response." });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { type = "error", message = ex.Message });
        }
    }
}
