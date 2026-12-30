using KKStudioSocket.Commands;
using KKStudioSocket.Integrations;
using KKStudioSocket.Models.Requests;
using Studio;
using UnityEngine;
using static KKStudioSocket.Services.TransformResolver;

namespace KKStudioSocket.Services
{
    internal static class CameraStateService
    {
        internal static Studio.CameraControl Controller
        {
            get
            {
                var ctrl = Studio.Studio.Instance?.cameraCtrl;
                if (ctrl == null || ctrl.mainCmaera == null)
                    throw new CommandException("CAMERA_NOT_READY", "Studio render camera is unavailable.");
                return ctrl;
            }
        }

        internal static OCICamera CameraObject(int? id)
        {
            var camera = Find(id) as OCICamera;
            if (camera == null)
                throw new CommandException("NOT_CAMERA", "Object " + id + " is not a camera.");
            if (camera.objectItem == null)
                throw new CommandException("CAMERA_NOT_READY", "Camera object is not initialized.");
            return camera;
        }

        internal static void Select(OCICamera camera)
        {
            var studio = Studio.Studio.Instance;
            if (studio.ociCamera == camera) return;
            // Drive OnValueChanged first so SaveCameraObjectFov sees the previous camera.
            if (studio.cameraSelector != null) studio.cameraSelector.SetCamera(camera);
            if (studio.ociCamera != camera)
            {
                if (camera == null) studio.ChangeCamera(studio.ociCamera, false, false);
                else studio.ChangeCamera(camera, true, false);
            }
            if (studio.ociCamera != camera)
                throw new CommandException("CAMERA_SWITCH_FAILED", "Studio did not select the requested camera.");
        }

        internal static object State(bool legacy = false)
        {
            var ctrl = Controller;
            var data = ctrl.Export();
            var render = ctrl.mainCmaera;
            var active = Studio.Studio.Instance.ociCamera;
            var pivot = ctrl.transBase == null ? data.pos : ctrl.transBase.TransformPoint(data.pos);
            var mode = active == null ? "free" : "object";
            var activeCameraId = active?.objectInfo.dicKey;
            if (legacy)
                return new Models.Responses.CameraViewResponse
                {
                    message = "Current camera view retrieved",
                    pos = XYZ(data.pos), rot = XYZ(data.rotate), fov = render.fieldOfView,
                    worldPosition = XYZ(render.transform.position), mode = mode, activeCameraId = activeCameraId
                };
            return new
            {
                mode, activeCameraId, pivot = XYZ(pivot), worldPosition = XYZ(render.transform.position),
                rotation = XYZ(render.transform.eulerAngles), orbitRotation = XYZ(data.rotate),
                distance = data.distance.magnitude, orbitOffset = XYZ(data.distance),
                fov = render.fieldOfView, nearClip = render.nearClipPlane, orthographic = render.orthographic
            };
        }

        internal static float Fov(float? requested)
        {
            float value = requested ?? Controller.fieldOfView;
            if (!Finite(value) || value < 1f || value > 179f)
                throw new CommandException("INVALID_FOV", "Vertical FOV must be between 1 and 179 degrees.");
            return value;
        }

        internal static object Orbit(Vector3 target, Quaternion rotation, float distance, float? fov)
        {
            var ctrl = Controller;
            if (Studio.Studio.Instance.ociCamera != null)
                throw new CommandException("CAMERA_OBJECT_ACTIVE", "Call camera_free before editing the free camera.");
            if (!Finite(distance) || distance <= 0)
                throw new CommandException("INVALID_DISTANCE", "Orbital distance must be positive.");
            var data = ctrl.Export();
            var basis = ctrl.transBase;
            data.pos = basis == null ? target : basis.InverseTransformPoint(target);
            data.rotate = (basis == null ? rotation : Quaternion.Inverse(basis.rotation) * rotation).eulerAngles;
            data.distance = new Vector3(0, 0, -distance);
            data.parse = Fov(fov);

