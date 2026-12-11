using Il2Cpp;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Draws a deck tile's snow mesh.
    internal static class DeckMesher
    {
        private const float PLAIN_STEP = 0.0625f, TRAIL_STEP = 0.03125f;

        private const float LEAST_DRAWN_DEPTH = 0.01f;
        // ---- Drawing: marching squares on "how far inside the deck", so the edge runs in a smooth line.

        internal static void Draw(DeckGroup group, DeckTile tile)
        {
            tile.Dirty = false;
            float depth = SnowDeck.Depth();
            if (!tile.Empty && tile.Height == null)
            {
                DeckReader.Read(group, tile);
                if (!tile.Empty)
                {
                    float centreX, centreZ;
                    group.ToWorld((tile.TileX + 0.5f) * SnowDeck.TILE, (tile.TileZ + 0.5f) * SnowDeck.TILE, out centreX, out centreZ);
                    if (ModServices.SnowDeck.m_Batch.Count == 0)
                    {
                        ModServices.SnowDeck.m_BatchSince = Time.realtimeSinceStartup;
                        ModServices.SnowDeck.m_BatchMinX = ModServices.SnowDeck.m_BatchMaxX = centreX; ModServices.SnowDeck.m_BatchMinZ = ModServices.SnowDeck.m_BatchMaxZ = centreZ;
                    }
                    ModServices.SnowDeck.m_BatchMinX = Math.Min(ModServices.SnowDeck.m_BatchMinX, centreX); ModServices.SnowDeck.m_BatchMaxX = Math.Max(ModServices.SnowDeck.m_BatchMaxX, centreX);
                    ModServices.SnowDeck.m_BatchMinZ = Math.Min(ModServices.SnowDeck.m_BatchMinZ, centreZ); ModServices.SnowDeck.m_BatchMaxZ = Math.Max(ModServices.SnowDeck.m_BatchMaxZ, centreZ);
                    tile.Waiting = true;
                    ModServices.SnowDeck.m_Batch.Add(tile);
                }
            }
            if (tile.Empty || depth < LEAST_DRAWN_DEPTH)
            {
                if (tile.Object != null) tile.Object.SetActive(false);
                return;
            }

            float step = tile.Fine ? TRAIL_STEP : PLAIN_STEP;
            int quads = (int)Math.Round(SnowDeck.TILE / step), side = quads + 1;
            // The surface at the grid's points (and a ring round them, for the normals), each worked out once.
            int ringed = side + 2;
            if (tile.Open == null || tile.OpenStep != step)
            {
                tile.OpenStep = step;
                tile.Edge.Clear();
                tile.Open = new float[ringed * ringed];
                tile.Bottom = new float[ringed * ringed];
                for (int pointIndex = 0; pointIndex < tile.Open.Length; pointIndex++) tile.Open[pointIndex] = float.PositiveInfinity;
                tile.Drawn = new float[side * side];
                for (int row = 0; row < side; row++)
                    for (int column = 0; column < side; column++)
                    {
                        float deckX = column * step, deckZ = row * step, x, z, open, terrain;
                        float deck = DeckShape.Between(tile.Height, deckX, deckZ);
                        group.ToWorld(tile.TileX * SnowDeck.TILE + deckX, tile.TileZ * SnowDeck.TILE + deckZ, out x, out z);
                        tile.Drawn[row * side + column] = float.IsNaN(deck) ? -1f
                            : DeckShape.Field(deck, DeckShape.Between(tile.Away, deckX, deckZ), DeckShape.GroundSnow(x, z, out open, out terrain) ? open : float.NaN);
                    }
            }
            float[] inside = tile.Drawn;

            Trail trail = null;
            if (tile.Trod || tile.Fine)
            {
                float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
                for (int corner = 0; corner < 4; corner++)
                {
                    float x, z;
                    group.ToWorld(tile.TileX * SnowDeck.TILE + ((corner & 1) == 0 ? -step : SnowDeck.TILE + step), tile.TileZ * SnowDeck.TILE + ((corner & 2) == 0 ? -step : SnowDeck.TILE + step), out x, out z);
                    minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minZ = Math.Min(minZ, z); maxZ = Math.Max(maxZ, z);
                }
                trail = Trail.Over(minX, minZ, maxX, maxZ);
            }

            TerrainSnow look = ModServices.SnowMaterial.ForRegion(SnowGround.NewVector(0f, 0f, 0f));
            var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var textureCoords = new List<Vector2>(); var triangles = new List<int>();
            var made = new Dictionary<int, int>();
            Func<float, float, float> heightAt = (deckX, deckZ) =>
            {
                float gridU = deckX / step, gridV = deckZ / step, x, z, y, floor;
                int column = (int)Math.Round(gridU), row = (int)Math.Round(gridV);
                if (Math.Abs(gridU - column) > 1e-3f || Math.Abs(gridV - row) > 1e-3f || column < -1 || row < -1 || column > side || row > side)
                {
                    long sampleKey = SnowMath.Key((int)Math.Round(deckX * 4096f), (int)Math.Round(deckZ * 4096f));
                    (float, float) held;
                    if (!tile.Edge.TryGetValue(sampleKey, out held)) { held.Item1 = DeckShape.Surface(group, tile, deckX, deckZ, depth, out held.Item2); tile.Edge[sampleKey] = held; }
                    y = held.Item1; floor = held.Item2;
                    group.ToWorld(tile.TileX * SnowDeck.TILE + deckX, tile.TileZ * SnowDeck.TILE + deckZ, out x, out z);
                    return DeckShape.Stepped(y, floor, trail, x, z);
                }
                int pointIndex = (row + 1) * ringed + column + 1;
                if (float.IsPositiveInfinity(tile.Open[pointIndex])) tile.Open[pointIndex] = DeckShape.Surface(group, tile, column * step, row * step, depth, out tile.Bottom[pointIndex]);
                group.ToWorld(tile.TileX * SnowDeck.TILE + column * step, tile.TileZ * SnowDeck.TILE + row * step, out x, out z);
                return DeckShape.Stepped(tile.Open[pointIndex], tile.Bottom[pointIndex], trail, x, z);
            };
            Func<int, float, float, int> point = (key, deckX, deckZ) =>
            {
                int index;
                if (made.TryGetValue(key, out index)) return index;
                float x, z;
                group.ToWorld(tile.TileX * SnowDeck.TILE + deckX, tile.TileZ * SnowDeck.TILE + deckZ, out x, out z);
                float y = heightAt(deckX, deckZ);
                float left = heightAt(deckX - step, deckZ), right = heightAt(deckX + step, deckZ);
                float back = heightAt(deckX, deckZ - step), front = heightAt(deckX, deckZ + step);
                if (float.IsNaN(left)) left = y; if (float.IsNaN(right)) right = y;
                if (float.IsNaN(back)) back = y; if (float.IsNaN(front)) front = y;
                float slopeU = left - right, slopeV = back - front, normalHeight = 2f * step;
                float inverseLength = 1f / (float)Math.Sqrt(slopeU * slopeU + normalHeight * normalHeight + slopeV * slopeV);
                var facing = SnowGround.NewVector((slopeU * group.Cos - slopeV * group.Sin) * inverseLength, normalHeight * inverseLength, (slopeU * group.Sin + slopeV * group.Cos) * inverseLength);
                index = vertices.Count;
                vertices.Add(SnowGround.NewVector(x, y, z));
                normals.Add(facing);
                var textureCoord = default(Vector2);
                textureCoord.x = (x - look.OriginX) / look.TileX; textureCoord.y = (z - look.OriginZ) / look.TileZ;
                textureCoords.Add(textureCoord);
                made[key] = index;
                return index;
            };

            var polygon = new List<int>(8);
            var cornerColumn = new int[4]; var cornerRow = new int[4];
            for (int row = 0; row < quads; row++)
                for (int column = 0; column < quads; column++)
                {
                    cornerColumn[0] = column; cornerRow[0] = row; cornerColumn[1] = column + 1; cornerRow[1] = row; cornerColumn[2] = column + 1; cornerRow[2] = row + 1; cornerColumn[3] = column; cornerRow[3] = row + 1;
                    int insideCount = 0;
                    for (int corner = 0; corner < 4; corner++) if (inside[cornerRow[corner] * side + cornerColumn[corner]] > 0f) insideCount++;
                    if (insideCount == 0) continue;
                    polygon.Clear();
                    for (int corner = 0; corner < 4; corner++)
                    {
                        int nextCorner = (corner + 1) & 3, firstIndex = cornerRow[corner] * side + cornerColumn[corner], secondIndex = cornerRow[nextCorner] * side + cornerColumn[nextCorner];
                        if (inside[firstIndex] > 0f) polygon.Add(point(firstIndex, cornerColumn[corner] * step, cornerRow[corner] * step));
                        if ((inside[firstIndex] > 0f) != (inside[secondIndex] > 0f))
                        {
                            float share = inside[firstIndex] / (inside[firstIndex] - inside[secondIndex]);
                            // one point per grid edge, whichever quad asks first
                            int key = side * side + Math.Min(firstIndex, secondIndex) * 2 + (cornerRow[corner] == cornerRow[nextCorner] ? 0 : 1);
                            polygon.Add(point(key, (cornerColumn[corner] + (cornerColumn[nextCorner] - cornerColumn[corner]) * share) * step, (cornerRow[corner] + (cornerRow[nextCorner] - cornerRow[corner]) * share) * step));
                        }
                    }
                    // A whole square's diagonal alternates, as on the ground, so a boot hole's shading has no one-way grain.
                    if (insideCount == 4 && ((column + row) & 1) != 0)
                    {
                        triangles.Add(polygon[1]); triangles.Add(polygon[0]); triangles.Add(polygon[3]); triangles.Add(polygon[1]); triangles.Add(polygon[3]); triangles.Add(polygon[2]);
                        continue;
                    }
                    // Anticlockwise from above; Unity's front faces wind clockwise, so the fan runs backwards. The
                    // grid is only turned, never mirrored.
                    for (int fan = 1; fan < polygon.Count - 1; fan++) { triangles.Add(polygon[0]); triangles.Add(polygon[fan + 1]); triangles.Add(polygon[fan]); }
                }

            if (triangles.Count == 0) { if (tile.Object != null) tile.Object.SetActive(false); return; }
            if (tile.Object == null)
            {
                tile.Object = new GameObject($"SeamlessOutdoors_Deck_{group.Identifier}_{tile.TileX}_{tile.TileZ}");
                tile.Mesh = new Mesh { name = tile.Object.name };
                tile.Mesh.MarkDynamic();
                tile.Object.AddComponent<MeshFilter>().sharedMesh = tile.Mesh;
                var renderer = tile.Object.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = look.Material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = true;
            }
            tile.Object.SetActive(!tile.Waiting);
            tile.Mesh.Clear();
            tile.Mesh.vertices = vertices.ToArray();
            tile.Mesh.normals = normals.ToArray();
            tile.Mesh.uv = textureCoords.ToArray();
            tile.Mesh.triangles = triangles.ToArray();
            tile.Mesh.RecalculateBounds();
        }
    }
}
