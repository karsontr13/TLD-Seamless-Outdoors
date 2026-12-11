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
    internal class RegionState
    {
        // The snow lying here now, and all that has ever melted here (SnowClock).
        public float Level, Melt;
        public readonly Dictionary<long, CellBlock> Blocks = new Dictionary<long, CellBlock>();
        public readonly Dictionary<long, FineBlock> Fine = new Dictionary<long, FineBlock>();
        // Items the player put down onto snow, by resting place: how high they were set (SnowItems).
        public readonly Dictionary<string, float> Items = new Dictionary<string, float>();
    }
}
