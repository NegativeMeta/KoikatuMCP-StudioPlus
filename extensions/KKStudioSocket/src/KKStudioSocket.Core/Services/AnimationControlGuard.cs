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
    import vngameengine
    game = getattr(vngameengine, 'vnge_game', None)
    res['available'] = True
    if game is None or getattr(vngameengine, 'vnge_version', None) != '42.9':
        res['error'] = 'VNGE not initialized'
    else:
        res['vngeReady'] = True
        gd = getattr(game, 'gdata', None)
        snaps = getattr(gd, 'mcp_animation_snapshots', {}) if gd is not None else {}
        try:
            res['snapshots'] = len(snaps)
            res['pendingLoads'] = sum(1 for s in snaps.values() if s.get('loading'))
            ids = []
            for k in snaps.keys():
                try:
                    ids.append(int(k))
                except Exception:
                    pass
            res['characterIds'] = sorted(ids)
        except Exception as e:
            res['error'] = 'snapshot scan failed: ' + str(e)
        mmdd = getattr(gd, 'mmdd', None) if gd is not None else None
        if mmdd is not None:
            try:
                res['mmddPlaying'] = bool(mmdd.isPlaying)
            except Exception:
                pass
            try:
                mc = getattr(mmdd, 'motionControllers', None)
                if mc is not None:
                    enabled = 0
                    for c in mc.values():
                        try:
                            if getattr(c, 'ociChar', None) is not None and bool(c.Enable):
                                enabled += 1
                        except Exception:
                            pass
                    res['enabledControllers'] = enabled
            except Exception as e:
                res['error'] = 'controller scan failed: ' + str(e)
except Exception as e:
    res['error'] = str(e)
animation_guard_result = json.dumps(res, ensure_ascii=False)
";

        public static AnimationControlState Query()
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

        private static ScriptEngine GetVngeEngine()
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
