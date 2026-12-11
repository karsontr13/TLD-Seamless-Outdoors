using Il2Cpp;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SeamlessOutdoors
{
    // The snow's height over a deck and where it joins the ground snow.
    internal static class DeckShape
    {
        // Ground snow stays as it lies and deck snow keeps its rounded side; within ARC_AT the inner corner is
        // filled with an arc (ARC_REACH, faded over ARC_FADE). Other crossings are rounded by CREASE only.
        private const float ARC_AT = 0.10f, ARC_FADE = 0.04f, ARC_REACH = 0.22f, CREASE = 0.09f;

        // A node value between nodes; (u, v) from the tile's own corner.
        internal static float Between(float[] values, float deckX, float deckZ)
        {
            float gridU = Math.Max(0f, Math.Min(SnowDeck.SIDE - 1.001f, deckX / SnowDeck.NODE + SnowDeck.PAD)), gridV = Math.Max(0f, Math.Min(SnowDeck.SIDE - 1.001f, deckZ / SnowDeck.NODE + SnowDeck.PAD));
            int column = (int)gridU, row = (int)gridV, pointIndex = row * SnowDeck.SIDE + column;
            float fractionU = gridU - column, fractionV = gridV - row;
            float sample00 = values[pointIndex], sample10 = values[pointIndex + 1], sample01 = values[pointIndex + SnowDeck.SIDE], sample11 = values[pointIndex + SnowDeck.SIDE + 1];
            // A corner with no deck under or beside it takes no part.
            float sum = 0f, weight = 0f;
            Take(sample00, (1f - fractionU) * (1f - fractionV), ref sum, ref weight); Take(sample10, fractionU * (1f - fractionV), ref sum, ref weight);
            Take(sample01, (1f - fractionU) * fractionV, ref sum, ref weight); Take(sample11, fractionU * fractionV, ref sum, ref weight);
            return weight > 1e-6f ? sum / weight : float.NaN;
        }

        private static void Take(float value, float share, ref float sum, ref float weight)
        {
            if (float.IsNaN(value)) return;
            sum += value * share; weight += share;
        }

        private const float LEAST_LIP = 0.06f;
        private const float MOST_LIP = 0.4f;
        private const float LIP_PER_DEPTH = 1.2f;
        // The untrodden snow's thickness: full on the deck, rounding down to nothing at its edge.
        private static float Thickness(float inside, float depth)
        {
            float lip = Math.Max(LEAST_LIP, Math.Min(MOST_LIP, depth * LIP_PER_DEPTH));
            float share = Math.Max(0f, Math.Min(1f, inside / lip));
            return depth * (float)Math.Sqrt(1f - (1f - share) * (1f - share));
        }

        private const float COLLAR_UNDER_GROUND = 0.04f;
        // The surface before any step, and how far down a step there goes.
        internal static float Surface(DeckGroup group, DeckTile tile, float deckX, float deckZ, float depth, out float bottom)
        {
            bottom = 0f;
            float deck = Between(tile.Height, deckX, deckZ), away = Between(tile.Away, deckX, deckZ);
            if (float.IsNaN(deck)) return float.NaN;
            float x, z;
            group.ToWorld(tile.TileX * SnowDeck.TILE + deckX, tile.TileZ * SnowDeck.TILE + deckZ, out x, out z);
            float open, terrain;
            bool ground = GroundSnow(x, z, out open, out terrain);
            float even = away + SnowDeck.EVEN_OUT;
            // A step goes down to the planks on the deck, to the ground out past it.
            bottom = even > 0f || !ground ? deck - SnowDeck.SINK : terrain - COLLAR_UNDER_GROUND;
            return Untrodden(deck, even, ground ? Joining(x, z, open, even, deck) : float.NaN, depth);
        }

        // The steps taken out of it: as on the ground, the same smoothed trail, down to its floor and no further.
        internal static float Stepped(float y, float bottom, Trail trail, float x, float z) =>
            trail == null || !(y > bottom) ? y : Math.Max(bottom, y - Math.Max(0f, trail.Sample(x, z)));

        // The ground snow as the join reads it. Far under the planks it joins nothing, and its evening (eight more
        // readings a point) is left out.
        internal static float Joining(float x, float z, float open, float even, float deck) =>
            open < deck - SnowDeck.FAR_UNDER ? open : Calm(x, z, open, even);

        // Where the two cross on the deck, the ground snow's small bumps drew a zigzag: it is evened there, and as it
        // is again out past the edge, where the ground's own mesh takes over.
        internal static float Calm(float x, float z, float open, float even)
        {
            float asItIs = SnowMath.Smooth((-even - 0.02f) / 0.14f);
            if (asItIs >= 1f) return open;
            float sum = 4f * open, weight = 4f;
            for (int rowStep = -1; rowStep <= 1; rowStep++)
                for (int columnStep = -1; columnStep <= 1; columnStep++)
                {
                    float other, ground;
                    if ((columnStep == 0 && rowStep == 0) || !GroundSnow(x + columnStep * SnowDeck.CALM_STEP, z + rowStep * SnowDeck.CALM_STEP, out other, out ground)) continue;
                    float share = columnStep == 0 || rowStep == 0 ? 2f : 1f;
                    sum += other * share; weight += share;
                }
            float calm = sum / weight;
            return calm + (open - calm) * asItIs;
        }

        // How much the ground snow (its surface at 'open'; NaN: none here) stands at the planks or above.
        internal static float Touching(float open, float deck) =>
            float.IsNaN(open) ? 0f : SnowMath.Smooth((open - (deck - SnowDeck.SINK - SnowDeck.TOUCH_BELOW)) / SnowDeck.TOUCH_OVER);

        // The snow's surface before any step. 'even': how far inside the deck snow's outline (below zero: outside).
        internal static float Untrodden(float deck, float even, float open, float depth)
        {
            float bare = deck - SnowDeck.SINK, top = bare + depth;
            float own = bare + (even > 0f ? Thickness(even, depth) : 0f);
            float touching = Touching(open, deck);
            if (touching <= 0f) return own;
            float ground = open + SnowDeck.JOIN_LIFT;
            if (even <= 0f) return open + SnowDeck.JOIN_LIFT * touching;
            float rounding = CREASE + (ARC_REACH - CREASE) * SnowMath.Smooth((ARC_AT + ARC_FADE * 0.5f - (top - open)) / ARC_FADE);
            float apart = Math.Max(0f, rounding - Math.Abs(own - ground));
            float both = Math.Max(own, ground) + apart * apart / (4f * rounding);
            return own + (both - own) * touching;
        }

        // Where the layer is drawn (above zero): within its own outline, and out into the ground snow that touches it.
        internal static float Field(float deck, float away, float open)
        {
            float runs = SnowMath.Smooth(Touching(open, deck) * 5f);
            float even = away + SnowDeck.EVEN_OUT;
            return even + (away + SnowDeck.OUT + SnowDeck.OVER - even) * runs;
        }

        private const float LEAST_GROUND_SNOW = 0.03f;
        // The ground snow's own surface here, as if no deck were over it.
        internal static bool GroundSnow(float x, float z, out float surface, out float ground)
        {
            surface = ground = 0f;
            SnowChunk chunk = ModServices.SnowWorld.ChunkAt(SnowMath.FloorDiv(SnowState.Cell(x), SnowState.BLOCK), SnowMath.FloorDiv(SnowState.Cell(z), SnowState.BLOCK));
            // Snow thinner than a few centimetres is no snow to join.
            return chunk != null && chunk.OpenSurfaceAt(x, z, out surface, out ground) && surface - ground > LEAST_GROUND_SNOW;
        }
    }
}
