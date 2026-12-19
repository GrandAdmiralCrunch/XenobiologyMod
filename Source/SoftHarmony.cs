using System;
using System.Reflection;

namespace Xenobiology
{
    /// <summary>
    /// Harmony (000_Harmony) through reflection only, as BDArmoryCompat does: Xenobiology has no compile-time reference
    /// to it, and features that need a patch on the game switch themselves off when it is not installed.
    /// </summary>
    internal static class SoftHarmony
    {
        private static bool sought;
        private static Type tHarmony, tMethod;
        private static MethodInfo patch;

        public static bool Installed
        {
            get
            {
                Find();
                return patch != null;
            }
        }

        private static void Find()
        {
            if (sought) return;
            sought = true;
            Assembly asm = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (a.GetName().Name == "0Harmony") { asm = a; break; }
            }
            if (asm == null) return;
            tHarmony = asm.GetType("HarmonyLib.Harmony", false);
            tMethod = asm.GetType("HarmonyLib.HarmonyMethod", false);
            if (tHarmony == null || tMethod == null) return;
            patch = tHarmony.GetMethod("Patch", new[] { typeof(MethodBase), tMethod, tMethod, tMethod, tMethod });
        }

        /// <summary>A Harmony instance with this id, or null when Harmony is not installed.</summary>
        public static object Create(string id)
        {
            return Installed ? Activator.CreateInstance(tHarmony, id) : null;
        }

        /// <summary>harmony.Patch(target, prefix, postfix, transpiler, finalizer); any of the four may be null. Throws what Harmony throws.</summary>
        public static void Patch(object harmony, MethodBase target, MethodInfo prefix, MethodInfo postfix, MethodInfo transpiler, MethodInfo finalizer)
        {
            if (harmony == null) throw new InvalidOperationException("Harmony is not installed");
            if (target == null) throw new ArgumentNullException("target");
            try
            {
                patch.Invoke(harmony, new object[] { target, Wrap(prefix), Wrap(postfix), Wrap(transpiler), Wrap(finalizer) });
            }
            catch (TargetInvocationException e)
            {
                throw e.InnerException ?? e;
            }
        }

        private static object Wrap(MethodInfo m)
        {
            return m == null ? null : Activator.CreateInstance(tMethod, m);
        }
    }
}
