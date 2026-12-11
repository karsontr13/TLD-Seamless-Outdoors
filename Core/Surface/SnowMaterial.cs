using Il2Cpp;
using MelonLoader;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SeamlessOutdoors
{
    internal class SnowMaterial
    {
        private Material m_Material;
        private readonly Dictionary<string, Material> m_ByTexture = new Dictionary<string, Material>();
        private TerrainSnow? m_RegionLook;
        private bool m_Searched;

        // One snow look for every region: the plain ground snow layer.
        // Regions' own first terrain layers can be ice or tiled blotches.
        private const string TEXTURE = "TRN_Snow_Ground_B_Noise";
        private const float TILE_METRES = 15f;

        public void ForgetRegion() { m_RegionLook = null; m_Searched = false; }

        // The stand-in look (the texture not loaded yet) is never kept.
        public TerrainSnow ForRegion(Vector3 position)
        {
            if (m_RegionLook != null) return m_RegionLook.Value;
            var look = new TerrainSnow { Material = Get(), OriginX = 0f, OriginZ = 0f, TileX = TILE_METRES, TileZ = TILE_METRES };
            try
            {
                Material material;
                if (!m_ByTexture.TryGetValue(TEXTURE, out material) || material == null)
                {
                    Texture2D texture = Find();
                    if (texture == null) return look;
                    material = new Material(Get()) { name = "SeamlessOutdoors_" + TEXTURE };
                    material.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    material.SetTexture("_MainTex", texture);
                    material.SetTextureScale("_MainTex", Vector2.one);
                    material.SetTextureOffset("_MainTex", Vector2.zero);
                    m_ByTexture[TEXTURE] = material;
                    MelonLogger.Msg($"Ground snow look: {TEXTURE}, tile {TILE_METRES} m.");
                }
                look.Material = material;
                m_RegionLook = look;
            }
            catch (Exception exception) { MelonLogger.Warning("Snow texture not read, using the default snow: " + exception.Message); }
            return look;
        }

        // Among the terrains' layers first; failing that, among everything loaded (once per region: it is slow).
        private Texture2D Find()
        {
            foreach (var terrain in Terrain.activeTerrains)
                foreach (var layer in terrain.terrainData.terrainLayers)
                    if (layer != null && layer.diffuseTexture != null && layer.diffuseTexture.name == TEXTURE) return layer.diffuseTexture;
            if (m_Searched) return null;
            m_Searched = true;
            foreach (var texture in Resources.FindObjectsOfTypeAll<Texture2D>())
                if (texture != null && texture.name == TEXTURE) return texture;
            return null;
        }

        // The game's own modelled snow (TRN_Snow_A07, as SI's window banks), else its painted ground snow.
        public Material Get()
        {
            if (m_Material != null) return m_Material;
            Material painted = null;
            foreach (var material in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (material == null) continue;
                if (material.name == "TRN_Snow_A07") { painted = material; break; }
                if (painted == null && material.name.StartsWith("TRN_GroundSnowPaintyA")) painted = material;
            }
            m_Material = painted != null ? new Material(painted) : new Material(Shader.Find("Standard")) { color = Color.white };
            m_Material.name = "SeamlessOutdoors_Snow";
            m_Material.hideFlags = HideFlags.DontUnloadUnusedAsset;
            MelonLogger.Msg("Snow material from " + (painted != null ? painted.name : "Standard shader"));
            return m_Material;
        }
    }
}
