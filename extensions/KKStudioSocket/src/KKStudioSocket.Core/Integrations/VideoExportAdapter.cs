using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;

namespace KKStudioSocket.Integrations
{
    internal sealed class VideoExportAdapter
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private readonly object plugin;
        private readonly Type type;
        private readonly Dictionary<FieldInfo, object> saved = new Dictionary<FieldInfo, object>();
        private static CommandException Missing() => new CommandException("CAPABILITY_UNAVAILABLE",
            "VideoExport 2.1.2 with an initialized MP4-compatible screenshot plugin is required.");
        private FieldInfo Field(string name) => type.GetField(name, Flags) ?? throw Missing();
        private object Get(string name) => Field(name).GetValue(plugin);
        private MethodInfo Method(string name) => type.GetMethod(name, Flags, null, Type.EmptyTypes, null) ?? throw Missing();
        private object Call(string name) => Method(name).Invoke(plugin, null);
        internal bool Recording => (bool)Call("get_isRecording");
        internal int Frame => (int)Call("get_currentRecordingFrame");
        internal int Limit => (int)Call("get_recordingFrameLimit");
        internal double Seconds => (double)Call("get_currentRecordingTime");

        internal VideoExportAdapter()
        {
            plugin = Chainloader.PluginInfos.Values.Select(p => p.Instance)
                .FirstOrDefault(p => p != null && p.GetType().FullName == "VideoExport.VideoExport") ?? throw Missing();
            type = plugin.GetType();
            if (type.Assembly.GetName().Version != new Version(2, 1, 2, 0)) throw Missing();
            foreach (var method in new[] { "RecordVideo", "StopRecording", "get_isRecording",
                "get_currentRecordingFrame", "get_currentRecordingTime", "get_recordingFrameLimit" }) Method(method);
            foreach (var field in new[] { "_outputFolder", "_globalFramesFolder", "_selectedLimitDuration",
                "_limitDurationNumber", "_closeWhenDone", "_extensions", "_screenshotPlugins" }) Field(field);
        }

        internal static bool Available()
        {
            try { new VideoExportAdapter(); return true; }
            catch (Exception) { return false; }
        }

        private void Set(string name, object value)
        {
            var field = Field(name);
            saved.Add(field, field.GetValue(plugin));
            if (field.FieldType.IsEnum) value = Enum.Parse(field.FieldType, (string)value);
            field.SetValue(plugin, value);
        }

        internal void Prepare(VideoCommand cmd, int count, string staging)
        {
            if (Recording || (bool)Get("_generatingVideo"))
                throw new CommandException("VIDEO_BUSY", "VideoExport is already recording or encoding.");
            var plugins = (IList)Get("_screenshotPlugins");
            var index = (int)Get("_selectedPlugin");
            var extensions = (IList)Get("_extensions");
            if (index < 0 || index >= plugins.Count || extensions.Count == 0 ||
                extensions[0].GetType().Name != "MP4Extension") throw Missing();
            var check = type.Assembly.GetType("VideoExport.VideoExtensions.IVideoExtension")?.GetMethod("IsCompatibleWithPlugin");
            var args = new object[] { plugins[index], null };
            if (check == null || !(bool)check.Invoke(extensions[0], args)) throw Missing();

            // Shadow the folder entries in memory. Never save the user's BepInEx config.
            var config = new ConfigFile(Path.Combine(staging, "temporary.cfg"), false) { SaveOnConfigSet = false };
            Set("_outputFolder", config.Bind("Video", "Output", staging, ""));
            Set("_globalFramesFolder", config.Bind("Video", "Frames", staging, ""));
            Set("_fps", cmd.fps.Value);
            Set("_exportFps", cmd.fps.Value);
            Set("_limitDuration", true);
            Set("_selectedLimitDuration", "Frames");
            Set("_limitDurationNumber", (float)count);
            Set("_autoGenerateVideo", true);
            Set("_selectedExtension", "MP4");
            Set("_resize", true);
            Set("_resizeX", cmd.width.Value);
            Set("_resizeY", cmd.height.Value);
            Set("_includeAudio", false);
            Set("_realignTimeline", false);
            Set("_prewarmLoopCount", 0);
            Set("_closeWhenDone", false);
            Set("_breakRecording", false);
        }

        internal void Start() => Call("RecordVideo");
        internal void Stop() => Call("StopRecording");

        internal void Restore()
        {
            foreach (var pair in saved) pair.Key.SetValue(plugin, pair.Value);
            saved.Clear();
        }
    }
}
