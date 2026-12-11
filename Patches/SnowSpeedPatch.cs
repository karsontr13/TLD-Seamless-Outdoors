using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using System;
using UnityEngine;

namespace SeamlessOutdoors
{
    [HarmonyPatch(typeof(PlayerMovement), nameof(PlayerMovement.GetSnowDepthMovementMultiplier))]
    internal static class SnowSpeedPatch
    {
        // Only late and deep winter slow the going (SnowSeason), the more the deeper the unpacked snow underfoot.
        private static void Postfix(ref float __result)
        {
            // Snowshoes: neither the mod's snow nor the game's own slows.
            if (SnowGear.WearingSnowshoes()) { __result = Math.Max(__result, 1f); return; }
            float depthShare = SnowHardship.Depth();
            if (depthShare > 0f) __result *= 1f + (ModServices.SnowSeason.Hard(1f, SnowSettings.SpeedLate, SnowSettings.SpeedDeep) - 1f) * depthShare;
        }
    }
}
