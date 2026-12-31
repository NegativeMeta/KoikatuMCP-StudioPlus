using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Coordinator = KKStudioSocket.Services.StudioOperationCoordinator;

namespace KKStudioSocket.Commands
{
    internal sealed class BatchCommandHandler : BaseCommandHandler
    {
        private readonly Stack<Action> _undo = new Stack<Action>();
        private readonly List<JObject> _results = new List<JObject>();
        private readonly Dictionary<string, JObject> _refs = new Dictionary<string, JObject>();

        internal BatchCommandHandler(Action<string> send) : base(send) { }

        internal void Handle(BatchCommand cmd, OperationRegistry operation)
        {
            cmd.mode = cmd.mode ?? "stop_on_error";
            if (cmd.operations == null || cmd.operations.Length == 0 || cmd.operations.Length > 100)
                throw new CommandException("INVALID_ARGUMENT", "Provide 1 to 100 operations.");
            if (cmd.mode != "stop_on_error" && cmd.mode != "continue" && cmd.mode != "atomic")
                throw new CommandException("INVALID_ARGUMENT", "Unknown batch mode.");
            if (cmd.expectedSceneRevision.HasValue && cmd.expectedSceneRevision != Coordinator.SceneRevision)
                throw new CommandException("STALE_SCENE_REFERENCE", "Refresh the scene revision before running the batch.");
            if (cmd.expectedMutationRevision.HasValue && cmd.expectedMutationRevision != Coordinator.MutationRevision)
                throw new CommandException("STALE_MUTATION_REFERENCE", "Refresh the mutation revision before running the batch.");
            if (cmd.mode == "atomic" && cmd.operations.Any(op => op?.tool != "update_transform"))
                throw new CommandException("NOT_REVERSIBLE", "Atomic batches only support update_transform.");
            KKStudioSocketPlugin.Instance.StartCoroutine(GuardedRun(cmd, operation));
        }

        private IEnumerator GuardedRun(BatchCommand cmd, OperationRegistry operation)
        {
            var steps = Run(cmd, operation);
            while (true)
            {
                try { if (!steps.MoveNext()) yield break; }
                catch (Exception ex)
                {
                    Finish(cmd, "BATCH_FAILED", ex.Message);
                    yield break;
                }
                yield return steps.Current;
            }
        }

        private IEnumerator Run(BatchCommand cmd, OperationRegistry operation)
        {
            string failure = null;
            int revision = Coordinator.SceneRevision;
            for (int index = 0; index < cmd.operations.Length; index++)
            {
                if (operation.CancelRequested) { failure = "CANCELLED"; break; }
                if (revision != Coordinator.SceneRevision) { failure = "STALE_SCENE_REFERENCE"; break; }
                var op = cmd.operations[index];
                JObject response = null;
                try
                {
                    var request = BatchCatalog.Build(op, _refs, cmd.dryRun, cmd.mcpVersion);
                    if (cmd.dryRun)
                        response = new JObject { ["ok"] = true, ["type"] = "validated" };
                    else
                    {
                        if (cmd.mode == "atomic") Snapshot(request.Value<int>("id"));
                        CommandDispatcher.Execute(request, json => response = JObject.Parse(json), true);
                    }
                }
                catch (Exception ex)
                {
                    response = JObject.Parse(CommandDispatcher.Error((ex as CommandException)?.Code ?? "INVALID_ARGUMENT", ex.Message));
                }

                // Handlers signal completion only after their own scene/map/Animator callbacks.
                while (response == null) yield return null;
                if ((op?.tool == "add_character" || op?.tool == "duplicate_object") && !cmd.dryRun && response.Value<bool>("ok"))
                {
                    var ids = op.tool == "add_character" ? new[] { response.Value<int>("objectId") }
                        : response["data"]["characterIds"].ToObject<int[]>();
                    var timer = Stopwatch.StartNew();
                    while (!ids.All(Ready) && timer.ElapsedMilliseconds < 30000 && revision == Coordinator.SceneRevision)
                        yield return null;
                    if (!ids.All(Ready))
                    {
                        response = JObject.Parse(CommandDispatcher.Error("CHARACTER_NOT_READY", "Character was added but did not finish loading."));
                        response["objectId"] = ids.First(id => !Ready(id));
                        response["partialMutation"] = true;
                    }
                }
                var ok = response.Value<bool>("ok");
                _results.Add(new JObject { ["index"] = index, ["tool"] = op?.tool, ["ref"] = op?.@ref,
                    ["ok"] = ok, ["result"] = response });
                if (ok)
                {
                    if (op.tool == "load_scene" || op.tool == "new_scene")
                        _refs.Clear(); // Previous object IDs may now identify unrelated objects.
                    if (op.@ref != null) _refs.Add(op.@ref, response);
                    if (op.tool == "load_scene" || op.tool == "new_scene" || op.tool == "import_scene" || op.tool == "set_map")
                        revision = Coordinator.SceneRevision;
                }
                else
                {
                    failure = "BATCH_FAILED";
                    if (cmd.mode != "continue") break;
                }
                // Keep atomic transforms in a single Unity tick. Yield for cancellation otherwise.
                if (!cmd.dryRun && cmd.mode != "atomic" && index + 1 < cmd.operations.Length) yield return null;
            }
            Finish(cmd, failure, failure == null ? null : "Inspect per-operation results for details.");
        }

        private static bool Ready(int id)
        {
            return Studio.Studio.Instance.dicObjectCtrl.TryGetValue(id, out var obj) &&
                obj is Studio.OCIChar actor && actor.charInfo != null && actor.charInfo.loadEnd && actor.charFileStatus != null;
        }

        private void Snapshot(int id)
        {
            var change = TransformResolver.Find(id).objectInfo.changeAmount;
            var pos = change.pos;
            var rot = change.rot;
            var scale = change.scale;
            _undo.Push(() =>
            {
                change.pos = pos;
                change.rot = rot;
                change.scale = scale;
                Coordinator.Mutated();
            });
        }

        private void Finish(BatchCommand cmd, string code, string message)
        {
            var rollbackErrors = new List<string>();
            bool rollback = code != null && _undo.Count != 0;
            if (rollback)
            {
                while (_undo.Count > 0)
                {
                    try { _undo.Pop()(); }
                    catch (Exception ex) { rollbackErrors.Add(ex.Message); }
                }
                if (rollbackErrors.Count > 0) code = "ROLLBACK_FAILED";
            }
            Send(JsonConvert.SerializeObject(new
            {
                type = code == null ? "success" : "error", code, message,
                data = new { cmd.mode, cmd.dryRun, results = _results, skipped = cmd.operations.Length - _results.Count,
                    rolledBack = rollback && rollbackErrors.Count == 0, rollbackErrors,
                    sceneRevision = Coordinator.SceneRevision }
            }));
        }
    }
}
