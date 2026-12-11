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
    // Snow on the ground since the save began: builds while it snows (per game hour 0.5, 1 or 2) and melts in sun.
    // Hours and Melt only grow; Level is what lies there now.
    internal class SnowClock
    {
        public float Hours;
        // Of the region the player is in.
        public float Level => ModServices.SnowState.Current != null ? ModServices.SnowState.Current.Level : 0f;
        public float Melt => ModServices.SnowState.Current != null ? ModServices.SnowState.Current.Melt : 0f;
        private float m_LastHour = -1f, m_Weight, m_MeltRate, m_TickAt, m_OutdoorTemperature = -10f;
        private const float MAX_STEP_HOURS = 6f;

        // Without waiting for the next second: the snow saved is wanted before the loading screen goes.
        public void TickNow() { m_TickAt = 0f; Tick(); }

        private const float LEAST_PLAYED_HOURS = 0.05f;
        // True once the game's own clock has been read, so the season is the save's.
        public bool Running => m_LastHour >= 0f;

        public void Tick()
        {
            // Snow state is dropped only at the main menu. The game restores its save at every door and region change,
            // and reading the file then would undo recent snow and trails.
            if (GameManager.IsMainMenuActive())
            {
                m_LastHour = -1f;
                if (ModServices.SnowSave.Loaded) { ModServices.SnowSave.Forget(); ModServices.SnowSeason.Forget(); MelonLogger.Msg("At the main menu: the snow in memory is let go."); }
                return;
            }
            float real = UnityEngine.Time.realtimeSinceStartup;
            if (real < m_TickAt) return;
            m_TickAt = real + 1f;

            ModServices.SnowSave.EnsureLoaded();
            if (!ModServices.SnowSave.Ready) { m_LastHour = -1f; return; }
            TimeOfDay timeOfDay = GameManager.GetTimeOfDayComponent();
            Weather weather = GameManager.GetWeatherComponent();
            if (timeOfDay == null || weather == null) return;

            float now = timeOfDay.GetHoursPlayedNotPaused();
            // Until the save's clock is back nothing is counted, avoiding a jump of snowfall.
            // The season is then the one stored in the snow file.
            if (now < LEAST_PLAYED_HOURS) { m_LastHour = -1f; ModServices.SnowSeason.Update(); return; }
            ModServices.SnowSeason.Set(now);
            float last = m_LastHour;
            m_LastHour = now;
            float passed = now - last;
            // A longer jump is a load, not hours spent in this weather.
            if (last >= 0f && passed > 0f && passed <= MAX_STEP_HOURS) Advance(passed * m_Weight, passed * m_MeltRate);

            WeatherStage stage = weather.GetWeatherStage();
            m_Weight = stage == WeatherStage.Blizzard ? 2f : stage == WeatherStage.HeavySnow ? 1f : stage == WeatherStage.LightSnow ? 0.5f : 0f;
            // The air outside, without fires; indoors the last reading outside stands.
            if (!weather.IsIndoorEnvironment()) m_OutdoorTemperature = weather.m_CurrentTemperatureWithoutHeatSources;
            // Melting: whenever the sun is in the sky (clear or partly cloudy, by day), frost or not; faster the
            // warmer it is (half speed at -2.5 C and colder, triple at 10 C and over).
            bool sun = (stage == WeatherStage.Clear || stage == WeatherStage.PartlyCloudy) && timeOfDay.IsDay();
            m_MeltRate = sun ? SeamlessOutdoorsMod.MeltPerSunHour.Value * Math.Max(0.5f, Math.Min(3f, 1f + m_OutdoorTemperature / 5f)) : 0f;
        }

        // Every region at once, those not visited too: the weather where the player is stands for all of them.
        private void Advance(float snowHours, float melt)
        {
            Hours += snowHours;
            foreach (string scene in ModServices.SnowRegionDepth.Scenes) ModServices.SnowSave.RegionOf(scene);
            foreach (var pair in ModServices.SnowSave.Regions)
            {
                RegionState region = pair.Value;
                // A milder season holds less (deep winter turning early again): what is over it melts.
                Take(region, region.Level - ModServices.SnowRegionDepth.MaxOf(pair.Key));
                region.Level = Math.Min(region.Level + snowHours * SeamlessOutdoorsMod.DepthPerSnowHour.Value, Math.Max(region.Level, ModServices.SnowRegionDepth.MaxOf(pair.Key)));
                Take(region, melt * ModServices.SnowRegionDepth.MeltOf(pair.Key));
            }
        }

        private const float BARE_LEVEL = 0.0005f;
        private static void Take(RegionState region, float melt)
        {
            if (melt <= 0f || region.Level <= 0f) return;
            melt = Math.Min(melt, region.Level);
            region.Level -= melt; region.Melt += melt;
            // All gone: the ground is as the game made it again, trails and dug pits with it.
            if (region.Level <= BARE_LEVEL) { region.Level = 0f; SnowSave.MeltedAway(region); }
        }

        public void AddDebugHours(float hours) => Advance(hours, 0f);
        public static void AddDebugMelt(float metres) { if (ModServices.SnowState.Current != null) Take(ModServices.SnowState.Current, metres); }
        public void Reset() { Hours = 0f; m_LastHour = -1f; m_Weight = 0f; m_MeltRate = 0f; }
    }
}
