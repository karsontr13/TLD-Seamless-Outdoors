using System.Collections.Generic;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Draws the terrain finer while snow lies on it: coarse far terrain rises through the snow as blue patches.
    internal class TerrainDetail
    {
        // The most screen pixels the drawn terrain may stray from its true shape under snow.
        private const float SNOWY_PIXEL_ERROR = 8f;
        // Thinner snow than this is wholly under the ground, so the game's own detail does.
        private const float NEEDED_FROM = 0.04f;
        private const float CHECK_SECONDS = 1f;

        // The game's own value of each terrain that was made finer.
        private readonly Dictionary<Terrain, float> m_Own = new Dictionary<Terrain, float>();
        private float m_CheckAt;

        public void Update()
        {
            if (Time.realtimeSinceStartup < m_CheckAt) return;
            m_CheckAt = Time.realtimeSinceStartup + CHECK_SECONDS;
            if (ModServices.SnowWorld.Active && ModServices.SnowClock.Level >= NEEDED_FROM) Refine();
            else Restore();
        }

        private void Refine()
        {
            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                float current = terrain.heightmapPixelError;
                if (current <= SNOWY_PIXEL_ERROR) continue;
                m_Own[terrain] = current;
                terrain.heightmapPixelError = SNOWY_PIXEL_ERROR;
            }
        }

        private void Restore()
        {
            if (m_Own.Count == 0) return;
            foreach (KeyValuePair<Terrain, float> pair in m_Own)
                if (pair.Key != null) pair.Key.heightmapPixelError = pair.Value;
            m_Own.Clear();
        }
    }
}
