using Il2Cpp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SeamlessOutdoors
{
    // How deep the snow is under and around whoever walks in it.
    internal class TrailDepth
    {
        internal static bool AboveGround(Vector3 feet)
        {
            SnowChunk chunk = ModServices.SnowWorld.ChunkAt(SnowMath.FloorDiv(SnowState.Cell(feet.x), SnowState.BLOCK), SnowMath.FloorDiv(SnowState.Cell(feet.z), SnowState.BLOCK));
            float surface, ground;
            return chunk != null && chunk.SurfaceAt(feet.x, feet.z, out surface, out ground) && feet.y > ground + OFF_GROUND;
        }

        // The snow still lying where the player stands (0 on floors and above the ground snow).
        public static float Under(Vector3 feet)
        {
            ModServices.SnowFine.m_FeetY = feet.y;
            ModServices.SnowFine.m_OnDeck = ModServices.SnowDeck.DepthAt(feet.x, feet.z, feet.y) >= 0f;
            if (!ModServices.SnowFine.m_OnDeck && AboveGround(feet)) return 0f;
            return Math.Max(0f, DepthAt(feet.x, feet.z) - Math.Max(0f, ModServices.SnowFineState.Removed(SnowFineState.Cell(feet.x), SnowFineState.Cell(feet.z))));
        }

        // Snow depth on the coarse surface at a point (what a step can take out), or -1 off the snow.
        internal static float DepthAt(float x, float z)
        {
            float onDeck = ModServices.SnowDeck.DepthAt(x, z, ModServices.SnowFine.m_FeetY);
            if (onDeck >= 0f) return onDeck;
            SnowChunk chunk = ModServices.SnowWorld.ChunkAt(SnowMath.FloorDiv(SnowState.Cell(x), SnowState.BLOCK), SnowMath.FloorDiv(SnowState.Cell(z), SnowState.BLOCK));
            float surface, ground;
            // Past the detailed snow, an animal's trail is laid by what has fallen.
            if (chunk == null) return ModServices.SnowFine.m_Plowing ? ModServices.SnowState.Fallen() : -1f;
            if (!chunk.SurfaceAt(x, z, out surface, out ground)) return -1f;
            // Walking on a deck: past its edge, the snow lying well below the feet is not stepped in.
            if (ModServices.SnowFine.m_OnDeck && ModServices.SnowFine.m_FeetY - ground > OFF_GROUND) return -1f;
            return surface - ground;
        }
        private float[] m_Nodes = new float[256];
        private int m_NodeX, m_NodeZ, m_NodeW, m_NodeH;
        private const float UNASKED = -1000f;

        internal void Depths(int firstColumn, int firstRow, int lastColumn, int lastRow)
        {
            m_NodeX = SnowMath.FloorDiv(firstColumn, SnowFine.NODE); m_NodeZ = SnowMath.FloorDiv(firstRow, SnowFine.NODE);
            m_NodeW = SnowMath.FloorDiv(lastColumn, SnowFine.NODE) + 2 - m_NodeX; m_NodeH = SnowMath.FloorDiv(lastRow, SnowFine.NODE) + 2 - m_NodeZ;
            if (m_Nodes.Length < m_NodeW * m_NodeH) m_Nodes = new float[m_NodeW * m_NodeH];
            for (int pointIndex = 0; pointIndex < m_NodeW * m_NodeH; pointIndex++) m_Nodes[pointIndex] = UNASKED;
        }

        private float Node(int column, int row)
        {
            int nodeIndex = row * m_NodeW + column;
            if (m_Nodes[nodeIndex] == UNASKED) m_Nodes[nodeIndex] = DepthAt((m_NodeX + column) * SnowFine.NODE * SnowFine.CELL, (m_NodeZ + row) * SnowFine.NODE * SnowFine.CELL);
            return m_Nodes[nodeIndex];
        }

        internal float DepthIn(int fineColumn, int fineRow)
        {
            int nodeColumn = SnowMath.FloorDiv(fineColumn, SnowFine.NODE), nodeRow = SnowMath.FloorDiv(fineRow, SnowFine.NODE), column = nodeColumn - m_NodeX, row = nodeRow - m_NodeZ;
            if (column < 0 || row < 0 || column >= m_NodeW - 1 || row >= m_NodeH - 1) return DepthAt(fineColumn * SnowFine.CELL, fineRow * SnowFine.CELL);
            float depth00 = Node(column, row), depth10 = Node(column + 1, row), depth01 = Node(column, row + 1), depth11 = Node(column + 1, row + 1);
            // At the snow's edge the cell itself is asked.
            if (depth00 < 0f || depth10 < 0f || depth01 < 0f || depth11 < 0f) return DepthAt(fineColumn * SnowFine.CELL, fineRow * SnowFine.CELL);
            float fractionX = (fineColumn - nodeColumn * SnowFine.NODE) / (float)SnowFine.NODE, fractionZ = (fineRow - nodeRow * SnowFine.NODE) / (float)SnowFine.NODE;
            return depth00 + (depth10 - depth00) * fractionX + (depth01 - depth00) * fractionZ + (depth00 - depth10 - depth01 + depth11) * fractionX * fractionZ;
        }
        // Feet this far over the ground itself are up on something (a rock, a trunk): they leave no steps.
        private const float OFF_GROUND = 0.45f;
    }
}
