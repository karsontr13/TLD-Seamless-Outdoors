using Il2Cpp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SeamlessOutdoors
{
    internal class FarTile
    {
        public int TileX, TileZ;
        public float[] Ground, Slope;
        // How much deeper or shallower the snow lies at each point: the near chunks' wind waves and drifts.
        public float[] Lie;
        public GameObject Object;
        public Mesh Mesh;
        public Vector3[] Vertices, Normals;
        // Hut handling (null when the tile has none): which hut each point lies inside (-1: none),
        // and where a point next to snow moves to on that hut's wall line (NaN: stays).
        public int[] HutIn;
        public float[] SnapX, SnapZ;
        public int HoleVersion = -1;
        public bool HasHoles;
        public bool Dirty = true;
        // Quads (j * TILE_CELLS + i) over trodden blocks, drawn in detail by their own mesh.
        public readonly List<int> TrailQuads = new List<int>();
        public GameObject TrailObject;
        public Mesh TrailMesh;
        public int TrailVersion = -1;
        public float CutAt;
        public long Drawn;      // what the last cut came out as (0: not cut yet)
    }
}
