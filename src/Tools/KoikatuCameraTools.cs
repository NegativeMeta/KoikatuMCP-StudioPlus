using System.ComponentModel;
using KoikatuMCP.Services;
using ModelContextProtocol.Server;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Models.Responses;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuCameraTools
{
    [McpServerTool, Description("Edit the free camera orbit. Position sets the base-relative pivot. Preserves orbital distance.")]
    public static async Task<string> CameraSetview(
        WebSocketService webSocketService,
        [Description("Orbit pivot [X, Y, Z] in Studio base coordinates (optional)")] float[]? position = null,
        [Description("Camera rotation [pitch, yaw, roll] in degrees (optional)")] float[]? rotation = null,
        [Description("Field of view in degrees (optional)")] float? fov = null)
    {
        try
        {
            var request = new CameraCommand
            {
                type = "camera",
                command = "setview",
                pos = position,
                rot = rotation,
                fov = fov
            };

            var response = await webSocketService.SendRequestAsync<CameraCommand, SuccessResponse>(request);

            if (response?.type == "success")
            {
                return $"✅ Camera view updated successfully! {response.message}";
            }
            else
            {
                throw new StudioCommandException("INVALID_RESPONSE", response?.message ?? "Unexpected Studio response.");
            }
        }
        catch (Exception ex)
        {
            return WebSocketService.ErrorJson(ex);
        }
    }

    [McpServerTool, Description("Read render worldPosition, rotation, vertical FOV, near clip, active camera and the free orbit pivot, offset and distance.")]
    public static Task<string> CameraGetState(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new CameraCommand { type = "camera", command = "get_state" });

    [McpServerTool, Description("Set a free orbit around a world target [x,y,z] with world Euler rotation in degrees and positive distance. Optional vertical FOV in degrees (1-179).")]
    public static Task<string> CameraSetOrbit(WebSocketService webSocketService,
        float[] target, float[] rotation, float distance, float? fov = null) =>
        webSocketService.SendJsonAsync(new CameraCommand {
            type = "camera", command = "set_orbit", target = target, rot = rotation, distance = distance, fov = fov });

    [McpServerTool, Description("Place the free camera at a world position. Supply either a world lookAt point or Euler rotation (degrees), or keep current orientation. Roll adds degrees around the optical axis.")]
    public static Task<string> CameraSetWorld(WebSocketService webSocketService,
        float[] position, float[]? lookAt = null, float[]? rotation = null, float? fov = null, float? roll = null) =>
        webSocketService.SendJsonAsync(new CameraCommand {
            type = "camera", command = "set_world", pos = position, lookAt = lookAt, rot = rotation, fov = fov, roll = roll });

    [McpServerTool, Description("Read a Studio camera object's world pose and FOV. Inactive cameras require KK_SaveCameraObjectFov for FOV. Use get_world_transform for pose alone.")]
    public static Task<string> CameraObjectGet(WebSocketService webSocketService, int cameraId) =>
        webSocketService.SendJsonAsync(new CameraCommand {
            type = "camera", command = "object_get", cameraId = cameraId });

    [McpServerTool, Description("Set camera object world position, Euler rotation or vertical FOV in degrees. Only FOV requires KK_SaveCameraObjectFov.")]
    public static Task<string> CameraObjectSet(WebSocketService webSocketService,
        int cameraId, float[]? position = null, float[]? rotation = null, float? fov = null) =>
        webSocketService.SendJsonAsync(new CameraCommand {
            type = "camera", command = "object_set", cameraId = cameraId, pos = position, rot = rotation, fov = fov });

    [McpServerTool, Description("Frame a posed character with the free perspective camera. Framing accepts face, bust, waist or full. Angle accepts front, side or back. Margin is the fraction reserved per edge [0, 0.5).")]
    public static Task<string> CameraFrameCharacter(WebSocketService webSocketService,
        int characterId, string framing, string angle = "front", float? fov = null, float margin = 0.1f) =>
        webSocketService.SendJsonAsync(new CameraCommand {
            type = "camera", command = "frame_character", characterId = characterId,
            framing = framing, angle = angle, fov = fov, margin = margin });

    [McpServerTool, Description("Place the free camera over a left or right shoulder. Offset [right,up,forward] replaces the default from that shoulder in torso axes. Aim at the target character's head or targetBone.")]
    public static Task<string> CameraOverShoulder(WebSocketService webSocketService, int foregroundId,
        int targetId, string shoulder, float[]? offset = null, float? fov = null, string? targetBone = null) =>
        webSocketService.SendJsonAsync(new CameraCommand {
            type = "camera", command = "over_shoulder", foregroundId = foregroundId, targetId = targetId,
            shoulder = shoulder, offset = offset, fov = fov, targetBone = targetBone });

    [McpServerTool, Description("Switch the viewport to a specific camera object")]
    public static async Task<string> CameraSwitch(
        WebSocketService webSocketService,
        [Description("ID of the camera object to switch to")] int cameraId)
    {
        try
        {
            var request = new CameraCommand
            {
                type = "camera",
                command = "switch",
                cameraId = cameraId
            };

            var response = await webSocketService.SendRequestAsync<CameraCommand, SuccessResponse>(request);

            if (response?.type == "success")
            {
                return $"✅ Switched to camera successfully! {response.message}";
            }
            else
            {
                throw new StudioCommandException("INVALID_RESPONSE", response?.message ?? "Unexpected Studio response.");
            }
        }
        catch (Exception ex)
        {
            return WebSocketService.ErrorJson(ex);
        }
    }

    [McpServerTool, Description("Return to free camera mode (default)")]
    public static async Task<string> CameraFree(
        WebSocketService webSocketService)
    {
        try
        {
            var request = new CameraCommand
            {
                type = "camera",
                command = "free"
            };

            var response = await webSocketService.SendRequestAsync<CameraCommand, SuccessResponse>(request);

            if (response?.type == "success")
            {
                return $"✅ Switched to free camera mode! {response.message}";
            }
            else
            {
                throw new StudioCommandException("INVALID_RESPONSE", response?.message ?? "Unexpected Studio response.");
            }
        }
        catch (Exception ex)
        {
            return WebSocketService.ErrorJson(ex);
        }
    }

    [McpServerTool, Description("Read the base-relative orbit pivot and rotation, rendered world position, FOV and active camera.")]
    public static async Task<string> CameraGetview(
        WebSocketService webSocketService)
    {
        try
        {
            var request = new CameraCommand
            {
                type = "camera",
                command = "getview"
            };

            var response = await webSocketService.SendRequestAsync<CameraCommand, CameraViewResponse>(request);

            if (response?.type == "success")
            {
                var pos = response.pos ?? new float[] { 0, 0, 0 };
                var rot = response.rot ?? new float[] { 0, 0, 0 };
                var fov = response.fov;
                var mode = response.mode ?? "unknown";
                var activeCameraId = response.activeCameraId;

                var result = $"📹 Current Camera Information:\n";
                result += $"   🎯 Orbit pivot: ({pos[0]:F2}, {pos[1]:F2}, {pos[2]:F2})\n";
                if (response.worldPosition is { Length: 3 } world)
                    result += $"   Render position: ({world[0]:F3}, {world[1]:F3}, {world[2]:F3})\n";
                result += $"   🔄 Orbit rotation: ({rot[0]:F2}, {rot[1]:F2}, {rot[2]:F2})\n";
                result += $"   🔍 Field of View: {fov:F1}°\n";
                result += $"   📷 Mode: {mode}\n";

                if (activeCameraId.HasValue)
                {
                    result += $"   🎬 Active Camera ID: {activeCameraId.Value}";
                }
                else
                {
                    result += $"   🎬 Active Camera: Free Camera";
                }

                return result;
            }
            else
            {
                throw new StudioCommandException("INVALID_RESPONSE", response?.message ?? "Unexpected Studio response.");
            }
        }
        catch (Exception ex)
        {
            return WebSocketService.ErrorJson(ex);
        }
    }
}