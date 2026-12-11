using Il2Cpp;
using UnityEngine;

namespace SeamlessOutdoors
{
    // The game's day clock, the HUD layer the mod draws on, and the font and atlas it draws with.
    internal class GameHud
    {
        // Where the clock sits on the HUD, until it has been seen once.
        private const float CLOCK_X = 524f, CLOCK_Y = 288f;

        private TimeWidget m_Clock;
        private UIPanel m_ClockPanel;
        private Transform m_ClockParent;
        private Transform m_Layer, m_ClockLayer;
        private Vector3 m_ClockPlace = new Vector3(CLOCK_X, CLOCK_Y, 0f);

        // The part of the HUD that goes with the game's "HUD off" setting.
        public Transform Layer => m_Layer;
        // Stays with HUD off, as the day clock does; the clock's own panel is see-through while it is away.
        public Transform ClockLayer => m_ClockLayer;
        public bool Shown => m_Layer.gameObject.activeInHierarchy;
        public UIAtlas Atlas => m_Clock.m_SunSprite.atlas;
        public Object Font { get; private set; }

        // The clock's place in the layer's own coordinates, as last shown.
        public Vector3 ClockPlace
        {
            get
            {
                if (m_Clock.gameObject.activeInHierarchy) m_ClockPlace = m_ClockLayer.InverseTransformPoint(m_Clock.transform.position);
                return m_ClockPlace;
            }
        }

        // How visible the clock's icons are now. The game moves the clock between panels, so its panel is followed.
        public float ClockOpacity()
        {
            if (!m_Clock.gameObject.activeInHierarchy) return 0f;
            if (m_Clock.transform.parent != m_ClockParent)
            {
                m_ClockParent = m_Clock.transform.parent;
                m_ClockPanel = m_Clock.GetComponentInParent<UIPanel>();
            }
            float panel = m_ClockPanel != null ? m_ClockPanel.alpha : 1f;
            return panel * Mathf.Max(m_Clock.m_SunSprite.color.a, m_Clock.m_MoonSprite.color.a);
        }

        // False until the game has built its clock and HUD. Asked every frame, so the first showing is not missed.
        public bool Ready()
        {
            if (m_Clock != null && m_Layer != null && m_ClockLayer != null) return true;
            GameObject widget = InterfaceManager.m_TimeWidget;
            Panel_HUD hud;
            if (widget == null || !InterfaceManager.TryGetPanel(out hud)) return false;
            m_Clock = widget.GetComponentInChildren<TimeWidget>(true);
            if (m_Clock == null) return false;
            m_ClockParent = null;
            Font = hud.m_Label_Message.ambigiousFont;
            Transform optional = hud.transform.Find("NonEssentialHud");
            m_Layer = optional != null ? optional : hud.transform;
            m_ClockLayer = hud.m_EssentialHud != null ? hud.m_EssentialHud.transform : m_Layer;
            return true;
        }
    }
}
