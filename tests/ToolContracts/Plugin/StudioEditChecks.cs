// Minimal native contracts for the real snapshot and undo code. No Unity or game DLLs.
using System;
using System.Collections.Generic;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Studio;

namespace Studio
{
    internal class ObjectCtrlInfo
    {
        internal ObjectCtrlInfo objectInfo => this;
        internal int dicKey = 7;
        internal object treeNodeObject = new object();
    }

    internal class OCIItem : ObjectCtrlInfo { }
    internal class OCILight : ObjectCtrlInfo { }
    internal interface ICommand { void Do(); void Undo(); void Redo(); }
    internal class UndoRedoManager
    {
        internal static UndoRedoManager Instance { get; } = new UndoRedoManager();
        private readonly Stack<ICommand> undo = new Stack<ICommand>();
        internal void Push(ICommand entry) => undo.Push(entry);
    }

    internal class AddObjectCommand
    {
        internal class AddItemCommand : ICommand
        {
            private object tno;
            public void Do()
            {
                var item = new OCIItem();
                tno = item.treeNodeObject;
                Studio.Instance.dicObjectCtrl[7] = item;
            }
            public void Undo() { tno = null; Studio.Instance.dicObjectCtrl.Remove(7); }
            public void Redo() => Do();
        }
    }

    internal class DynamicBone
    {
        private static int next;
        private readonly int id = ++next;
        internal int GetInstanceID() => id;
        internal bool enabled = true;
        internal int resets;
        internal void ResetParticlesPosition() => resets++;
    }

    internal class OIBoneInfo { internal enum BoneGroup { Hair, Breast, Skirt } }
    internal class FKCtrl
    {
        internal static readonly OIBoneInfo.BoneGroup[] parts = Enum.GetValues<OIBoneInfo.BoneGroup>();
    }

    internal class ChaInfo { internal enum DynamicBoneKind { BreastL, BreastR } }
    internal partial class OCIChar
    {
        internal OCIChar oiCharInfo => this;
        internal bool enableFK;
        internal bool[] activeFK = new bool[3];
        internal bool[] dynamicBust = { true, true };
        internal DynamicBone[] hairDynamic = { new DynamicBone(), new DynamicBone { enabled = false } };
        internal DynamicBone[] skirtDynamic = { new DynamicBone() };
        internal DynamicBone[] bust = { new DynamicBone(), new DynamicBone() };
        internal DynamicBone getDynamicBoneBust(ChaInfo.DynamicBoneKind side) => bust[(int)side];
        internal void playDynamicBoneBust(ChaInfo.DynamicBoneKind side, bool value) => bust[(int)side].enabled = value;
    }
}

internal static class StudioEditChecks
{
    internal static void Check()
    {
        var objects = Studio.Studio.Instance.dicObjectCtrl;
        var create = new AddObjectCommand.AddItemCommand();
        create.Do();
        UndoRedoManager.Instance.Push(create);
        var old = objects[7];
        ObjectCtrlInfo edited = null;
        var entry = new NativeEdit(old, _ => edited = null, current => edited = current);
        entry.Do();
        if (edited != old) throw new Exception("Original edit missed its target.");
        entry.Undo();
        create.Undo();
        objects[7] = new OCIItem();
        entry.Redo();
        if (edited != null) throw new Exception("Reused ID received an unrelated edit.");
        create.Redo();
        entry.Redo();
        if (edited != objects[7] || edited == old) throw new Exception("Redo missed the recreated item.");
        objects.Clear();

        var actor = new OCIChar();
        void Run(PhysicsCommand cmd) => CharacterPhysicsService.Execute(actor, cmd, () => { });
        Run(new PhysicsCommand { command = "physics_set", hair = false, bustRight = false });
        if (actor.hairDynamic[0].enabled || actor.bust[1].enabled || !actor.bust[0].enabled ||
            actor.dynamicBust[1] || !actor.skirtDynamic[0].enabled) throw new Exception("Wrong dynamics channels.");
        Run(new PhysicsCommand { command = "physics_set", hair = true });
        Run(new PhysicsCommand { command = "physics_reset" });
        if (!actor.hairDynamic[0].enabled || actor.hairDynamic[1].enabled || !actor.bust[1].enabled ||
            !actor.dynamicBust[1] || actor.skirtDynamic[0].resets != 1) throw new Exception("Snapshot reset failed.");
        actor.enableFK = actor.activeFK[0] = true;
        try { Run(new PhysicsCommand { command = "physics_set", hair = true, skirt = false }); }
        catch (CommandException ex) when (ex.Code == "CONTROL_CONFLICT" && actor.skirtDynamic[0].enabled)
        {
            Console.WriteLine("Native edit identity, recreated items, mixed physics states, reset and FK preflight passed.");
            return;
        }
        throw new Exception("FK conflict was not rejected before mutation.");
    }
}
