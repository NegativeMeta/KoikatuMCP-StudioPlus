using System;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using KKStudioSocket.Commands;

namespace KKStudioSocket.Integrations
{
    internal static class MoreAccessoriesAdapter
    {
        private static MethodInfo Sync()
        {
            var plugin = Chainloader.PluginInfos.Values.Select(p => p.Instance)
                .FirstOrDefault(p => p != null && p.GetType().FullName == "MoreAccessoriesKOI.MoreAccessories");
            return plugin?.GetType().GetMethod("ArraySync", BindingFlags.Public | BindingFlags.Static,
                null, new[] { typeof(ChaControl) }, null);
        }

        internal static bool Available() => Sync()?.ReturnType == typeof(void);

        internal static void EnsureSlot(ChaControl cha, int slot, Action editing)
        {
            var sync = Sync();
            if (sync?.ReturnType != typeof(void))
                throw new CommandException("CAPABILITY_UNAVAILABLE", "Extra slots require MoreAccessories.ArraySync(ChaControl).");
            var accessory = cha.nowCoordinate.accessory;
            var parts = accessory.parts;
            if (slot < parts.Length && slot < cha.objAccessory.Length && slot < cha.fileStatus.showAccessory.Length) return;
            editing();
            if (slot >= parts.Length)
            {
                var extended = new ChaFileAccessory.PartsInfo[slot + 1];
                Array.Copy(parts, extended, parts.Length);
                for (int i = parts.Length; i < extended.Length; i++)
                    extended[i] = new ChaFileAccessory.PartsInfo();
                accessory.parts = extended;
            }
            sync.Invoke(null, new object[] { cha });
            if (cha.objAccessory.Length <= slot || cha.fileStatus.showAccessory.Length <= slot ||
                cha.infoAccessory.Length <= slot || accessory.parts.Length <= slot)
                throw new CommandException("CAPABILITY_UNAVAILABLE", "MoreAccessories did not synchronize this Studio slot.");
        }
    }
}
