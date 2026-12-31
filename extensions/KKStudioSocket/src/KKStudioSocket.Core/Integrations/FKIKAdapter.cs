using System;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using KKStudioSocket.Commands;
using Studio;

namespace KKStudioSocket.Integrations
{
    internal static class FKIKAdapter
    {
        private static MethodInfo Method()
        {
            var plugin = Chainloader.PluginInfos.Values.FirstOrDefault(p =>
                p.Instance != null && p.Instance.GetType().FullName == "KK_Plugins.FKIK");
            return plugin?.Instance.GetType().GetMethod("EnableFKIK", BindingFlags.Public | BindingFlags.Static,
                null, new[] { typeof(OCIChar) }, null);
        }

        internal static bool Available() => Method() != null;

        internal static void Enable(OCIChar actor)
        {
            var method = Method();
            if (method == null) throw new CommandException("CAPABILITY_UNAVAILABLE", "KK_FKIK.EnableFKIK is unavailable.");
            method.Invoke(null, new object[] { actor });
        }
    }
}
