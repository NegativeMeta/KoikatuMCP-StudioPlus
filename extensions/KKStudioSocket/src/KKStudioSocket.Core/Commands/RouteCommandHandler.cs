using System;
using System.Linq;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Studio;
using UnityEngine;
using static KKStudioSocket.Services.TransformResolver;

namespace KKStudioSocket.Commands
{
    internal sealed class RouteCommandHandler : SceneEditHandler
    {
        internal RouteCommandHandler(Action<string> reply) : base(reply) { }

        private static void CheckPoint(RoutePoint p, bool creating)
        {
            if (p == null || (!creating && p.position == null && p.speed == null && p.easing == null))
                throw Invalid("Supply point properties.");
            if (creating || p.position != null) Vector(p.position, "position");
            Range(p.speed, "speed", 0.0001f);
            if (p.easing != null && !Enum.GetNames(typeof(StudioTween.EaseType)).Contains(p.easing))
                throw Invalid("Expected a Studio easing name such as linear or easeInOutQuad.");
        }

        private static void Apply(OCIRoutePoint point, RoutePoint p)
        {
            if (p.position != null)
                CharacterMovementService.Place(point, Vector(p.position, "position"), null);
            if (p.speed.HasValue) point.speed = p.speed.Value;
            if (p.easing != null) point.easeType = (StudioTween.EaseType)Enum.Parse(typeof(StudioTween.EaseType), p.easing);
        }

        private OCIRoute Create(RouteCommand cmd)
        {
            if (string.IsNullOrEmpty(cmd.name) || cmd.name.Trim().Length == 0 || cmd.points == null ||
                cmd.points.Length < 2 || cmd.points.Length > (Studio.Studio.optionSystem.routePointLimit ? 11 : 1024))
                throw Invalid("Provide a name and 2-11 points (up to 1024 with Studio's route limit disabled).");
            foreach (var p in cmd.points) CheckPoint(p, true);
            var previous = App.dicObjectCtrl.Values.OfType<OCIRoute>().ToArray();
            Editing = true;
            App.AddRoute();
            var route = App.dicObjectCtrl.Values.OfType<OCIRoute>().Except(previous).Single();
            route.name = cmd.name;
            route.routeInfo.loop = cmd.loop == true;
            route.routeInfo.orient = cmd.orient == true ? OIRouteInfo.Orient.Y : OIRouteInfo.Orient.None;
            while (route.listPoint.Count < cmd.points.Length)
                if (route.AddPoint() == null) throw Invalid("Studio refused another point.");
            while (route.listPoint.Count > cmd.points.Length)
                route.DeletePoint(route.listPoint.Last());
            for (int i = 0; i < cmd.points.Length; ++i) Apply(route.listPoint[i], cmd.points[i]);
            route.Stop(true);
            route.UpdateLine();
            return route;
        }

        private void Attach(OCIRoute route, RouteCommand cmd)
        {
            var obj = Find(cmd.objectId);
            var t = Root(obj);
            if (obj is OCIRoutePoint || route.childRoot.IsChildOf(t))
                throw Invalid("Cannot attach a route point or create a cycle.");
            for (ObjectCtrlInfo parent = route; parent != null; parent = parent.parentInfo)
                if (parent == obj) throw Invalid("Attachment would create a cycle.");
            var pos = t.position;
            var rot = t.rotation;
            Editing = true;
            if (obj.treeNodeObject.parent != route.childNodeRoot)
                App.treeNodeCtrl.SetParent(obj.treeNodeObject, route.childNodeRoot);
            if (obj.parentInfo != route || obj.treeNodeObject.parent != route.childNodeRoot)
                throw new CommandException("ATTACHMENT_REJECTED", "Studio refused the route attachment.");
            CharacterMovementService.Cancel(obj.objectInfo.dicKey);
            if (cmd.keepWorld != false) CharacterMovementService.Place(obj, pos, rot);
            else
            {
                obj.objectInfo.changeAmount.pos = Vector3.zero;
                obj.objectInfo.changeAmount.rot = Vector3.zero;
            }
        }

        internal void Handle(RouteCommand cmd) => Run(() =>
        {
            var r = cmd.command == "route_create" ? Create(cmd) : Find(cmd.routeId) as OCIRoute;
            if (r == null) throw Invalid("Expected a route ID.");
            switch (cmd.command)
            {
                case "route_create": case "route_get": break;
                case "route_update_point":
                    if (r.isPlay) throw new CommandException("CONTROL_CONFLICT", "Stop the route before editing.");
                    if (!cmd.index.HasValue || cmd.index < 0 || cmd.index >= r.listPoint.Count) throw Invalid("Invalid point index.");
                    var patch = new RoutePoint { position = cmd.position, speed = cmd.speed, easing = cmd.easing };
                    CheckPoint(patch, false);
                    Editing = true;
                    Apply(r.listPoint[cmd.index.Value], patch);
                    r.UpdateLine();
                    break;
                case "route_attach": Attach(r, cmd); break;
                case "route_play":
                    Editing = true;
                    if (!r.Play()) throw Invalid("Studio needs at least two points.");
                    break;
                case "route_stop": Editing = true; r.Stop(true); break;
                default: throw Invalid("Unknown route command.");
            }
            return new { routeId = r.objectInfo.dicKey, r.name, r.routeInfo.loop, r.routeInfo.active, playing = r.isPlay,
                orient = r.routeInfo.orient != OIRouteInfo.Orient.None, orientation = r.routeInfo.orient.ToString(),
                children = r.routeInfo.child.Select(o => o.dicKey).ToArray(),
                points = r.listPoint.Select((p, index) => new { index, position = XYZ(p.position), p.speed,
                    easing = p.easeType.ToString(), connection = p.connection.ToString() }).ToArray() };
        });

        internal void Handle(MovementCommand cmd) => Run(() =>
        {
            if (cmd.command != "character_walk_to" && cmd.command != "character_follow_path")
                throw Invalid("Unknown movement command.");
            var actor = Actor(cmd.characterId);
            var path = cmd.command == "character_walk_to" ? new[] { cmd.destination } : cmd.points;
            if (path == null || path.Length > 4096) throw Invalid("Supply up to 4096 points.");
            Range(cmd.speed, "speed", 0.0001f);
            return CharacterMovementService.Begin(actor, path.Select(p => Vector(p, "point")).ToArray(), cmd, () => Editing = true);
        });
    }
}
