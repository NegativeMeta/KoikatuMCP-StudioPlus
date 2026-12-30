using System.ComponentModel;
using System.Text.Json;
using KoikatuMCP.Services;
using KKStudioSocket.Models.Requests;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuExpressionTools
{
    [McpServerTool, Description("Read a character's facial expression state: pattern indices (eyesPtn, eyebrowPtn, mouthPtn), open amounts (eyesOpenMax, mouthOpenMax, eyebrowOpenMax), eyesBlink, eyesYure, eye/neck look patterns (eyesLookPtn, neckLookPtn), tearsLv, tongueState, hohoAkaRate (blush), skinTuyaRate, mouthFixed, hideEyesHighlight, plus the live values reported by ChaControl (live.*) and eyesPtnNum.")]
    public static Task<string> GetExpression(
        WebSocketService webSocketService,
        int objectId) =>
        Send(webSocketService, new FaceCommand
        {
            type = "face",
            command = "get",
            objectId = objectId
        }, 10000);

    [McpServerTool, Description("Change a character's facial expression. Every parameter is optional; only the provided ones are applied and echoed back with before/after changes. Pattern indices are integers (eyes/eyebrow/mouth: 0..N-1, use get_expression to inspect current values; eyesPtnNum gives the eye pattern count), open amounts are 0..1 floats, tears is a level int (0..3), tongue/tongueState an int, blush a 0..1 float, eyesLook/neckLook are look pattern indices, blink/eyesYure/mouthFixed/hideEyesHighlight booleans. Changes update ChaFileStatus so they persist in saved scenes.")]
    public static Task<string> SetExpression(
        WebSocketService webSocketService,
        int objectId,
        [Description("Eye pattern index")] int? eyes = null,
        [Description("Eyebrow pattern index")] int? eyebrow = null,
        [Description("Mouth pattern index")] int? mouth = null,
        [Description("Eye open amount 0..1")] float? eyesOpen = null,
        [Description("Mouth open amount 0..1")] float? mouthOpen = null,
        [Description("Eyebrow open amount 0..1")] float? eyebrowOpen = null,
        [Description("Enable/disable blinking")] bool? blink = null,
        [Description("Eye look pattern index")] int? eyesLook = null,
        [Description("Neck/head look pattern index")] int? neckLook = null,
        [Description("Tears level (0-3)")] int? tears = null,
        [Description("Tongue state (0-?)")] int? tongue = null,
        [Description("Blush (hohoAkaRate) 0..1")] float? blush = null,
        [Description("Fix the mouth state")] bool? mouthFixed = null,
        [Description("Eyes shaking / yure flag")] bool? eyesYure = null,
        [Description("Hide the eye highlight")] bool? hideEyesHighlight = null,
        [Description("Optional: refuse to change if the scene revision differs from this value")] int? expectedSceneRevision = null) =>
        Send(webSocketService, new FaceCommand
        {
            type = "face",
            command = "set",
            objectId = objectId,
            eyes = eyes,
            eyebrow = eyebrow,
            mouth = mouth,
            eyesOpen = eyesOpen,
            mouthOpen = mouthOpen,
            eyebrowOpen = eyebrowOpen,
            blink = blink,
            eyesLook = eyesLook,
            neckLook = neckLook,
            tears = tears,
            tongue = tongue,
            blush = blush,
            mouthFixed = mouthFixed,
            eyesYure = eyesYure,
            hideEyesHighlight = hideEyesHighlight,
            expectedSceneRevision = expectedSceneRevision
        }, 10000);

    private static async Task<string> Send(WebSocketService service, FaceCommand request, int timeoutMs)
    {
        try
        {
            return await service.SendRequestAsync<FaceCommand, string>(request, timeoutMs)
                ?? JsonSerializer.Serialize(new { type = "error", message = "Empty face response." });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { type = "error", message = ex.Message });
        }
    }
}
