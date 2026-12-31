using System;
using System.Collections.Generic;
using System.Linq;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;
using Studio;
using UnityEngine;
using Group = Studio.OIBoneInfo.BoneGroup;

namespace KKStudioSocket.Services
{
    // Only remember switches explicitly changed by this session, keyed by live component.
    internal static class CharacterPhysicsService
    {
        private sealed class Snapshot
        {
            internal WeakReference Owner;
            internal readonly Dictionary<int, bool> Enabled = new Dictionary<int, bool>();
            internal readonly bool?[] Bust = new bool?[2];
        }

        private static readonly Dictionary<int, Snapshot> Saved = new Dictionary<int, Snapshot>();
        internal static void Clear() => Saved.Clear();
        internal static void Forget(OCIChar actor) => Saved.Remove(actor.objectInfo.dicKey);

        private static bool Controlled(OCIChar actor, Group group)
        {
            int index = Array.IndexOf(FKCtrl.parts, group);
            return actor.oiCharInfo.enableFK && index >= 0 && actor.oiCharInfo.activeFK[index];
        }

        private static DynamicBone[] Live(DynamicBone[] bones) =>
            (bones ?? new DynamicBone[0]).Where(b => b != null).ToArray();

        internal static object Execute(OCIChar actor, PhysicsCommand cmd, Action editing)
        {
            var characterId = actor.objectInfo.dicKey;
            var hair = Live(actor.hairDynamic);
            var skirt = Live(actor.skirtDynamic);
            var bust = new[] { actor.charInfo.getDynamicBoneBust(ChaInfo.DynamicBoneKind.BreastL),
                               actor.charInfo.getDynamicBoneBust(ChaInfo.DynamicBoneKind.BreastR) };
            var requested = new[] { cmd.bustLeft, cmd.bustRight };
            if (!Saved.TryGetValue(characterId, out var snapshot) || !ReferenceEquals(snapshot.Owner.Target, actor))
            {
                Saved.Remove(characterId);
                snapshot = new Snapshot { Owner = new WeakReference(actor) };
            }
            bool reset = cmd.command == "physics_reset";
            bool set = cmd.command == "physics_set";
            if (!reset && !set && cmd.command != "physics_get")
                throw new CommandException("INVALID_ARGUMENT", "Unknown physics command.");
            bool hairFK = Controlled(actor, Group.Hair), skirtFK = Controlled(actor, Group.Skirt),
                bustFK = Controlled(actor, Group.Breast);
            if (set)
            {
                if (!cmd.hair.HasValue && !cmd.skirt.HasValue && !requested.Any(v => v.HasValue))
                    throw new CommandException("INVALID_ARGUMENT", "Select at least one physics channel.");
                if ((cmd.hair.HasValue && hair.Length == 0) || (cmd.skirt.HasValue && skirt.Length == 0) ||
                    Enumerable.Range(0, 2).Any(i => requested[i].HasValue &&
                        (bust[i] == null || actor.dynamicBust == null || actor.dynamicBust.Length <= i)))
                    throw new CommandException("CAPABILITY_UNAVAILABLE", "A selected dynamics group is missing. Inspect physics_get.");
                if ((cmd.hair == true && hairFK) || (cmd.skirt == true && skirtFK) || (requested.Contains(true) && bustFK))
                    throw new CommandException("CONTROL_CONFLICT", "Disable the corresponding FK group before enabling dynamics.");
                Saved[characterId] = snapshot;
            }
            if (set || reset)
            {
                editing();
                Apply(hair, cmd.hair, hairFK, snapshot, reset);
                Apply(skirt, cmd.skirt, skirtFK, snapshot, reset);
                for (int i = 0; i < bust.Length; i++)
                {
                    var bone = bust[i];
                    if (bone == null) continue;
                    int key = bone.GetInstanceID();
                    if (set && requested[i].HasValue)
                    {
                        if (!snapshot.Enabled.ContainsKey(key))
                        {
                            snapshot.Enabled[key] = bone.enabled;
                            snapshot.Bust[i] = actor.dynamicBust[i];
                        }
                        actor.dynamicBust[i] = requested[i].Value;
                        actor.charInfo.playDynamicBoneBust((ChaInfo.DynamicBoneKind)i, requested[i].Value);
                    }
                    if (reset)
                    {
                        if (snapshot.Enabled.TryGetValue(key, out var previous) && snapshot.Bust[i].HasValue)
                        {
                            actor.dynamicBust[i] = snapshot.Bust[i].Value;
                            actor.charInfo.playDynamicBoneBust((ChaInfo.DynamicBoneKind)i, previous && !bustFK);
                        }
                        bone.ResetParticlesPosition();
                    }
                }
                if (reset) Forget(actor);
            }
            return new { characterId, hair = hair.Select(b => b.enabled).ToArray(),
                skirt = skirt.Select(b => b.enabled).ToArray(), bustLeft = bust[0]?.enabled, bustRight = bust[1]?.enabled,
                actor.dynamicBust, hairFK, skirtFK, bustFK, hasSnapshot = Saved.ContainsKey(characterId) };
        }

        private static void Apply(DynamicBone[] bones, bool? value, bool fk, Snapshot snapshot, bool reset)
        {
            foreach (var bone in bones)
            {
                var key = bone.GetInstanceID();
                if (reset)
                {
                    if (snapshot.Enabled.TryGetValue(key, out var previous)) bone.enabled = previous && !fk;
                    bone.ResetParticlesPosition();
                }
                else if (value.HasValue)
                {
                    if (!snapshot.Enabled.ContainsKey(key)) snapshot.Enabled[key] = bone.enabled;
                    bone.enabled = value.Value;
                }
            }
        }
    }
}
