using System.ComponentModel;
using KKStudioSocket.Models.Requests;
using KoikatuMCP.Services;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuAttachmentTools
{
    [McpServerTool, Description("List available Studio attachment points with key, ID, name and group.")]
    public static Task<string> ListAttachmentPoints(WebSocketService webSocketService, int characterId) =>
        webSocketService.SendJsonAsync(new AttachmentCommand {
            type = "attachment", command = "list_attachment_points", characterId = characterId });

    [McpServerTool, Description("Parent at a native attachment key, ID or name. Local overrides take precedence. Other bones require constraint_create.")]
    public static Task<string> AttachToBone(WebSocketService webSocketService, int objectId, int characterId, string bone, bool keepWorld = true,
        float[]? localPosition = null, float[]? localRotation = null) =>
        webSocketService.SendJsonAsync(new AttachmentCommand {
            type = "attachment", command = "attach_to_bone", objectId = objectId, characterId = characterId,
            bone = bone, keepWorld = keepWorld, localPosition = localPosition,
            localRotation = localRotation });

    [McpServerTool, Description("Link source (driver) to target (follower) with NodesConstraints. Use object or bone references without offsets.")]
    public static Task<string> ConstraintCreate(WebSocketService webSocketService, TargetRef source, TargetRef target, bool position = true,
        bool rotation = true, bool scale = false, bool keepOffset = true) =>
        webSocketService.SendJsonAsync(new ConstraintCommand {
            type = "constraint", command = "constraint_create", source = source, target = target, position = position,
            rotation = rotation, scale = scale, keepOffset = keepOffset });

    [McpServerTool, Description("List live NodesConstraints links with session IDs.")]
    public static Task<string> ConstraintList(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new ConstraintCommand {
            type = "constraint", command = "constraint_list" });

    [McpServerTool, Description("Remove one current NodesConstraints link using its session ID.")]
    public static Task<string> ConstraintDelete(WebSocketService webSocketService, int constraintId) =>
        webSocketService.SendJsonAsync(new ConstraintCommand {
            type = "constraint", command = "constraint_delete", constraintId = constraintId });
}
