using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Scripting.Hosting;
using Newtonsoft.Json.Linq;

namespace KKStudioSocket.Services
{
    /// <summary>
    /// Snapshot of VNGE's animation-control state (character_animation_control snapshots and MMDD
    /// motion controllers). Saving or replacing a scene while any of these is active would store a
    /// half-released character state, so scene operations check this guard first.
    /// </summary>
    public class AnimationControlState
    {
        public bool Available;
        public bool VngeReady;
        public int Snapshots;
        public int PendingLoads;
        public int EnabledControllers;
        public bool MmddPlaying;
        public bool MmddInitialized;
        public bool MmddLoaded;
        public bool MmddCompatible;
        public string VngeVersion;
        public int[] SnapshotIds = new int[0];

        public object Report()
        {
            return new {
                available = Available, vngeReady = VngeReady, known = Error == null, error = Error,
                active = IsActive, snapshots = Snapshots, pendingLoads = PendingLoads,
                enabledMotionControllers = EnabledControllers, mmddPlaying = MmddPlaying,
                mmddInitialized = MmddInitialized, characterIds = CharacterIds, snapshotIds = SnapshotIds
            };
        }
        public List<int> CharacterIds = new List<int>();
        public string Error;

        public bool IsActive
        {
            get { return Snapshots > 0 || PendingLoads > 0 || EnabledControllers > 0; }
        }
    }

    public static class AnimationControlGuard
    {
        private const string Script = @"
import json
res = {'available': False, 'vngeReady': False, 'snapshots': 0, 'pendingLoads': 0, 'enabledControllers': 0, 'mmddPlaying': False, 'characterIds': [], 'error': None}
try:
    import sys
    res['mmddLoaded'] = 'mmddirector' in sys.modules
    import vngameengine
    res['vngeVersion'] = getattr(vngameengine, 'vnge_version', None)
    game = getattr(vngameengine, 'vnge_game', None)
    res['available'] = True
    if game is None or getattr(vngameengine, 'vnge_version', None) != '42.9':
        res['error'] = 'VNGE not initialized'
    else:
        res['vngeReady'] = True
        gd = getattr(game, 'gdata', None)
        snaps = getattr(gd, 'mcp_animation_snapshots', {}) if gd is not None else {}
        from Studio import Studio
        objects = Studio.Instance.dicObjectCtrl
        ids = [k for k in snaps if (filter_id < 0 or k == filter_id)
               and objects.ContainsKey(k) and objects[k] == snaps[k]['obj']]
        res['snapshots'] = len(ids)
        res['pendingLoads'] = sum(1 for k in ids if snaps[k].get('loading'))
        res['characterIds'] = sorted(ids)
        mmdd = getattr(gd, 'mmdd', None)
        res['mmddInitialized'] = mmdd is not None
        if mmdd is not None:
            res['mmddCompatible'] = all(callable(getattr(mmdd, name, None)) for name in ('saveToScene', 'loadFromScene', 'cleanup'))
            res['mmddPlaying'] = bool(mmdd.isPlaying)
            for c in mmdd.motionControllers.values():
                obj = getattr(c, 'ociChar', None)
                if obj is not None and c.Enable and (filter_id < 0 or obj.objectInfo.dicKey == filter_id):
                    res['enabledControllers'] += 1
                    if obj.objectInfo.dicKey not in res['characterIds']:
                        res['characterIds'].append(obj.objectInfo.dicKey)
        res['snapshotIds'] = sorted(ids)

except Exception as e:
    res['error'] = str(e)
animation_guard_result = json.dumps(res, ensure_ascii=False)
";

        public static AnimationControlState Query(int? characterId = null)
        {
            var state = new AnimationControlState();
            try
            {
                var engine = GetVngeEngine();
                if (engine == null)
                {
                    state.Error = "VNGE Unity.Console engine is unavailable";
                    return state;
                }

                var scope = engine.CreateScope();
                scope.SetVariable("filter_id", characterId ?? -1);
                engine.CreateScriptSourceFromString(Script).Execute(scope);
                var json = scope.GetVariable<string>("animation_guard_result");
                if (string.IsNullOrEmpty(json))
                {
                    state.Error = "Guard script returned no result";
                    return state;
                }

                var jo = JObject.Parse(json);
                state.Available = jo.Value<bool?>("available") ?? false;
                state.VngeReady = jo.Value<bool?>("vngeReady") ?? false;
                state.Snapshots = jo.Value<int?>("snapshots") ?? 0;
                state.PendingLoads = jo.Value<int?>("pendingLoads") ?? 0;
                state.EnabledControllers = jo.Value<int?>("enabledControllers") ?? 0;
                state.MmddPlaying = jo.Value<bool?>("mmddPlaying") ?? false;
                state.MmddLoaded = jo.Value<bool?>("mmddLoaded") ?? false;
                state.MmddCompatible = jo.Value<bool?>("mmddCompatible") ?? false;
                state.VngeVersion = jo.Value<string>("vngeVersion");
                state.MmddInitialized = jo.Value<bool?>("mmddInitialized") ?? false;
                if (jo["snapshotIds"] != null) state.SnapshotIds = jo["snapshotIds"].ToObject<int[]>();
                state.Error = jo.Value<string>("error");
                var ids = jo["characterIds"] as JArray;
                if (ids != null)
                {
                    foreach (var id in ids)
                    {
                        try { state.CharacterIds.Add((int)id); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                state.Error = ex.GetBaseException().Message;
            }
            return state;
        }

        internal static ScriptEngine GetVngeEngine()
        {
            var console = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "Unity.Console");
            var program = console == null ? null : console.GetType("Unity.Console.Program");
            var getter = program == null ? null : program.GetMethod("get_MainEngine",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            return getter == null ? null : getter.Invoke(null, null) as ScriptEngine;
        }
    }
}
