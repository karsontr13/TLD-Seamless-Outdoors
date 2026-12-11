namespace SeamlessOutdoors
{
    // Game-free wording of the season indicator and its announcement (run by Tests/).
    internal static class SeasonText
    {
        private static readonly string[] TITLES = { "Early winter", "Middle winter", "Late winter", "Deep winter" };
        private static readonly string[] NEWS =
        {
            "The thaw has come. The snow will sink.",
            "The snow begins to pile up.",
            "Deep snow slows you down. Animals grow scarce.",
            "The snow will keep rising. Animals are scarce.",
        };

        internal static string Title(int season) => TITLES[season];

        internal static string Announcement(int season) => NEWS[season];

        // "12 days to deep winter · Snow 74 cm"; days below 1 and centimetres below 0 are left out.
        internal static string Detail(int season, int daysLeft, int snowCentimetres)
        {
            string next = TITLES[(season + 1) % SeasonCalendar.SEASONS].ToLowerInvariant();
            string days = daysLeft < 1 ? "" : $"{daysLeft} {(daysLeft == 1 ? "day" : "days")} to {next}";
            string snow = snowCentimetres < 0 ? "" : $"Snow {snowCentimetres} cm";
            return days.Length > 0 && snow.Length > 0 ? $"{days}  ·  {snow}" : days + snow;
        }
    }
}
