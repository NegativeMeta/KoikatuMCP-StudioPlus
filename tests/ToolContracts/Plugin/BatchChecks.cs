// Compile the plugin's real batch handler, route table, DTOs and coordinator against a
// deterministic in-memory scene. No Unity assemblies, network, host or game are started.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using KKStudioSocket;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Studio
{
    internal class Map { internal static Map Instance => null; internal bool isLoading => false; }
    internal class Studio
    {
        internal static Studio Instance { get; } = new Studio();
        internal Dictionary<int, ObjectCtrlInfo> dicObjectCtrl = new Dictionary<int, ObjectCtrlInfo>();
    }
    internal partial class OCIChar : ObjectCtrlInfo
    {
        internal OCIChar charInfo => this;
        internal bool loadEnd => true;
        internal object charFileStatus => this;
    }
}

namespace KKStudioSocket
{
    internal class KKStudioSocketPlugin
    {
        internal static KKStudioSocketPlugin Instance { get; } = new KKStudioSocketPlugin();
        internal static KKStudioSocketPlugin Logger => Instance;
        internal void LogError(Exception ex) => throw ex;
        internal void LogWarning(Exception ex) => Console.WriteLine(ex.Message);
        internal static void EnqueueMainThreadAction(Action action) => action();
        internal static Action OnFrame;
        internal static IEnumerator Pending;
        internal void StartCoroutine(IEnumerator routine)
        {
            if (OperationRegistry.Current?.Name == "render_sequence") { Pending = routine; return; }
            int frames = 0;
            while (routine.MoveNext())
            {
                if (++frames > 200) throw new Exception("Coroutine did not complete.");
                OnFrame?.Invoke();
            }
        }
    }

    internal class TransformResolver
    {
        internal TransformResolver objectInfo => this;
        internal TransformResolver changeAmount => this;
        internal int pos = 0, rot = 2, scale = 3;
        internal static readonly TransformResolver Object = new TransformResolver();
        internal static TransformResolver Find(int id) => id == 7 ? Object : throw new CommandException("OBJECT_NOT_FOUND", "Unknown object.");
    }

    internal static class CommandDispatcher
    {
        internal static string Error(string code, string message) =>
            JsonConvert.SerializeObject(new { type = "error", code, message, ok = false });

        internal static void Execute(JObject request, Action<string> send, bool inBatch)
        {
            if (!inBatch) throw new Exception("Missing inner dispatch flag.");
            if ((string)request["type"] == "add")
            {
                KKStudioSocketPlugin.OnFrame = () =>
                {
                    KKStudioSocketPlugin.OnFrame = null;
                    send("{\"ok\":true,\"objectId\":7}");
                };
                return;
            }
            TransformResolver.Find((int)request["id"]).pos = (int)request["pos"][0];
            StudioOperationCoordinator.Mutated();
            send("{\"ok\":true}");
        }
    }
}

public static class BatchChecks
{
    private static BatchOperation Move(int i, object id) => new BatchOperation
    {
        tool = "update_transform", args = JObject.FromObject(new { objectId = id, position = new[] { i, 0, 0 } })
    };

    private static JObject Run(BatchCommand cmd, bool cancel = false)
    {
        JObject reply = null;
        var operation = new OperationRegistry("batch");
        if (cancel) KKStudioSocketPlugin.OnFrame = () => OperationRegistry.Lookup(operation.Id, true);
        try
        {
            new BatchCommandHandler(json => reply = JObject.Parse(json)).Handle(cmd, operation);
            return reply ?? throw new Exception("No batch response.");
        }
        finally
        {
            KKStudioSocketPlugin.OnFrame = null;
            operation.Complete(reply?.Value<string>("type") == "success", reply?.Value<string>("code"));
        }
    }

    private static void Expect(string code, BatchCommand cmd)
    {
        try { Run(cmd); }
        catch (CommandException ex) when (ex.Code == code) { return; }
        throw new Exception("Expected " + code);
    }

