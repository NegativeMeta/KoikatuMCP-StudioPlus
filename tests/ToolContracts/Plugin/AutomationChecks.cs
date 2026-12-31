global using Vector3 = System.Numerics.Vector3;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KKStudioSocket;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Newtonsoft.Json.Linq;

namespace UnityEngine
{
    internal static class SystemInfo { internal static int maxTextureSize => 8192; }
    internal class WaitForEndOfFrame { }
}

namespace KKStudioSocket.Commands
{
    internal static class ScreenshotCommandHandler
    {
        internal static byte[] Png(int width, int height, bool hideUI, bool transparency, bool mark)
        {
            if (width != 854 || height != 480 || !hideUI || transparency || mark) throw new Exception("Capture options");
            return BitConverter.GetBytes(FrameSynchronizationService.Samples.Last());
        }
    }
}

internal static class AutomationChecks
{
    private static void Reject(string code, Action run)
    {
        try { run(); }
        catch (CommandException ex) when (ex.Code == code) { return; }
        throw new Exception("Expected " + code);
    }

    internal static void Check(Dictionary<string, JObject> refs)
    {
        JObject Build(string name, string json) => BatchCatalog.Build(new BatchOperation {
            tool = name, args = JObject.Parse(json)
        }, refs, false, null);
        var pair = Build("camera_shot_reverse_shot",
            "{actorA:'$actor.objects.0.objectId',actorB:0,options:{shoulder:'right',createCameras:false}}").ToObject<CinemaCommand>();
        var path = Build("camera_path_create",
            "{points:[[0,1,2],{position:[1,2,3]}],duration:2,lookAt:{objectId:'$actor.objects.0.objectId'}}").ToObject<CinemaCommand>();
        if (pair.actorA != 7 || pair.actorB != 0 || pair.options.createCameras != false || path.lookAt.objectId != 7 ||
            path.points[0] is not JArray || path.points[1] is not JObject ||
            (string)Build("arrange_characters", "{ids:[7,8]}")["layout"] != "line" ||
            (int)Build("character_sit", "{characterId:7,seat:{position:[1,2,3],height:0}}")["seat"]["height"] != 0 ||
            (int)Build("character_navigate", "{characterId:7,destination:[1,0,2],options:{speed:2}}")["options"]["speed"] != 2)
            throw new Exception("Automation route mismatch.");
        Reject("INVALID_ARGUMENT", () => Build("camera_path_create", "{points:[[1,2]],duration:2}"));
        Reject("INVALID_ARGUMENT", () => Build("camera_path_create", "{points:[],duration:2,easing:'bad'}"));
        Reject("INVALID_ARGUMENT", () => Build("camera_shot_reverse_shot", "{actorA:1,actorB:2,options:{extra:0}}"));
        Reject("INVALID_ARGUMENT", () => Build("arrange_characters", "{ids:[1],layout:'unknown'}"));
        Reject("INVALID_ARGUMENT", () => Build("character_sit", "{characterId:1,seat:{position:[0,0,0],objectId:2}}"));
        Reject("INVALID_ARGUMENT", () => Build("camera_path_create", "{points:[{},[0,0,0]],duration:2}"));
        Reject("INVALID_COMMAND", () => Build("render_sequence", "{}"));

        var cells = new bool[5, 3];
        cells[2, 1] = cells[2, 2] = true;
        var route = GridPlanner.Plan(cells, 5, 9);
        if (route.Last() != 9 || !route.Any(i => i < 5)) throw new Exception("A* failed to detour.");
        cells[2, 0] = true;
        Reject("NO_PATH", () => GridPlanner.Plan(cells, 5, 9));
        Reject("PATH_BLOCKED", () => GridPlanner.Plan(cells, 5, 7));
        Cinema();
        Metadata();
        Sequence();
        Console.WriteLine("Automation routes, obstacle planning, KKEx keys and 150 synchronized PNG samples passed.");
    }

