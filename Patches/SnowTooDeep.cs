using HarmonyLib;
using Il2Cpp;
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SeamlessOutdoors
{
    [HarmonyPatch(typeof(PlayerManager), nameof(PlayerManager.CanPlaceCurrentPlaceable))]
    internal static class SnowTooDeep
    {
        private static void Postfix(PlayerManager __instance, ref bool __result)
        {
            if (!SnowItems.TooDeepToPlace(__instance)) return;
            __result = false;
            ModServices.SnowItems.TellTooDeep();
        }
    }
}
