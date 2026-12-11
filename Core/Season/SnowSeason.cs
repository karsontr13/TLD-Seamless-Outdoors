using MelonLoader;
using System;

namespace SeamlessOutdoors
{
    // Four repeating winter stages set each region's depth share and the hardship (late and deep only).
    // Counted from played hours kept in the snow file, so it is known behind the loading screen.
    internal class SnowSeason
    {
        private static readonly string[] NAMES = { "early winter", "middle winter", "late winter", "deep winter" };
        // A season's share (and its hardship) comes on over this much of it, then holds.
        private const float RAMP = 0.5f;

        private readonly Func<int, float> m_SeasonDays = SnowSettings.SeasonDays;
        public float Hours;
        private float m_Share = 0.08f, m_Hardship;
        private int m_Season = -1;
        private float m_Progress;
        private int m_DaysLeft;

        // Share of each region's depth the snow may reach now.
        public float Share => m_Share;
        // 0 early, 1 middle, 2 late, 3 deep winter.
        public int Now => m_Season;
        // 0: snow is no burden (early and middle winter); 1: late winter; 2: deep winter.
        public float Hardship => m_Hardship;

        // How far into the stage (0..1).
        public float Progress => m_Progress;
        // Days to the next stage; 0 while a stage is forced from the menu.
        public int DaysLeft => m_DaysLeft;

        // Back at the main menu: no season is known until a game is read.
        public void Forget() => m_Season = -1;

        public void Set(float hoursPlayed)
        {
            Hours = hoursPlayed;
            Update();
        }

        public void Update()
        {
            int season;
            float progress;
            bool first;
            if (SnowSettings.SeasonForced >= 0)
            {
                // Previewed from the menu: the season in full.
                season = SnowSettings.SeasonForced; progress = 1f; first = false;
            }
            else SeasonCalendar.Find(Hours / 24f, m_SeasonDays, out season, out progress, out first);

            m_Progress = progress;
            m_DaysLeft = SnowSettings.SeasonForced >= 0 ? 0 : SeasonCalendar.DaysLeft(season, progress, m_SeasonDays);
            float rampShare = Math.Min(1f, progress / RAMP);
            // Share of each region's depth the snow may reach, as set in the menu.
            float full = SnowSettings.SeasonShare(season);
            float before = first ? full : SnowSettings.SeasonShare((season + 3) % 4);
            m_Share = before + (full - before) * rampShare;
            m_Hardship = SeasonCalendar.Hardship(season, rampShare);
            if (season != m_Season)
            {
                m_Season = season;
                MelonLogger.Msg($"Season: {NAMES[season]} (day {Hours / 24f:F0}).");
            }
        }

        // The value for the hardship now: none, late winter's and deep winter's, eased between.
        public float Hard(float none, float late, float deep) =>
            m_Hardship <= 1f ? none + (late - none) * m_Hardship : late + (deep - late) * (m_Hardship - 1f);
    }
}
