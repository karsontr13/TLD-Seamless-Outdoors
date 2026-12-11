using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace SeamlessOutdoors
{
    // In late and deep winter it snows far more often: when the game picks the next weather, it is a snowy one
    // 75 times in 100 (late) or 85 (deep), and else one without snow. Early and middle winter are the game's own.
    [HarmonyPatch(typeof(WeatherTransition), nameof(WeatherTransition.ChooseNextWeatherSet))]
    internal static class SnowWeather
    {
        // How the snowy share, and the rest, is split between the kinds of weather.
        private static readonly (WeatherStage Stage, float Weight)[] LATE_SNOW =
            { (WeatherStage.LightSnow, 55f), (WeatherStage.HeavySnow, 33f), (WeatherStage.Blizzard, 12f) };
        private static readonly (WeatherStage Stage, float Weight)[] DEEP_SNOW =
            { (WeatherStage.LightSnow, 45f), (WeatherStage.HeavySnow, 37f), (WeatherStage.Blizzard, 18f) };
        private static readonly (WeatherStage Stage, float Weight)[] DRY =
            { (WeatherStage.Clear, 30f), (WeatherStage.PartlyCloudy, 30f), (WeatherStage.Cloudy, 20f), (WeatherStage.LightFog, 12f), (WeatherStage.DenseFog, 8f) };

        // True lets the game choose. Weather it forces (clear, aurora, weights of its own) is left to it.
        private static bool Prefix(WeatherTransition __instance, WeatherTransitionWeights __0, bool __1, bool __2)
        {
            int season = ModServices.SnowSeason.Now;
            if (season < 2 || __0 != null || __1 || __2 || !ModServices.SnowSave.Ready) return true;
            Weather weather = GameManager.GetWeatherComponent();
            if (weather == null) return true;
            float chance = SnowSettings.SnowyChance(season == 3);
            if (chance <= 0f) return true;
            bool snow = Random.value < chance;
            var kinds = !snow ? DRY : season == 2 ? LATE_SNOW : DEEP_SNOW;
            float total = 0f;
            foreach (var kind in kinds) total += kind.Weight;
            float roll = Random.value * total;
            WeatherStage stage = kinds[0].Stage;
            foreach (var kind in kinds)
            {
                stage = kind.Stage;
                if ((roll -= kind.Weight) <= 0f) break;
            }
            if (stage == WeatherStage.Blizzard && WeatherTransition.m_SuppressBlizzards) stage = WeatherStage.HeavySnow;
            // A region without weather of this kind keeps the game's own choosing.
            if (weather.ChooseWeatherSetOfType(stage) == null) return true;
            __instance.ActivateWeatherSet(stage);
            MelonLogger.Msg($"Winter weather: {stage} next.");
            return false;
        }
    }
}
