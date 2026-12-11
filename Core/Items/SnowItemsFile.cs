using MelonLoader;
using System;
using System.IO;
using System.Reflection;

namespace SeamlessOutdoors
{
    // The items (snow shovel, snowshoes) travel inside this dll: at start they are put into the Mods folder as the
    // .modcomponent file ModComponent looks for, if that file is missing or is another version.
    internal static class SnowItemsFile
    {
        private const string FILE_NAME = "SeamlessOutdoorsItems.modcomponent";

        public static void Install()
        {
            try
            {
                Assembly assembly = typeof(SnowItemsFile).Assembly;
                using (Stream stream = assembly.GetManifestResourceStream(FILE_NAME))
                {
                    if (stream == null) { MelonLogger.Warning("Items file is not inside the dll."); return; }
                    var wanted = new byte[stream.Length];
                    int read = 0;
                    while (read < wanted.Length) { int got = stream.Read(wanted, read, wanted.Length - read); if (got <= 0) break; read += got; }
                    string target = Path.Combine(Path.GetDirectoryName(assembly.Location), FILE_NAME);
                    if (File.Exists(target) && File.ReadAllBytes(target).AsSpan().SequenceEqual(wanted)) return;
                    File.WriteAllBytes(target, wanted);
                    MelonLogger.Msg($"Items file put into the Mods folder ({wanted.Length / 1024} KB).");
                }
            }
            catch (Exception exception) { MelonLogger.Warning("Items file not put into the Mods folder: " + exception.Message); }
        }
    }
}
