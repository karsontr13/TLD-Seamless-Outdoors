using Il2Cpp;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SeamlessOutdoors
{
    // One thing's effect on the surrounding snow, computed once in world space.
    // Detailed chunks and the 2 m layer share it, so nothing pops in when approaching.
    internal class Obstacle
    {
        public bool Tree;
        public float MinX, MinZ, MaxX, MaxZ;            // as far as it acts
        public float CentreX, CentreZ, Radius, Least;             // a tree well
        public float Reach, Amp, Peak, Fade;            // a drift ring
        public float[] Distance;                        // m to its footprint, W x H, KEPT apart from (MinX, MinZ)
        public int Columns, Rows;
    }
}
