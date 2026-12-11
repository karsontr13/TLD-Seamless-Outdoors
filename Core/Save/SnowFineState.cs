using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SeamlessOutdoors
{
    internal class SnowFineState
    {
        public const int BLOCK = 64;
        // 1/32 m: a 2 m block lines up with 16 coarse cells.
        public const float CELL = 0.03125f;

        private RegionState m_Region;
        public void Enter(RegionState region) { m_Region = region; Version++; }
        public void Leave() { m_Region = null; Version++; }

        // Bumped when blocks come or go, so the far layer redraws the trails it shows.
        public int Version;

        public static int Cell(float worldCoordinate) => (int)Math.Floor(worldCoordinate / CELL + 0.5f);

        public FineBlock Block(long key)
        {
            FineBlock block;
            return m_Region != null && m_Region.Fine.TryGetValue(key, out block) ? block : null;
        }

        public bool Has(int blockX, int blockZ) => m_Region != null && m_Region.Fine.ContainsKey(SnowMath.Key(blockX, blockZ));

        public IEnumerable<long> Keys => m_Region != null ? m_Region.Fine.Keys : (IEnumerable<long>)Array.Empty<long>();

        // What is gone now: dug-out snow refills with the snowfall since, heaped snow stays.
        public float Removed(int fineColumn, int fineRow)
        {
            int blockX = SnowMath.FloorDiv(fineColumn, BLOCK), blockZ = SnowMath.FloorDiv(fineRow, BLOCK);
            FineBlock block = Block(SnowMath.Key(blockX, blockZ));
            if (block == null) return 0f;
            int cellIndex = (fineRow - blockZ * BLOCK) * BLOCK + (fineColumn - blockX * BLOCK);
            float removed = block.Removed[cellIndex];
            if (removed <= 0f) return removed;
            return Math.Max(0f, removed - Math.Max(0f, ModServices.SnowClock.Hours - block.Stamp[cellIndex]) * SeamlessOutdoorsMod.DepthPerSnowHour.Value);
        }

        // Removed() over a box of cells, row by row into 'values', looking each block up once.
        public void Read(int firstColumn, int firstRow, int width, int height, float[] values)
        {
            float hours = ModServices.SnowClock.Hours, refill = SeamlessOutdoorsMod.DepthPerSnowHour.Value;
            for (int lineIndex = 0; lineIndex < height; lineIndex++)
            {
                int fineRow = firstRow + lineIndex, blockZ = SnowMath.FloorDiv(fineRow, BLOCK), row = (fineRow - blockZ * BLOCK) * BLOCK;
                for (int column = 0; column < width;)
                {
                    int fineColumn = firstColumn + column, blockX = SnowMath.FloorDiv(fineColumn, BLOCK), localColumn = fineColumn - blockX * BLOCK;
                    int run = Math.Min(width - column, BLOCK - localColumn), targetIndex = lineIndex * width + column;
                    FineBlock block = Block(SnowMath.Key(blockX, blockZ));
                    if (block == null) Array.Clear(values, targetIndex, run);
                    else
                        for (int index = 0; index < run; index++)
                        {
                            int sourceIndex = row + localColumn + index;
                            float removed = block.Removed[sourceIndex];
                            values[targetIndex + index] = removed <= 0f ? removed : Math.Max(0f, removed - Math.Max(0f, hours - block.Stamp[sourceIndex]) * refill);
                        }
                    column += run;
                }
            }
        }

        public FineBlock Ensure(int blockX, int blockZ)
        {
            if (m_Region == null) return null;
            long key = SnowMath.Key(blockX, blockZ);
            FineBlock block;
            if (!m_Region.Fine.TryGetValue(key, out block)) { block = new FineBlock(); m_Region.Fine[key] = block; Version++; }
            return block;
        }

        // Returns true when a new block was made.
        public bool Set(int fineColumn, int fineRow, float removed, float hours)
        {
            if (m_Region == null) return false;
            int blockX = SnowMath.FloorDiv(fineColumn, BLOCK), blockZ = SnowMath.FloorDiv(fineRow, BLOCK);
            long key = SnowMath.Key(blockX, blockZ);
            bool made = false;
            FineBlock block;
            if (!m_Region.Fine.TryGetValue(key, out block)) { block = new FineBlock(); m_Region.Fine[key] = block; made = true; Version++; }
            int cellIndex = (fineRow - blockZ * BLOCK) * BLOCK + (fineColumn - blockX * BLOCK);
            block.Removed[cellIndex] = removed;
            block.Stamp[cellIndex] = hours;
            block.Revision++;
            return made;
        }
    }
}
