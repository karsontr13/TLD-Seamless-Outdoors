using Il2Cpp;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SeamlessOutdoors
{
    // What one chunk's snow lies on: ground height, room under roofs, slopes.
    // Worked out on a padded grid so two neighbours agree on every cell they share.
    internal class ChunkGround
    {
        public int PointsPerSide, FirstColumn, FirstRow;
        public float[] Ground, Cap, Taper;
        // Extra depth (fraction of the snow's) where it banks up against a rock or log.
        public float[] Drift;
        // On an open porch the snow has spilled onto: how far in from the floor's edge (below zero: not on one), and
        // how high that floor stands over the ground outside (that much less snow lies on it).
        public float[] Inward, Rise;
        // Smooth signed field whose sign is where snow lies (+) or not (-); the mesh ends where it crosses zero,
        // between grid points, so its edge runs along the true line (a hut's wall exactly) instead of in stairs.
        public float[] Field;
        public List<Collider> Colliders;
        public int Rays;
    }
}