            // CameraUpdate clamps these values during LateUpdate. Avoid a transient, misleading success.
            if ((ctrl.isLimitDir && distance > ctrl.limitDir) ||
                (ctrl.isLimitPos && data.pos.magnitude > ctrl.limitPos))
                throw new CommandException("CAMERA_LIMIT", "Requested orbit exceeds Studio's active distance or pivot limit.");

            ctrl.Import(data);
            // Match CameraUpdate immediately, without SetCamera's side effect of replacing cameraReset.
            ctrl.transform.SetPositionAndRotation(target + rotation * data.distance, rotation);
            return State();
        }

        internal static Quaternion Look(Vector3 direction)
        {
            if (direction.sqrMagnitude < 1e-10f)
                throw new CommandException("INVALID_TARGET", "Camera position and lookAt must differ.");
            var up = Mathf.Abs(Vector3.Dot(direction.normalized, Vector3.up)) > 0.99999f ? Vector3.forward : Vector3.up;
            return Quaternion.LookRotation(direction, up);
        }

        internal static object World(CameraCommand cmd)
        {
            var position = Vector(cmd.pos, "position");
            if (cmd.lookAt != null && cmd.rot != null)
                throw new CommandException("INVALID_ARGUMENT", "Choose either lookAt or rotation.");
            var rotation = cmd.rot == null ? Controller.mainCmaera.transform.rotation : Quaternion.Euler(Vector(cmd.rot, "rotation"));
            var distance = Controller.Export().distance.magnitude;
            if (distance <= 0) distance = 1f;
            if (cmd.lookAt != null)
            {
                var direction = Vector(cmd.lookAt, "lookAt") - position;
                rotation = Look(direction);
                distance = direction.magnitude;
            }
            if (cmd.roll.HasValue)
            {
                if (!Finite(cmd.roll.Value)) throw new CommandException("INVALID_ARGUMENT", "Roll must be finite.");
                rotation *= Quaternion.AngleAxis(cmd.roll.Value, Vector3.forward);
            }
            return Orbit(position + rotation * Vector3.forward * distance, rotation, distance, cmd.fov);
        }

        internal static object ObjectView(CameraCommand cmd, bool update)
        {
            var camera = CameraObject(cmd.cameraId);
            var t = camera.objectItem.transform;
            if (update)
            {
                if (cmd.pos == null && cmd.rot == null && !cmd.fov.HasValue)
                    throw new CommandException("INVALID_ARGUMENT", "Supply position, rotation or fov.");
                var position = cmd.pos == null ? t.position : Vector(cmd.pos, "position");
                var rotation = cmd.rot == null ? t.rotation : Quaternion.Euler(Vector(cmd.rot, "rotation"));
                var guide = camera.guideObject;
                if (guide == null || guide.transformTarget == null)
                    throw new CommandException("CAMERA_NOT_READY", "Camera guide is unavailable.");
                if (cmd.fov.HasValue) CameraFovAdapter.Set(camera, Fov(cmd.fov));
                if (cmd.pos != null) guide.SetWorldPos(position);
                if (cmd.rot != null)
                {
                    var parent = guide.nonconnect && guide.parent != null ? guide.parent : t.parent;
                    guide.changeAmount.rot = (parent == null ? rotation : Quaternion.Inverse(parent.rotation) * rotation).eulerAngles;
                }
                if (cmd.pos != null || cmd.rot != null) t.SetPositionAndRotation(position, rotation);
                if (!cmd.fov.HasValue)
                    return new { cameraId = cmd.cameraId, position = XYZ(t.position), rotation = XYZ(t.eulerAngles) };
            }
            var fov = CameraFovAdapter.Read(camera, out var source);
            return new
            {
                cameraId = cmd.cameraId, active = Studio.Studio.Instance.ociCamera == camera,
                position = XYZ(t.position), rotation = XYZ(t.eulerAngles), fov, fovSource = source
            };
        }
    }
}
