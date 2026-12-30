using System.ComponentModel;
using System.Text.Json;
using KoikatuMCP.Services;
using KKStudioSocket.Models.Requests;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuPoseTools
{
    [McpServerTool, Description("List the FK bones Studio knows about for a character (from Studio's bone table) with current FK rotation. Each item: id, bone (transform name, e.g. cf_j_arm_L_01), name (display name), group, groupName, level, fkActive, rot [x,y,z] euler degrees, overridden. Use search/group to filter. Pass the numeric id or the bone name to rotate_bone.")]
    public static Task<string> ListBones(
        WebSocketService webSocketService,
        int objectId,
        [Description("Optional case-insensitive substring filter on transform name or display name")] string? search = null,
        [Description("Optional bone group filter: Arm, Hand, Leg, Head, Neck, Hair, Breast, Skirt, Body")] string? group = null) =>
        Send(webSocketService, new PoseCommand
        {
            type = "pose",
            command = "bones",
            objectId = objectId,
            search = search,
            group = group
        }, 10000);

    [McpServerTool, Description("Pose a character by rotating one bone (FK). bone = numeric bone id or bone name from list_bones. rot = [x,y,z] euler angles in degrees applied to the bone's local rotation (mode 'set' replaces, 'add' adds to the current value). The plugin enables FK mode and the bone's FK group automatically; the pose is stored in the character's scene data, so save_scene keeps it. Returns previousRot, rot, fkEnabled and warnings.")]
    public static Task<string> RotateBone(
        WebSocketService webSocketService,
        int objectId,
        [Description("Bone id (number as string) or bone name from list_bones")] string bone,
        [Description("Euler angles [x,y,z] in degrees")] float[] rot,
        [Description("'set' (default) or 'add'")] string mode = "set",
        [Description("Optional: refuse to change if the scene revision differs from this value")] int? expectedSceneRevision = null) =>
        Send(webSocketService, new PoseCommand
        {
            type = "pose",
            command = "rotate",
            objectId = objectId,
            bone = bone,
            rot = rot,
            mode = mode,
            expectedSceneRevision = expectedSceneRevision
        }, 10000);

    [McpServerTool, Description("Reset FK posing on a character. scope 'all' (default): reset every bone group and leave FK mode (animation controls the character again); scope 'group' with group = RightLeg/LeftLeg/RightArm/LeftArm/RightHand/LeftHand/Neck/Hair/Breast/Skirt/Body: reset and disable that group only; scope 'bone' with bone: set that single bone's stored rotation to zero.")]
    public static Task<string> ResetPose(
        WebSocketService webSocketService,
        int objectId,
        [Description("all (default), group or bone")] string scope = "all",
        [Description("Bone group name for scope=group")] string? group = null,
        [Description("Bone id/name for scope=bone")] string? bone = null,
        [Description("For scope=group/all: also disable FK for the group so the animator drives it again (default true)")] bool disableFk = true,
        [Description("Optional: refuse to change if the scene revision differs from this value")] int? expectedSceneRevision = null) =>
        Send(webSocketService, new PoseCommand
        {
            type = "pose",
            command = "reset",
            objectId = objectId,
            scope = scope,
            group = group,
            bone = bone,
            disableFk = disableFk,
            expectedSceneRevision = expectedSceneRevision
        }, 10000);

    [McpServerTool, Description("List saved Studio pose files (.dat in UserData/studio/pose) with their stored pose name, size and modified time. Newest first.")]
    public static Task<string> ListPoses(
        WebSocketService webSocketService,
        [Description("Case-insensitive substring filter on file name")] string? search = null,
        int offset = 0,
        [Description("Page size (1-200, default 50)")] int limit = 50) =>
        Send(webSocketService, new PoseCommand
        {
            type = "pose",
            command = "list_poses",
            search = search,
            offset = offset,
            limit = limit
        }, 10000);

    [McpServerTool, Description("Save the character's current pose (current animation frame + FK/IK bone state + expression) as a native Studio pose file in UserData/studio/pose via Studio's PauseCtrl. Returns the generated fileName, stored name, sizeBytes.")]
    public static Task<string> SavePose(
        WebSocketService webSocketService,
        int objectId,
        [Description("Display name stored inside the pose file (default: 'pose <timestamp>')")] string? name = null,
        [Description("Optional: refuse to save if the scene revision differs from this value")] int? expectedSceneRevision = null) =>
        Send(webSocketService, new PoseCommand
        {
            type = "pose",
            command = "save_pose",
            objectId = objectId,
            name = name,
            expectedSceneRevision = expectedSceneRevision
        }, 15000);

    [McpServerTool, Description("Apply a saved Studio pose file to a character (native PauseCtrl.Load): sets the animation frame, FK/IK bone state and expression stored in the pose. fileName comes from list_poses (with or without .dat). verifies the pose was saved for the same body sex. Returns fileName, name, fkEnabled.")]
    public static Task<string> LoadPose(
        WebSocketService webSocketService,
        int objectId,
        [Description("Pose file name from list_poses, with or without .dat")] string fileName,
        [Description("Optional: refuse to load if the scene revision differs from this value")] int? expectedSceneRevision = null) =>
        Send(webSocketService, new PoseCommand
        {
            type = "pose",
            command = "load_pose",
            objectId = objectId,
            fileName = fileName,
            expectedSceneRevision = expectedSceneRevision
        }, 15000);

    private static async Task<string> Send(WebSocketService service, PoseCommand request, int timeoutMs)
    {
        try
        {
            return await service.SendRequestAsync<PoseCommand, string>(request, timeoutMs)
                ?? JsonSerializer.Serialize(new { type = "error", message = "Empty pose response." });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { type = "error", message = ex.Message });
        }
    }
}
