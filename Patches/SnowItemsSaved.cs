using HarmonyLib;
using Il2Cpp;
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SeamlessOutdoors
{
    [HarmonyPatch(typeof(GearManager), nameof(GearManager.Serialize))]
    internal static class SnowItemsSaved
    {
        private static void Prefix()
        {
            MelonLoader.MelonLogger.Msg($"Game saving items: {ModServices.SnowItems.Lifted} lowered to where they lie without snow.");
            ModServices.SnowItems.Lower();
        }
        private static void Postfix() => ModServices.SnowItems.Raise();
    }
}
