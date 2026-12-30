using System.ComponentModel;
using KoikatuMCP.Services;
using ModelContextProtocol.Server;
using Microsoft.Extensions.AI;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Models.Responses;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuScreenshotTools
{
    [McpServerTool, Description("Capture the current Studio view immediately as a PNG image.")]
    public static Task<AIContent> Screenshot(WebSocketService webSocketService,
        [Description("Image width in pixels (default 854)")] int? width = null,
        [Description("Image height in pixels (default 480)")] int? height = null,
        [Description("Include alpha channel for transparency (default false)")] bool? transparency = null,
        [Description("Include capture mark overlay (default true)")] bool? mark = null) =>
        Capture(webSocketService, new ScreenshotCommand {
            type = "screenshot", width = width, height = height, transparency = transparency, mark = mark });

    [McpServerTool, Description("Capture a PNG after 0-300 additional frames and the end of the render frame. Defaults to 854x480, one additional frame, hidden UI and no mark. With hideUI=false, the PNG is resampled from the visible game window including its UI.")]
    public static Task<AIContent> CaptureFrame(WebSocketService webSocketService,
        int width = 854, int height = 480, int waitFrames = 1, bool hideUI = true, bool mark = false) =>
        Capture(webSocketService, new ScreenshotCommand {
            type = "capture_frame", width = width, height = height, waitFrames = waitFrames, hideUI = hideUI, mark = mark });

    [McpServerTool, Description("Pause and evaluate timeline at time in seconds or mmdd at an integer VMD frame. Capture a PNG after one extra frame and render completion.")]
    public static Task<AIContent> CaptureAtTime(WebSocketService webSocketService,
        string source, float? time = null, int? frame = null, int width = 854, int height = 480) =>
        Capture(webSocketService, new ScreenshotCommand {
            type = "capture_at_time", source = source, time = time, frame = frame, width = width, height = height });

    private static async Task<AIContent> Capture(WebSocketService service, ScreenshotCommand request)
    {
        try
        {
            int timeout = request.type == "screenshot" ? 5000 : 15000 + 250 * Math.Clamp(request.waitFrames ?? 1, 0, 300);
            var response = await service.SendRequestAsync<ScreenshotCommand, ScreenshotSuccessResponse>(request, timeout);
            if (response?.type == "success" && response.data != null)
                return new DataContent($"data:image/png;base64,{response.data.image}");

            throw new StudioCommandException("CAPTURE_FAILED", response?.message ?? "Empty capture response.");
        }
        catch (Exception ex)
        {
            return new TextContent(WebSocketService.ErrorJson(ex));
        }
    }
}
