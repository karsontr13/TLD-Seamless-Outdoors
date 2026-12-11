using HarmonyLib;
using Il2Cpp;
using System;
using UnityEngine;

namespace SeamlessOutdoors
{
    // In late and deep winter animals keep out of sight: each spawn region keeps fewer of them about. The game
    // itself puts them away and brings them back, as it does between day and night.
    [HarmonyPatch(typeof(SpawnRegion), nameof(SpawnRegion.CalculateTargetPopulation))]
    internal static class SnowHiding
    {
        private static void Postfix(SpawnRegion __instance, ref int __result)
        {
            if (__result <= 0 || ModServices.SnowSeason.Hardship <= 0f) return;
            // Share hidden: prey half in late winter and most in deep winter; predators half as many.
            float hidden = ModServices.SnowSeason.Hard(0f, SnowSettings.HideLate, SnowSettings.HideDeep) * (__instance.IsPredator() ? 0.5f : 1f);
            // Most regions hold one to three: which way each rounds is its own, the same every time asked.
            Vector3 position = __instance.transform.position;
            double own = Math.Abs(Math.Sin(position.x * 12.9898 + position.z * 78.233) * 43758.5453);
            own -= Math.Floor(own);
            __result = (int)Math.Floor(__result * (1f - hidden) + own);
        }
    }
}
