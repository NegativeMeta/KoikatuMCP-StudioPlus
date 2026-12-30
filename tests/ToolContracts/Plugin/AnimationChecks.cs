using System;
using System.Collections.Generic;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Newtonsoft.Json.Linq;

namespace KKStudioSocket.Services
{
    internal class AnimationControlGuard
    {
        internal static AnimationControlGuard State = new AnimationControlGuard();
        internal static AnimationControlGuard Query() => State;
        internal bool MmddInitialized, MmddPlaying;
        internal int PendingLoads, EnabledControllers;
        internal string Error;
        internal int[] SnapshotIds = Array.Empty<int>();
        internal int Snapshots => SnapshotIds.Length;
    }
}

namespace KKStudioSocket.Commands
{
    internal class MmddCommandHandler
    {
        internal static readonly List<string> Calls = new List<string>();
        internal static Action<string> Pending;
        internal MmddCommandHandler(Action<string> send) { Pending = send; }
        internal void Handle(string json, string resource = null)
        {
            var request = JObject.Parse(json);
            Calls.Add((string)request["command"] + request.Value<string>("characterId"));
        }
    }
}

internal static class AnimationChecks
{
    internal static void Check()
    {
        var state = AnimationControlGuard.State;
        var events = MmddCommandHandler.Calls;
        const string ok = "{'type':'success'}";
        void Prepare(string policy) => AnimationSessionService.Prepare(
            new SceneCommand { animationPolicy = policy }, () => events.Add("save"),
            error => events.Add(JObject.Parse(error).Value<string>("code")));
        void Expect(string expected)
        {
            if (string.Join(",", events) != expected)
                throw new Exception("Unexpected animation preparation: " + string.Join(",", events));
            events.Clear();
        }

        Prepare("bake_pose");
        Prepare("preserve_mmdd");
        state.Error = "unavailable";
        Prepare("commit_builtin");
        Expect("BAKE_POSE_UNSUPPORTED,MMDD_NOT_INITIALIZED,ANIMATION_STATE_UNKNOWN");
        state.Error = null;
        state.MmddInitialized = true;
        state.SnapshotIds = new[] { 5, 6 };
        state.PendingLoads = 1;
        Prepare("restore");
        state.PendingLoads = 0;
        Prepare("preserve_mmdd");
        Expect("ANIMATION_CONTROL_ACTIVE,ANIMATION_CONTROL_ACTIVE");
        Prepare("commit_builtin");
        Expect("commit_all");
        MmddCommandHandler.Pending("{'type':'error','code':'CONTROL_CONFLICT'}");
        Expect("CONTROL_CONFLICT");
        Prepare("restore");
        Expect("control5");
        MmddCommandHandler.Pending(ok);
        Expect("control6");
        state.EnabledControllers = 2;
        MmddCommandHandler.Pending(ok);
        Expect("project_save");
        MmddCommandHandler.Pending(ok);
        Expect("save");
        state.SnapshotIds = Array.Empty<int>();
        state.MmddPlaying = true;
        Prepare("preserve_mmdd");
        state.MmddPlaying = false;
        Prepare("preserve_mmdd");
        Expect("ANIMATION_CONTROL_ACTIVE,project_save");
        MmddCommandHandler.Pending(ok);
        Expect("save");
        Console.WriteLine("Animation policy preflight, sequential restores and MMDD staging passed.");
    }
}
