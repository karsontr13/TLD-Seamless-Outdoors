using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SeamlessOutdoors
{
    [HarmonyPatch(typeof(SaveGameSystem), nameof(SaveGameSystem.DeleteSaveFiles))]
    internal static class SnowSaveDeleted
    {
        private static void Postfix(string name) => SnowSave.Remove(name, "the game deleted that save");
    }
}
