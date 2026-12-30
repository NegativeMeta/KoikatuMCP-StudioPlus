using System;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace KKStudioSocket.Services
{
    internal static class AnimationSessionService
    {
        // Called only after path, overwrite and revision checks. A restore may span many frames.
        internal static void Prepare(SceneCommand cmd, Action resume, Action<string> fail)
        {
            var policy = cmd.animationPolicy;
            if (policy == "bake_pose")
            {
                fail(CommandDispatcher.Error("BAKE_POSE_UNSUPPORTED", "MMDD dummy bones and IK have no verified Studio FK conversion."));
                return;
            }
            if (policy != "restore" && policy != "commit_builtin" && policy != "preserve_mmdd")
            {
                fail(CommandDispatcher.Error("INVALID_ANIMATION_POLICY", "Unknown save policy: " + policy));
                return;
            }

            var state = AnimationControlGuard.Query();
            if (policy == "preserve_mmdd" && !state.MmddInitialized)
            {
                fail(CommandDispatcher.Error("MMDD_NOT_INITIALIZED", "Initialize VNGE and MMD Director first."));
                return;
            }
            if (state.Error != null)
            {
                fail(CommandDispatcher.Error("ANIMATION_STATE_UNKNOWN", state.Error));
                return;
            }
            if (state.PendingLoads > 0 || state.MmddPlaying ||
                (policy == "preserve_mmdd" ? state.Snapshots > 0 : state.EnabledControllers > 0))
            {
                fail(CommandDispatcher.Error("ANIMATION_CONTROL_ACTIVE", "Pause playback, finish loads and resolve conflicting animation owners first."));
                return;
            }

            var revision = StudioOperationCoordinator.SceneRevision;
            int next = 0;
            Action stageProject = () => new MmddCommandHandler(json =>
            {
                var result = JObject.Parse(json);
                if (result.Value<string>("type") == "error") { fail(json); return; }
                StudioOperationCoordinator.Mutated();
                resume();
            }).Handle(JsonConvert.SerializeObject(new { command = "project_save" }));
            Action advance = null;
            Action<string> completed = json =>
            {
                var result = JObject.Parse(json);
                if (result.Value<string>("type") == "error") { fail(json); return; }
                StudioOperationCoordinator.Mutated();
                if (policy == "restore") KKStudioSocketPlugin.EnqueueMainThreadAction(advance);
                else resume();
            };
            advance = () =>
            {
                if (revision != StudioOperationCoordinator.SceneRevision)
                {
                    fail(CommandDispatcher.Error("STALE_SCENE_REFERENCE", "Scene changed during animation preparation."));
                    return;
                }
                if (next == state.SnapshotIds.Length)
                {
                    // A verified restore may legitimately re-enable the original motion tracks.
                    if (next > 0 && AnimationControlGuard.Query().EnabledControllers > 0) stageProject();
                    else resume();
                    return;
                }
                var request = new { command = "control", mode = "restore", characterId = state.SnapshotIds[next++] };
                new MmddCommandHandler(completed).Handle(JsonConvert.SerializeObject(request), "character_animation_mcp_bridge.py");
            };
            if (policy == "restore") advance();
            else if (policy == "preserve_mmdd")
                stageProject();
            else if (state.Snapshots == 0) resume();
            else new MmddCommandHandler(completed).Handle(JsonConvert.SerializeObject(new { command = "commit_all", mmddPolicy = "disable" }),
                "character_animation_mcp_bridge.py");
        }
    }
}
