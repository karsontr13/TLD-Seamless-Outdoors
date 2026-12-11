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
    // Packed or dug cells of one 64 x 64 block; untouched blocks are never stored. Each cell keeps its depth
    // then and the snow hours and melt then; untouched cells keep the block's start values.
    internal class CellBlock
    {
        public readonly float[] Base = new float[SnowState.BLOCK * SnowState.BLOCK];
        public readonly float[] Stamp = new float[SnowState.BLOCK * SnowState.BLOCK];
        public readonly float[] MeltStamp = new float[SnowState.BLOCK * SnowState.BLOCK];
        public float Base0, Stamp0, Melt0;

        public CellBlock(float base0, float stamp0, float melt0)
        {
            Base0 = base0; Stamp0 = stamp0; Melt0 = melt0;
            for (int index = 0; index < Base.Length; index++) { Base[index] = base0; Stamp[index] = stamp0; MeltStamp[index] = melt0; }
        }
    }
}
