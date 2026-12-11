using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using System;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Builds the snow in one long frame just before the loading screen closes,
    // so the world is never seen being built.
    [HarmonyPatch(typeof(Panel_Loading), nameof(Panel_Loading.Enable))]
    internal static class SnowBehindLoading
    {
        private static void Prefix(Panel_Loading __instance, bool __0)
        {
            try
            {
                if (__0) { ModServices.SnowSave.Trusted = false; return; }
                if (!__instance.IsEnabled() || GameManager.IsMainMenuActive() || !ModServices.SnowWorld.Snowy(GameManager.m_ActiveScene)) return;
                ModServices.SnowClock.TickNow();
                // The player already stands where the save has them; only the clock is not back yet.
                ModServices.SnowSave.Trusted = true;
                ModServices.SnowWorld.Prime();
            }
            catch (Exception exception) { MelonLogger.Warning("Snow not built behind the loading screen: " + exception); }
        }
    }
}
