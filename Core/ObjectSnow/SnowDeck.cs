using Il2Cpp;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Walkable snow on decks: touching modules share one grid read by rays, and it takes footprints.
    // Near the shore it joins the ground snow as one surface, sharing the same trail record.
    internal class SnowDeck
    {
        internal const float TILE = 2f, NODE = 0.125f;           // a tile; the spacing the deck is read at
        internal const int CELLS = 16, PAD = 11, SIDE = CELLS + 1 + 2 * PAD;
        internal const float SINK = 0.012f;                      // the bare edge sits this far in the planks
        private const double BUDGET_MS = 2.0, NEW_BUDGET_MS = 4.0;
        private const float REDRAW_DEPTH = 0.01f;
        // Searching for decks scans every collider, so it runs only after scenes change or a known deck is gone.
        private static readonly float[] LOOK_AFTER = { 0f, 4f, 15f };
        private int m_Look, m_SceneCount = -1;
        private float m_SceneAt, m_GoneAt;
        private const float TOUCHING = 0.5f;                    // boxes this near belong to one deck
        // The deck mesh runs OUT past the planks where ground snow reaches them, then OVER further,
        // JOIN_LIFT above the ground mesh, so the two meet on one smooth surface.
        internal const float OUT = 0.3f, OVER = 0.12f, JOIN_LIFT = 0.006f, TOUCH_BELOW = 0.03f, TOUCH_OVER = 0.06f;
        // Under that run the ground's mesh stays HIDE below it, coming up to it over the last HIDE_ENDS.
        private const float HIDE = 0.08f, HIDE_ENDS = 0.15f;
        // The deck snow's outline is the evened distance this much further out,
        // hiding the uneven plank ends.
        internal const float EVEN_OUT = 0.04f, CALM_STEP = 0.3f;
        private const float COLLAR_FEET = 1f;
        internal const float FAR_UNDER = 0.35f;
        // This far inside the edge the ground's snow is held under the planks; nearer, the two overlap and meet.
        private const float HELD_INSIDE = 0.14f, HELD_UNDER = 0.06f;
        private const float FEET_REACH = 0.6f;                  // feet this near a deck's height walk its snow

        // Meshes whose baked cap the deck layer stands in for.
        public static bool Replaces(string meshName) => meshName.StartsWith("Dock");
        private static bool IsDeck(string colliderName) => colliderName.StartsWith("OBJ_Dock") || IsBridge(colliderName);

        // The rail bridge is one mesh with its girders: planks lie BRIDGE_PLANKS under its highest point.
        // Snow lies level at the planks and nothing under the bridge gets any.
        private static bool IsBridge(string colliderName) => colliderName.StartsWith("STR_BridgeA");
        private const float BRIDGE_PLANKS = 1.1f, BRIDGE_UNDER = 2.2f;

        // Tiles new since the last showing: shown all at once, not one by one as they are built.
        internal readonly List<DeckTile> m_Batch = new List<DeckTile>();
        internal float m_BatchSince, m_BatchMinX, m_BatchMinZ, m_BatchMaxX, m_BatchMaxZ;
        private const double BATCH_BUDGET_MS = 7.0;
        private const float BATCH_PATIENCE_SECONDS = 12f;

        private readonly List<DeckGroup> m_Groups = new List<DeckGroup>();
        private float m_TileScanAt, m_Shown = -1f;
        private bool m_Reported;

        private const float GONE_CHECK_SECONDS = 10f;
        private const float URGENT_DISTANCE_SQUARED = 9f;
        // ---- Per frame.

        public void Update(Vector3 player)
        {
            float now = Time.realtimeSinceStartup;
            int scenes = UnityEngine.SceneManagement.SceneManager.sceneCount;
            if (scenes != m_SceneCount) { m_SceneCount = scenes; m_SceneAt = now; m_Look = 0; }
            if (m_Look < LOOK_AFTER.Length && (now >= m_SceneAt + LOOK_AFTER[m_Look] || (ModServices.SnowWorld.Priming && m_Look == 0))) { m_Look++; Discover(); }
            else if (now >= m_GoneAt)
            {
                m_GoneAt = now + GONE_CHECK_SECONDS;
                bool gone = false;
                foreach (DeckGroup group in m_Groups) foreach (DeckSurface distance in group.Decks) gone |= distance.Collider == null;
                if (gone) Discover();
            }
            if (m_Groups.Count == 0) return;
            if (now >= m_TileScanAt) { m_TileScanAt = now + 0.5f; Tiles(player); }

            float depth = Depth();
            if (Math.Abs(depth - m_Shown) >= REDRAW_DEPTH)
            {
                m_Shown = depth;
                foreach (DeckGroup group in m_Groups) foreach (DeckTile tile in group.Tiles.Values) { tile.Dirty = true; tile.Open = null; }
            }

            var watch = Stopwatch.StartNew();
            while (true)
            {
                DeckGroup bestGroup = null; DeckTile best = null; float bestDistance = float.MaxValue;
                int bestTier = 3;      // 0: underfoot, 1: never drawn, 2: to be redrawn
                foreach (DeckGroup group in m_Groups)
                    foreach (DeckTile tile in group.Tiles.Values)
                    {
                        if (!tile.Dirty) continue;
                        float x, z;
                        group.ToWorld((tile.TileX + 0.5f) * TILE, (tile.TileZ + 0.5f) * TILE, out x, out z);
                        float distance = (x - player.x) * (x - player.x) + (z - player.z) * (z - player.z);
                        // A tile never drawn comes before one only to be redrawn (those underfoot aside): the near
                        // ones are marked again and again, and the far end of a dock waited until walked up to.
                        bool never = !tile.Empty && tile.Height == null;
                        int tier = distance <= URGENT_DISTANCE_SQUARED ? 0 : never ? 1 : 2;
                        if (tier < bestTier || (tier == bestTier && distance < bestDistance)) { bestTier = tier; bestDistance = distance; best = tile; bestGroup = group; }
                    }
                // What is under the feet is redrawn this frame, the rest within the budget.
                if (best == null || (!ModServices.SnowWorld.Priming && bestTier > 0 && watch.Elapsed.TotalMilliseconds > (bestTier == 1 || m_Batch.Count > 0 ? BATCH_BUDGET_MS : BUDGET_MS))) break;
                DeckMesher.Draw(bestGroup, best);
            }
            if (m_Batch.Count > 0 && BatchReady(player)) ShowBatch();
        }

        private const float BATCH_EDGE_MARGIN = 12f;
        // Ready when everything is read and drawn and the nearby ground snow under it is built,
        // so the collar never appears piece by piece.
        private bool BatchReady(Vector3 player)
        {
            if (Time.realtimeSinceStartup - m_BatchSince > BATCH_PATIENCE_SECONDS) return true;
            float near = SeamlessOutdoorsMod.NearRadius.Value - BATCH_EDGE_MARGIN, size = SnowState.BLOCK * SnowState.CELL;
            foreach (DeckGroup group in m_Groups)
                foreach (DeckTile tile in group.Tiles.Values)
                {
                    if (tile.Empty) continue;
                    if (tile.Height == null || (tile.Waiting && tile.Dirty)) return false;
                    if (!tile.Waiting) continue;
                    float x, z;
                    group.ToWorld((tile.TileX + 0.5f) * TILE, (tile.TileZ + 0.5f) * TILE, out x, out z);
                    if ((x - player.x) * (x - player.x) + (z - player.z) * (z - player.z) < near * near
                        && ModServices.SnowWorld.ChunkAt((int)Math.Floor(x / size), (int)Math.Floor(z / size)) == null) return false;
                }
            return true;
        }

        private void ShowBatch()
        {
            foreach (DeckTile tile in m_Batch)
            {
                tile.Waiting = false;
                if (tile.Object != null) tile.Object.SetActive(true);
            }
            m_Batch.Clear();
            // The ground mesh is held down only now, so no dip shows without deck snow over it.
            ModServices.SnowWorld.DirtyChunks((m_BatchMinX + m_BatchMaxX) * 0.5f, (m_BatchMinZ + m_BatchMaxZ) * 0.5f,
                                  Math.Max(m_BatchMaxX - m_BatchMinX, m_BatchMaxZ - m_BatchMinZ) * 0.5f + TILE + OUT + OVER);
        }

        internal static float Depth() => Math.Max(0f, Math.Min(ModServices.SnowClock.Level, ModServices.SnowRegionDepth.Max));

        private const float SAME_DECK_HEIGHT = 1.5f;
        // ---- The decks in the region, grouped by heading.

        private void Discover()
        {
            var found = new List<MeshCollider>();
            foreach (var collider in UnityEngine.Object.FindObjectsOfType<MeshCollider>())
                if (collider != null && collider.enabled && !collider.isTrigger && IsDeck(collider.name)) found.Add(collider);
            int had = 0;
            foreach (DeckGroup group in m_Groups) had += group.Decks.Count;
            bool same = found.Count == had;
            foreach (DeckGroup group in m_Groups) foreach (DeckSurface deck in group.Decks) if (deck.Collider == null) same = false;
            if (same) return;

            Clear();
            // Whatever touches, directly or through others, is one deck: one surface, no edge where modules meet.
            var boxes = new List<Bounds>();
            foreach (var collider in found) boxes.Add(collider.bounds);
            var clusterOf = new int[found.Count];
            for (int index = 0; index < clusterOf.Length; index++) clusterOf[index] = index;
            for (bool changed = true; changed;)
            {
                changed = false;
                for (int index = 0; index < clusterOf.Length; index++)
                    for (int innerIndex = 0; innerIndex < clusterOf.Length; innerIndex++)
                    {
                        if (clusterOf[innerIndex] <= clusterOf[index]) continue;
                        Vector3 firstMin = boxes[index].min, firstMax = boxes[index].max, secondMin = boxes[innerIndex].min, secondMax = boxes[innerIndex].max;
                        if (firstMin.x - secondMax.x > TOUCHING || secondMin.x - firstMax.x > TOUCHING || firstMin.z - secondMax.z > TOUCHING || secondMin.z - firstMax.z > TOUCHING
                            || Math.Abs(firstMin.y - secondMin.y) > SAME_DECK_HEIGHT) continue;
                        clusterOf[innerIndex] = clusterOf[index];
                        changed = true;
                    }
            }
            for (int root = 0; root < clusterOf.Length; root++)
            {
                float biggest = 0f, yaw = 0f;
                var members = new List<int>();
                for (int index = 0; index < clusterOf.Length; index++)
                {
                    if (clusterOf[index] != root) continue;
                    members.Add(index);
                    Vector3 size = found[index].sharedMesh != null ? found[index].sharedMesh.bounds.size : boxes[index].size;
                    float area = size.x * size.z;
                    if (area > biggest) { biggest = area; yaw = found[index].transform.eulerAngles.y % 90f; }
                }
                if (members.Count == 0) continue;
                double angle = -yaw * Math.PI / 180.0;
                DeckGroup group = new DeckGroup { Identifier = m_Groups.Count, Cos = (float)Math.Cos(angle), Sin = (float)Math.Sin(angle) };
                m_Groups.Add(group);
                foreach (int index in members)
                {
                    DeckSurface deck = new DeckSurface { Collider = found[index], MinX = boxes[index].min.x, MaxX = boxes[index].max.x, MinZ = boxes[index].min.z, MaxZ = boxes[index].max.z, Top = boxes[index].max.y };
                    if (IsBridge(found[index].name)) { deck.Highest = deck.Top - BRIDGE_PLANKS; deck.Lowest = deck.Top - BRIDGE_UNDER; }
                    group.Decks.Add(deck);
                }
            }
            if (!m_Reported || found.Count > 0)
            {
                m_Reported = true;
                MelonLogger.Msg($"Deck snow: {found.Count} deck colliders in {m_Groups.Count} deck(s).");
            }
        }

        private const float TILE_BOUNDS_MARGIN = 2.5f;
        private void Tiles(Vector3 player)
        {
            // Deck snow reaches as far as the plain ground snow, so docks seen across ice never pop in.
            float reach = Math.Max(SeamlessOutdoorsMod.CapSnowDistance.Value, SeamlessOutdoorsMod.MidRadius.Value);
            foreach (DeckGroup group in m_Groups)
            {
                var wanted = new HashSet<long>();
                foreach (DeckSurface deck in group.Decks)
                {
                    float nearestX = Math.Max(deck.MinX, Math.Min(player.x, deck.MaxX)), nearestZ = Math.Max(deck.MinZ, Math.Min(player.z, deck.MaxZ));
                    if ((nearestX - player.x) * (nearestX - player.x) + (nearestZ - player.z) * (nearestZ - player.z) > reach * reach) continue;
                    float minDeckX = float.MaxValue, minDeckZ = float.MaxValue, maxDeckX = float.MinValue, maxDeckZ = float.MinValue;
                    for (int corner = 0; corner < 4; corner++)
                    {
                        float deckX, deckZ;
                        group.ToDeck((corner & 1) == 0 ? deck.MinX : deck.MaxX, (corner & 2) == 0 ? deck.MinZ : deck.MaxZ, out deckX, out deckZ);
                        minDeckX = Math.Min(minDeckX, deckX); maxDeckX = Math.Max(maxDeckX, deckX); minDeckZ = Math.Min(minDeckZ, deckZ); maxDeckZ = Math.Max(maxDeckZ, deckZ);
                    }
                    const float ROUND = OUT + OVER;
                    for (int tileV = (int)Math.Floor((minDeckZ - ROUND) / TILE); tileV <= (int)Math.Floor((maxDeckZ + ROUND) / TILE); tileV++)
                        for (int tileU = (int)Math.Floor((minDeckX - ROUND) / TILE); tileU <= (int)Math.Floor((maxDeckX + ROUND) / TILE); tileU++)
                        {
                            // The turned box is much wider than the deck: only tiles whose middle is near its own box.
                            float x, z;
                            group.ToWorld((tileU + 0.5f) * TILE, (tileV + 0.5f) * TILE, out x, out z);
                            if (x < deck.MinX - TILE_BOUNDS_MARGIN || x > deck.MaxX + TILE_BOUNDS_MARGIN || z < deck.MinZ - TILE_BOUNDS_MARGIN || z > deck.MaxZ + TILE_BOUNDS_MARGIN) continue;
                            if ((x - player.x) * (x - player.x) + (z - player.z) * (z - player.z) <= reach * reach) wanted.Add(SnowMath.Key(tileU, tileV));
                        }
                }
                var gone = new List<long>();
                foreach (var pair in group.Tiles) if (!wanted.Contains(pair.Key)) gone.Add(pair.Key);
                foreach (long key in gone) { Drop(group.Tiles[key]); group.Tiles.Remove(key); }
                foreach (long key in wanted)
                    if (!group.Tiles.ContainsKey(key)) group.Tiles[key] = new DeckTile { TileX = (int)(key >> 32), TileZ = (int)(uint)key };
                // Trails are drawn fine only near the player.
                float fineReach = SeamlessOutdoorsMod.TrailRadius.Value;
                foreach (DeckTile tile in group.Tiles.Values)
                {
                    float x, z;
                    group.ToWorld((tile.TileX + 0.5f) * TILE, (tile.TileZ + 0.5f) * TILE, out x, out z);
                    // As on the ground, a trail is seen from far off too (coarser), so none comes in on walking up.
                    bool trod = Trodden(group, tile);
                    bool fine = trod && (x - player.x) * (x - player.x) + (z - player.z) * (z - player.z) <= fineReach * fineReach;
                    if (fine != tile.Fine || trod != tile.Trod) { tile.Fine = fine; tile.Trod = trod; tile.Dirty = true; }
                }
            }
        }

        private static bool Trodden(DeckGroup group, DeckTile tile)
        {
            float block = SnowFineState.BLOCK * SnowFineState.CELL;
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            for (int corner = 0; corner < 4; corner++)
            {
                float x, z;
                group.ToWorld((tile.TileX + (corner & 1)) * TILE, (tile.TileZ + (corner >> 1)) * TILE, out x, out z);
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minZ = Math.Min(minZ, z); maxZ = Math.Max(maxZ, z);
            }
            for (int blockZ = (int)Math.Floor(minZ / block); blockZ <= (int)Math.Floor(maxZ / block); blockZ++)
                for (int blockX = (int)Math.Floor(minX / block); blockX <= (int)Math.Floor(maxX / block); blockX++)
                    if (ModServices.SnowFineState.Has(blockX, blockZ)) return true;
            return false;
        }

        private const float LEAST_DECK_DEPTH = 0.01f;
        // ---- What the ground's snow asks.

        public bool Overlaps(float minX, float minZ, float maxX, float maxZ)
        {
            if (Depth() < LEAST_DECK_DEPTH) return false;
            const float ROUND = OUT + OVER;
            foreach (DeckGroup group in m_Groups)
                foreach (DeckSurface deck in group.Decks)
                    if (deck.MaxX + ROUND >= minX && deck.MinX - ROUND <= maxX && deck.MaxZ + ROUND >= minZ && deck.MinZ - ROUND <= maxZ) return true;
            return false;
        }

        // True where a deck stands well over the ground snow (a pier over ice): trail records there
        // belong to the deck, not to the snow below.
        public bool HighOver(float x, float z, float surface)
        {
            foreach (DeckGroup group in m_Groups)
            {
                float deckX, deckZ;
                group.ToDeck(x, z, out deckX, out deckZ);
                int tileU = (int)Math.Floor(deckX / TILE), tileV = (int)Math.Floor(deckZ / TILE);
                DeckTile tile;
                if (!group.Tiles.TryGetValue(SnowMath.Key(tileU, tileV), out tile) || tile.Height == null) continue;
                deckX -= tileU * TILE; deckZ -= tileV * TILE;
                float deck = DeckShape.Between(tile.Height, deckX, deckZ);
                if (!float.IsNaN(deck) && deck - surface > FAR_UNDER) return true;
            }
            return false;
        }

        // No higher than this may the ground's mesh be drawn here, where the ground's snow would lie at 'open' by
        // itself: under the planks well inside a deck, and under the collar.
        public float CeilingAt(float x, float z, float open)
        {
            float lowest = float.MaxValue, depth = Depth();
            foreach (DeckGroup group in m_Groups)
            {
                float deckX, deckZ;
                group.ToDeck(x, z, out deckX, out deckZ);
                int tileU = (int)Math.Floor(deckX / TILE), tileV = (int)Math.Floor(deckZ / TILE);
                DeckTile tile;
                if (!group.Tiles.TryGetValue(SnowMath.Key(tileU, tileV), out tile) || tile.Height == null || tile.Waiting) continue;
                deckX -= tileU * TILE; deckZ -= tileV * TILE;
                float inside = DeckShape.Between(tile.Inside, deckX, deckZ), deck = DeckShape.Between(tile.Height, deckX, deckZ);
                if (float.IsNaN(deck)) continue;
                if (inside >= HELD_INSIDE) lowest = Math.Min(lowest, deck - HELD_UNDER);
                float away = DeckShape.Between(tile.Away, deckX, deckZ), past = Math.Max(0f, -away);
                if (DeckShape.Touching(open, deck) <= 0f || past >= OUT || inside <= -0.5f) continue;
                float hidden = HIDE * (1f - SnowMath.Smooth((past - (OUT - HIDE_ENDS)) / HIDE_ENDS));
                float even = away + EVEN_OUT;
                lowest = Math.Min(lowest, DeckShape.Untrodden(deck, even, DeckShape.Calm(x, z, open, even), depth) - hidden);
            }
            return lowest;
        }

        // The ground's snow was redrawn about here: the deck's, which meets it, follows.
        public void GroundChanged(float x, float z, float reach)
        {
            foreach (DeckGroup group in m_Groups)
                foreach (DeckTile tile in group.Tiles.Values)
                {
                    if (tile.Empty) continue;
                    float centreX, centreZ;
                    group.ToWorld((tile.TileX + 0.5f) * TILE, (tile.TileZ + 0.5f) * TILE, out centreX, out centreZ);
                    if (Math.Abs(centreX - x) <= reach + TILE && Math.Abs(centreZ - z) <= reach + TILE) { tile.Dirty = true; tile.Open = null; }
                }
        }

        // ---- Walking on it.

        // The thickness of this layer's snow at a point (what a step can take out), on a deck or its collar, for
        // feet at about the planks' height; -1 elsewhere.
        public float DepthAt(float x, float z, float feetY)
        {
            foreach (DeckGroup group in m_Groups)
            {
                float deckX, deckZ;
                group.ToDeck(x, z, out deckX, out deckZ);
                int tileU = (int)Math.Floor(deckX / TILE), tileV = (int)Math.Floor(deckZ / TILE);
                DeckTile tile;
                if (!group.Tiles.TryGetValue(SnowMath.Key(tileU, tileV), out tile) || tile.Height == null) continue;
                deckX -= tileU * TILE; deckZ -= tileV * TILE;
                float deck = DeckShape.Between(tile.Height, deckX, deckZ), away = DeckShape.Between(tile.Away, deckX, deckZ), even = away + EVEN_OUT;
                if (float.IsNaN(deck) || Math.Abs(feetY - deck) > (even > 0f ? FEET_REACH : COLLAR_FEET)) continue;
                float open, terrain;
                bool ground = DeckShape.GroundSnow(x, z, out open, out terrain);
                if (even <= 0f && (!ground || DeckShape.Touching(open, deck) <= 0f || DeckShape.Field(deck, away, open) <= 0f)) continue;
                float bottom = even > 0f ? deck - SINK : terrain;
                return Math.Max(0f, DeckShape.Untrodden(deck, even, ground ? DeckShape.Joining(x, z, open, even, deck) : float.NaN, Depth()) - bottom);
            }
            return -1f;
        }

        // A footprint was written at this fine cell: the tiles round it are redrawn, finely.
        public void Touch(int fineColumn, int fineRow)
        {
            float x = fineColumn * SnowFineState.CELL, z = fineRow * SnowFineState.CELL;
            const float REACH = 0.1f;               // a tile's edge also reads its neighbour's cells
            foreach (DeckGroup group in m_Groups)
            {
                float deckX, deckZ;
                group.ToDeck(x, z, out deckX, out deckZ);
                for (int tileV = (int)Math.Floor((deckZ - REACH) / TILE); tileV <= (int)Math.Floor((deckZ + REACH) / TILE); tileV++)
                    for (int tileU = (int)Math.Floor((deckX - REACH) / TILE); tileU <= (int)Math.Floor((deckX + REACH) / TILE); tileU++)
                    {
                        DeckTile tile;
                        if (group.Tiles.TryGetValue(SnowMath.Key(tileU, tileV), out tile) && !tile.Empty) { tile.Fine = tile.Trod = true; tile.Dirty = true; }
                    }
            }
        }

        // ----

        private static void Drop(DeckTile tile)
        {
            if (tile.Object != null) UnityEngine.Object.Destroy(tile.Object);
            if (tile.Mesh != null) UnityEngine.Object.Destroy(tile.Mesh);
            tile.Object = null; tile.Mesh = null;
        }

        private void Clear()
        {
            m_Batch.Clear();
            foreach (DeckGroup group in m_Groups) foreach (DeckTile tile in group.Tiles.Values) Drop(tile);
            m_Groups.Clear();
            m_TileScanAt = 0f;
        }

        public void DropAll()
        {
            Clear();
            m_SceneCount = -1; m_Shown = -1f; m_Reported = false;
        }
    }
}
