using Il2Cpp;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SeamlessOutdoors
{
    // The region's terrains: heights, slopes and when they change.
    internal class GroundTerrains
    {
        private const float HOLE_DEPTH = 3f;
        private readonly List<TerrainPiece> m_Terrains = new List<TerrainPiece>();

        // Terrain heights per world cell, by 64 x 64 block (NaN: no terrain): a chunk's padding is its neighbours'
        // ground too, which each analysis sampled again. Kept for the region; a few MB at most.
        private readonly Dictionary<long, float[]> m_Heights = new Dictionary<long, float[]>();
        private const int MAX_HEIGHT_BLOCKS = 600;

        internal float CellHeight(int column, int row)
        {
            int blockX = SnowMath.FloorDiv(column, SnowState.BLOCK), blockZ = SnowMath.FloorDiv(row, SnowState.BLOCK);
            long key = SnowMath.Key(blockX, blockZ);
            float[] heights;
            if (!m_Heights.TryGetValue(key, out heights))
            {
                if (m_Heights.Count >= MAX_HEIGHT_BLOCKS) m_Heights.Clear();
                heights = new float[SnowState.BLOCK * SnowState.BLOCK];
                for (int pointIndex = 0; pointIndex < heights.Length; pointIndex++) heights[pointIndex] = float.PositiveInfinity;
                m_Heights[key] = heights;
            }
            int cell = (row - blockZ * SnowState.BLOCK) * SnowState.BLOCK + (column - blockX * SnowState.BLOCK);
            if (float.IsPositiveInfinity(heights[cell]))
            {
                float ground;
                heights[cell] = TerrainHeight(column * SnowState.CELL, row * SnowState.CELL, out ground) ? ground : float.NaN;
            }
            return heights[cell];
        }

        private string m_Region = "";

        public void CacheTerrains(string region)
        {
            m_Region = region;
            m_Terrains.Clear();
            ModServices.SnowGround.m_Natural.Clear();
            m_Heights.Clear();
            ModServices.SnowShape.Forget();
            foreach (var terrain in Terrain.activeTerrains)
                if (Ours(terrain)) m_Terrains.Add(PieceOf(terrain));
            m_Ice = null;
            foreach (var collider in UnityEngine.Object.FindObjectsOfType<MeshCollider>())
                if (collider.name.EndsWith("Terrain_Mesh_Frozen") && collider.gameObject.scene.name.StartsWith(region)) { m_Ice = collider; break; }
        }

        // Some regions' frozen water is a mesh of its own over the bed (Pleasant Valley's creek: ice up to metres over
        // the terrain, the snow lay under it unseen). Where its flat surface stands over the terrain, it is the ground.
        private MeshCollider m_Ice;
        private const float ICE_FLAT = 0.99f, ICE_FROM = 1000f;

        // Only the region's own terrains count: while a save loads, other scenes' terrains are briefly active.
        private bool Ours(Terrain terrain) => terrain != null && terrain.terrainData != null && terrain.gameObject.scene.name.StartsWith(m_Region);

        private static TerrainPiece PieceOf(Terrain terrain)
        {
            Vector3 position = terrain.transform.position, size = terrain.terrainData.size;
            TerrainData data = terrain.terrainData;
            int resolution = data.heightmapResolution;
            var points = new float[resolution * resolution];
            Array.Fill(points, float.NaN);
            return new TerrainPiece { Terrain = terrain, Data = data, MinX = position.x, MinZ = position.z, MaxX = position.x + size.x, MaxZ = position.z + size.z, BaseHeight = position.y, Resolution = resolution, Points = points, HoleResolution = data.holesResolution, Holes = new Dictionary<int, bool>() };
        }

        // Marks ground changed only under a terrain that is new or gone for good.
        // A terrain that is merely switched off stays known (some regions toggle water terrain).
        public List<TerrainPiece> TerrainChanges()
        {
            List<TerrainPiece> changed = null;
            for (int index = m_Terrains.Count - 1; index >= 0; index--)
                if (m_Terrains[index].Terrain == null)
                {
                    (changed ??= new List<TerrainPiece>()).Add(m_Terrains[index]);
                    m_Terrains.RemoveAt(index);
                }
            var now = Terrain.activeTerrains;
            for (int index = 0; index < now.Length; index++)
            {
                if (!Ours(now[index])) continue;
                bool found = false;
                for (int innerIndex = 0; innerIndex < m_Terrains.Count && !found; innerIndex++) found = m_Terrains[innerIndex].Terrain.Pointer == now[index].Pointer;
                if (found) continue;
                TerrainPiece piece = PieceOf(now[index]);
                m_Terrains.Add(piece);
                (changed ??= new List<TerrainPiece>()).Add(piece);
            }
            if (changed != null) { ModServices.SnowGround.m_Natural.Clear(); m_Heights.Clear(); ModServices.SnowShape.Forget(); }
            return changed;
        }

        public int TerrainCount => m_Terrains.Count;

        private const float SAME_GROUND = 0.02f;
        // The smooth slope of the terrain that is the ground here; false where something else is (ice, a hole).
        public bool TerrainSlope(float x, float z, float ground, out float slopeX, out float slopeZ)
        {
            slopeX = slopeZ = 0f;
            for (int index = 0; index < m_Terrains.Count; index++)
            {
                TerrainPiece piece = m_Terrains[index];
                if (x < piece.MinX || z < piece.MinZ || x > piece.MaxX || z > piece.MaxZ || piece.Terrain == null) continue;
                if (Math.Abs(piece.Height(x, z) + piece.BaseHeight - ground) > SAME_GROUND) continue;
                piece.Slope(x, z, out slopeX, out slopeZ);
                return true;
            }
            return false;
        }

        // Highest terrain under the point (a lake terrain can lie under the main one).
        public bool TerrainHeight(float x, float z, out float y)
        {
            y = float.MinValue;
            float cutAt = float.MinValue;
            for (int index = 0; index < m_Terrains.Count; index++)
            {
                TerrainPiece piece = m_Terrains[index];
                if (x < piece.MinX || z < piece.MinZ || x > piece.MaxX || z > piece.MaxZ || piece.Terrain == null) continue;
                if (piece.Open(x, z)) { cutAt = Math.Max(cutAt, piece.Height(x, z) + piece.BaseHeight); continue; }
                y = Math.Max(y, piece.Height(x, z) + piece.BaseHeight);
            }
            // In a cave mouth's hole there is no ground. Another terrain far below (the sea ice, 100 m under the
            // airfield) is not it: taken for it, the snow dropped down the hole as a curtain across the passage.
            if (y < cutAt - HOLE_DEPTH) { y = float.MinValue; return false; }
            if (y > float.MinValue && m_Ice != null)
            {
                Bounds ice = m_Ice.bounds;
                RaycastHit hit;
                if (y < ice.max.y && x >= ice.min.x && x <= ice.max.x && z >= ice.min.z && z <= ice.max.z
                    && m_Ice.Raycast(new Ray(SnowGround.NewVector(x, ICE_FROM, z), SnowGround.NewVector(0f, -1f, 0f)), out hit, 2f * ICE_FROM) && hit.normal.y > ICE_FLAT)
                    y = Math.Max(y, hit.point.y);
            }
            return y > float.MinValue;
        }
    }
}
