using System;
using System.Collections.Generic;
using UnityEngine;

namespace SeamlessOutdoors
{
    internal struct VehicleBox
    {
        public float MinX, MinY, MinZ, MaxX, MaxY, MaxZ;
        public bool Whole;        // an interior mesh: its own bounds are the box
        public float Roof;        // under this (local y) the inside takes no object snow; 0: not set
        public float Floor;       // a floor high over the ground (local y): snow stays under it, none cut; NaN: cut
    }
}
