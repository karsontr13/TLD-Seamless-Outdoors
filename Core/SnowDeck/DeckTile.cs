using Il2Cpp;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SeamlessOutdoors
{
    internal class DeckTile
    {
        public int TileX, TileZ;
        public float[] Height, Inside;      // per node: the deck's height; how far inside its edge (below zero: outside)
        // The same distance, evened so uneven plank ends do not make ribs.
        public float[] Away;
        public bool Empty, Dirty = true, Fine, Trod;
        // The surface before any step, on the grid it is drawn on: kept while only the steps change, so a
        // footprint costs what it does on the ground, not the whole surface worked out again.
        public float[] Open, Bottom, Drawn;     // heights (NaN: not yet), how far down a step goes, the drawn field
        public float OpenStep;
        public readonly Dictionary<long, (float, float)> Edge = new Dictionary<long, (float, float)>();   // points off the grid
        public bool Waiting;                // drawn, but kept unseen until the rest of its batch is
        public GameObject Object;
        public Mesh Mesh;
    }
}
