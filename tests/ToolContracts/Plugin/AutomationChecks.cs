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

        var snap = Build("snap_to_ground", "{objectId:7,fallbackToPlane:true,planeY:0.5,offset:0.1,dryRun:true}")
            .ToObject<StagingCommand>();
        var preview = new GroundPlacement(snap, 2, 1.9f, null);
        snap.dryRun = false;
        var applied = new GroundPlacement(snap, 2, 1.9f, null);
        var solid = new GroundPlacement(snap, 2, 1.9f, 1.25f);
        if (!preview.UsePlane || preview.Snapped || Math.Abs(preview.ToY - 0.7f) > 1e-5 ||
            !applied.Snapped || applied.ToY != preview.ToY || !applied.UsePlane ||
            applied.Reason != "No solid collider below bounds; used reference plane Y=0.5." ||
            solid.UsePlane || !solid.Snapped || Math.Abs(solid.ToY - 1.45f) > 1e-5)
            throw new Exception("Snap preview, fallback or solid precedence failed.");
        var miss = new GroundPlacement(Build("snap_to_ground", "{objectId:7,fallbackToPlane:false}")
            .ToObject<StagingCommand>(), 2, 2, null);
        if (miss.Snapped || miss.UsePlane || miss.ToY != 2 ||
            miss.Reason != "No external solid collider below bounds center within range.")
            throw new Exception("Missing solid with fallback disabled.");
        foreach (float y in new[] { 2f, 2.4f })
        {
            var ground = new GroundPlacement(new StagingCommand(), y, y, null);
            if (!ground.Snapped || !ground.UsePlane || ground.ToY != 0) throw new Exception("Default plane.");
        }
        var navigation = Build("character_navigate", "{characterId:7,destination:[-3,0,2],options:{stepHeight:0.3}}")
            .ToObject<NavigationCommand>();
        if (navigation.options.stepHeight != 0.3f || GridPlanner.Obstructs(0, 1.6f, -1, 0.2f, 0.2f) ||
            !GridPlanner.Obstructs(0, 1.6f, -1, 0.21f, 0.2f) || GridPlanner.Obstructs(0, 1.6f, 1.6f, 2, 0.2f) ||
            GridPlanner.Obstructs(-0.1f, 1.6f, -1, 0.19f, navigation.options.stepHeight.Value) ||
            !GridPlanner.Plan(new bool[7, 1], 0, 6).SequenceEqual(new[] { 6 }))
            throw new Exception("Step threshold or direct path.");
        // Synthetic low floor plus one tall prop, using the two reported XZ routes.
        foreach (int startZ in new[] { -1, 1 })
        {
            var grid = new bool[21, 21];
            int start = (8 + startZ * 4) * 21 + 16, end = 16 * 21 + 4;
            var blockedBy = new List<string>();
            if (GridPlanner.Obstructs(0, 1.6f, -1, 0.15f, 0.2f))
                GridPlanner.Mark(grid, 0, 20, 0, 20, start, end, blockedBy, 5, "Floor");
            GridPlanner.Mark(grid, 8, 12, 10, 18, start, end, blockedBy, 6, "Prop");
            if (GridPlanner.Plan(grid, start, end, blockedBy).Last() != end)
                throw new Exception("Level walk missed its destination.");
        }
        var obstacles = new bool[5, 3];
        var blockers = new List<string>();
        GridPlanner.Mark(obstacles, 0, 1, 0, 1, 5, 9, blockers, 8, "Wall");
        GridPlanner.Mark(obstacles, 3, 4, 1, 2, 5, 9, blockers, 9, "House");
        GridPlanner.Mark(obstacles, 0, 4, 0, 2, 5, 9, blockers, 10, "Block");
        try { GridPlanner.Plan(obstacles, 5, 9, blockers); throw new Exception("Missing endpoint error."); }
        catch (CommandException ex) when (ex.Code == "PATH_BLOCKED" &&
            ex.Message.Contains("start blocked by #8 (Wall)") && ex.Message.Contains("destination blocked by #9 (House)") &&
            ex.Message.Contains("start and destination blocked by #10 (Block)")) { }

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
        CinemaGeometry.Landmarks Actor(Vector3 head, Vector3 right, float width) => new() {
            Head = head, Width = width, Top = head + Vector3.UnitY * (0.85f * width),
            HeadHeight = 1.1f * width,
            Left = head - (right + Vector3.UnitY) * width / 2,
            Right = head + (right - Vector3.UnitY) * width / 2
        };
        var a = new Vector3(-1, 2, 0);
        var b = new Vector3(1, 2, 0);
        foreach (var normal in new[] { Vector3.UnitZ, -Vector3.UnitZ })
        {
            var left = Actor(a, normal, 0.5f);
            var right = Actor(b, normal, 0.5f);
            var first = CinemaGeometry.ShoulderCamera(left, right, right.Right, Vector3.UnitX, normal,
                Vector3.Zero, "bust", 1.78f, 0.03f, null, null).Position;
            var second = CinemaGeometry.ShoulderCamera(right, left, left.Right, -Vector3.UnitX, normal,
                Vector3.Zero, "bust", 1.78f, 0.03f, null, null).Position;
            if (Vector3.Dot(first - a, normal) <= 0 || Vector3.Dot(second - a, normal) <= 0 ||
                first.X <= b.X || second.X >= a.X || first.Z != second.Z)
                throw new Exception("Shot pair crossed the action axis or lost its foreground.");
        }
        var one = Actor(new Vector3(0, 1.34f, 0), Vector3.UnitX, 0.22f);
        var two = Actor(new Vector3(0.9f, 1.4f, 0.4f), new Vector3(-0.81915f, 0, 0.57358f), 0.24f);
        var axis = Vector3.Normalize(new Vector3(0.9f, 0, 0.4f));
        var side = Vector3.Cross(Vector3.UnitY, axis);
        foreach (var normal in new[] { side, -side })
        foreach (var (subject, front, direction) in new[] { (one, two, axis), (two, one, -axis) })
        {
            var shoulder = Vector3.Dot(front.Right - front.Left, normal) > 0 ? front.Right : front.Left;
            float previous = 1;
            foreach (string size in new[] { "closeUp", "bust", "medium", "wide" })
            {
                var frame = CinemaGeometry.ShoulderCamera(subject, front, shoulder, direction, normal,
                    Vector3.Zero, size, 16f/9, 0.03f, null, null);
                // Reproject from the returned aim, independently of the solver's camera basis.
                var view = Vector3.Normalize(frame.Aim - frame.Position);
                var up = Vector3.Normalize(Vector3.Cross(view, Vector3.Cross(Vector3.UnitY, view)));
                var crown = subject.Top - frame.Position;
                double room = 0.5 - Vector3.Dot(crown, up) /
                    (2 * Math.Tan(frame.Fov * Math.PI / 360) * Vector3.Dot(crown, view));
                if (frame.Clipped || frame.Overlap || frame.Headroom < 0.10f || frame.Headroom > 0.20f ||
                    Math.Abs(room - frame.Headroom) > 1e-5 || frame.ShoulderHeight < 0.25f || frame.ShoulderHeight > 0.35f ||
                    frame.HeadX < 0.30f || frame.HeadX > 0.40f || frame.HeadCoverage >= previous || frame.HeadCoverage <= 0 ||
                    frame.ForegroundCoverage > 0.35f || frame.ForegroundCoverage < 0.1f ||
                    Vector3.Dot(frame.Position - front.Head, normal) <= 0 || Vector3.Dot(frame.Position - front.Head, direction) <= 0)
                    throw new Exception($"OTS framing or size progression failed for {size}, {direction}, {normal}.");
                previous = frame.HeadCoverage;
            }
            var manual = CinemaGeometry.ShoulderCamera(subject, front, shoulder, direction, normal,
                Vector3.Zero, "medium", 16f/9, 0.03f, 32, 1.45f);
            var forced = CinemaGeometry.ShoulderCamera(subject, front, shoulder, direction, normal,
                Vector3.Zero, "medium", 16f/9, 0.03f, 32, null);
            if (manual.Fov != 32 || Math.Abs(manual.Position.Y - 1.45f) > 1e-5 ||
                forced.Fov != 32 || forced.ForegroundCoverage > 0.35f || forced.ShoulderHeight > 0.35f || forced.Overlap)
                throw new Exception("Forced OTS camera properties.");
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