    private static void Cinema()
    {
        var a = new Vector3(-1, 2, 0);
        var b = new Vector3(1, 2, 0);
        foreach (var normal in new[] { Vector3.UnitZ, -Vector3.UnitZ })
        {
            var first = CinemaGeometry.ShoulderCamera(b, b + normal / 4, Vector3.UnitX, normal, 0.5f, 2, 1, 0.2f, 1.78f);
            var second = CinemaGeometry.ShoulderCamera(a, a + normal / 4, -Vector3.UnitX, normal, 0.5f, 2, 1, 0.2f, 1.78f);
            if (Vector3.Dot(first - a, normal) <= 0 || Vector3.Dot(second - a, normal) <= 0 ||
                first.X <= b.X || second.X >= a.X || first.Z != second.Z)
                throw new Exception("Shot pair crossed the action axis or lost its foreground.");
        }
        var points = new[] { a, Vector3.Zero, b };
        if (CinemaGeometry.Spline(points, false, 0) != a || CinemaGeometry.Spline(points, false, 1) != b ||
            CinemaGeometry.Spline(points, false, 0.5f) != Vector3.Zero ||
            CinemaGeometry.Spline(points, true, 1) != a ||
            CinemaGeometry.Spline(new[] { a, b }, false, 0.5f) != (a + b) / 2)
            throw new Exception("Catmull-Rom endpoints, midpoint or loop closure failed.");
    }

    private static void Metadata()
    {
        using var stream = new MemoryStream();
        var writer = new BinaryWriter(stream);
        writer.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        writer.Write("【KStudio】");
        writer.Write("KKEx");
        writer.Write(3);
        byte[] map = { 0x82, 0xa1, 65, 0x92, 1, 0x81, 1, 0xc4, 2, 42, 42, 0xa1, 66, 0x90 };
        writer.Write(map.Length);
        writer.Write(map);
        stream.Position = 0;
        if (!SceneMetadata.Keys(stream).SequenceEqual(new[] { "A", "B" })) throw new Exception("Incorrect KKEx keys.");
        stream.Position = stream.Length - 1;
        writer.Write((byte)0x9f);
        stream.Position = 0;
        Reject("CAPABILITY_UNAVAILABLE", () => SceneMetadata.Keys(stream));
    }

    private static void Sequence()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N"));
        var cmd = new SequenceCommand { command = "render_sequence", start = 2, end = 7, fps = 30, outputDir = dir };
        JObject Run()
        {
            JObject reply = null;
            new SequenceCommandHandler(json => reply = JObject.Parse(json)).Handle(cmd);
            return reply;
        }
        try
        {
            cmd.expectedSceneRevision = StudioOperationCoordinator.SceneRevision + 1;
            if ((string)Run()["code"] != "STALE_SCENE_REFERENCE" || Directory.Exists(dir)) throw new Exception("Stale sequence.");
            cmd.expectedSceneRevision = null;
            var start = Run();
            var id = (string)start["operationId"];
            if (id == null || OperationRegistry.Current?.Id != id || (int)start["data"]["frames"] != 150)
                throw new Exception("Missing asynchronous PNG export.");
            var coroutine = KKStudioSocketPlugin.Pending;
            int waits = 0;
            while (coroutine.MoveNext()) if (++waits > 300) throw new Exception("Sequence stalled.");
            var report = JObject.FromObject(OperationRegistry.Lookup(id, false));
            if ((string)report["status"] != "completed" || (int)report["progress"]["written"] != 150 ||
                Directory.GetFiles(dir, "*.png").Length != 150) throw new Exception("Sequence frame count.");
            for (int i = 0; i < 150; ++i)
            {
                var bytes = File.ReadAllBytes(Path.Combine(dir, $"frame_{i:D6}.png"));
                if (BitConverter.ToDouble(bytes, 0) != 2 + i / 30d) throw new Exception("Incorrect frame time.");
            }
            if ((string)Run()["code"] != "OUTPUT_EXISTS") throw new Exception("Overwrite accepted.");
            cmd.prefix = "cancel_";
            id = (string)Run()["operationId"];
            coroutine = KKStudioSocketPlugin.Pending;
            coroutine.MoveNext();
            coroutine.MoveNext();
            OperationRegistry.Lookup(id, true);
            if (coroutine.MoveNext() || OperationRegistry.Current != null || Directory.GetFiles(dir, "cancel_*").Length != 0 ||
                (string)JObject.FromObject(OperationRegistry.Lookup(id, false))["status"] != "cancelled")
                throw new Exception("Cancellation failed.");
            cmd.prefix = "stale_";
            id = (string)Run()["operationId"];
            coroutine = KKStudioSocketPlugin.Pending;
            coroutine.MoveNext();
            coroutine.MoveNext();
            StudioOperationCoordinator.BumpSceneRevision();
            if (coroutine.MoveNext() || OperationRegistry.Current != null || Directory.GetFiles(dir, "stale_*").Length != 0 ||
                (string)JObject.FromObject(OperationRegistry.Lookup(id, false))["code"] != "SCENE_CHANGED")
                throw new Exception("Sequence survived a scene change.");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
