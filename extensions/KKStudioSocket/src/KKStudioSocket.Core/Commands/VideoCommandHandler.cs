using System;
using System.IO;
using KKStudioSocket.Integrations;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Newtonsoft.Json;
using UnityEngine;

namespace KKStudioSocket.Commands
{
    internal sealed class VideoCommandHandler : SceneEditHandler
    {
        private static VideoCommandHandler active;
        private static object last;
        private VideoExportAdapter adapter;
        private OperationRegistry operation;
        private Action<double> sample;
        private string staging, output, failure;
        private int revision, count, fps, sampled, captureRate, targetRate, vsync;
        private double start;
        private bool stopping;
        private float lastProgress;

        internal VideoCommandHandler(Action<string> reply) : base(reply) { }

        internal void Handle(VideoCommand cmd)
        {
            try
            {
                adapter = active?.adapter ?? new VideoExportAdapter();
                switch (cmd.command)
                {
                    case "video_status":
                        SendResult(new { isRecording = adapter.Recording, currentRecordingFrame = adapter.Frame,
                            currentRecordingTime = adapter.Seconds, recordingFrameLimit = adapter.Limit,
                            operation = active?.operation.Report(), stopping = active?.stopping, error = active?.failure, last });
                        break;
                    case "video_cancel":
                        if (active == null) throw new CommandException("NOT_CANCELLABLE", "No MCP export is running.");
                        SendResult(OperationRegistry.Lookup(active.operation.Id, true));
                        break;
                    case "video_export":
                        Begin(cmd);
                        Send(JsonConvert.SerializeObject(new { type = "success", operationId = operation.Id,
                            data = new { operationId = operation.Id, frames = count, outputPath = output, status = "running" } }));
                        break;
                    default: throw Invalid("Unknown video command.");
                }
            }
            catch (Exception ex) { SendFailure(ex); }
        }

        private void Begin(VideoCommand cmd)
        {
            if (active != null || OperationRegistry.Busy) throw new CommandException("STUDIO_BUSY", "Wait for Studio to be idle.");
            if (string.IsNullOrEmpty(cmd.outputPath) || !Path.IsPathRooted(cmd.outputPath) ||
                Path.GetPathRoot(cmd.outputPath).Length < 3 || !string.Equals(Path.GetExtension(cmd.outputPath), ".mp4", StringComparison.OrdinalIgnoreCase))
                throw Invalid("Use a new absolute .mp4 filename.");
            output = Path.GetFullPath(cmd.outputPath);
            if (File.Exists(output) || Directory.Exists(output) || !Directory.Exists(Path.GetDirectoryName(output)))
                throw Invalid("Output requires an existing parent directory and a new filename.");
            Range(cmd.start, "start");
            Range(cmd.end, "end");
            if (!cmd.start.HasValue || !cmd.end.HasValue || cmd.end <= cmd.start || !cmd.fps.HasValue ||
                cmd.fps < 1 || cmd.fps > 240 || !ValidSize(cmd.width) || !ValidSize(cmd.height))
                throw Invalid("Use start < end, 1-240 fps and even dimensions from 2 to 8192.");
            start = cmd.start.Value;
            fps = cmd.fps.Value;
            var frames = (cmd.end.Value - start) * fps;
            if (frames < 0.5 || frames > 1000000) throw Invalid("Expected 1-1000000 frames.");
            count = (int)Math.Round(frames, MidpointRounding.AwayFromZero);
            staging = Path.Combine(Path.GetDirectoryName(output), "mcp-video-" + Guid.NewGuid().ToString("N"));
            captureRate = Time.captureFramerate;
            targetRate = Application.targetFrameRate;
            vsync = QualitySettings.vSyncCount;
            revision = StudioOperationCoordinator.SceneRevision;
            try
            {
                adapter.Prepare(cmd, count, staging);
                sample = FrameSynchronizationService.Prepare(cmd.source, start + (count - 1) / (double)fps);
                sample(start);
                operation = new OperationRegistry("video_export");
                adapter.Start();
                if (!adapter.Recording) throw new CommandException("VIDEO_START_FAILED", "VideoExport did not enter recording mode.");
                lastProgress = Time.realtimeSinceStartup;
                active = this;
            }
            catch
            {
                if (operation != null && adapter.Recording)
                {
                    active = this;
                    failure = "VIDEO_START_FAILED";
                    Stop();
                }
                else
                {
                    adapter.Restore();
                    if (operation != null)
                    {
                        RestoreTiming();
                        operation.Complete(false, "VIDEO_START_FAILED");
                    }
                }
                throw;
            }
        }

