// Exercise the real video handler with a controllable frame counter and no encoder or game.
using System;
using System.Collections.Generic;
using System.IO;
using KKStudioSocket.Commands;
using KKStudioSocket.Integrations;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Newtonsoft.Json.Linq;

namespace UnityEngine
{
    internal static class Time { internal static int captureFramerate; internal static float realtimeSinceStartup => 1; }
    internal static class Application { internal static int targetFrameRate; }
    internal static class QualitySettings { internal static int vSyncCount; }
}

namespace KKStudioSocket.Commands
{
    internal abstract class SceneEditHandler : BaseCommandHandler
    {
        protected SceneEditHandler(Action<string> send) : base(send) { }
        protected static CommandException Invalid(string message) => new CommandException("INVALID_ARGUMENT", message);
        protected static void Range(float? value, string name)
        {
            if (!value.HasValue || !float.IsFinite(value.Value) || value < 0) throw Invalid(name);
        }
    }
}

namespace KKStudioSocket.Services
{
    internal static class FrameSynchronizationService
    {
        internal static readonly List<double> Samples = new();
        internal static Action<double> Prepare(string source, double lastSecond)
        {
            if (source != "timeline" || Math.Abs(lastSecond - (2 + 149 / 30d)) > 1e-6) throw new Exception("Incorrect sample interval.");
            Samples.Clear();
            return Samples.Add;
        }
    }
}

namespace KKStudioSocket.Integrations
{
    internal sealed class VideoExportAdapter
    {
        internal static VideoExportAdapter Current;
        internal bool Recording, StopRequested, Restored;
        internal int Frame, Limit;
        internal double Seconds => Frame / 30d;
        internal string Staging;

        internal void Prepare(VideoCommand cmd, int count, string staging)
        {
            Current = this;
            Staging = staging;
            Limit = count;
        }

        internal void Start() { Recording = true; UnityEngine.Time.captureFramerate = 30; }
        internal void Stop() => StopRequested = true;
        internal void Restore() => Restored = true;
    }
}

internal static class VideoChecks
{
    private static JObject Run(VideoCommand cmd)
    {
        JObject result = null;
        new VideoCommandHandler(json => result = JObject.Parse(json)).Handle(cmd);
        return result ?? throw new Exception("Missing video reply.");
    }

    internal static void Check()
    {
        var path = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".mp4");
        var cmd = new VideoCommand { command = "video_export", source = "timeline", start = 2, end = 7,
            fps = 30, width = 640, height = 360, outputPath = path };
        var id = (string)Run(cmd)["operationId"];
        var adapter = VideoExportAdapter.Current;
        if (id == null || id != OperationRegistry.Current?.Id || adapter.Limit != 150)
            throw new Exception("Missing asynchronous export.");
        for (int n = 0; n <= 150; n++)
        {
            adapter.Frame = n;
            VideoCommandHandler.Tick();
        }
        var samples = FrameSynchronizationService.Samples;
        if (samples.Count != 150 || samples[0] != 2 || Math.Abs(samples[149] - (7 - 1 / 30d)) > 1e-6)
            throw new Exception("Incorrect sample count or endpoints.");
        Directory.CreateDirectory(adapter.Staging);
        var fixture = Path.Combine(adapter.Staging, "fixture.mp4");
        try
        {
            File.WriteAllBytes(fixture, new byte[] { 1 });
            adapter.Recording = false;
            VideoCommandHandler.Tick();
            if (!File.Exists(path) || !adapter.Restored || OperationRegistry.Busy || UnityEngine.Time.captureFramerate != 0)
                throw new Exception("Export publication or cleanup failed.");
            if ((string)Run(cmd)["code"] != "INVALID_ARGUMENT") throw new Exception("No overwrite guard.");
        }
        finally
        {
            if (File.Exists(fixture)) File.Delete(fixture);
            File.Delete(path);
            if (Directory.Exists(adapter.Staging)) Directory.Delete(adapter.Staging);
        }

        Run(cmd);
        adapter = VideoExportAdapter.Current;
        Run(new VideoCommand { command = "video_cancel" });
        VideoCommandHandler.Tick();
        if (!adapter.StopRequested || !OperationRegistry.Busy || adapter.Restored)
            throw new Exception("Video cancellation did not wait for encoder drain.");
        adapter.Recording = false;
        VideoCommandHandler.Tick();
        var status = Run(new VideoCommand { command = "video_status" });
        if (!adapter.Restored || OperationRegistry.Busy || (string)status["data"]["last"]["operation"]["status"] != "cancelled")
            throw new Exception("Video cancellation did not release the operation.");
        Console.WriteLine("Simulated 150-frame sampling, publication, overwrite guard and video cancellation passed.");
    }
}
