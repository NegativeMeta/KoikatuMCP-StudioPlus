using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Newtonsoft.Json;
using UnityEngine;

namespace KKStudioSocket.Commands
{
    internal sealed class SequenceCommandHandler : SceneEditHandler
    {
        internal SequenceCommandHandler(Action<string> reply) : base(reply) { }

        internal void Handle(SequenceCommand cmd)
        {
            OperationRegistry job = null;
            try
            {
                if (cmd.command != "render_sequence") throw Invalid("Unknown sequence command.");
                if (OperationRegistry.Busy) throw new CommandException("STUDIO_BUSY", "Wait for Studio to be idle.");
                int revision = StudioOperationCoordinator.SceneRevision;
                if (cmd.expectedSceneRevision.HasValue && cmd.expectedSceneRevision != revision)
                    throw new CommandException("STALE_SCENE_REFERENCE", "Refresh the scene revision before rendering.");
                Range(cmd.start, "start");
                Range(cmd.end, "end");
                int w = cmd.width ?? 854, h = cmd.height ?? 480, fps = cmd.fps ?? 0;
                int max = Math.Min(8192, SystemInfo.maxTextureSize);
                if (!cmd.start.HasValue || !cmd.end.HasValue || cmd.end <= cmd.start || fps < 1 || fps > 240 ||
                    w < 1 || h < 1 || w > max || h > max)
                    throw Invalid("Use start < end, 1-240 fps and dimensions within 1-" + max + ".");
                double start = cmd.start.Value, exact = (cmd.end.Value - start) * fps;
                if (exact < 0.5 || exact > 1000000) throw Invalid("Expected 1-1000000 frames.");
                int frames = (int)Math.Round(exact, MidpointRounding.AwayFromZero);
                string prefix = cmd.prefix ?? "frame_";
                if (!Regex.IsMatch(prefix, @"\A[a-zA-Z0-9_-]{1,64}\z") || string.IsNullOrEmpty(cmd.outputDir) ||
                    !Path.IsPathRooted(cmd.outputDir) || Path.GetPathRoot(cmd.outputDir).Length < 3)
                    throw Invalid("Use an absolute outputDir and a 1-64 character prefix of letters, digits, _ or -.");
                string outputDir = Path.GetFullPath(cmd.outputDir);
                string pattern = prefix + "%06d.png";
                var sample = FrameSynchronizationService.Prepare(cmd.source ?? "timeline", start + (frames - 1) / (double)fps);
                Directory.CreateDirectory(outputDir);
                if (File.Exists(Path.Combine(outputDir, prefix + "000000.png")))
                    throw new CommandException("OUTPUT_EXISTS", "Choose a new directory or prefix. Existing PNGs are never overwritten.");
                job = new OperationRegistry("render_sequence");
                job.Progress = new { written = 0, frames, outputDir, pattern };
                KKStudioSocketPlugin.Instance.StartCoroutine(Render(job, revision, sample, start, fps, frames, w, h, outputDir, prefix, pattern));
                Send(JsonConvert.SerializeObject(new { type = "success", operationId = job.Id,
                    data = new { operationId = job.Id, frames, outputDir, pattern, width = w, height = h, status = "running" } }));
            }
            catch (Exception ex)
            {
                job?.Complete(false, "SEQUENCE_START_FAILED");
                SendFailure(ex is IOException || ex is UnauthorizedAccessException
                    ? new CommandException("OUTPUT_UNAVAILABLE", ex.Message) : ex);
            }
        }

        private static bool Ready(OperationRegistry job, int revision)
        {
            if (job.CancelRequested) job.Complete(false, "CANCELLED");
            else if (revision != StudioOperationCoordinator.SceneRevision || StudioOperationCoordinator.IsBusy)
                job.Complete(false, "SCENE_CHANGED");
            else return true;
            return false;
        }

        private static IEnumerator Render(OperationRegistry job, int revision, Action<double> sample,
            double start, int fps, int frames, int width, int height, string outputDir, string prefix, string pattern)
        {
            try
            {
                for (int i = 0; i < frames; ++i)
                {
                    yield return null;
                    if (!Ready(job, revision)) yield break;
                    try { sample(start + i / (double)fps); }
                    catch (Exception ex) { Fail(job, ex, "SEEK_FAILED"); yield break; }
                    yield return new WaitForEndOfFrame();
                    if (!Ready(job, revision)) yield break;
                    try
                    {
                        var png = ScreenshotCommandHandler.Png(width, height, true, false, false);
                        var file = Path.Combine(outputDir, prefix + i.ToString("D6", CultureInfo.InvariantCulture) + ".png");
                        using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write))
                            stream.Write(png, 0, png.Length);
                        job.Progress = new { written = i + 1, frames, outputDir, pattern };
                    }
                    catch (Exception ex) { Fail(job, ex, "FRAME_WRITE_FAILED"); yield break; }
                }
                job.Complete(true, null);
            }
            finally
            {
                if (OperationRegistry.Current == job) job.Complete(false, "SEQUENCE_INTERRUPTED");
            }
        }

        private static void Fail(OperationRegistry job, Exception ex, string fallback)
        {
            job.Progress = new { last = job.Progress, error = ex.Message };
            job.Complete(false, (ex as CommandException)?.Code ?? fallback);
        }
    }
}