        private static bool ValidSize(int? size) => size.HasValue && size >= 2 && size <= 8192 && size % 2 == 0;

        // RecordVideo starts its own coroutine and captures at end of frame. Never wait or encode here.
        internal static void Tick()
        {
            var job = active;
            if (job == null) return;
            try { job.Advance(); }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogWarning(ex);
                job.failure = (ex as CommandException)?.Code ?? "VIDEO_FAILED";
                try
                {
                    if (job.adapter.Recording && !job.stopping) { job.Stop(); return; }
                }
                catch (Exception stopError) { KKStudioSocketPlugin.Logger.LogWarning(stopError); }
                job.Finish();
            }
        }

        private void RestoreTiming()
        {
            // The native safe coroutine can exit on exception before resetting Unity's global timing.
            Time.captureFramerate = captureRate;
            Application.targetFrameRate = targetRate;
            QualitySettings.vSyncCount = vsync;
        }

        private void Stop()
        {
            stopping = true;
            lastProgress = Time.realtimeSinceStartup;
            adapter.Stop();
        }

        private void Advance()
        {
            if (operation.CancelRequested) failure = "CANCELLED";
            if (revision != StudioOperationCoordinator.SceneRevision) failure = "SCENE_CHANGED";
            if (!adapter.Recording) { Finish(); return; }
            // Keep the slot until the encoder has drained. Restoring closeWhenDone during recording
            // could cause VideoExport to close Studio after a cancellation.
            if (failure == null && Time.realtimeSinceStartup - lastProgress > 120) failure = "VIDEO_TIMEOUT";
            if (failure != null)
            {
                if (!stopping) Stop();
                return;
            }
            int frame = adapter.Frame;
            if (frame == sampled || frame >= count) return;
            if (frame != sampled + 1 || adapter.Limit != count)
                throw new CommandException("VIDEO_DESYNC", "Unexpected VideoExport frame counter.");
            sample(start + frame / (double)fps);
            sampled = frame;
            lastProgress = Time.realtimeSinceStartup;
        }

        private void Finish()
        {
            try
            {
                if (failure == null)
                {
                    var files = Directory.GetFiles(staging, "*.mp4");
                    if (adapter.Frame != count || sampled != count - 1 || files.Length != 1 || new FileInfo(files[0]).Length == 0)
                        failure = "VIDEO_INCOMPLETE";
                    else File.Move(files[0], output); // Same-volume publication, without overwrite.
                }
            }
            catch (Exception ex) { failure = "VIDEO_PUBLISH_FAILED"; KKStudioSocketPlugin.Logger.LogWarning(ex); }
            finally
            {
                try { adapter.Restore(); RestoreTiming(); }
                catch (Exception ex) { failure = "VIDEO_RESTORE_FAILED"; KKStudioSocketPlugin.Logger.LogWarning(ex); }
                operation.Complete(failure == null, failure);
                last = new { operation = operation.Report(), outputPath = output, staging, expectedFrames = count };
                active = null;
                SendCallback = null;
            }
            try { if (Directory.Exists(staging) && Directory.GetFileSystemEntries(staging).Length == 0) Directory.Delete(staging); }
            catch (Exception ex) { KKStudioSocketPlugin.Logger.LogWarning(ex); }
        }
    }
}
