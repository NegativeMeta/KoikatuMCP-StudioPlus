using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Bootstrap;
using KKStudioSocket.Commands;

namespace KKStudioSocket.Services
{
    internal static class SceneDependencyService
    {
        // ExtendedSave keys are not necessarily BepInEx GUIDs. Only known owners can be missing.
        private static readonly Dictionary<string, string> Owners = new Dictionary<string, string>
        {
            { "timeline", "com.joan6694.illusionplugins.timeline" },
            { "nodesConstraints", "com.joan6694.illusionplugins.nodesconstraints" },
            { "com.deathweasel.bepinex.materialeditor", "com.deathweasel.bepinex.materialeditor" },
            { "com.rikkibalboa.bepinex.savecameraobjectfov", "com.rikkibalboa.bepinex.savecameraobjectfov" }
        };

        internal static object Inspect(string fileName)
        {
            if (!SceneCommandHandler.TryResolveScenePath(fileName, false, out var name, out var path, out var code, out var error))
                throw new CommandException(code, error);
            if (!SceneCommandHandler.TryValidateSceneFile(path, out code, out error))
                throw new CommandException(code, error);
            string[] keys;
            using (var input = File.OpenRead(path)) keys = SceneMetadata.Keys(input);
            var dependencies = keys.Select(key =>
            {
                bool known = Owners.TryGetValue(key, out var guid);
                bool loaded = Chainloader.PluginInfos.ContainsKey(guid ?? key);
                return new { key, pluginId = guid ?? (loaded ? key : null),
                    status = loaded ? "loaded" : known ? "missing" : "unknown" };
            }).ToArray();
            return new { fileName = name, dependencies,
                missing = dependencies.Where(d => d.status == "missing").Select(d => d.pluginId).ToArray(),
                unknowns = dependencies.Where(d => d.status == "unknown").Select(d => d.key).ToArray(),
                scope = "Scene KKEx v3 keys versus BepInEx registry. Does not inventory zipmods or embedded cards." };
        }
    }
}
