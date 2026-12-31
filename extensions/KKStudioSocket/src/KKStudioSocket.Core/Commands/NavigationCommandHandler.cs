using System;
using System.Linq;
using System.Collections.Generic;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Studio;
using UnityEngine;
using static KKStudioSocket.Services.TransformResolver;

namespace KKStudioSocket.Commands
{
    internal sealed class NavigationCommandHandler : SceneEditHandler
    {
        internal NavigationCommandHandler(Action<string> reply) : base(reply) { }

        internal void Handle(NavigationCommand cmd) => Run(() =>
        {
            if (cmd.command != "character_navigate") throw Invalid("Unknown navigation command.");
            var options = cmd.options ?? new NavigationSettings();
            Range(options.cellSize, "cellSize", 0.05f, 10);
            Range(options.clearance, "clearance", 0, 10);
            Range(options.stepHeight, "stepHeight", 0, 2);
            Range(options.speed, "speed", 0.001f, 100);
            var actor = Actor(cmd.characterId);
            var root = Root(actor);
            var start = root.position;
            var end = Vector(cmd.destination, "destination");
            if (Mathf.Abs(start.y - end.y) > 0.01f) throw Invalid("Only level navigation is supported.");
            var body = BoundsOf(actor, false);
            float cell = options.cellSize ?? 0.25f;
            float stepHeight = options.stepHeight ?? 0.2f;
            float pad = StagingCommandHandler.Footprint(actor) + (options.clearance ?? 0.05f) + cell / 2;
            var delta = (end - start) / cell;
            if (delta.magnitude > 192) throw Invalid("Destination exceeds 192 grid steps. Increase cellSize.");
            int dx = Mathf.RoundToInt(delta.x), dz = Mathf.RoundToInt(delta.z);
            int width = Math.Abs(dx) + 65, height = Math.Abs(dz) + 65;
            int x = 32 - Math.Min(0, dx), z = 32 - Math.Min(0, dz);
            var origin = start - new Vector3(x, 0, z) * cell;
            var blocked = new bool[width, height];
            int startCell = z * width + x, endCell = (z + dz) * width + x + dx;
            var blockers = new List<string>();
            var warnings = new List<string> { "Static renderer bounds only. Map walls, terrain and moving obstacles are not tracked." };
            int obstacles = 0;
            foreach (var obj in App.dicObjectCtrl.Values)
            {
                if (obj == actor || (!(obj is OCIItem) && !(obj is OCIChar))) continue;
                Bounds box;
                try
                {
                    if (Root(obj).IsChildOf(root)) continue;
                    box = BoundsOf(obj, false);
                }
                catch (CommandException ex) { warnings.Add(ex.Message); continue; }
                if (!GridPlanner.Obstructs(body.min.y, body.max.y, box.min.y, box.max.y, stepHeight)) continue;
                int left = Mathf.Max(0, Mathf.CeilToInt((box.min.x - pad - origin.x) / cell));
                int right = Mathf.Min(width - 1, Mathf.FloorToInt((box.max.x + pad - origin.x) / cell));
                int low = Mathf.Max(0, Mathf.CeilToInt((box.min.z - pad - origin.z) / cell));
                int high = Mathf.Min(height - 1, Mathf.FloorToInt((box.max.z + pad - origin.z) / cell));
                if (left > right || low > high) continue;
                ++obstacles;
                GridPlanner.Mark(blocked, left, right, low, high, startCell, endCell, blockers,
                    obj.objectInfo.dicKey, obj.treeNodeObject?.textName ?? obj.GetType().Name);
            }
            var route = GridPlanner.Plan(blocked, startCell, endCell, blockers);
            var points = route.Select(i => origin + new Vector3(i % width, 0, i / width) * cell).ToList();
            if (points.Count == 0 || points.Last() != end) points.Add(end);
            var movement = CharacterMovementService.Begin(actor, points.ToArray(),
                new MovementCommand { speed = options.speed, faceDirection = options.faceDirection }, () => Editing = true);
            return new { cmd.characterId, movement, obstacles, cellSize = cell, stepHeight, waypoints = points.Select(XYZ).ToArray(), warnings };
        });
    }
}
