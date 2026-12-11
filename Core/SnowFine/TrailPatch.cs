using Il2Cpp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SeamlessOutdoors
{
    internal class TrailPatch
    {
        public int BlockX, BlockZ;
        public GameObject Object;
        public Mesh Mesh;
        public Vector3[] Vertices, Normals;
        public float[] Heights;
        // By the snow's edge (a hut's wall): where each point was drawn to, whether it stands on the edge itself,
        // and, near the edge, how much it follows the snow further in and the way there (in patch cells).
        public float[] PlaceX, PlaceZ;
        public bool[] OnEdge;
        public sbyte[] InwardX, InwardZ;
        public float[] ByEdge;
        public Vector2[] TextureCoords;
        public TerrainSnow Look;
        public bool Dirty = true;
        // When it first fell due, so that far patches are redrawn in turn.
        public float Since;
        // Squared distance from the feet, while sorting.
        public float Away;
        // The snow's surface under the patch (with a ring round it) holds until a coarse chunk is redrawn;
        // steps only change what is taken out of it.
        public bool Stale = true;
        // Or only these of its cells (-1..N+1 with the ring), where a chunk's redraw changed the surface.
        public int StaleI0 = int.MaxValue, StaleJ0 = int.MaxValue, StaleI1 = int.MinValue, StaleJ1 = int.MinValue;
        public float[] SurfaceHeights, Ground;
        public Vector3[] Coarse;
        public byte[] CoarseState;          // 0 not looked at, 1 there is one, 2 none
    }
}
