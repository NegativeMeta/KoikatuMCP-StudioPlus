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
        internal Dictionary<int, OCIChar> dicObjectCtrl = new Dictionary<int, OCIChar>();
    }
    internal class OCIChar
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
        internal static void EnqueueMainThreadAction(Action action) => action();
        internal static Action OnFrame;
        internal void StartCoroutine(IEnumerator routine)
        {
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

    public static void Check(string[] toolNames)
    {
        var routes = (IDictionary)typeof(BatchCatalog).GetField("Routes", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var excluded = new[] { "screenshot", "capture_frame", "batch_execute", "operation_status", "operation_cancel", "wait_for_idle" };
        if (!new HashSet<string>(routes.Keys.Cast<string>()).SetEquals(toolNames.Except(excluded)))
            throw new Exception("Batch catalog and MCP inventory differ.");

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
        AnimationChecks.Check();
        Console.WriteLine("Batch catalog, 50-step recovery, dry run, references, cancellation and revisions passed.");
    }
}
