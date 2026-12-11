using Il2Cpp;
using UnityEngine;

namespace SeamlessOutdoors
{
    // The season beside the day clock: shown with it (the status key), or all the time if set so.
    internal class SeasonIndicator
    {
        private const int OFF = 0, ALWAYS = 2;
        private const float LEAST_OPACITY = 0.01f;
        // From the clock's centre to the badge, and from the badge to the text.
        private const float BADGE_X = -92f, BADGE_Y = 14f, TEXT_X = -26f, TITLE_Y = 8f, DETAIL_Y = -10f;
        private const float BADGE_SCALE = 0.6f, DETAIL_OPACITY = 0.75f;
        private const int TITLE_SIZE = 15, DETAIL_SIZE = 12, TEXT_DEPTH = 95;

        private GameObject m_Root;
        private UIWidget m_Fade;
        private SeasonBadge m_Badge;
        private UILabel m_Title, m_Detail;
        private int m_Season, m_DaysLeft, m_Centimetres, m_Percent;

        public void LateUpdate()
        {
            int mode = SnowSettings.Indicator;
            if (mode == OFF || !ModServices.SnowClock.Running || !ModServices.GameHud.Ready()) { Hide(); return; }
            float opacity = ModServices.GameHud.ClockOpacity();
            bool withClock = opacity > LEAST_OPACITY;
            bool alone = !withClock && mode == ALWAYS && ModServices.GameHud.Shown && !InterfaceManager.IsOverlayActiveImmediate();
            if (!withClock && !alone) { Hide(); return; }

            if (m_Root == null) Build();
            if (!m_Root.activeSelf) m_Root.SetActive(true);
            m_Root.transform.localPosition = ModServices.GameHud.ClockPlace + new Vector3(BADGE_X, BADGE_Y, 0f);
            // Fades with the clock's own icons.
            m_Fade.alpha = withClock ? opacity : 1f;
            if (m_Detail.gameObject.activeSelf != withClock) m_Detail.gameObject.SetActive(withClock);
            Refresh(withClock);
        }

        private void Hide()
        {
            if (m_Root != null && m_Root.activeSelf) m_Root.SetActive(false);
        }

        private void Build()
        {
            m_Root = HudParts.Node("SeasonIndicator", ModServices.GameHud.ClockLayer, 0f, 0f);
            m_Fade = m_Root.AddComponent<UIWidget>();
            m_Badge = new SeasonBadge(m_Root.transform, ModServices.GameHud.Atlas, 0f, 0f, BADGE_SCALE);
            Object font = ModServices.GameHud.Font;
            m_Title = HudParts.Label(m_Root.transform, font, TITLE_SIZE, UIWidget.Pivot.Right, TEXT_X, TITLE_Y, 1f, TEXT_DEPTH);
            m_Detail = HudParts.Label(m_Root.transform, font, DETAIL_SIZE, UIWidget.Pivot.Right, TEXT_X, DETAIL_Y, DETAIL_OPACITY, TEXT_DEPTH);
            m_Season = -1;
        }

        // Texts and ring are redone only when what they say changes.
        private void Refresh(bool detailed)
        {
            SnowSeason season = ModServices.SnowSeason;
            int now = season.Now;
            int percent = (int)(season.Progress * 100f);
            int centimetres = !detailed || !ModServices.SnowWorld.Active ? -1
                : Mathf.RoundToInt(Mathf.Max(0f, Mathf.Min(ModServices.SnowClock.Level, ModServices.SnowRegionDepth.Max)) * 100f);
            bool newSeason = now != m_Season;
            if (newSeason) m_Title.text = SeasonText.Title(now).ToUpperInvariant();
            if (newSeason || percent != m_Percent) m_Badge.Show(now, season.Progress);
            if (newSeason || (detailed && (season.DaysLeft != m_DaysLeft || centimetres != m_Centimetres)))
            {
                m_DaysLeft = season.DaysLeft;
                m_Centimetres = centimetres;
                m_Detail.text = SeasonText.Detail(now, m_DaysLeft, centimetres);
            }
            m_Season = now;
            m_Percent = percent;
        }
    }
}
