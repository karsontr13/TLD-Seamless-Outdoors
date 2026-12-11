using Il2Cpp;
using UnityEngine;

namespace SeamlessOutdoors
{
    // A round gauge like the game's need icons: a snowflake in a ring of four stages that fills with the winter.
    internal class SeasonBadge
    {
        private const int DEPTH = 90;
        private const int BACK_SIZE = 110, RING_SIZE = 120, FLAKE_SIZE = 54;
        // Part of the whole circle one stage's arc covers, and the degrees left open before it.
        private const float ARC_FILL = 0.228f, ARC_GAP_DEGREES = 4f;
        private static readonly Color BACK = new Color(0f, 0f, 0f, 1f);
        private static readonly Color RING_EMPTY = new Color(0.39f, 0.39f, 0.39f, 0.45f);
        private static readonly Color RING_FULL = new Color(0.98f, 0.98f, 0.98f, 1f);

        private readonly UISprite[] m_Arcs = new UISprite[SeasonCalendar.SEASONS];

        public SeasonBadge(Transform parent, UIAtlas atlas, float x, float y, float scale)
        {
            Transform badge = HudParts.Node("Badge", parent, x, y).transform;
            badge.localScale = new Vector3(scale, scale, 1f);
            HudParts.Sprite(badge, atlas, "icoBack_survival", BACK_SIZE, BACK, DEPTH);
            for (int index = 0; index < SeasonCalendar.SEASONS; index++)
            {
                Arc(badge, atlas, index, RING_EMPTY, DEPTH + 1).fillAmount = ARC_FILL;
                m_Arcs[index] = Arc(badge, atlas, index, RING_FULL, DEPTH + 2);
            }
            HudParts.Sprite(badge, atlas, "ico_snowflake", FLAKE_SIZE, RING_FULL, DEPTH + 3);
        }

        // Stages passed are full, this one as far as it has run, those to come empty.
        public void Show(int season, float progress)
        {
            for (int index = 0; index < SeasonCalendar.SEASONS; index++)
            {
                float share = index < season ? 1f : index > season ? 0f : Mathf.Clamp01(progress);
                m_Arcs[index].fillAmount = ARC_FILL * share;
                m_Arcs[index].enabled = share > 0f;
            }
        }

        // Filled clockwise from the top, a quarter of the circle for each stage.
        private static UISprite Arc(Transform badge, UIAtlas atlas, int stage, Color color, int depth)
        {
            UISprite arc = HudParts.Sprite(badge, atlas, "crosshair_interactive", RING_SIZE, color, depth);
            arc.transform.localEulerAngles = new Vector3(0f, 0f, -360f / SeasonCalendar.SEASONS * stage - ARC_GAP_DEGREES);
            arc.type = UIBasicSprite.Type.Filled;
            arc.fillDirection = UIBasicSprite.FillDirection.Radial360;
            arc.invert = true;
            return arc;
        }
    }
}
