using System.ComponentModel;
using KKStudioSocket.Models.Requests;
using KoikatuMCP.Services;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuIKTools
{
    [McpServerTool, Description("Read active FK and IK modes, groups and hand pose IDs.")]
    public static Task<string> KinematicsGet(WebSocketService webSocketService, int characterId) =>
        webSocketService.SendJsonAsync(new IKCommand {
            type = "ik", command = "kinematics_get", characterId = characterId });

    [McpServerTool, Description("Select animation, fk, ik or fkik (requires KK_FKIK).")]
    public static Task<string> KinematicsSet(WebSocketService webSocketService, int characterId, string mode) =>
        webSocketService.SendJsonAsync(new IKCommand {
            type = "ik", command = "kinematics_set", characterId = characterId, mode = mode });

    [McpServerTool, Description("List named IK targets, local and world poses, rotation support and limb groups.")]
    public static Task<string> ListIkTargets(WebSocketService webSocketService, int characterId) =>
        webSocketService.SendJsonAsync(new IKCommand {
            type = "ik", command = "list_ik_targets", characterId = characterId });

    [McpServerTool, Description("Edit a named IK target in world or local space. Enable IK mode first. enabled affects the entire limb group.")]
    public static Task<string> SetIkTarget(WebSocketService webSocketService, int characterId, string target, float[]? position = null,
        float[]? rotation = null, string space = "world", bool? enabled = null) =>
        webSocketService.SendJsonAsync(new IKCommand {
            type = "ik", command = "set_ik_target", characterId = characterId, target = target, position = position,
            rotation = rotation, space = space, enabled = enabled });

    [McpServerTool, Description("List native hand pose IDs per side.")]
    public static Task<string> ListHandPoses(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new IKCommand {
            type = "ik", command = "list_hand_poses" });

    [McpServerTool, Description("Set a left or right hand pose by catalog ID.")]
    public static Task<string> SetHandPose(WebSocketService webSocketService, int characterId, string side, int poseId) =>
        webSocketService.SendJsonAsync(new IKCommand {
            type = "ik", command = "set_hand_pose", characterId = characterId, side = side, poseId = poseId });

    [McpServerTool, Description("Direct eyes, neck or both at a target. Follow updates the shared Studio gaze point until reset or scene change.")]
    public static Task<string> LookAt(WebSocketService webSocketService, int characterId, TargetRef target, string mode = "both",
        bool follow = false) =>
        webSocketService.SendJsonAsync(new GazeCommand {
            type = "gaze", command = "look_at", characterId = characterId, target = target, mode = mode,
            follow = follow });

    [McpServerTool, Description("Stop gaze tracking and restore neutral eye and neck patterns.")]
    public static Task<string> LookAtReset(WebSocketService webSocketService, int characterId) =>
        webSocketService.SendJsonAsync(new GazeCommand {
            type = "gaze", command = "look_at_reset", characterId = characterId });
}
