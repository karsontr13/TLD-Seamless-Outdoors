using System;

namespace SeamlessOutdoors
{
    // Game-free calendar of the four winter stages (run by Tests/).
    internal static class SeasonCalendar
    {
        internal const int SEASONS = 4;
        private const int LATE_WINTER = 2, DEEP_WINTER = 3;

        // Which stage 'day' falls in and how far into it (0..1); 'first' marks the very first early winter.
        internal static void Find(float day, Func<int, float> seasonDays, out int season, out float progress, out bool first)
        {
            float year = 0f;
            for (int index = 0; index < SEASONS; index++) year += seasonDays(index);
            first = day < year;
            float left = Math.Max(0f, day) % year;
            for (season = 0; season < SEASONS - 1 && left >= seasonDays(season); season++) left -= seasonDays(season);
            progress = left / seasonDays(season);
            // The very first early winter has nothing before it.
            first &= season == 0;
        }

        // Whole days until the next stage begins, at least one.
        internal static int DaysLeft(int season, float progress, Func<int, float> seasonDays) =>
            Math.Max(1, (int)Math.Ceiling((1f - progress) * seasonDays(season)));

        // 0: no burden; rises to 1 over late winter and to 2 over deep winter.
        internal static float Hardship(int season, float rampShare) =>
            season == LATE_WINTER ? rampShare : season == DEEP_WINTER ? 1f + rampShare : 0f;
    }
}
