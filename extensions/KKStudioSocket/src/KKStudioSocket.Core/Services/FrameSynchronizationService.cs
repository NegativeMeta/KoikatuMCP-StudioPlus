using System;
using KKStudioSocket.Commands;
using KKStudioSocket.Integrations;
using KKStudioSocket.Models.Requests;

namespace KKStudioSocket.Services
{
    internal static class FrameSynchronizationService
    {
        internal static Action<double> Prepare(string source, double lastSecond)
        {
            if (double.IsNaN(lastSecond) || double.IsInfinity(lastSecond) || lastSecond < 0)
                throw new CommandException("INVALID_ARGUMENT", "Expected nonnegative finite time.");
            if (source == "timeline")
            {
                var timeline = new TimelineAdapter();
                if ((float)lastSecond > timeline.Duration)
                    throw new CommandException("INVALID_ARGUMENT", "Time exceeds Timeline duration.");
                return seconds => { timeline.Seek((float)seconds); CameraPathService.Sample(seconds); };
            }
            if (source == "mmdd")
            {
                var sample = MmddCommandHandler.PrepareSampler(lastSecond);
                return seconds => { sample(seconds); CameraPathService.Sample(seconds); };
            }
            throw new CommandException("INVALID_ARGUMENT", "Choose timeline or mmdd.");
        }

        internal static void Evaluate(ScreenshotCommand cmd)
        {
            if (cmd.source == "timeline" && cmd.time.HasValue && !cmd.frame.HasValue)
                Prepare(cmd.source, cmd.time.Value)(cmd.time.Value);
            else if (cmd.source == "mmdd" && cmd.frame.HasValue && !cmd.time.HasValue)
            {
                double seconds = cmd.frame.Value / 30.0;
                Prepare(cmd.source, seconds)(seconds);
            }
            else throw new CommandException("INVALID_ARGUMENT", "Supply time in seconds for timeline or frame for mmdd.");
        }
    }
}
