using System;
using System.Collections;
using System.Reflection;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Models.Responses;
using KKStudioSocket.Services;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace KKStudioSocket.Commands
{
    public class ScreenshotCommandHandler : BaseCommandHandler
    {
        private static bool capturePending;

        public ScreenshotCommandHandler(Action<string> sendCallback) : base(sendCallback) { }

        public void Handle(ScreenshotCommand cmd)
        {
            try
            {
                int width = cmd.width ?? 854;
                int height = cmd.height ?? 480;
                if (width < 1 || height < 1 || width > SystemInfo.maxTextureSize || height > SystemInfo.maxTextureSize)
                    throw new CommandException("INVALID_DIMENSIONS", "Dimensions must be positive and within Unity's maximum texture size.");
                if (capturePending)
                    throw new CommandException("CAPTURE_BUSY", "A synchronized capture is already pending.");

                if (cmd.type == "capture_at_time")
                {
                    FrameSynchronizationService.Evaluate(cmd);
                    KKStudioSocketPlugin.Instance.StartCoroutine(CaptureFrame(width, height, 1, true, false));
                }
                else if (cmd.type == "capture_frame")
                {
                    int wait = cmd.waitFrames ?? 1;
                    if (wait < 0 || wait > 300)
                        throw new CommandException("INVALID_ARGUMENT", "waitFrames must be between 0 and 300.");
                    KKStudioSocketPlugin.Instance.StartCoroutine(CaptureFrame(width, height, wait, cmd.hideUI ?? true, cmd.mark ?? false));
                }
                else
                {
                    Capture(width, height, true, cmd.transparency ?? false, cmd.mark ?? true);
                }
            }
            catch (Exception ex) { SendFailure(ex); }
        }

        private IEnumerator CaptureFrame(int width, int height, int wait, bool hideUI, bool mark)
        {
            capturePending = true;
            Image overlay = null;
            bool wasEnabled = false;
            int revision = StudioOperationCoordinator.SceneRevision;
            try
            {
                for (int i = 0; i < wait; i++) yield return null;
                // Screen readback includes the visible UI. Enable Studio's own capture
                // mark for this render only, and restore it even if encoding fails.
                if (!hideUI && mark)
                {
                    try
                    {
                        CheckScene(revision);
                        var shot = Studio.Studio.Instance?.gameScreenShot;
                        var field = typeof(Studio.GameScreenShot).GetField("imageCap",
                            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                        overlay = shot == null ? null : field?.GetValue(shot) as Image;
                        if (overlay == null)
                            throw new CommandException("MARK_UNAVAILABLE", "Studio capture mark is unavailable.");
                        wasEnabled = overlay.enabled;
                        overlay.enabled = true;
                    }
                    catch (Exception ex)
                    {
                        SendFailure(ex);
                        yield break;
                    }
                }

                // Even waitFrames=0 captures after this frame's animation, IK and LateUpdate.
                yield return new WaitForEndOfFrame();
                try
                {
                    CheckScene(revision);
                    Capture(width, height, hideUI, false, mark);
                }
                catch (Exception ex) { SendFailure(ex); }
            }
            finally
            {
                if (overlay != null) overlay.enabled = wasEnabled;
                capturePending = false;
            }
        }

        private static void CheckScene(int revision)
        {
            if (StudioOperationCoordinator.IsBusy || revision != StudioOperationCoordinator.SceneRevision)
                throw new CommandException("SCENE_CHANGED", "Studio changed scenes or became busy while waiting.");
        }

        private void Capture(int width, int height, bool hideUI, bool transparency, bool mark)
        {
            var png = Png(width, height, hideUI, transparency, mark);

            Send(JsonConvert.SerializeObject(new ScreenshotSuccessResponse
            {
                message = "Screenshot captured successfully",
                data = new ScreenshotData
                {
                    image = Convert.ToBase64String(png), width = width, height = height,
                    format = "png", transparency = transparency, size = png.Length
                }
            }));
        }

        internal static byte[] Png(int width, int height, bool hideUI, bool transparency, bool mark)
        {
            var shot = Studio.Studio.Instance?.gameScreenShot;
            if (shot == null) throw new CommandException("CAPTURE_UNAVAILABLE", "GameScreenShot is not available.");
            var png = hideUI ? shot.CreatePngScreen(width, height, transparency, mark) : ReadScreen(width, height);
            if (png == null || png.Length == 0)
                throw new CommandException("CAPTURE_FAILED", "Studio returned an empty image.");

            return png;
        }

        private static byte[] ReadScreen(int width, int height)
        {
            var previous = RenderTexture.active;
            Texture2D screen = null, scaled = null;
            RenderTexture target = null;
            try
            {
                RenderTexture.active = null;
                screen = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                screen.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
                screen.Apply();
                if (width == Screen.width && height == Screen.height) return screen.EncodeToPNG();

                target = RenderTexture.GetTemporary(width, height, 0);
                Graphics.Blit(screen, target);
                RenderTexture.active = target;
                scaled = new Texture2D(width, height, TextureFormat.RGB24, false);
                scaled.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                scaled.Apply();
                return scaled.EncodeToPNG();
            }
            finally
            {
                RenderTexture.active = previous;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                if (screen != null) UnityEngine.Object.Destroy(screen);
                if (scaled != null) UnityEngine.Object.Destroy(scaled);
            }
        }
    }
}
