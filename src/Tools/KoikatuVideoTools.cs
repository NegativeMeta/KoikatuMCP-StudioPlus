using System.ComponentModel;
using KKStudioSocket.Models.Requests;
using KoikatuMCP.Services;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuVideoTools
{
    [McpServerTool, Description("Start a silent MP4 export to a new absolute filename. Source timeline or mmdd, start inclusive and end exclusive in seconds. Returns an operation ID.")]
    public static Task<string> VideoExport(WebSocketService webSocketService,
        string outputPath, string source, float start, float end, int fps, int width, int height) =>
        webSocketService.SendJsonAsync(new VideoCommand {
            type = "video", command = "video_export",
            outputPath = outputPath, source = source, start = start, end = end, fps = fps, width = width, height = height });

    [McpServerTool, Description("Read VideoExport frame counters and the last MCP export result.")]
    public static Task<string> VideoStatus(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new VideoCommand {
            type = "video", command = "video_status" });

    [McpServerTool, Description("Request cancellation of the active MCP export only.")]
    public static Task<string> VideoCancel(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new VideoCommand {
            type = "video", command = "video_cancel" });
}
