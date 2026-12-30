using System.ComponentModel;
using KKStudioSocket.Models.Requests;
using KoikatuMCP.Services;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuEffectsTools
{
    [McpServerTool, Description("Read scene effects, component availability and installed color filters.")]
    public static Task<string> EffectsGet(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new EffectsCommand {
            type = "effects", command = "effects_get" });

    [McpServerTool, Description("Patch native Studio effects. Use RGB [0,1], filter no from effects_get and an item ID for caster (-1 clears).")]
    public static Task<string> EffectsSet(WebSocketService webSocketService, BloomSettings? bloom = null, FogSettings? fog = null,
        DofSettings? dof = null, AmbientOcclusionSettings? ambientOcclusion = null,
        VignetteSettings? vignette = null, SunShaftsSettings? sunShafts = null,
        ColorCorrectionSettings? colorCorrection = null) =>
        webSocketService.SendJsonAsync(new EffectsCommand {
            type = "effects", command = "effects_set", bloom = bloom, fog = fog, dof = dof,
            ambientOcclusion = ambientOcclusion, vignette = vignette, sunShafts = sunShafts,
            colorCorrection = colorCorrection });

    [McpServerTool, Description("Enable DOF at target depth. focalSize is the width of the sharp region. Follow tracks the target during this scene.")]
    public static Task<string> CameraFocus(WebSocketService webSocketService, TargetRef target, float? aperture = null, float? focalSize = null,
        bool follow = false) =>
        webSocketService.SendJsonAsync(new EffectsCommand {
            type = "effects", command = "camera_focus", target = target, aperture = aperture, focalSize = focalSize,
            follow = follow });
}
