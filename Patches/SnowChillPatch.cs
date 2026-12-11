using HarmonyLib;
using Il2Cpp;
using System;
using UnityEngine;

namespace SeamlessOutdoors
{
    [HarmonyPatch(typeof(Freezing), nameof(Freezing.CalculateBodyTemperature))]
    internal static class SnowChillPatch
    {
        private static void Postfix(ref float __result)
        {
            if (!ModServices.SnowWorld.Active) return;
            Weather weather = GameManager.GetWeatherComponent();
            if (weather != null && !weather.IsIndoorEnvironment()) __result -= SnowHardship.Chill();
        }
    }
}
