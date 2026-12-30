using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using KKStudioSocket.Commands;
using Studio;

namespace KKStudioSocket.Integrations
{
    internal static class CameraFovAdapter
    {
        private const string Guid = "com.rikkibalboa.bepinex.savecameraobjectfov";

        // Resolve the live dictionary each time. The plugin can replace it on scene load.
        internal static IDictionary<OCICamera, float> RequireStore()
        {
            if (!Chainloader.PluginInfos.TryGetValue(Guid, out var plugin) || plugin.Instance == null)
                throw new CommandException("CAMERA_FOV_UNAVAILABLE", "KK_SaveCameraObjectFov.dll is not loaded.");
            var type = plugin.Instance.GetType();
            var field = type.GetField("cameras", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            var store = field?.GetValue(null) as IDictionary<OCICamera, float>;
            if (type.FullName != "Plugins.SaveCameraObjectFov" || store == null || store.IsReadOnly)
                throw new CommandException("CAMERA_FOV_INCOMPATIBLE", "KK_SaveCameraObjectFov has no compatible initialized camera store.");
            return store;
        }

        internal static float Read(OCICamera camera, out string source)
        {
            var studio = Studio.Studio.Instance;
            if (studio.ociCamera == camera)
            {
                source = "render";
                return studio.cameraCtrl.mainCmaera.fieldOfView;
            }
            if (RequireStore().TryGetValue(camera, out var value))
            {
                source = "stored";
                return value;
            }
            // ChangeCameraPostfix initializes unvisited cameras from the current parse.
            source = "inherited";
            return studio.cameraCtrl.fieldOfView;
        }

        internal static void Set(OCICamera camera, float value)
        {
            RequireStore()[camera] = value;
            var studio = Studio.Studio.Instance;
            if (studio.ociCamera == camera) studio.cameraCtrl.fieldOfView = value;
        }
    }
}