    private static void CheckDirectionRoutes(Dictionary<string, JObject> refs)
    {
        JObject Build(string tool, string json) => BatchCatalog.Build(new BatchOperation {
            tool = tool, args = JObject.Parse(json)
        }, refs, false, null);

        void Reject(string tool, string json)
        {
            try { Build(tool, json); }
            catch (CommandException ex) when (ex.Code == "INVALID_ARGUMENT") { return; }
            throw new Exception("Invalid arguments accepted for " + tool);
        }

        var route = Build("route_create", @"{name:'test',loop:true,orient:true,
            points:[{position:[0,1,0],easing:'linear'},{position:[1,1,0],speed:4}]}").ToObject<RouteCommand>();
        var walk = Build("character_walk_to", @"{characterId:'$actor.objects.0.objectId',destination:[1,2,3],
            animation:{group:1,category:2,no:3},faceDirection:false,speed:4}").ToObject<MovementCommand>();
        var path = Build("character_follow_path", "{characterId:7,points:[[0,0,5],[2,0,5]]}").ToObject<MovementCommand>();
        var timeline = Build("timeline_set_keyframes", @"{trackId:'A',keys:[{time:0,value:[1,2,3]},
            {time:1.5,value:[4,5,6],interpolation:'smooth'}]}").ToObject<TimelineCommand>();
        var motion = Build("mmdd_motion_set", "{characterId:7,enabled:false,delay:15,speed:0.5}").ToObject<MmddCommand>();
        if (route.points[1].speed != 4 || !route.loop.Value || route.points[0].easing != "linear" ||
            walk.characterId != 7 || walk.animation.no != 3 || walk.faceDirection != false || path.points[1][0] != 2 ||
            timeline.keys[1].time != 1.5f || ((JArray)timeline.keys[1].value).Count != 3 ||
            motion.enabled != false || motion.delay != 15 || motion.speed != .5f ||
            (int)Build("timeline_create_track", "{target:{objectId:-1},property:'cameraFov'}")["target"]["objectId"] != -1 ||
            (string)Build("camera_follow", "{target:{objectId:7,bone:'head'}}")["target"]["bone"] != "head")
            throw new Exception("Motion wire contract mismatch.");
        Reject("route_create", "{name:'bad',points:[{speed:2}]}");
        Reject("route_update_point", "{routeId:7,index:1,position:[0,2]}");
        Reject("character_walk_to", "{characterId:7,destination:[1,2,3],animation:{no:3}}");
        Reject("character_follow_path", "{characterId:7,points:[[0,0,0],[1,1]]}");
        Reject("timeline_set_keyframes", "{trackId:'x',keys:[{time:0}]}");
        Reject("mmdd_motion_set", "{characterId:7,enabled:1}");
        Reject("character_animation_set", "{characterId:7,group:0,category:0,no:3,speed:4}");
        Console.WriteLine("Route, walk, camera follow, Timeline and MMDD batch arguments passed.");

