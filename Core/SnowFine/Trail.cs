using Il2Cpp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SeamlessOutdoors
{
    // The very trail the ground's patches draw, for a mesh on a grid of its own (the decks'): read between the
    // fine cells over a box in the world.
    internal class Trail
    {
        private int m_FirstColumn, m_FirstRow, m_Columns, m_Rows;
        private float[] m_Values;

        public static Trail Over(float minX, float minZ, float maxX, float maxZ)
        {
            Trail trail = new Trail();
            trail.m_FirstColumn = (int)Math.Floor(minX / SnowFine.CELL) - SnowFine.SMOOTH_PAD; trail.m_FirstRow = (int)Math.Floor(minZ / SnowFine.CELL) - SnowFine.SMOOTH_PAD;
            trail.m_Columns = (int)Math.Ceiling(maxX / SnowFine.CELL) + SnowFine.SMOOTH_PAD + 1 - trail.m_FirstColumn; trail.m_Rows = (int)Math.Ceiling(maxZ / SnowFine.CELL) + SnowFine.SMOOTH_PAD + 1 - trail.m_FirstRow;
            trail.m_Values = new float[trail.m_Columns * trail.m_Rows];
            var spare = new float[trail.m_Columns * trail.m_Rows];
            SnowFine.Smoothed(trail.m_FirstColumn, trail.m_FirstRow, trail.m_Columns, trail.m_Rows, ref trail.m_Values, ref spare);
            return trail;
        }

        public float Sample(float x, float z)
        {
            float fractionX = x / SnowFine.CELL - m_FirstColumn, fractionZ = z / SnowFine.CELL - m_FirstRow;
            int column = Math.Max(0, Math.Min(m_Columns - 2, (int)fractionX)), row = Math.Max(0, Math.Min(m_Rows - 2, (int)fractionZ));
            fractionX = Math.Max(0f, Math.Min(1f, fractionX - column)); fractionZ = Math.Max(0f, Math.Min(1f, fractionZ - row));
            int sampleIndex = row * m_Columns + column;
            float lowerValue = m_Values[sampleIndex] + (m_Values[sampleIndex + 1] - m_Values[sampleIndex]) * fractionX;
            float upperValue = m_Values[sampleIndex + m_Columns] + (m_Values[sampleIndex + m_Columns + 1] - m_Values[sampleIndex + m_Columns]) * fractionX;
            return lowerValue + (upperValue - lowerValue) * fractionZ;
        }
    }
}
