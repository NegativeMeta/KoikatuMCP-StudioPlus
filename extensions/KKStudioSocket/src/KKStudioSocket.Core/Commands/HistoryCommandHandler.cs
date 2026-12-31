using System;
using System.Text.RegularExpressions;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Newtonsoft.Json.Linq;
using Studio;

namespace KKStudioSocket.Commands
{
    internal sealed class HistoryCommandHandler : SceneEditHandler
    {
        internal HistoryCommandHandler(Action<string> reply) : base(reply) { }

        internal void Handle(HistoryCommand cmd)
        {
            switch (cmd.command)
            {
                case "scene_checkpoint":
                    var label = (cmd.name ?? "scene").Trim();
                    if (!Regex.IsMatch(label, @"^[\w -]{1,60}\z"))
                        throw Invalid("Use 1-60 letters, digits, spaces, underscores or hyphens.");
                    var id = "mcp_checkpoint_" + label + "_" + Guid.NewGuid().ToString("N") + ".png";
                    new SceneCommandHandler(json =>
                    {
                        var result = JObject.Parse(json);
                        if ((string)result["type"] == "success") result["data"]["checkpointId"] = id;
                        Send(result.ToString());
                    }).Handle(new SceneCommand { command = "save", fileName = id });
                    return;
                case "scene_restore_checkpoint":
                    if (!Regex.IsMatch(cmd.checkpointId ?? "", @"^mcp_checkpoint_[\w -]{1,60}_[0-9a-f]{32}\.png\z"))
                        throw Invalid("Supply the checkpointId returned by scene_checkpoint.");
                    new SceneCommandHandler(Send).Handle(new SceneCommand {
                        command = "load", fileName = cmd.checkpointId, confirmReplace = true, backupCurrent = true });
                    return;
                case "import_scene":
                    if (cmd.expectedSceneRevision.HasValue && cmd.expectedSceneRevision != StudioOperationCoordinator.SceneRevision)
                        throw new CommandException("STALE_SCENE_REFERENCE", "Refresh the scene revision before import.");
                    new SceneCommandHandler(Send).Import(new SceneCommand { fileName = cmd.fileName,
                        expectedSceneRevision = cmd.expectedSceneRevision ?? 0, backupCurrent = cmd.backupCurrent ?? true });
                    return;
                default: Run(() => History(cmd)); return;
            }
        }

        private object History(HistoryCommand cmd)
        {
            var manager = UndoRedoManager.Instance;
            if (manager == null) throw Missing("Studio undo manager");
            bool undo = cmd.command == "undo";
            int requested = cmd.steps ?? 1, applied = 0;
            if (cmd.command != "history_status")
            {
                if (!undo && cmd.command != "redo") throw Invalid("Unknown history command.");
                if (requested < 1 || requested > 100) throw Invalid("Use 1-100 steps.");
                if (AnimationControlGuard.Query().IsActive)
                    throw new CommandException("ANIMATION_CONTROL_ACTIVE", "Release animation control before changing history.");
                while (applied < requested && (undo ? manager.CanUndo : manager.CanRedo))
                {
                    Editing = true;
                    if (undo) manager.Undo(); else manager.Redo();
                    applied++;
                }
                if (applied == 0) throw new CommandException("HISTORY_EMPTY", "No native " + cmd.command + " entry.");
            }
            return new { canUndo = manager.CanUndo, canRedo = manager.CanRedo, applied,
                scope = "Native Studio history includes manual edits. Use checkpoints for changes outside the stacks." };
        }
    }
}
