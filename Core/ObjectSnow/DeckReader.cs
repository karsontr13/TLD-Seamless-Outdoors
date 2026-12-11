using Il2Cpp;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Reads a deck tile's shape from its colliders.
    internal static class DeckReader
    {
        private const float POST_ABOVE = 0.12f, BEAM_BELOW = 0.25f;  // off the level round it: a post's top, a beam under the edge
        private const int GAP_NODES = 3;                        // gaps up to this many nodes (the joints) are snowed over
        private const float FARTHEST = 1.5f;                    // distances from the outline are kept up to this
        private const int AWAY_RADIUS = 2, AWAY_PASSES = 3;     // the distance is evened over some 30 cm

        private const float DECK_RAY_LENGTH = 30f;
        private const float FLATTEST_NORMAL = 0.7f;
        // ---- Reading the deck.

        // The highest upward face of the group's decks under a point.
        private static bool Hit(DeckGroup group, float x, float z, out float y)
        {
            y = float.MinValue;
            foreach (DeckSurface deck in group.Decks)
            {
                if (x < deck.MinX || x > deck.MaxX || z < deck.MinZ || z > deck.MaxZ || deck.Collider == null) continue;
                var ray = new Ray(SnowGround.NewVector(x, deck.Top + 0.5f, z), Vector3.down);
                RaycastHit hit;
                if (!deck.Collider.Raycast(ray, out hit, DECK_RAY_LENGTH) || hit.normal.y <= FLATTEST_NORMAL || hit.point.y < deck.Lowest) continue;
                float top = Math.Min(hit.point.y, deck.Highest);
                if (top > y) y = top;
            }
            return y > float.MinValue;
        }

        internal static void Read(DeckGroup group, DeckTile tile)
        {
            var raw = new float[SnowDeck.SIDE * SnowDeck.SIDE];
            float firstDeckX = tile.TileX * SnowDeck.TILE - SnowDeck.PAD * SnowDeck.NODE, firstDeckZ = tile.TileZ * SnowDeck.TILE - SnowDeck.PAD * SnowDeck.NODE;
            bool any = false;
            for (int row = 0; row < SnowDeck.SIDE; row++)
                for (int column = 0; column < SnowDeck.SIDE; column++)
                {
                    float x, z, y;
                    group.ToWorld(firstDeckX + column * SnowDeck.NODE, firstDeckZ + row * SnowDeck.NODE, out x, out z);
                    raw[row * SnowDeck.SIDE + column] = Hit(group, x, z, out y) ? y : float.NaN;
                    any |= !float.IsNaN(raw[row * SnowDeck.SIDE + column]);
                }
            if (!any) { tile.Empty = true; return; }

            // Posts and rails are brought down to the deck's level round them (they then stand out of the snow);
            // faces well under that level are no deck.
            var level = new float[SnowDeck.SIDE * SnowDeck.SIDE];
            var near = new List<float>(49);
            for (int row = 0; row < SnowDeck.SIDE; row++)
                for (int column = 0; column < SnowDeck.SIDE; column++)
                {
                    int pointIndex = row * SnowDeck.SIDE + column;
                    level[pointIndex] = raw[pointIndex];
                    if (float.IsNaN(raw[pointIndex])) continue;
                    near.Clear();
                    for (int rowStep = -3; rowStep <= 3; rowStep++)
                        for (int columnStep = -3; columnStep <= 3; columnStep++)
                        {
                            int nearColumn = column + columnStep, nearRow = row + rowStep;
                            if (nearColumn >= 0 && nearRow >= 0 && nearColumn < SnowDeck.SIDE && nearRow < SnowDeck.SIDE && !float.IsNaN(raw[nearRow * SnowDeck.SIDE + nearColumn])) near.Add(raw[nearRow * SnowDeck.SIDE + nearColumn]);
                        }
                    near.Sort();
                    float middle = near[near.Count / 2];
                    if (raw[pointIndex] > middle + POST_ABOVE) level[pointIndex] = middle;
                    else if (raw[pointIndex] < middle - BEAM_BELOW) level[pointIndex] = float.NaN;
                }
            // The joints between modules and other narrow gaps are bridged.
            var filled = (float[])level.Clone();
            for (int row = 0; row < SnowDeck.SIDE; row++)
                for (int column = 0; column < SnowDeck.SIDE; column++)
                {
                    int pointIndex = row * SnowDeck.SIDE + column;
                    if (!float.IsNaN(level[pointIndex])) continue;
                    for (int axis = 0; axis < 2; axis++)
                    {
                        int stride = axis == 0 ? 1 : SnowDeck.SIDE, position = axis == 0 ? column : row, firstGap = 0, secondGap = 0;
                        for (int reach = 1; reach <= GAP_NODES && position - reach >= 0 && firstGap == 0; reach++) if (!float.IsNaN(level[pointIndex - reach * stride])) firstGap = reach;
                        for (int reach = 1; reach <= GAP_NODES && position + reach < SnowDeck.SIDE && secondGap == 0; reach++) if (!float.IsNaN(level[pointIndex + reach * stride])) secondGap = reach;
                        if (firstGap == 0 || secondGap == 0 || firstGap + secondGap > GAP_NODES + 1) continue;
                        float firstHeight = level[pointIndex - firstGap * stride], secondHeight = level[pointIndex + secondGap * stride];
                        if (Math.Abs(firstHeight - secondHeight) > POST_ABOVE) continue;
                        filled[pointIndex] = firstHeight + (secondHeight - firstHeight) * firstGap / (firstGap + secondGap);
                        break;
                    }
                }

            // Where the edge really runs between a node on the deck and one off it: halved in on by more rays.
            var edgeX = new List<float>(); var edgeZ = new List<float>();
            for (int row = 0; row < SnowDeck.SIDE; row++)
                for (int column = 0; column < SnowDeck.SIDE; column++)
                    for (int axis = 0; axis < 2; axis++)
                    {
                        if (axis == 0 ? column == SnowDeck.SIDE - 1 : row == SnowDeck.SIDE - 1) continue;
                        int pointIndex = row * SnowDeck.SIDE + column, other = pointIndex + (axis == 0 ? 1 : SnowDeck.SIDE);
                        bool hasNear = !float.IsNaN(filled[pointIndex]), hasFar = !float.IsNaN(filled[other]);
                        if (hasNear == hasFar) continue;
                        float deck = hasNear ? filled[pointIndex] : filled[other];
                        float low = 0f, high = 1f;                  // from the node on the deck to the one off it
                        for (int step = 0; step < 4; step++)
                        {
                            float halfway = (low + high) * 0.5f;
                            float along = hasNear ? halfway : 1f - halfway;
                            float x, z, y;
                            group.ToWorld(firstDeckX + (column + (axis == 0 ? along : 0f)) * SnowDeck.NODE, firstDeckZ + (row + (axis == 1 ? along : 0f)) * SnowDeck.NODE, out x, out z);
                            if (Hit(group, x, z, out y) && y > deck - BEAM_BELOW) low = halfway; else high = halfway;
                        }
                        float share = hasNear ? (low + high) * 0.5f : 1f - (low + high) * 0.5f;
                        edgeX.Add((column + (axis == 0 ? share : 0f)) * SnowDeck.NODE); edgeZ.Add((row + (axis == 1 ? share : 0f)) * SnowDeck.NODE);
                    }

            tile.Height = filled;
            tile.Inside = new float[SnowDeck.SIDE * SnowDeck.SIDE];
            for (int row = 0; row < SnowDeck.SIDE; row++)
                for (int column = 0; column < SnowDeck.SIDE; column++)
                {
                    int pointIndex = row * SnowDeck.SIDE + column;
                    float nearest = FARTHEST * FARTHEST;
                    for (int edge = 0; edge < edgeX.Count; edge++)
                    {
                        float offsetU = edgeX[edge] - column * SnowDeck.NODE, offsetV = edgeZ[edge] - row * SnowDeck.NODE, squared = offsetU * offsetU + offsetV * offsetV;
                        if (squared < nearest) nearest = squared;
                    }
                    nearest = (float)Math.Sqrt(nearest);
                    tile.Inside[pointIndex] = float.IsNaN(filled[pointIndex]) ? -nearest : nearest;
                }
            // Off the deck, a node still needs a height for the edge cells it corners: its neighbour's.
            tile.Away = Evened(tile.Inside);
            for (int pass = 0; pass < SnowDeck.PAD; pass++)
            {
                var from = (float[])tile.Height.Clone();
                for (int pointIndex = 0; pointIndex < from.Length; pointIndex++)
                {
                    if (!float.IsNaN(from[pointIndex])) continue;
                    int column = pointIndex % SnowDeck.SIDE, row = pointIndex / SnowDeck.SIDE; float sum = 0f; int count = 0;
                    if (column > 0 && !float.IsNaN(from[pointIndex - 1])) { sum += from[pointIndex - 1]; count++; }
                    if (column < SnowDeck.SIDE - 1 && !float.IsNaN(from[pointIndex + 1])) { sum += from[pointIndex + 1]; count++; }
                    if (row > 0 && !float.IsNaN(from[pointIndex - SnowDeck.SIDE])) { sum += from[pointIndex - SnowDeck.SIDE]; count++; }
                    if (row < SnowDeck.SIDE - 1 && !float.IsNaN(from[pointIndex + SnowDeck.SIDE])) { sum += from[pointIndex + SnowDeck.SIDE]; count++; }
                    if (count > 0) tile.Height[pointIndex] = sum / count;
                }
            }
        }

        private static float[] Evened(float[] values)
        {
            var source = (float[])values.Clone();
            var smoothed = new float[source.Length];
            for (int pass = 0; pass < AWAY_PASSES; pass++)
                for (int axis = 0; axis < 2; axis++)
                {
                    int stride = axis == 0 ? 1 : SnowDeck.SIDE;
                    for (int pointIndex = 0; pointIndex < source.Length; pointIndex++)
                    {
                        int position = axis == 0 ? pointIndex % SnowDeck.SIDE : pointIndex / SnowDeck.SIDE;
                        float sum = 0f;
                        for (int step = -AWAY_RADIUS; step <= AWAY_RADIUS; step++)
                            sum += source[pointIndex + (Math.Max(0, Math.Min(SnowDeck.SIDE - 1, position + step)) - position) * stride];
                        smoothed[pointIndex] = sum / (2 * AWAY_RADIUS + 1);
                    }
                    var swap = source; source = smoothed; smoothed = swap;
                }
            return source;
        }
    }
}
