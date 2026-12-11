using HarmonyLib;
using Il2Cpp;
using System;
using UnityEngine;

namespace SeamlessOutdoors
{
    [HarmonyPatch(typeof(PlayerManager), nameof(PlayerManager.PlayerCanSprint))]
    internal static class SnowshoesNoRunning
    {
        private static void Postfix(ref bool __result)
        {
            if (__result && SnowGear.WearingSnowshoes()) __result = false;
        }
    }
}
