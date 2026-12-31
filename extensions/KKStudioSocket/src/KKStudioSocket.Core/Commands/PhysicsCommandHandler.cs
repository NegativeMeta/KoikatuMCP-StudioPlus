using System;
using System.Collections;
using System.Linq;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Studio;

namespace KKStudioSocket.Commands
{
    internal sealed class PhysicsCommandHandler : SceneEditHandler
    {
        internal PhysicsCommandHandler(Action<string> reply) : base(reply) { }

        internal void Handle(PhysicsCommand cmd)
        {
            if (cmd.command != "physics_settle")
            {
                Run(() => CharacterPhysicsService.Execute(Actor(cmd.characterId), cmd, () => Editing = true));
                return;
            }
            int frames = cmd.frames ?? 30;
            if (frames < 1 || frames > 300) throw Invalid("Use 1-300 frames.");
            var ids = cmd.characterIds ?? App.dicObjectCtrl.Where(p => p.Value is OCIChar).Select(p => p.Key).ToArray();
            var actors = ids.Distinct().Select(id => Actor(id)).ToArray();
            KKStudioSocketPlugin.Instance.StartCoroutine(Settle(actors, frames, StudioOperationCoordinator.SceneRevision));
        }

        private IEnumerator Settle(OCIChar[] actors, int frames, int revision)
        {
            for (int i = 0; i < frames; i++) yield return null;
            Run(() =>
            {
                if (revision != StudioOperationCoordinator.SceneRevision ||
                    actors.Any(a => Actor(a.objectInfo.dicKey) != a))
                    throw new CommandException("STALE_SCENE_REFERENCE", "Character or scene changed while settling.");
                var query = new PhysicsCommand { command = "physics_get" };
                return new { frames, timeScale = UnityEngine.Time.timeScale,
                    characters = actors.Select(a => CharacterPhysicsService.Execute(a, query, null)).ToArray() };
            });
        }
    }
}
