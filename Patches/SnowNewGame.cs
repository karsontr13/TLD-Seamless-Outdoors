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
    [HarmonyPatch(typeof(GameManager), nameof(GameManager.LaunchSandbox))]
    internal static class SnowNewGame
    {
        private static void Prefix()
        {
            MelonLogger.Msg("A new sandbox game: it starts with no snow of ours.");
            ModServices.SnowSave.Forget();
            ModServices.SnowSave.NewGame = true;
        }
    }
}
