using MelonLoader;
using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;

namespace SeamlessOutdoors
{
    // Compiles every method of the mod ahead on its own thread while at the menu,
    // so first-run compilation does not stall the frames after loading.
    internal static class SnowJit
    {
        public static void Start()
        {
            var worker = new Thread(Run) { IsBackground = true, Name = "SeamlessOutdoors jit", Priority = ThreadPriority.BelowNormal };
            worker.Start();
        }

        private static void Run()
        {
            var watch = Stopwatch.StartNew();
            int prepared = 0, skipped = 0;
            Type[] types;
            try { types = typeof(SnowJit).Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException exception) { types = Array.FindAll(exception.Types, type => type != null); }
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            foreach (Type type in types)
            {
                if (type.ContainsGenericParameters) continue;
                MethodBase[] methods;
                try
                {
                    var found = new System.Collections.Generic.List<MethodBase>();
                    found.AddRange(type.GetMethods(all));
                    found.AddRange(type.GetConstructors(all));
                    methods = found.ToArray();
                }
                catch (Exception) { continue; }
                foreach (MethodBase method in methods)
                {
                    if (method.IsAbstract || method.ContainsGenericParameters || (method is MethodInfo methodInfo && methodInfo.IsGenericMethodDefinition)) continue;
                    try { RuntimeHelpers.PrepareMethod(method.MethodHandle); prepared++; }
                    catch (Exception) { skipped++; }
                }
            }
            MelonLogger.Msg($"[jit] {prepared} methods compiled ahead in {watch.ElapsedMilliseconds} ms ({skipped} skipped).");
        }
    }
}
