using System.ComponentModel;
using KKStudioSocket.Models.Requests;
using KoikatuMCP.Services;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuTransferTools
{
    [McpServerTool, Description("Duplicate a Studio subtree 1-20 times. Offset is a local step. Set includeChildren=false to retain only each cloned root.")]
    public static Task<string> DuplicateObject(WebSocketService webSocketService, int objectId, int count = 1, float[]? offset = null,
        bool includeChildren = true) =>
        webSocketService.SendJsonAsync(new TransferCommand {
            type = "transfer", command = "duplicate_object", objectId = objectId, count = count, offset = offset,
            includeChildren = includeChildren }, 60000);

    [McpServerTool, Description("Rename the workspace node. Native persistence is available for folders and cameras.")]
    public static Task<string> RenameObject(WebSocketService webSocketService, int objectId, string name) =>
        webSocketService.SendJsonAsync(new TransferCommand {
            type = "transfer", command = "rename_object", objectId = objectId, name = name });

    [McpServerTool, Description("Copy selected transform channels in local or world space. World scale assumes no shear.")]
    public static Task<string> CopyTransform(WebSocketService webSocketService, int sourceId, int[] targetIds, bool position = true,
        bool rotation = true, bool scale = true, string space = "local") =>
        webSocketService.SendJsonAsync(new TransferCommand {
            type = "transfer", command = "copy_transform", sourceId = sourceId, targetIds = targetIds,
            position = position, rotation = rotation, scale = scale, space = space });

    [McpServerTool, Description("Copy local FK and IK data, hand poses and optional facial expression. Preserve destination kinematic mode.")]
    public static Task<string> CopyPose(WebSocketService webSocketService, int sourceCharacterId, int[] targetCharacterIds, bool includeFK = true,
        bool includeIK = true, bool includeHands = true, bool includeExpression = false) =>
        webSocketService.SendJsonAsync(new TransferCommand {
            type = "transfer", command = "copy_pose", sourceCharacterId = sourceCharacterId,
            targetCharacterIds = targetCharacterIds, includeFK = includeFK, includeIK = includeIK,
            includeHands = includeHands, includeExpression = includeExpression });

    [McpServerTool, Description("Reflect paired FK bones, IK targets and hands across local X. Direction is left_to_right, right_to_left or swap.")]
    public static Task<string> MirrorPose(WebSocketService webSocketService, int characterId, string direction = "swap") =>
        webSocketService.SendJsonAsync(new TransferCommand {
            type = "transfer", command = "mirror_pose", characterId = characterId, direction = direction });
}