        var light = Build("update_light", "{objectId:7,shadow:false,drawTarget:true}").ToObject<UpdateCommand>();
        var character = Build("character_light_set", "{rotation:[-12,20],intensity:0,shadow:false}").ToObject<LightingCommand>();
        if (light.id != 7 || light.shadow != false || light.drawTarget != true ||
            character.rotation[0] != -12 || character.shadow != false || character.intensity != 0)
            throw new Exception("Light channels lost on the wire.");
        var effects = Build("effects_set", @"{bloom:{intensity:0.3},fog:{color:[0,0.4,1]},dof:{enabled:false},
            ambientOcclusion:{radius:0.1},vignette:{enabled:true},sunShafts:{caster:'$actor.objects.0.objectId'},
            colorCorrection:{no:0,blend:0.3}}").ToObject<EffectsCommand>();
        if (effects.bloom.intensity != .3f || effects.fog.color[2] != 1 || effects.dof.enabled != false ||
            effects.ambientOcclusion.radius != .1f || effects.vignette.enabled != true ||
            effects.sunShafts.caster != 7 || effects.colorCorrection.no != 0)
            throw new Exception("Effect object or reference lost.");
        var aim = Build("light_aim_at", "{lightId:2,target:{objectId:'$actor.objects.0.objectId',bone:'head',offset:[0,1,0]}}");
        var ik = Build("set_ik_target", "{characterId:7,target:'RightHand',enabled:false,rotation:[1,2,3]}");
        var gaze = Build("look_at", "{characterId:5,target:{objectId:7}}");
        var attach = Build("attach_to_bone", "{characterId:7,objectId:9,bone:'hand'}");
        var link = Build("constraint_create", "{source:{objectId:7,bone:'head'},target:{objectId:9}}");
        var copy = Build("copy_pose", "{sourceCharacterId:3,targetCharacterIds:['$actor.objects.0.objectId']}");
        if ((int)aim["target"]["objectId"] != 7 || (string)ik["space"] != "world" || (bool)ik["enabled"] ||
            (string)gaze["mode"] != "both" || (bool)gaze["follow"] || !(bool)attach["keepWorld"] ||
            !(bool)link["keepOffset"] || (bool)link["scale"] || !(bool)link["rotation"] ||
            (int)copy["targetCharacterIds"][0] != 7 || !(bool)copy["includeIK"] || (bool)copy["includeExpression"] ||
            (string)Build("mirror_pose", "{characterId:7}")["direction"] != "swap")
            throw new Exception("Direction batch defaults or references changed.");
        Reject("character_light_set", "{rotation:[1,2,3]}");
        Reject("update_transform", "{objectId:7,rotation:[1,2]}");
        Reject("effects_set", "{dof:{distance:1}}");
        Reject("effects_set", "{fog:{color:[0,1]}}");
        Reject("camera_focus", "{target:{bone:'head'}}");
        Reject("set_hand_pose", "{characterId:7,side:'both',poseId:0}");
        Reject("kinematics_set", "{characterId:7,mode:'pose'}");
        Reject("constraint_create", "{source:{objectId:7},target:8}");
        Reject("duplicate_object", "{objectId:7,count:21}");
        Reject("copy_transform", "{sourceId:7,targetIds:[false]}");
        Reject("mirror_pose", "{characterId:7,direction:'up'}");
        Console.WriteLine("Lighting, nested effects, IK, gaze, attachment, constraint and transfer routes passed.");
    }

    public static void Check(string[] toolNames)
    {
        var routes = (IDictionary)typeof(BatchCatalog).GetField("Routes", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var excluded = new[] { "screenshot", "capture_frame", "batch_execute", "operation_status", "operation_cancel", "wait_for_idle",
            "capture_at_time", "timeline_play", "mmdd_load_motion", "mmdd_load_morph", "mmdd_load_audio", "video_export", "video_status", "video_cancel", "audio_play",
            "render_sequence", "scene_restore_checkpoint", "scene_template_list", "scene_template_save", "scene_template_apply" };
        if (!new HashSet<string>(routes.Keys.Cast<string>()).SetEquals(toolNames.Except(excluded)))
            throw new Exception("Batch catalog and MCP inventory differ.");

        VideoChecks.Check();
        var video = new OperationRegistry("video_export");
        OperationRegistry.Lookup(video.Id, true);
        if (!video.CancelRequested || OperationRegistry.Current != video)
            throw new Exception("Cancellation must wait for VideoExport to stop.");
        video.Complete(false, "CANCELLED");
        if (OperationRegistry.Current != null || (string)JObject.FromObject(OperationRegistry.Lookup(video.Id, false))["status"] != "cancelled")
            throw new Exception("Video cancellation did not release the dispatcher.");

        foreach (var mode in new[] { "stop_on_error", "continue", "atomic" })
        {
            TransformResolver.Object.pos = -1;
            var result = Run(new BatchCommand {
                operations = Enumerable.Range(1, 50).Select(i => Move(i, i == 25 ? 404 : 7)).ToArray(), mode = mode
            });
            var data = result["data"];
            if ((string)result["type"] != "error" || (bool)data["rolledBack"] != (mode == "atomic") ||
                (string)data["results"][24]["result"]["code"] != "OBJECT_NOT_FOUND" ||
                (int)data["skipped"] != (mode == "continue" ? 0 : 25) ||
                TransformResolver.Object.pos != (mode == "atomic" ? -1 : mode == "continue" ? 50 : 24))
                throw new Exception("Batch failure recovery: " + mode + " " + result);
        }

        var create = new BatchOperation { tool = "add_folder", @ref = "root", args = JObject.Parse("{'name':'A'}") };
        var cmd = new BatchCommand { operations = new[] { create, Move(8, "$root.objectId") }, dryRun = true };
        var before = StudioOperationCoordinator.MutationRevision;
        if ((string)Run(cmd)["type"] != "success" || StudioOperationCoordinator.MutationRevision != before)
            throw new Exception("Dry run failed.");
        cmd.dryRun = false;
        if ((string)Run(cmd)["type"] != "success" || TransformResolver.Object.pos != 8)
            throw new Exception("Deferred reference failed.");
        cmd.mode = "atomic";
        Expect("NOT_REVERSIBLE", cmd);
        cmd.mode = "continue";
        cmd.expectedMutationRevision = before;
        Expect("STALE_MUTATION_REFERENCE", cmd);
        cmd.expectedMutationRevision = null;
        cmd.expectedSceneRevision = 0;
        Expect("STALE_SCENE_REFERENCE", cmd);
        cmd.expectedSceneRevision = null;
        cmd.operations = new[] { Move(4, 7), Move(9, 7) };
        if ((string)Run(cmd, true)["code"] != "CANCELLED" || TransformResolver.Object.pos != 4)
            throw new Exception("Cancellation was not honored between steps.");
        cmd.operations = new[] { Move(1, "$future.objectId"), Move(2, 7) };
        if ((string)Run(cmd)["data"]["results"][0]["result"]["code"] != "INVALID_REFERENCE")
            throw new Exception("Forward reference accepted.");
        var refs = new Dictionary<string, JObject> { ["actor"] = JObject.Parse("{'data':{'objects':[{'objectId':7}]}}") };
        var expression = BatchCatalog.Build(new BatchOperation {
            tool = "set_expression", args = JObject.Parse("{'characterId':'$actor.objects.0.objectId','blink':true}")
        }, refs, false, null);
        if ((int)expression["objectId"] != 7 || (string)expression["type"] != "face")
            throw new Exception("Nested reference failed.");
        CheckDirectionRoutes(refs);
        FinishingChecks.Check(refs);
        AutomationChecks.Check(refs);
        StudioEditChecks.Check();
        AnimationChecks.Check();
        Console.WriteLine("Batch catalog, 50-step recovery, dry run, references, cancellation and revisions passed.");
    }
}
