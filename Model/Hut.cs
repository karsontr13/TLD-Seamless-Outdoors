using Il2Cpp;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SeamlessOutdoors
{
    // A small roofed building's footprint: its collider's oriented box (yaw only), drawn in by HUT_INSET.
    internal class Hut
    {
        public float PivotX, PivotZ, Cos, Sin, CentreX, CentreZ, HalfWidth, HalfDepth, MinX, MaxX, MinZ, MaxZ;
        // A floor high over the ground (a trailer on its legs): the snow stays under this height. NaN: no snow inside.
        public float Floor = float.NaN;
        // A vehicle's roof inside (world height): no object snow below it within the box. NaN: not asked.
        public float RoofAt = float.NaN;
        public void ToLocal(float x, float z, out float localX, out float localZ)
        {
            float offsetX = x - PivotX, offsetZ = z - PivotZ;
            localX = Cos * offsetX - Sin * offsetZ - CentreX;
            localZ = Sin * offsetX + Cos * offsetZ - CentreZ;
        }

        public void ToWorld(float localX, float localZ, out float x, out float z)
        {
            float shiftedX = localX + CentreX, shiftedZ = localZ + CentreZ;
            x = PivotX + Cos * shiftedX + Sin * shiftedZ;
            z = PivotZ - Sin * shiftedX + Cos * shiftedZ;
        }
    }
}
