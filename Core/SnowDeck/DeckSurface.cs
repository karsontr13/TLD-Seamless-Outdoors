using Il2Cpp;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SeamlessOutdoors
{
    internal class DeckSurface
    {
        public MeshCollider Collider;
        public float MinX, MaxX, MinZ, MaxZ, Top;
        public float Highest = float.MaxValue, Lowest = float.MinValue;     // faces are read between these
    }
}
