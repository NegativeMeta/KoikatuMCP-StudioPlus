using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Newtonsoft.Json.Linq;
using Studio;
using UnityEngine;

namespace KKStudioSocket.Integrations
{
    // All calls run on the Studio thread. Private editing APIs are pinned to the inspected assembly.
    internal sealed class TimelineAdapter
    {
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        private readonly Type type;
        private readonly object self;
        private readonly IDictionary tracks;
        private static TimelineAdapter range;
        private float start, end, previous;
        private bool loop;
        private static readonly Dictionary<string, object> Ids = new Dictionary<string, object>();
        private static readonly Dictionary<string, string> Models = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "position", "guideObjectPos" }, { "rotation", "guideObjectRot" },
            { "cameraPosition", "cameraPos" }, { "cameraRotation", "cameraRot" },
            { "cameraDistance", "cameraOZoom" }, { "cameraFov", "cameraFOV" },
            { "intensity", "lightStrength" }, { "color", "lightColor" },
            { "eyesOpen", "characterEyesOpen" }, { "mouthOpen", "characterMouthOpen" },
            { "eyebrowsOpen", "characterEyebrowsOpen" }
        };

        private static CommandException Missing() => new CommandException("CAPABILITY_UNAVAILABLE",
            "Timeline is not initialized or its API/model is incompatible. Editing requires Timeline 1.6.0.");
        private static CommandException Invalid(string message) => new CommandException("INVALID_ARGUMENT", message);
        private static FieldInfo Field(Type t, string name) => t.GetField(name, All) ?? throw Missing();
        private static object Read(object obj, string name) => Field(obj.GetType(), name).GetValue(obj);
        private static MethodInfo Method(Type t, string name, int count) =>
            t.GetMethods(All).SingleOrDefault(m => m.Name == name && m.GetParameters().Length == count) ?? throw Missing();
        private object Call(string name, params object[] args) => Method(type, name, args.Length).Invoke(self, args);

        internal TimelineAdapter()
        {
            type = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "Timeline")
                ?.GetType("Timeline.Timeline") ?? throw Missing();
            self = Field(type, "_self").GetValue(null);
            if ((self as UnityEngine.Object) == null) throw Missing();
            tracks = Read(self, "_interpolables") as IDictionary ?? throw Missing();
            foreach (var name in new[] { "Play", "Pause", "get_isPlaying", "get_playbackTime", "get_duration" })
                Method(type, name, 0);
            Method(type, "Seek", 1);
        }

        internal static bool Available()
        {
            try { new TimelineAdapter(); return true; }
            catch (Exception) { return false; }
        }

        private bool Editable => type.Assembly.GetName().Version == new Version(1, 6, 0, 0);
        private bool Playing => (bool)Call("get_isPlaying");
        private float TimeNow => (float)Call("get_playbackTime");
        internal float Duration => (float)Call("get_duration");
        internal object Status() => new { isPlaying = Playing, time = TimeNow, duration = Duration, editingSupported = Editable,
            trackCount = tracks.Count, start = range?.start, end = range?.end, loop = range?.loop };

        private float CheckTime(float? t)
        {
            if (!t.HasValue || !TransformResolver.Finite(t.Value) || t < 0 || t > Duration)
                throw Invalid("Time must be within Timeline duration in seconds.");
            return t.Value;
        }

        internal void Pause()
        {
            range = null;
            Call("Pause");
        }

        internal void Seek(float? t)
        {
            var time = CheckTime(t);
            Pause();
            // Native Seek skips evaluation when the cursor already matches (including frame zero).
            if (TimeNow == time && Editable)
            {
                Call("Interpolate", true);
                Call("Interpolate", false);
            }
            else Call("Seek", time);
        }

        internal void Play(TimelineCommand cmd)
        {
            start = CheckTime(cmd.start ?? TimeNow);
            end = CheckTime(cmd.end ?? Duration);
            if (start >= end) throw Invalid("Playback requires start < end.");
            loop = cmd.loop == true;
            Seek(start);
            Call("Play"); // Native Play toggles playback.
            previous = start;
            range = this;
        }

        internal static void Clear() { range = null; Ids.Clear(); }

        internal static void Tick()
        {
            var active = range;
            if (active == null) return;
            try
            {
                var now = active.TimeNow;
                if (!active.Playing) { range = null; return; }
                if (now >= active.end || now < active.previous)
                {
                    if (!active.loop) { active.Seek(active.end); return; }
                    active.Call("Seek", active.start);
                    now = active.start;
                }
                active.previous = now;
            }
            catch (Exception ex) { range = null; KKStudioSocketPlugin.Logger.LogWarning(ex); }
        }

        private object Describe(object track)
        {
            var id = Ids.FirstOrDefault(p => ReferenceEquals(p.Value, track)).Key ?? Guid.NewGuid().ToString("N");
            Ids[id] = track;
            var obj = Read(track, "oci") as ObjectCtrlInfo;
            var model = (string)Read(track, "id");
            return new { trackId = id, objectId = obj?.objectInfo.dicKey, model, owner = Read(track, "owner"),
                property = Models.FirstOrDefault(p => p.Value == model).Key, enabled = Read(track, "enabled"),
                alias = Read(track, "alias"), times = ((IDictionary)Read(track, "keyframes")).Keys.Cast<float>().ToArray() };
        }

        internal object List()
        {
            foreach (var stale in Ids.Where(p => !ReferenceEquals(tracks[p.Value.GetHashCode()], p.Value)).ToArray())
                Ids.Remove(stale.Key);
            return tracks.Values.Cast<object>().Select(Describe).ToArray();
        }

        private object Create(TimelineCommand cmd, Action editing)
        {
            var target = cmd.target;
            if (target == null || target.bone != null || target.offset != null)
                throw Invalid("Use a root objectId or -1 for the main camera.");
            if (!Models.TryGetValue(cmd.property ?? "", out var modelId)) throw Missing();
            var camera = modelId.StartsWith("camera", StringComparison.Ordinal);
            if (camera && target.objectId != -1) throw Invalid("Use objectId -1 for the main camera.");
            var obj = camera ? null : TransformResolver.Find(target.objectId);
            if ((modelId.StartsWith("light") && !(obj is OCILight)) ||
                (modelId.StartsWith("character") && !(obj is OCIChar))) throw Invalid("Incompatible target.");
            var model = ((IEnumerable)Read(self, "_interpolableModelsList")).Cast<object>()
                .FirstOrDefault(m => (string)Read(m, "owner") == "Timeline" && (string)Read(m, "id") == modelId) ?? throw Missing();
            var trackType = type.Assembly.GetType("Timeline.Interpolable") ?? throw Missing();
            // Avoid the UI's selected OCI and selected guide. Supply the root guide explicitly.
            var track = modelId.StartsWith("guideObject")
                ? Activator.CreateInstance(trackType, obj, obj.guideObject, model)
                : Activator.CreateInstance(trackType, obj, model);
            var hash = track.GetHashCode();
            if (tracks.Contains(hash))
            {
                var existing = tracks[hash];
                if ((string)Read(existing, "id") != modelId || (string)Read(existing, "owner") != "Timeline" ||
                    !ReferenceEquals(Read(existing, "oci"), obj) || !Equals(Read(existing, "parameter"), Read(track, "parameter")))
                    throw new CommandException("TRACK_CONFLICT", "Timeline track hash collision.");
                return Describe(existing);
            }
            var tree = Read(self, "_interpolablesTree");
            var add = Method(tree.GetType(), "AddLeaf", 2);
            var remove = Method(tree.GetType(), "RemoveLeaf", 1);
            editing();
            tracks.Add(hash, track);
            try
            {
                add.Invoke(tree, new object[] { track, null });
                Call("UpdateInterpolablesView");
                return Describe(track);
            }
            catch
            {
                tracks.Remove(hash);
                remove.Invoke(tree, new[] { track });
                throw;
            }
        }

        private static float Number(JToken t)
        {
            if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float) || !TransformResolver.Finite((float)t))
                throw Invalid("Expected a finite number.");
            return (float)t;
        }

        private static object ConvertValue(string model, object raw)
        {
            if (raw == null) throw Invalid("Missing key value.");
            var token = JToken.FromObject(raw);
            if (token is JArray array)
            {
                var v = array.Select(Number).ToArray();
                if (model == "lightColor" && (v.Length == 3 || v.Length == 4) && v.All(x => x >= 0 && x <= 1))
                    return new Color(v[0], v[1], v[2], v.Length == 4 ? v[3] : 1);
                if (model == "cameraPos" || model == "guideObjectPos") return TransformResolver.Vector(v, "position");
                if (model == "cameraRot" || model == "guideObjectRot") return Quaternion.Euler(TransformResolver.Vector(v, "rotation"));
            }
            else
            {
                float f = Number(token);
                if (model == "cameraOZoom" && f > 0) return -f;
                if (model == "cameraFOV" && f >= 1 && f <= 179) return f;
                if (model == "lightStrength" && f >= 0.1f && f <= 2) return f;
                if (model.StartsWith("character") && f >= 0 && f <= 1) return f;
            }
            throw Invalid("Invalid value for " + model + ".");
        }

        internal object Edit(TimelineCommand cmd, Action editing)
        {
            if (!Editable) throw Missing();
            if (Playing) throw new CommandException("CONTROL_CONFLICT", "Pause Timeline before editing.");
            if (cmd.command == "timeline_create_track") return Create(cmd, editing);
            if (!Ids.TryGetValue(cmd.trackId ?? "", out var track) || !ReferenceEquals(tracks[track.GetHashCode()], track))
                throw new CommandException("TRACK_NOT_FOUND", "Refresh timeline_tracks for a current trackId.");
            var model = (string)Read(track, "id");
            if ((string)Read(track, "owner") != "Timeline" || !Models.ContainsValue(model)) throw Missing();
            var keys = (IDictionary)Read(track, "keyframes");
            var keyType = type.Assembly.GetType("Timeline.Keyframe") ?? throw Missing();
            if (cmd.command == "timeline_delete_keyframe")
            {
                var t = CheckTime(cmd.time);
                if (!keys.Contains(t)) throw new CommandException("KEYFRAME_NOT_FOUND", "No key at that time.");
                var pairType = typeof(KeyValuePair<,>).MakeGenericType(typeof(float), keyType);
                var pairs = Array.CreateInstance(pairType, 1);
                pairs.SetValue(Activator.CreateInstance(pairType, t, keys[t]), 0);
                editing();
                Call("DeleteKeyframes", pairs, false);
                if (keys.Contains(t)) throw new CommandException("EDIT_FAILED", "Timeline refused to delete the key.");
                return Describe(track);
            }
            var changes = cmd.command == "timeline_set_keyframes" ? cmd.keys :
                new[] { new TimelineKey { time = cmd.time, value = cmd.value, interpolation = cmd.interpolation } };
            if (changes == null || changes.Length == 0 || changes.Length > 4096) throw Invalid("Supply 1-4096 keys.");
            var staged = new Dictionary<float, object>();
            var valueField = Field(keyType, "value");
            var curveField = Field(keyType, "curve");
            var current = Method(track.GetType(), "GetValue", 0).Invoke(track, null);
            foreach (var change in changes)
            {
                var time = CheckTime(change?.time);
                if (staged.Keys.Any(t => Mathf.Approximately(t, time)) ||
                    (!keys.Contains(time) && Call("FindOccupant", track, time, null) != null))
                    throw Invalid("Duplicate or overlapping key times.");
                var value = ConvertValue(model, change.value);
                if (current == null || current.GetType() != value.GetType()) throw Missing();
                if (change.interpolation != null && change.interpolation != "linear" && change.interpolation != "smooth")
                    throw Invalid("Use linear or smooth interpolation.");
                var curve = change.interpolation == "smooth" ? AnimationCurve.EaseInOut(0, 0, 1, 1) : AnimationCurve.Linear(0, 0, 1, 1);
                staged.Add(time, Activator.CreateInstance(keyType, value, track, curve));
            }
            editing();
            foreach (var pair in staged)
            {
                if (!keys.Contains(pair.Key)) keys.Add(pair.Key, pair.Value);
                else
                {
                    // Preserve references held by Timeline's keyframe selection.
                    valueField.SetValue(keys[pair.Key], valueField.GetValue(pair.Value));
                    curveField.SetValue(keys[pair.Key], curveField.GetValue(pair.Value));
                }
            }
            Call("UpdateGrid");
            return Describe(track);
        }
    }
}
