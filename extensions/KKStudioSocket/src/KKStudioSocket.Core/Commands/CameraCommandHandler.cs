using System;
using Newtonsoft.Json;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Models.Responses;
using KKStudioSocket.Services;
using UnityEngine;
using static KKStudioSocket.Services.CameraStateService;
using static KKStudioSocket.Services.TransformResolver;

namespace KKStudioSocket.Commands
{
    public class CameraCommandHandler : BaseCommandHandler
    {
        public CameraCommandHandler(Action<string> sendCallback) : base(sendCallback) { }

        public void Handle(CameraCommand cmd)
        {
            try
            {
                var command = cmd.command?.ToLowerInvariant();
                switch (command)
                {
                    case "get_state":
                        SendResult(State());
                        break;
                    case "set_orbit":
                        SendResult(Orbit(Vector(cmd.target, "target"), Quaternion.Euler(Vector(cmd.rot, "rotation")),
                            cmd.distance ?? 0, cmd.fov));
                        break;
                    case "set_world":
                        SendResult(World(cmd));
                        break;
                    case "object_get":
                    case "object_set":
                        SendResult(ObjectView(cmd, command == "object_set"));
                        break;
                    case "frame_character":
                        SendResult(CameraFramingService.Frame(cmd));
                        break;
                    case "over_shoulder":
                        SendResult(CameraFramingService.OverShoulder(cmd));
                        break;
                    case "setview":
                        // Preserve the legacy base-relative pivot, rotation and orbital offset.
                        var ctrl = Controller;
                        var pivot = cmd.pos == null ? ctrl.targetPos : Vector(cmd.pos, "position");
                        var angles = cmd.rot == null ? ctrl.cameraAngle : Vector(cmd.rot, "rotation");
                        if (cmd.fov.HasValue) ctrl.fieldOfView = Fov(cmd.fov);
                        if (cmd.pos != null) ctrl.targetPos = pivot;
                        if (cmd.rot != null) ctrl.cameraAngle = angles;
                        Success("Camera view updated successfully");
                        break;
                    case "switch":
                        Select(CameraObject(cmd.cameraId));
                        Success("Switched to camera " + cmd.cameraId);
                        break;
                    case "getview":
                        Send(JsonConvert.SerializeObject(State(true)));
                        break;
                    case "free":
                        Select(null);
                        Success("Switched to free camera mode");
                        break;
                    default:
                        throw new CommandException("INVALID_COMMAND", "Unsupported camera command: " + cmd.command);
                }
            }
            catch (Exception ex) { SendFailure(ex); }
        }

        private void Success(string message)
        {
            Send(JsonConvert.SerializeObject(new SuccessResponse { message = message }));
        }
    }
}
