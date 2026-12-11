using Il2Cpp;
using MelonLoader;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Half width of the broken trail, its rim, the share of the snow taken (middle), and the most taken (m).
    internal struct AnimalBuild
    {
        public float Half, Rim, Share, Most;
        public AnimalBuild(float half, float rim, float share, float most) { Half = half; Rim = rim; Share = share; Most = most; }
    }
}
