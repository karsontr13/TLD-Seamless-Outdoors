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
    [HarmonyPatch(typeof(SaveGameSystem), nameof(SaveGameSystem.OnSaveCompleted))]
    internal static class SnowWriteOnSave
    {
        private static void Postfix(string name)
        {
            // The game saves other files too (profile_survival, as on the way to the main menu): taken for the
            // game's save, the snow kept trails walked since the last real one.
            if (name != SaveGameSystem.m_CurrentSaveName) return;
            try { ModServices.SnowSave.Write(name); }
            catch (Exception exception) { MelonLogger.Warning("Snow file not written: " + exception.Message); }
        }
    }
}
