using Il2Cpp;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SeamlessOutdoors
{
    internal class DeckGroup
    {
        public int Identifier;
        public float Cos, Sin;
        public readonly List<DeckSurface> Decks = new List<DeckSurface>();
        public readonly Dictionary<long, DeckTile> Tiles = new Dictionary<long, DeckTile>();
        public void ToWorld(float deckX, float deckZ, out float x, out float z) { x = deckX * Cos - deckZ * Sin; z = deckX * Sin + deckZ * Cos; }
        public void ToDeck(float x, float z, out float deckX, out float deckZ) { deckX = x * Cos + z * Sin; deckZ = -x * Sin + z * Cos; }
    }
}
