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
    // Snow taken out of (or, below zero, heaped onto) the fallen snow by footsteps, in 3 cm cells,
    // and the snow hours when it was; later snowfall fills it back in.
    internal class FineBlock
    {
        public readonly float[] Removed = new float[SnowFineState.BLOCK * SnowFineState.BLOCK];
        public readonly float[] Stamp = new float[SnowFineState.BLOCK * SnowFineState.BLOCK];
        public int Revision;        // bumped by every write, so drawers know whether to draw it again
    }
}
