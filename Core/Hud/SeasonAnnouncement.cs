using Il2Cpp;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Names the new season in the upper middle of the screen for a few seconds when it turns.
    internal class SeasonAnnouncement
    {
        private const int OFF = 0;
        private const float SECONDS = 7f, FADE_IN_SECONDS = 0.8f, FADE_OUT_SECONDS = 1.5f;
        private const float CENTRE_Y = 190f, TITLE_Y = -4f, LINE_Y = -36f, BADGE_Y = 42f;
        private const float BADGE_SCALE = 0.7f, LINE_OPACITY = 0.8f;
        private const int TITLE_SIZE = 30, LINE_SIZE = 16, TEXT_DEPTH = 95;

        private GameObject m_Root;
        private UIWidget m_Fade;
        private SeasonBadge m_Badge;
        private UILabel m_Title, m_Line;
        private int m_Known = -1;
        private float m_Left;

        public void LateUpdate()
        {
            if (GameManager.IsMainMenuActive()) { m_Known = -1; m_Left = 0f; Hide(); return; }
            // The first season read from a save is not news.
            if (!ModServices.SnowClock.Running) { Hide(); return; }
            int season = ModServices.SnowSeason.Now;
            if (season != m_Known)
            {
                if (m_Known >= 0 && SnowSettings.Indicator != OFF) m_Left = SECONDS;
                m_Known = season;
                if (m_Root != null) Write(season);
            }
            // Waits behind menus and loading screens.
            if (m_Left <= 0f || InterfaceManager.IsOverlayActiveImmediate() || !ModServices.GameHud.Ready()) { Hide(); return; }

            if (m_Root == null) { Build(); Write(season); }
            if (!m_Root.activeSelf) m_Root.SetActive(true);
            m_Left -= Time.deltaTime;
            m_Fade.alpha = Mathf.Clamp01(Mathf.Min((SECONDS - m_Left) / FADE_IN_SECONDS, m_Left / FADE_OUT_SECONDS));
        }

        private void Hide()
        {
            if (m_Root != null && m_Root.activeSelf) m_Root.SetActive(false);
        }

        private void Build()
        {
            m_Root = HudParts.Node("SeasonAnnouncement", ModServices.GameHud.Layer, 0f, CENTRE_Y);
            m_Fade = m_Root.AddComponent<UIWidget>();
            m_Badge = new SeasonBadge(m_Root.transform, ModServices.GameHud.Atlas, 0f, BADGE_Y, BADGE_SCALE);
            Object font = ModServices.GameHud.Font;
            m_Title = HudParts.Label(m_Root.transform, font, TITLE_SIZE, UIWidget.Pivot.Center, 0f, TITLE_Y, 1f, TEXT_DEPTH);
            m_Line = HudParts.Label(m_Root.transform, font, LINE_SIZE, UIWidget.Pivot.Center, 0f, LINE_Y, LINE_OPACITY, TEXT_DEPTH);
        }

        private void Write(int season)
        {
            m_Title.text = SeasonText.Title(season).ToUpperInvariant();
            m_Line.text = SeasonText.Announcement(season);
            m_Badge.Show(season, ModServices.SnowSeason.Progress);
        }
    }
}
