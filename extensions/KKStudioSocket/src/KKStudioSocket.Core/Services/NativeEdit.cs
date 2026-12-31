using System;
using System.Collections.Generic;
using System.Reflection;
using Studio;

namespace KKStudioSocket.Services
{
    // Push only after a successful direct edit. Undo and redo run from Studio's own UI too.
    internal sealed class NativeEdit : Studio.ICommand
    {
        private readonly int id;
        private readonly WeakReference original;
        private readonly Action<ObjectCtrlInfo> before, after;
        private readonly Studio.ICommand creation;
        private readonly FieldInfo node;

        internal NativeEdit(ObjectCtrlInfo owner, Action<ObjectCtrlInfo> before, Action<ObjectCtrlInfo> after)
        {
            id = owner.objectInfo.dicKey;
            original = new WeakReference(owner);
            this.before = before;
            this.after = after;
            // Redo of AddItemCommand/AddLightCommand creates a fresh controller with the same ID.
            // Match the actual tree node held by that command. Never trust an ID match alone.
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            if (!(owner is OCIItem) && !(owner is OCILight)) return;
            var manager = UndoRedoManager.Instance;
            var stack = typeof(UndoRedoManager).GetField("undo", flags)?.GetValue(manager) as Stack<Studio.ICommand>;
            if (stack == null || owner.treeNodeObject == null) return;
            foreach (var entry in stack)
            {
                var type = entry.GetType();
                if (type.FullName != "Studio.AddObjectCommand+AddItemCommand" &&
                    type.FullName != "Studio.AddObjectCommand+AddLightCommand") continue;
                var field = type.GetField("tno", flags);
                if (!ReferenceEquals(field?.GetValue(entry), owner.treeNodeObject)) continue;
                creation = entry;
                node = field;
                break;
            }
        }

        private void Apply(Action<ObjectCtrlInfo> edit)
        {
            if (!Studio.Studio.Instance.dicObjectCtrl.TryGetValue(id, out var current)) return;
            if (ReferenceEquals(current, original.Target) || (creation != null && current.treeNodeObject != null &&
                ReferenceEquals(node.GetValue(creation), current.treeNodeObject))) edit(current);
        }

        public void Do() => Apply(after);
        public void Redo() => Apply(after);
        public void Undo() => Apply(before);
    }
}
