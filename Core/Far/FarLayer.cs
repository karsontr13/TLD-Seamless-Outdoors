using Il2Cpp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SeamlessOutdoors
{
    internal class FarLayer
    {
        private const int TILE_CELLS = 32;
        // A layer is never sunk by more than this share of the snow's depth: thin snow stays above the ground.
        private const float MID_SINK_SHARE = 0.35f, HORIZON_SINK_SHARE = 0.45f;
        private const double BUDGET_MS = 1.0, WARM_BUDGET_MS = 6.0;
        // The tile being worked out, a slice at a time (its drifts' obstacles first).
        private IEnumerator<object> m_Job;
        private long m_JobKey;

        private readonly string m_Name;
        private readonly float m_Step, m_Tile, m_Sink;
        private readonly Func<float> m_Radius;
        private readonly Func<float, float, bool> m_Hole;
        private readonly Func<int> m_HoleVersion;
        private readonly Func<float, float, float, bool> m_NearHoles;
        private readonly Dictionary<long, FarTile> m_Tiles = new Dictionary<long, FarTile>();
        private readonly List<long> m_Missing = new List<long>();
        private float m_ScanAt, m_ShownFallen = -1f;

        // Bumped when a tile comes or goes, so the coarser layer knows to redo its holes.
        public int Version;
        public float LastX, LastZ;
        public int Count => m_Tiles.Count;
        public double BuildMsTotal; public int BuildCount;

        private readonly bool m_Buildings, m_Trails;
        // Tiles holding trodden blocks, worked out again when blocks come or go.
        private readonly HashSet<long> m_TrailTiles = new HashSet<long>();
        private int m_TrailTilesVersion = -1;

        public FarLayer(string name, float step, float sink, bool buildings, bool trails, Func<float> radius, Func<float, float, bool> hole,
                        Func<int> holeVersion, Func<float, float, float, bool> nearHoles)
        {
            m_Name = name; m_Step = step; m_Tile = TILE_CELLS * step; m_Sink = sink; m_Buildings = buildings;
            // A quad is one trail block: both 2 m.
            m_Trails = trails && Math.Abs(step - SnowFineState.BLOCK * SnowFineState.CELL) < 0.001f;
            m_Radius = radius; m_Hole = hole; m_HoleVersion = holeVersion; m_NearHoles = nearHoles;
        }

        private float CentreX(FarTile tile) => (tile.TileX + 0.5f) * m_Tile;
        private float CentreZ(FarTile tile) => (tile.TileZ + 0.5f) * m_Tile;

        // Tiles still to be made, or to be cut round the finer layer.
        public bool Pending
        {
            get
            {
                if (m_Job != null || m_Missing.Count > 0) return true;
                int holes = m_HoleVersion();
                foreach (FarTile tile in m_Tiles.Values) if (tile.Dirty || tile.HoleVersion != holes) return true;
                return false;
            }
        }

        public bool Covers(float x, float z)
        {
            FarTile tile;
            return m_Tiles.TryGetValue(SnowMath.Key((int)Math.Floor(x / m_Tile), (int)Math.Floor(z / m_Tile)), out tile) && tile.Object != null;
        }

        private const float REDRAW_FALLEN_STEP = 0.01f;
        private const float RECUT_SECONDS = 0.4f;
        public void Update(Vector3 position, bool mayBuild)
        {
            LastX = position.x; LastZ = position.z;
            float real = Time.realtimeSinceStartup;
            if (real >= m_ScanAt) { m_ScanAt = real + 1f; Scan(position); }

            float fallen = ModServices.SnowState.Fallen();
            if (Math.Abs(fallen - m_ShownFallen) >= REDRAW_FALLEN_STEP) { m_ShownFallen = fallen; foreach (FarTile tile in m_Tiles.Values) tile.Dirty = true; }

            var watch = Stopwatch.StartNew();
            double budget = ModServices.SnowWorld.Priming ? double.MaxValue : ModServices.SnowWorld.Warming ? WARM_BUDGET_MS : BUDGET_MS;
            if (mayBuild)
                while ((m_Job != null || m_Missing.Count > 0) && watch.Elapsed.TotalMilliseconds < budget)
                {
                    if (m_Job == null)
                    {
                        m_JobKey = m_Missing[0];
                        m_Missing.RemoveAt(0);
                        m_Job = Make(m_JobKey, position.y);
                    }
                    var buildWatch = Stopwatch.StartNew();
                    if (!m_Job.MoveNext()) m_Job = null;
                    BuildMsTotal += buildWatch.Elapsed.TotalMilliseconds;
                }
            // Tiles' upkeep keeps its own slice, so building never holds it off.
            watch.Restart();

            int holes = m_HoleVersion(), trails = ModServices.SnowFineState.Version;
            if (m_Trails && m_TrailTilesVersion != trails)
            {
                m_TrailTilesVersion = trails;
                m_TrailTiles.Clear();
                foreach (long key in ModServices.SnowFineState.Keys)
                    m_TrailTiles.Add(SnowMath.Key(SnowMath.FloorDiv((int)(key >> 32), TILE_CELLS), SnowMath.FloorDiv((int)(uint)key, TILE_CELLS)));
            }
            foreach (FarTile tile in m_Tiles.Values)
            {
                if (!ModServices.SnowWorld.Priming && watch.Elapsed.TotalMilliseconds > BUDGET_MS) break;
                bool trailsMoved = m_Trails && tile.TrailVersion != trails;
                if (tile.HoleVersion != holes || trailsMoved)
                {
                    // Only tiles by the finer layer, with trails (or still holding an old hole or trail) need their quads redone.
                    if (tile.HasHoles || tile.TrailQuads.Count > 0 || m_NearHoles(CentreX(tile), CentreZ(tile), m_Tile)
                        || (trailsMoved && m_TrailTiles.Contains(SnowMath.Key(tile.TileX, tile.TileZ))))
                    {
                        // While chunks are coming in the holes change many times a second.
                        float now = Time.realtimeSinceStartup;
                        if (ModServices.SnowWorld.Priming || now - tile.CutAt >= RECUT_SECONDS) { tile.CutAt = now; Cut(tile, holes); }
                    }
                    else { tile.HoleVersion = holes; tile.TrailVersion = trails; }
                }
                if (tile.Dirty) Redraw(tile, fallen);
            }
        }

        private const float LOOK_MARGIN = 8f;
        private const float LOOK_HEIGHT = 200f;
        // Builds a tile in slices. The 2 m layer reads the same drifts and wind waves as the detailed snow,
        // so nothing pops up where the detailed chunks begin.
        private IEnumerator<object> Make(long key, float height)
        {
            int tileX = (int)(key >> 32), tileZ = (int)(uint)key, pointsPerSide = TILE_CELLS + 1;
            float[] lie = null;
            if (m_Buildings)
            {
                var things = new List<Obstacle>();
                var collect = ModServices.SnowShape.Collect(SnowGround.NewVector((tileX + 0.5f) * m_Tile, height, (tileZ + 0.5f) * m_Tile),
                                                SnowGround.NewVector(m_Tile * 0.5f + LOOK_MARGIN, LOOK_HEIGHT, m_Tile * 0.5f + LOOK_MARGIN), ModServices.SnowWorld.Mask, things);
                while (collect.MoveNext()) yield return null;
                lie = new float[pointsPerSide * pointsPerSide];
                SnowShape.Apply(things, tileX * m_Tile, tileZ * m_Tile, m_Step, pointsPerSide, lie);
                for (int row = 0; row < pointsPerSide; row++)
                    for (int column = 0; column < pointsPerSide; column++)
                        lie[row * pointsPerSide + column] = (1f + lie[row * pointsPerSide + column])
                            * SnowChunk.Ripple(SnowState.Cell((tileX * TILE_CELLS + column) * m_Step), SnowState.Cell((tileZ * TILE_CELLS + row) * m_Step));
                yield return null;
            }
            FarTile tile = Build(tileX, tileZ, ModServices.SnowState.Fallen(), lie);
            if (tile != null) { m_Tiles[key] = tile; Version++; BuildCount++; }
        }

        private const float DROP_TILES = 1.5f;
        private const float LOAD_TILES = 0.75f;
        private void Scan(Vector3 position)
        {
            float radius = m_Radius();
            var gone = new List<long>();
            foreach (var pair in m_Tiles)
            {
                float offsetX = CentreX(pair.Value) - position.x, offsetZ = CentreZ(pair.Value) - position.z;
                if (pair.Value.Object == null || offsetX * offsetX + offsetZ * offsetZ > (radius + m_Tile * DROP_TILES) * (radius + m_Tile * DROP_TILES)) gone.Add(pair.Key);
            }
            foreach (long key in gone) { Destroy(m_Tiles[key]); m_Tiles.Remove(key); }
            if (gone.Count > 0) Version++;

            m_Missing.Clear();
            int playerTileX = (int)Math.Floor(position.x / m_Tile), playerTileZ = (int)Math.Floor(position.z / m_Tile), reach = (int)Math.Ceiling(radius / m_Tile) + 1;
            for (int offsetZ = -reach; offsetZ <= reach; offsetZ++)
                for (int offsetX = -reach; offsetX <= reach; offsetX++)
                {
                    int tileX = playerTileX + offsetX, tileZ = playerTileZ + offsetZ;
                    float x = (tileX + 0.5f) * m_Tile - position.x, z = (tileZ + 0.5f) * m_Tile - position.z;
                    if (x * x + z * z > (radius + m_Tile * LOAD_TILES) * (radius + m_Tile * LOAD_TILES) || m_Tiles.ContainsKey(SnowMath.Key(tileX, tileZ))
                        || (m_Job != null && SnowMath.Key(tileX, tileZ) == m_JobKey)) continue;
                    m_Missing.Add(SnowMath.Key(tileX, tileZ));
                }
            float playerX = position.x, playerZ = position.z, tile = m_Tile;
            m_Missing.Sort((first, second) => DistanceSquared(first, playerX, playerZ, tile).CompareTo(DistanceSquared(second, playerX, playerZ, tile)));
        }

        private static float DistanceSquared(long key, float x, float z, float tile)
        {
            float offsetX = ((int)(key >> 32) + 0.5f) * tile - x, offsetZ = ((int)(uint)key + 0.5f) * tile - z;
            return offsetX * offsetX + offsetZ * offsetZ;
        }

        private const float BARE_SLOPE_NORMAL = SnowGround.TERRAIN_SLOPE_NONE;
        private const float FULL_SLOPE_NORMAL = SnowGround.TERRAIN_SLOPE_FULL;
        private FarTile Build(int tileX, int tileZ, float fallen, float[] lie)
        {
            int pointsPerSide = TILE_CELLS + 1;
            FarTile tile = new FarTile { TileX = tileX, TileZ = tileZ, Ground = new float[pointsPerSide * pointsPerSide], Slope = new float[pointsPerSide * pointsPerSide], Lie = lie };
            float minX = tileX * m_Tile, minZ = tileZ * m_Tile;
            int found = 0;
            for (int row = 0; row < pointsPerSide; row++)
                for (int column = 0; column < pointsPerSide; column++)
                {
                    float ground;
                    tile.Ground[row * pointsPerSide + column] = ModServices.GroundTerrains.TerrainHeight(minX + column * m_Step, minZ + row * m_Step, out ground) ? ground : float.NaN;
                    if (!float.IsNaN(tile.Ground[row * pointsPerSide + column])) found++;
                }
            if (found == 0) return null;

            // Huts get the near chunks' rule here too (their box, snow right up to the wall line, none inside),
            // so they do not change shape when the detailed snow takes over.
            List<Hut> huts = null;
            int[] hutOf = null;
            if (m_Buildings)
            {
                float groundSum = 0f; int groundCount = 0;
                foreach (float value in tile.Ground) if (!float.IsNaN(value)) { groundSum += value; groundCount++; }
                var colliders = new List<Collider>();
                foreach (var collider in Physics.OverlapBox(SnowGround.NewVector(minX + m_Tile * 0.5f, groundSum / groundCount, minZ + m_Tile * 0.5f), SnowGround.NewVector(m_Tile * 0.5f + 3f, 40f, m_Tile * 0.5f + 3f),
                                                     Quaternion.identity, ModServices.SnowWorld.Mask, QueryTriggerInteraction.Ignore))
                    if (collider != null && collider.attachedRigidbody == null && collider.GetIl2CppType().Name != "TerrainCollider") colliders.Add(collider);
                huts = ModServices.GroundBuildings.FindHuts(colliders, ModServices.SnowWorld.Mask);
                // Far off, the snow under a high floor is not seen: only the closed insides are cut.
                huts.RemoveAll(hut => !float.IsNaN(hut.Floor));
                if (huts.Count > 0) hutOf = new int[pointsPerSide * pointsPerSide];
            }

            for (int row = 0; row < pointsPerSide; row++)
                for (int column = 0; column < pointsPerSide; column++)
                {
                    int pointIndex = row * pointsPerSide + column;
                    if (hutOf != null) hutOf[pointIndex] = -1;
                    if (float.IsNaN(tile.Ground[pointIndex])) continue;
                    if (hutOf != null)
                        for (int hutIndex = 0; hutIndex < huts.Count; hutIndex++)
                        {
                            float localX, localZ;
                            huts[hutIndex].ToLocal(minX + column * m_Step, minZ + row * m_Step, out localX, out localZ);
                            if (Math.Abs(localX) <= huts[hutIndex].HalfWidth && Math.Abs(localZ) <= huts[hutIndex].HalfDepth) { hutOf[pointIndex] = hutIndex; break; }
                        }
                    if (hutOf != null && hutOf[pointIndex] >= 0) { tile.Slope[pointIndex] = 0f; continue; }
                    float height = tile.Ground[pointIndex];
                    float leftHeight = column > 0 && Has(tile, pointIndex - 1) ? tile.Ground[pointIndex - 1] : height, rightHeight = column < pointsPerSide - 1 && Has(tile, pointIndex + 1) ? tile.Ground[pointIndex + 1] : height;
                    float lowerHeight = row > 0 && Has(tile, pointIndex - pointsPerSide) ? tile.Ground[pointIndex - pointsPerSide] : height, upperHeight = row < pointsPerSide - 1 && Has(tile, pointIndex + pointsPerSide) ? tile.Ground[pointIndex + pointsPerSide] : height;
                    float offsetX = leftHeight - rightHeight, offsetZ = lowerHeight - upperHeight, normalHeight = 2f * m_Step;
                    float normalY = normalHeight / (float)Math.Sqrt(offsetX * offsetX + normalHeight * normalHeight + offsetZ * offsetZ);
                    // The same slope rule as the near chunks: no snow on faces steeper than about 50 degrees.
                    tile.Slope[pointIndex] = SnowMath.Smooth((normalY - BARE_SLOPE_NORMAL) / (FULL_SLOPE_NORMAL - BARE_SLOPE_NORMAL)) * ModServices.GroundBuildings.Mouth(minX + column * m_Step, minZ + row * m_Step, height);
                }

            // Points inside a hut next to snow move onto its wall line, at the snow's height (as in SnowGround).
            if (hutOf != null)
            {
                tile.SnapX = new float[pointsPerSide * pointsPerSide]; tile.SnapZ = new float[pointsPerSide * pointsPerSide];
                for (int pointIndex = 0; pointIndex < pointsPerSide * pointsPerSide; pointIndex++) { tile.SnapX[pointIndex] = float.NaN; tile.SnapZ[pointIndex] = float.NaN; }
                for (int row = 0; row < pointsPerSide; row++)
                    for (int column = 0; column < pointsPerSide; column++)
                    {
                        int pointIndex = row * pointsPerSide + column, hutIndex = hutOf[pointIndex];
                        if (hutIndex < 0) continue;
                        Hut hut = huts[hutIndex];
                        float localX, localZ, offsetX = 0f, offsetZ = 0f; int seen = 0;
                        hut.ToLocal(minX + column * m_Step, minZ + row * m_Step, out localX, out localZ);
                        for (int rowStep = -1; rowStep <= 1; rowStep++)
                            for (int columnStep = -1; columnStep <= 1; columnStep++)
                            {
                                int nextColumn = column + columnStep, nextRow = row + rowStep;
                                if ((columnStep == 0 && rowStep == 0) || nextColumn < 0 || nextRow < 0 || nextColumn >= pointsPerSide || nextRow >= pointsPerSide) continue;
                                int neighbour = nextRow * pointsPerSide + nextColumn;
                                if (hutOf[neighbour] >= 0 || !Has(tile, neighbour)) continue;
                                float nextLocalX, nextLocalZ;
                                hut.ToLocal(minX + nextColumn * m_Step, minZ + nextRow * m_Step, out nextLocalX, out nextLocalZ);
                                offsetX += nextLocalX - localX; offsetZ += nextLocalZ - localZ; seen++;
                            }
                        if (seen == 0) continue;
                        if (Math.Abs(offsetX) >= Math.Abs(offsetZ)) localX = offsetX > 0f ? hut.HalfWidth : -hut.HalfWidth; else localZ = offsetZ > 0f ? hut.HalfDepth : -hut.HalfDepth;
                        hut.ToWorld(localX, localZ, out tile.SnapX[pointIndex], out tile.SnapZ[pointIndex]);
                    }
                tile.HutIn = hutOf;
            }

            TerrainSnow look = ModServices.SnowMaterial.ForRegion(SnowGround.NewVector(minX + m_Tile * 0.5f, 0f, minZ + m_Tile * 0.5f));
            tile.Object = new GameObject($"SeamlessOutdoors_{m_Name}_{tileX}_{tileZ}");
            tile.Mesh = new Mesh { name = tile.Object.name };
            tile.Vertices = new Vector3[pointsPerSide * pointsPerSide];
            tile.Normals = new Vector3[pointsPerSide * pointsPerSide];
            var textureCoords = new Vector2[pointsPerSide * pointsPerSide];
            for (int row = 0; row < pointsPerSide; row++)
                for (int column = 0; column < pointsPerSide; column++)
                {
                    int pointIndex = row * pointsPerSide + column;
                    bool snapped = tile.SnapX != null && !float.IsNaN(tile.SnapX[pointIndex]);
                    var textureCoord = default(Vector2);
                    textureCoord.x = ((snapped ? tile.SnapX[pointIndex] : minX + column * m_Step) - look.OriginX) / look.TileX;
                    textureCoord.y = ((snapped ? tile.SnapZ[pointIndex] : minZ + row * m_Step) - look.OriginZ) / look.TileZ;
                    textureCoords[pointIndex] = textureCoord;
                }
            Redraw(tile, fallen);
            tile.Mesh.uv = textureCoords;
            Cut(tile, m_HoleVersion());
            tile.Object.AddComponent<MeshFilter>().sharedMesh = tile.Mesh;
            var renderer = tile.Object.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = look.Material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            ModServices.SnowWorld.Register(renderer);
            return tile;
        }

        private static bool Has(FarTile tile, int pointIndex) => !float.IsNaN(tile.Ground[pointIndex]);

        private void Redraw(FarTile tile, float fallen)
        {
            int pointsPerSide = TILE_CELLS + 1;
            float minX = tile.TileX * m_Tile, minZ = tile.TileZ * m_Tile;
            float lowest = float.MaxValue;
            for (int pointIndex = 0; pointIndex < tile.Ground.Length; pointIndex++) if (Has(tile, pointIndex)) lowest = Math.Min(lowest, tile.Ground[pointIndex]);
            for (int row = 0; row < pointsPerSide; row++)
                for (int column = 0; column < pointsPerSide; column++)
                {
                    int pointIndex = row * pointsPerSide + column;
                    var vertex = default(Vector3);
                    vertex.x = minX + column * m_Step; vertex.z = minZ + row * m_Step;
                    // As the near chunks: thin snow tucks into the ground so no slivers poke out on slopes.
                    float depth = ModServices.SnowRegionDepth.Soft(fallen * tile.Slope[pointIndex] * (tile.Lie != null ? tile.Lie[pointIndex] : 1f));
                    float sink = Math.Min(m_Sink, depth * (m_Buildings ? MID_SINK_SHARE : HORIZON_SINK_SHARE));
                    vertex.y = Has(tile, pointIndex) ? tile.Ground[pointIndex] + depth - sink - SnowChunk.TUCK * (1f - SnowMath.Smooth(depth / SnowChunk.TUCK_DEPTH)) : lowest;
                    tile.Vertices[pointIndex] = vertex;
                }
            if (tile.SnapX != null)
                for (int row = 0; row < pointsPerSide; row++)
                    for (int column = 0; column < pointsPerSide; column++)
                    {
                        int pointIndex = row * pointsPerSide + column;
                        if (float.IsNaN(tile.SnapX[pointIndex])) continue;
                        float sum = 0f; int seen = 0;
                        for (int rowStep = -1; rowStep <= 1; rowStep++)
                            for (int columnStep = -1; columnStep <= 1; columnStep++)
                            {
                                int nextColumn = column + columnStep, nextRow = row + rowStep;
                                if ((columnStep == 0 && rowStep == 0) || nextColumn < 0 || nextRow < 0 || nextColumn >= pointsPerSide || nextRow >= pointsPerSide) continue;
                                int neighbour = nextRow * pointsPerSide + nextColumn;
                                if (tile.HutIn[neighbour] >= 0 || !Has(tile, neighbour)) continue;
                                sum += tile.Vertices[neighbour].y; seen++;
                            }
                        var vertex = tile.Vertices[pointIndex];
                        vertex.x = tile.SnapX[pointIndex]; vertex.z = tile.SnapZ[pointIndex];
                        if (seen > 0) vertex.y = sum / seen;
                        tile.Vertices[pointIndex] = vertex;
                    }
            for (int row = 0; row < pointsPerSide; row++)
                for (int column = 0; column < pointsPerSide; column++)
                {
                    int pointIndex = row * pointsPerSide + column;
                    float height = tile.Vertices[pointIndex].y;
                    float leftHeight = column > 0 ? tile.Vertices[pointIndex - 1].y : height, rightHeight = column < pointsPerSide - 1 ? tile.Vertices[pointIndex + 1].y : height;
                    float lowerHeight = row > 0 ? tile.Vertices[pointIndex - pointsPerSide].y : height, upperHeight = row < pointsPerSide - 1 ? tile.Vertices[pointIndex + pointsPerSide].y : height;
                    float normalX = leftHeight - rightHeight, normalY = 2f * m_Step, normalZ = lowerHeight - upperHeight;
                    float inverseLength = 1f / (float)Math.Sqrt(normalX * normalX + normalY * normalY + normalZ * normalZ);
                    var normal = default(Vector3); normal.x = normalX * inverseLength; normal.y = normalY * inverseLength; normal.z = normalZ * inverseLength;
                    tile.Normals[pointIndex] = normal;
                }
            tile.Mesh.vertices = tile.Vertices;
            tile.Mesh.normals = tile.Normals;
            tile.Mesh.RecalculateBounds();
            tile.Dirty = false;
            if (tile.TrailQuads.Count > 0) BuildTrails(tile);
        }

        // Quads where the finer layer lies are left out.
        private void Cut(FarTile tile, int version)
        {
            int pointsPerSide = TILE_CELLS + 1;
            float minX = tile.TileX * m_Tile, minZ = tile.TileZ * m_Tile;
            var triangles = new List<int>();
            tile.HasHoles = false;
            tile.TrailQuads.Clear();
            // Which quads are left out or drawn as trails, and what those trails hold. Trails are redrawn only
            // when their own content changes, not whenever a hole or trail version moves.
            long drawn = 17;
            bool trails = m_Trails && m_TrailTiles.Contains(SnowMath.Key(tile.TileX, tile.TileZ));
            for (int row = 0; row < TILE_CELLS; row++)
                for (int column = 0; column < TILE_CELLS; column++)
                {
                    int pointIndex = row * pointsPerSide + column;
                    if (!Has(tile, pointIndex) || !Has(tile, pointIndex + 1) || !Has(tile, pointIndex + pointsPerSide) || !Has(tile, pointIndex + pointsPerSide + 1)) continue;
                    if (m_Hole(minX + (column + 0.5f) * m_Step, minZ + (row + 0.5f) * m_Step)) { tile.HasHoles = true; drawn = drawn * 31 + row * TILE_CELLS + column; continue; }
                    // A trodden block (not against a hut's wall) gets the detailed trail mesh instead.
                    if (trails && ModServices.SnowFineState.Has(tile.TileX * TILE_CELLS + column, tile.TileZ * TILE_CELLS + row) && !Snapped(tile, pointIndex) && !Snapped(tile, pointIndex + 1)
                        && !Snapped(tile, pointIndex + pointsPerSide) && !Snapped(tile, pointIndex + pointsPerSide + 1)) { tile.TrailQuads.Add(row * TILE_CELLS + column); continue; }
                    if (((column + row) & 1) == 0) { triangles.Add(pointIndex); triangles.Add(pointIndex + pointsPerSide); triangles.Add(pointIndex + 1); triangles.Add(pointIndex + 1); triangles.Add(pointIndex + pointsPerSide); triangles.Add(pointIndex + pointsPerSide + 1); }
                    else { triangles.Add(pointIndex); triangles.Add(pointIndex + pointsPerSide); triangles.Add(pointIndex + pointsPerSide + 1); triangles.Add(pointIndex); triangles.Add(pointIndex + pointsPerSide + 1); triangles.Add(pointIndex + 1); }
                }
            tile.HoleVersion = version;
            tile.TrailVersion = ModServices.SnowFineState.Version;
            if (tile.TrailQuads.Count > 0)
            {
                var set = new HashSet<int>(tile.TrailQuads);
                foreach (int quad in tile.TrailQuads)
                {
                    int column = quad % TILE_CELLS, row = quad / TILE_CELLS;
                    FineBlock block = ModServices.SnowFineState.Block(SnowMath.Key(tile.TileX * TILE_CELLS + column, tile.TileZ * TILE_CELLS + row));
                    int open = (TrailNext(tile, set, column - 1, row) ? 1 : 0) | (TrailNext(tile, set, column + 1, row) ? 2 : 0)
                             | (TrailNext(tile, set, column, row - 1) ? 4 : 0) | (TrailNext(tile, set, column, row + 1) ? 8 : 0);
                    drawn = ((drawn * 31 + 4096 + quad) * 31 + (block != null ? block.Revision : 0)) * 31 + open;
                }
            }
            if (drawn == 0) drawn = 1;
            if (drawn == tile.Drawn) return;
            tile.Drawn = drawn;
            tile.Mesh.triangles = triangles.ToArray();
            BuildTrails(tile);
        }

        private static bool Snapped(FarTile tile, int pointIndex) => tile.SnapX != null && !float.IsNaN(tile.SnapX[pointIndex]);

        // Each trodden quad as a 12.5 cm grid on the same two triangles the quad is drawn with (so its edge meets
        // the quads around it), less the snow the steps took out: the trail's trench, seen from afar.
        private const int TRAIL_SUB = 16;

        private const float UNDER_GROUND = 0.05f;
        private void BuildTrails(FarTile tile)
        {
            if (tile.TrailQuads.Count == 0)
            {
                if (tile.TrailObject != null) { UnityEngine.Object.Destroy(tile.TrailObject); UnityEngine.Object.Destroy(tile.TrailMesh); tile.TrailObject = null; tile.TrailMesh = null; }
                return;
            }
            int pointsPerSide = TILE_CELLS + 1, subdivisions = TRAIL_SUB, subPoints = subdivisions + 1, cellsPerStep = SnowFineState.BLOCK / subdivisions;
            TerrainSnow look = ModServices.SnowMaterial.ForRegion(SnowGround.NewVector(CentreX(tile), 0f, CentreZ(tile)));
            var set = new HashSet<int>(tile.TrailQuads);
            var vertices = new List<Vector3>(tile.TrailQuads.Count * subPoints * subPoints);
            var normals = new List<Vector3>(vertices.Capacity);
            var textureCoords = new List<Vector2>(vertices.Capacity);
            var triangles = new List<int>(tile.TrailQuads.Count * subdivisions * subdivisions * 6);
            var heights = new float[subPoints * subPoints];
            var removed = new float[subPoints * subPoints];
            foreach (int quad in tile.TrailQuads)
            {
                int column = quad % TILE_CELLS, row = quad / TILE_CELLS, pointIndex = row * pointsPerSide + column;
                int blockX = tile.TileX * TILE_CELLS + column, blockZ = tile.TileZ * TILE_CELLS + row;
                bool even = ((column + row) & 1) == 0;
                Vector3 vertex00 = tile.Vertices[pointIndex], vertex10 = tile.Vertices[pointIndex + 1], vertex01 = tile.Vertices[pointIndex + pointsPerSide], vertex11 = tile.Vertices[pointIndex + pointsPerSide + 1];
                float ground00 = tile.Ground[pointIndex], ground10 = tile.Ground[pointIndex + 1], ground01 = tile.Ground[pointIndex + pointsPerSide], ground11 = tile.Ground[pointIndex + pointsPerSide + 1];
                // Where the next quad is plain, the edge stays on the plain surface so no slit opens there.
                bool openLeft = TrailNext(tile, set, column - 1, row), openRight = TrailNext(tile, set, column + 1, row);
                bool openBelow = TrailNext(tile, set, column, row - 1), openAbove = TrailNext(tile, set, column, row + 1);
                for (int subRow = 0; subRow < subPoints; subRow++)
                    for (int subColumn = 0; subColumn < subPoints; subColumn++)
                    {
                        float fractionX = subColumn / (float)subdivisions, fractionZ = subRow / (float)subdivisions;
                        int subIndex = subRow * subPoints + subColumn;
                        float baseY = SnowChunk.Triangle(vertex00.y, vertex10.y, vertex01.y, vertex11.y, fractionX, fractionZ, even);
                        float groundY = SnowChunk.Triangle(ground00, ground10, ground01, ground11, fractionX, fractionZ, even);
                        bool pinned = (subColumn == 0 && !openLeft) || (subColumn == subdivisions && !openRight) || (subRow == 0 && !openBelow) || (subRow == subdivisions && !openAbove);
                        float took = pinned ? 0f : Taken(blockX * SnowFineState.BLOCK + subColumn * cellsPerStep, blockZ * SnowFineState.BLOCK + subRow * cellsPerStep);
                        removed[subIndex] = took;
                        heights[subIndex] = took > 0f ? Math.Max(baseY - took, groundY - UNDER_GROUND) : baseY;
                    }
                int firstVertex = vertices.Count;
                float cell = m_Step / subdivisions;
                for (int subRow = 0; subRow < subPoints; subRow++)
                    for (int subColumn = 0; subColumn < subPoints; subColumn++)
                    {
                        int subIndex = subRow * subPoints + subColumn;
                        var point = default(Vector3);
                        point.x = vertex00.x + subColumn * cell; point.z = vertex00.z + subRow * cell; point.y = heights[subIndex];
                        vertices.Add(point);
                        float leftHeight = subColumn > 0 ? heights[subIndex - 1] : heights[subIndex], rightHeight = subColumn < subdivisions ? heights[subIndex + 1] : heights[subIndex];
                        float lowerHeight = subRow > 0 ? heights[subIndex - subPoints] : heights[subIndex], upperHeight = subRow < subdivisions ? heights[subIndex + subPoints] : heights[subIndex];
                        float normalX = (leftHeight - rightHeight) / ((subColumn > 0 ? 1 : 0) + (subColumn < subdivisions ? 1 : 0)), normalZ = (lowerHeight - upperHeight) / ((subRow > 0 ? 1 : 0) + (subRow < subdivisions ? 1 : 0)), normalY = cell;
                        float inverseLength = 1f / (float)Math.Sqrt(normalX * normalX + normalY * normalY + normalZ * normalZ);
                        // Untouched snow shades as the quads around it.
                        float fractionX = subColumn / (float)subdivisions, fractionZ = subRow / (float)subdivisions, carvedShare = SnowMath.Smooth(removed[subIndex] / 0.03f);
                        Vector3 normal00 = tile.Normals[pointIndex], normal10 = tile.Normals[pointIndex + 1], normal01 = tile.Normals[pointIndex + pointsPerSide], normal11 = tile.Normals[pointIndex + pointsPerSide + 1];
                        float baseX = SnowChunk.Triangle(normal00.x, normal10.x, normal01.x, normal11.x, fractionX, fractionZ, even), baseY = SnowChunk.Triangle(normal00.y, normal10.y, normal01.y, normal11.y, fractionX, fractionZ, even), baseZ = SnowChunk.Triangle(normal00.z, normal10.z, normal01.z, normal11.z, fractionX, fractionZ, even);
                        normalX = baseX + (normalX * inverseLength - baseX) * carvedShare; normalY = baseY + (normalY * inverseLength - baseY) * carvedShare; normalZ = baseZ + (normalZ * inverseLength - baseZ) * carvedShare;
                        inverseLength = 1f / (float)Math.Sqrt(normalX * normalX + normalY * normalY + normalZ * normalZ);
                        var normal = default(Vector3); normal.x = normalX * inverseLength; normal.y = normalY * inverseLength; normal.z = normalZ * inverseLength;
                        normals.Add(normal);
                        var textureCoord = default(Vector2); textureCoord.x = (point.x - look.OriginX) / look.TileX; textureCoord.y = (point.z - look.OriginZ) / look.TileZ;
                        textureCoords.Add(textureCoord);
                    }
                for (int subRow = 0; subRow < subdivisions; subRow++)
                    for (int subColumn = 0; subColumn < subdivisions; subColumn++)
                    {
                        int corner = firstVertex + subRow * subPoints + subColumn;
                        if (((blockX * subdivisions + subColumn + blockZ * subdivisions + subRow) & 1) == 0) { triangles.Add(corner); triangles.Add(corner + subPoints); triangles.Add(corner + 1); triangles.Add(corner + 1); triangles.Add(corner + subPoints); triangles.Add(corner + subPoints + 1); }
                        else { triangles.Add(corner); triangles.Add(corner + subPoints); triangles.Add(corner + subPoints + 1); triangles.Add(corner); triangles.Add(corner + subPoints + 1); triangles.Add(corner + 1); }
                    }
            }
            if (tile.TrailObject == null)
            {
                tile.TrailObject = new GameObject(tile.Object.name + "_Trails");
                tile.TrailMesh = new Mesh { name = tile.TrailObject.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                tile.TrailObject.AddComponent<MeshFilter>().sharedMesh = tile.TrailMesh;
                var renderer = tile.TrailObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = look.Material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = true;
                ModServices.SnowWorld.Register(renderer);
            }
            tile.TrailMesh.Clear();
            tile.TrailMesh.vertices = vertices.ToArray();
            tile.TrailMesh.normals = normals.ToArray();
            tile.TrailMesh.uv = textureCoords.ToArray();
            tile.TrailMesh.triangles = triangles.ToArray();
            tile.TrailMesh.RecalculateBounds();
        }

        // The quad beside is drawn as a trail too (in this tile, or one of the next tile's that would be).
        private bool TrailNext(FarTile tile, HashSet<int> set, int column, int row)
        {
            if (column >= 0 && row >= 0 && column < TILE_CELLS && row < TILE_CELLS) return set.Contains(row * TILE_CELLS + column);
            int blockX = tile.TileX * TILE_CELLS + column, blockZ = tile.TileZ * TILE_CELLS + row;
            return ModServices.SnowFineState.Has(blockX, blockZ) && !m_Hole((blockX + 0.5f) * m_Step, (blockZ + 0.5f) * m_Step);
        }

        // Snow the steps took out around a fine cell, averaged so the 12.5 cm grid reads the boot holes as a trench.
        private static float Taken(int fineColumn, int fineRow)
        {
            float sum = 0f;
            for (int offsetZ = -2; offsetZ <= 2; offsetZ += 2)
                for (int offsetX = -2; offsetX <= 2; offsetX += 2)
                    sum += Math.Max(0f, ModServices.SnowFineState.Removed(fineColumn + offsetX, fineRow + offsetZ));
            return sum / 9f;
        }

        private static void Destroy(FarTile tile)
        {
            if (tile.Object != null) UnityEngine.Object.Destroy(tile.Object);
            if (tile.Mesh != null) UnityEngine.Object.Destroy(tile.Mesh);
            if (tile.TrailObject != null) UnityEngine.Object.Destroy(tile.TrailObject);
            if (tile.TrailMesh != null) UnityEngine.Object.Destroy(tile.TrailMesh);
        }

        // The tiles over this box go; the next scan builds them again.
        public void DropOver(float minX, float minZ, float maxX, float maxZ)
        {
            var gone = new List<long>();
            foreach (var pair in m_Tiles)
            {
                float x = CentreX(pair.Value), z = CentreZ(pair.Value), half = m_Tile * 0.5f;
                if (x + half >= minX && x - half <= maxX && z + half >= minZ && z - half <= maxZ) gone.Add(pair.Key);
            }
            // A half-built tile was read from the old ground.
            m_Job = null;
            m_ScanAt = 0f;
            if (gone.Count == 0) return;
            foreach (long key in gone) { Destroy(m_Tiles[key]); m_Tiles.Remove(key); }
            m_ScanAt = 0f;
            Version++;
        }

        public void DropAll()
        {
            m_Job = null;
            m_Missing.Clear();
            m_ScanAt = 0f;
            if (m_Tiles.Count == 0) return;
            foreach (FarTile tile in m_Tiles.Values) Destroy(tile);
            m_Tiles.Clear();
            m_Missing.Clear();
            m_ShownFallen = -1f;
            Version++;
        }
    }
}
