using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Snow on objects: baked caps in three thicknesses; copies standing alike share one mesh, reshaped with depth.
    // Only caps near the player are shaped, on a per-frame budget. House roofs are handled by SnowRoofs.
    internal class SnowCaps
    {
        // A cap comes in once the snow reaches this share of its thinnest stage (from nothing it would be ragged).
        internal const float SHOW_AT = 0.6f, RESHAPE_STEP = 0.01f, SWITCH_EVERY = 0.4f, KEEP_PAST = 8f;
        private const float SETTLE_SECONDS = 3f, CHECK_EVERY = 2f;
        // New objects made per show/hide pass, and how soon the next pass comes while some still wait,
        // to spread the cost over frames.
        private const int CREATE_PER_PASS = 20;
        internal const float SWITCH_SOON = 0.05f;
        private const float ROOF_REACH = 8f;         // a building this near over a piece shelters it: no snow on it
        private const int LOOKS_PER_PASS = 60;       // pieces looked over for a roof above them per pass
        // A bigger thing is seen from farther off, and its snow with it: a piece shows out to PER_RADIUS times its
        // radius (never nearer than CapSnowDistance, never past FAR_MOST), so it comes in only a few pixels big.
        private const float PER_RADIUS = 200f, FAR_MOST = 800f;
        private const int WARM_CREATE_PER_PASS = 120;
        // Each pass spends no more than this looking pieces over (rays) and making their objects (at least one each).
        private const double LOOK_BUDGET_MS = 1.5, CREATE_BUDGET_MS = 1.5;
        internal volatile Exception m_PrepareError;

        internal List<ObjectCap> m_Caps;
        private HashSet<string> m_Families;
        internal readonly List<CapPiece> m_Pieces = new List<CapPiece>();
        private Material m_Material;
        private IntPtr m_MaterialOf;
        internal TerrainSnow m_Look;
        internal float m_SwitchAt, m_CheckAt, m_ScanAt = -1f;
        private int m_Lists = -1, m_Scenes = -1, m_Unfit;
        internal bool m_Failed;

        public bool Hidden;          // the benchmark and the debug key
        public int ShownPieces, ShownTriangles;
        public double ReshapeMsMax, SwitchMsMax;

        public void Update(Vector3 player, float fallen)
        {
            if (m_Failed || !SeamlessOutdoorsMod.CapSnow.Value) { DropAll(); return; }
            try
            {
                if (m_Caps == null) CapLibrary.Load();
                if (m_PrepareError != null) throw new InvalidOperationException("a cap could not be unpacked", m_PrepareError);
                float now = Time.realtimeSinceStartup;

                // Scenes and instanced art come in after the region does: look again once they have stopped changing.
                if (now >= m_CheckAt)
                {
                    m_CheckAt = now + CHECK_EVERY;
                    var list = RenderObjectInstance.s_RenderObjectInstanceList;
                    int lists = list != null ? list.Count : 0, scenes = UnityEngine.SceneManagement.SceneManager.sceneCount;
                    if (lists != m_Lists || scenes != m_Scenes) { m_Lists = lists; m_Scenes = scenes; m_ScanAt = now + SETTLE_SECONDS; }
                }
                if (m_ScanAt >= 0f && (now >= m_ScanAt || ModServices.SnowWorld.Priming)) { m_ScanAt = -1f; Scan(); m_SwitchAt = 0f; }
                if (m_Pieces.Count == 0) return;

                float depth = Math.Min(fallen, ModServices.SnowRegionDepth.Max);
                m_Look = ModServices.SnowMaterial.ForRegion(player);     // the caps' texture mapping needs its tiling
                ModServices.CapShaper.Reshape(depth);
                if (now >= m_SwitchAt || ModServices.SnowWorld.Priming) { m_SwitchAt = now + SWITCH_EVERY; Switch(player); }
            }
            catch (Exception exception)
            {
                m_Failed = true;
                MelonLogger.Error("Object snow off: " + exception);
                DropAll();
            }
        }

        public void ShowNow() => m_SwitchAt = 0f;

        // The things that get snow, by their meshes' names without the detail level: their built-in snow goes.
        public HashSet<string> Families
        {
            get
            {
                if (m_Caps == null || m_Failed) return null;
                if (m_Families == null)
                {
                    m_Families = new HashSet<string>();
                    foreach (ObjectCap cap in m_Caps) m_Families.Add(SnowVanilla.Family(cap.MeshName));
                }
                return m_Families;
            }
        }

        public void DropAll()
        {
            foreach (CapPiece piece in m_Pieces) { if (piece.Object != null) UnityEngine.Object.Destroy(piece.Object); if (piece.Own != null) UnityEngine.Object.Destroy(piece.Own); }
            m_Pieces.Clear();
            if (m_Caps != null)
                foreach (ObjectCap cap in m_Caps)
                {
                    if (cap.Mesh != null) UnityEngine.Object.Destroy(cap.Mesh);
                    cap.Mesh = null; cap.Shaped = -1f; cap.Visible = false;
                    cap.Prepared = false; cap.Queued = false;
                    cap.Indices = null; cap.From = null; cap.Mapped = null; cap.Places = null; cap.Stages[0] = cap.Stages[1] = cap.Stages[2] = null;
                }
            if (m_Material != null) UnityEngine.Object.Destroy(m_Material);
            m_Material = null; m_MaterialOf = IntPtr.Zero;
            m_ScanAt = -1f; m_CheckAt = 0f; m_Lists = m_Scenes = -1;
            ShownPieces = ShownTriangles = 0;
        }

        private const int MATRIX_BYTES = 64;
        // ---- Where the caps' meshes stand in the region.

        // tradedOnly: only the instanced art is read again, as standing objects from the last scan can only go.
        // This avoids a long search of every mesh in the scene.
        private void Scan(bool tradedOnly = false)
        {
            var watch = Stopwatch.StartNew();
            var before = tradedOnly ? new List<CapPiece>(m_Pieces) : null;
            // Standing pieces are handed to the new list, so object snow does not blink when a scene loads.
            var standing = new Dictionary<(ObjectCap, int, int, int), CapPiece>();
            foreach (CapPiece piece in m_Pieces)
                if (piece.Object != null && !standing.TryAdd(PlaceKey(piece), piece)) UnityEngine.Object.Destroy(piece.Object);
            m_Pieces.Clear();
            var byMesh = new Dictionary<string, List<ObjectCap>>();
            var counts = new HashSet<int>();
            foreach (ObjectCap cap in m_Caps)
            {
                string key = cap.MeshName + "#" + cap.MeshVertices;
                List<ObjectCap> ways;
                if (!byMesh.TryGetValue(key, out ways)) byMesh[key] = ways = new List<ObjectCap>();
                ways.Add(cap);
                counts.Add(cap.MeshVertices);
                cap.Placed = 0;
            }
            m_Unfit = 0;
            var taken = new HashSet<(IntPtr, int, int, int)>();
            // By a mesh's pointer, so each of the region's many meshes has its name read only once.
            var known = new Dictionary<IntPtr, List<ObjectCap>>();
            Func<Mesh, List<ObjectCap>> capsOf = mesh =>
            {
                List<ObjectCap> ways;
                if (known.TryGetValue(mesh.Pointer, out ways)) return ways;
                int vertices = mesh.vertexCount;
                // The docks wear the walkable deck layer instead (SnowDeck).
                if (counts.Contains(vertices) && !SnowDeck.Replaces(mesh.name) && !CapClipper.InsidePart(mesh.name)) byMesh.TryGetValue(mesh.name.Replace(" Instance", "") + "#" + vertices, out ways);
                // A name and a point count are not the mesh: the mid rock comes 5 m and 18 m big under both. Only
                // caps baked from a mesh of this very size may lie on it.
                if (ways != null)
                {
                    Vector3 size = mesh.bounds.size;
                    ways = ways.FindAll(way => SameSize(way.MeshSize, size));
                    if (ways.Count == 0) ways = null;
                }
                known[mesh.Pointer] = ways;
                return ways;
            };

            // Instanced art first, with matrices read from the GPU draw buffer (CPU copies can hold NaN).
            var list = RenderObjectInstance.s_RenderObjectInstanceList;
            for (int listIndex = 0; list != null && listIndex < list.Count; listIndex++)
            {
                try
                {
                    var batches = list[listIndex] != null ? list[listIndex].m_Batches : null;
                    if (batches == null || batches.m_Names == null) continue;
                    var buffer = batches.m_Objects.m_InstancedMatrices;
                    if (buffer == null || buffer.count == 0) continue;
                    Il2CppStructArray<Matrix4x4> matrices = null;
                    for (int nameIndex = 0; nameIndex < batches.m_Names.Count; nameIndex++)
                    {
                        var renderInfo = batches.m_Batches.m_RenderInfos[nameIndex];
                        if (renderInfo == null || renderInfo.m_Mesh == null) continue;
                        List<ObjectCap> ways = capsOf(renderInfo.m_Mesh);
                        if (ways == null) continue;
                        if (matrices == null)
                        {
                            matrices = new Il2CppStructArray<Matrix4x4>(buffer.count);
                            buffer.InternalGetData(new Il2CppSystem.Array(matrices.Pointer), 0, 0, buffer.count, MATRIX_BYTES);
                        }
                        int start = batches.m_Batches.m_StartIndexes[nameIndex], count = batches.m_Batches.m_ObjectCounts[nameIndex];
                        Span<Matrix4x4> read = matrices.AsSpan();
                        for (int instanceIndex = start; instanceIndex < start + count && instanceIndex < read.Length; instanceIndex++)
                        {
                            Matrix4x4 matrix = read[instanceIndex];
                            if (Math.Abs(matrix.m33 - 1f) < 0.01f) Place(ways, renderInfo.m_Mesh.Pointer, matrix, null, taken);
                        }
                    }
                }
                catch (Exception exception) { MelonLogger.Warning("Object snow, instanced art not read: " + exception.Message); }
            }
            int instanced = m_Pieces.Count;

            if (tradedOnly)
                foreach (CapPiece old in before)
                {
                    if (!old.HasSource || old.Source == null || !old.Source.enabled || !taken.Add(old.Taken)) continue;
                    m_Pieces.Add(new CapPiece
                    {
                        Cap = old.Cap, Position = old.Position, Rotation = old.Rotation, Scale = old.Scale, Centre = old.Centre,
                        Radius = old.Radius, Source = old.Source, HasSource = true, Taken = old.Taken,
                    });
                    old.Cap.Placed++;
                }
            else foreach (var filter in UnityEngine.Object.FindObjectsOfType<MeshFilter>())
            {
                if (filter == null) continue;
                Mesh mesh = filter.sharedMesh;
                if (mesh == null) continue;
                List<ObjectCap> ways = capsOf(mesh);
                if (ways == null) continue;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (renderer != null && renderer.enabled) Place(ways, mesh.Pointer, filter.transform.localToWorldMatrix, renderer, taken);
            }

            LeaveFiresBare(tradedOnly);

            foreach (CapPiece piece in m_Pieces)
            {
                CapPiece old;
                if (!standing.Remove(PlaceKey(piece), out old)) continue;
                piece.Object = old.Object; piece.IsShown = old.IsShown; piece.Looked = old.Looked; piece.Sheltered = old.Sheltered; piece.Active = old.Active;
                piece.Cars = old.Cars; piece.Insides = old.Insides; piece.Own = old.Own; piece.OwnShaped = old.OwnShaped;
                piece.Object.transform.rotation = piece.Rotation;
                piece.Object.transform.localScale = piece.Scale;
            }
            foreach (CapPiece left in standing.Values) { UnityEngine.Object.Destroy(left.Object); if (left.Own != null) UnityEngine.Object.Destroy(left.Own); }

            int used = 0;
            foreach (ObjectCap cap in m_Caps) if (cap.Placed > 0) used++;
            MelonLogger.Msg($"Object snow: {m_Pieces.Count} pieces ({instanced} instanced) wear {used} of {m_Caps.Count} caps; "
                          + $"{m_Unfit} copies stand like none of the baked ones. Scan {watch.Elapsed.TotalMilliseconds:F0} ms.");
        }

        // Places the game set up for a fire (barrels, ringed fire pits) get no snow of ours: nothing small close about
        // one is capped.
        private const float FIRE_ROUND = 1.2f, FIRE_HIGH = 1.5f, FIRE_THING = 2f;
        // Where the fires are, from the last full scan: the search of every object for them (hidden ones too) is
        // a long one, and fire places do not move.
        private readonly List<Vector3> m_Fires = new List<Vector3>();

        private void LeaveFiresBare(bool known)
        {
            var fires = m_Fires;
            if (!known)
            {
                fires.Clear();
                foreach (var fire in UnityEngine.Object.FindObjectsOfType<Fire>(true))
                    if (fire != null) fires.Add(fire.transform.position);
            }
            if (fires.Count == 0) return;
            m_Pieces.RemoveAll(piece =>
            {
                if (piece.Radius > FIRE_THING) return false;
                foreach (var fire in fires)
                {
                    float offsetX = piece.Position.x - fire.x, offsetZ = piece.Position.z - fire.z;
                    if (offsetX * offsetX + offsetZ * offsetZ < FIRE_ROUND * FIRE_ROUND && Math.Abs(piece.Position.y - fire.y) < FIRE_HIGH) return true;
                }
                return false;
            });
        }

        private static (ObjectCap, int, int, int) PlaceKey(CapPiece piece) =>
            (piece.Cap, (int)Math.Round(piece.Position.x * 20f), (int)Math.Round(piece.Position.y * 20f), (int)Math.Round(piece.Position.z * 20f));

        private void Place(List<ObjectCap> ways, IntPtr mesh, Matrix4x4 matrix, MeshRenderer source, HashSet<(IntPtr, int, int, int)> taken)
        {
            float scaleX = (float)Math.Sqrt(matrix.m00 * matrix.m00 + matrix.m10 * matrix.m10 + matrix.m20 * matrix.m20);
            float scaleY = (float)Math.Sqrt(matrix.m01 * matrix.m01 + matrix.m11 * matrix.m11 + matrix.m21 * matrix.m21);
            float scaleZ = (float)Math.Sqrt(matrix.m02 * matrix.m02 + matrix.m12 * matrix.m12 + matrix.m22 * matrix.m22);
            if (!(scaleX > 1e-4f && scaleY > 1e-4f && scaleZ > 1e-4f)) return;
            var spot = (mesh, (int)Math.Round(matrix.m03 * 5f), (int)Math.Round(matrix.m13 * 5f), (int)Math.Round(matrix.m23 * 5f));
            if (!taken.Add(spot)) return;

            // The way that is up for this copy, in the mesh's own space: it must be near a baked one's (turning
            // about the vertical changes nothing). Of those near enough, the nearest.
            float upX = matrix.m10 / (scaleX * scaleX), upY = matrix.m11 / (scaleY * scaleY), upZ = matrix.m12 / (scaleZ * scaleZ);
            float length = Math.Max((float)Math.Sqrt(upX * upX + upY * upY + upZ * upZ), 1e-9f);
            float most = SeamlessOutdoorsMod.CapSnowScaleRange.Value;
            float least = (float)Math.Cos(SeamlessOutdoorsMod.CapSnowTilt.Value * Math.PI / 180.0);
            ObjectCap cap = null;
            float best = least;
            foreach (ObjectCap way in ways)
            {
                float lean = (upX * way.UpAxis.x + upY * way.UpAxis.y + upZ * way.UpAxis.z) / length;
                if (lean < best || !Near(scaleX, way.Scale.x, most) || !Near(scaleY, way.Scale.y, most) || !Near(scaleZ, way.Scale.z, most)) continue;
                best = lean; cap = way;
            }
            if (cap == null) { m_Unfit++; return; }

            // A mirrored copy: one axis turned over, which Unity draws with the faces the right way out.
            float determinant = matrix.m00 * (matrix.m11 * matrix.m22 - matrix.m12 * matrix.m21) - matrix.m01 * (matrix.m10 * matrix.m22 - matrix.m12 * matrix.m20) + matrix.m02 * (matrix.m10 * matrix.m21 - matrix.m11 * matrix.m20);
            Vector3 forward = SnowGround.NewVector(matrix.m02 / scaleZ, matrix.m12 / scaleZ, matrix.m22 / scaleZ), upward = SnowGround.NewVector(matrix.m01 / scaleY, matrix.m11 / scaleY, matrix.m21 / scaleY);
            CapPiece piece = new CapPiece
            {
                Cap = cap,
                Position = SnowGround.NewVector(matrix.m03, matrix.m13, matrix.m23),
                Rotation = Quaternion.LookRotation(forward, upward),
                Scale = SnowGround.NewVector(determinant < 0f ? -scaleX : scaleX, scaleY, scaleZ),
                Centre = matrix.MultiplyPoint3x4(cap.Centre),
                Radius = cap.Radius * Math.Max(scaleX, Math.Max(scaleY, scaleZ)),
                Source = source,
                HasSource = source != null,
                Taken = spot,
            };
            m_Pieces.Add(piece);
            cap.Placed++;
        }

        private static bool SameSize(Vector3 baked, Vector3 size)
        {
            float slack = Math.Max(0.02f * Math.Max(baked.x, Math.Max(baked.y, baked.z)), 0.001f);
            return Math.Abs(baked.x - size.x) <= slack && Math.Abs(baked.y - size.y) <= slack && Math.Abs(baked.z - size.z) <= slack;
        }

        private static bool Near(float scale, float baked, float most) => scale <= baked * most && scale >= baked / most;
        internal readonly SnowUpload m_Upload = new SnowUpload();

        private Material CapMaterial(Vector3 position)
        {
            TerrainSnow look = ModServices.SnowMaterial.ForRegion(position);
            if (m_Material != null && m_MaterialOf == look.Material.Pointer) return m_Material;
            if (m_Material != null) UnityEngine.Object.Destroy(m_Material);
            m_Material = new Material(look.Material) { name = "SeamlessOutdoors_CapSnow", enableInstancing = true };
            m_Material.hideFlags = HideFlags.DontUnloadUnusedAsset;
            m_MaterialOf = look.Material.Pointer;
            foreach (CapPiece piece in m_Pieces) if (piece.Object != null) piece.Object.GetComponent<MeshRenderer>().sharedMaterial = m_Material;
            return m_Material;
        }

        // ---- Which pieces show: those near enough, whose object is still there.

        // The game swaps most objects for instanced art shortly after loading. When many vanish at once,
        // rescan before hiding any piece, so standing ones do not blink.
        private const int TRADED = 50;
        private const float TRADE_WATCH_SECONDS = 20f;    // only this long after the loading screen
        private float m_WatchUntil;

        private void LookAgainIfTraded()
        {
            if (ModServices.SnowWorld.Priming) { m_WatchUntil = Time.realtimeSinceStartup + TRADE_WATCH_SECONDS; return; }
            if (Time.realtimeSinceStartup > m_WatchUntil) return;
            int gone = 0;
            foreach (CapPiece piece in m_Pieces)
                if (piece.HasSource && piece.Source == null && ++gone > TRADED) break;
            if (gone <= TRADED) return;
            Scan(true);
            ModServices.SnowVanilla.Rescan();
            ModServices.SnowRoofs.Traded();
        }

        private const double WARMING_BUDGET_FACTOR = 2.0;
        private void Switch(Vector3 player)
        {
            LookAgainIfTraded();
            var watch = Stopwatch.StartNew();
            float reach = SeamlessOutdoorsMod.CapSnowDistance.Value;
            int shown = 0, triangles = 0, made = 0, looked = 0;
            long lookTicks = 0, madeTicks = 0;
            int clipped = 0;
            double millisecondsPerTick = 1000.0 / Stopwatch.Frequency;
            double createBudget = ModServices.SnowWorld.Warming ? WARMING_BUDGET_FACTOR * CREATE_BUDGET_MS : CREATE_BUDGET_MS;
            bool waiting = false;
            foreach (ObjectCap cap in m_Caps) cap.Near = false;
            foreach (CapPiece piece in m_Pieces)
            {
                float offsetX = piece.Centre.x - player.x, offsetY = piece.Centre.y - player.y, offsetZ = piece.Centre.z - player.z;
                float far = (float)Math.Sqrt(offsetX * offsetX + offsetY * offsetY + offsetZ * offsetZ) - piece.Radius;
                float mine = Math.Max(reach, Math.Min(piece.Radius * PER_RADIUS, FAR_MOST));
                bool near = far <= (piece.IsShown ? mine + KEEP_PAST : mine);
                if (near && !piece.Looked)
                {
                    if (ModServices.SnowWorld.Priming || (looked < LOOKS_PER_PASS && (looked == 0 || lookTicks * millisecondsPerTick < LOOK_BUDGET_MS)))
                    {
                        long start = Stopwatch.GetTimestamp();
                        piece.Looked = true; piece.Sheltered = UnderRoof(piece); piece.Cars = CapClipper.CarsInReach(piece); piece.Insides = CapClipper.InsidesInReach(piece); looked++;
                        lookTicks += Stopwatch.GetTimestamp() - start;
                    }
                    else waiting = true;
                }
                near = near && piece.Looked && !piece.Sheltered;
                if (near) piece.Cap.Near = true;
                bool isShown = near && !Hidden && ModServices.SnowWorld.Shown && piece.Cap.Visible && piece.Cap.Mesh != null;
                // Cut down, picked up or switched off with its object (a broken-down limb).
                if (isShown && piece.HasSource) isShown = piece.Source != null && piece.Source.enabled && piece.Source.gameObject.activeInHierarchy;
                // With no snow yet they are made behind the loading screen all the same, and left switched off.
                if (!isShown && ModServices.SnowWorld.Priming && !ModServices.SnowWorld.Shown && near && piece.Cap.Mesh != null && piece.Object == null)
                {
                    piece.Object = Create(piece); piece.OwnSet = false;
                    piece.Object.SetActive(false);
                    piece.Active = false;
                }
                if (isShown && piece.Object == null)
                {
                    if (ModServices.SnowWorld.Priming || (made < (ModServices.SnowWorld.Warming ? WARM_CREATE_PER_PASS : CREATE_PER_PASS) && (made == 0 || madeTicks * millisecondsPerTick < createBudget)))
                    {
                        long start = Stopwatch.GetTimestamp();
                        piece.Object = Create(piece); piece.Active = true; piece.OwnSet = false; made++;
                        madeTicks += Stopwatch.GetTimestamp() - start;
                    }
                    else { isShown = false; waiting = true; }
                }
                if (piece.Object != null && piece.Active != isShown) { piece.Object.SetActive(isShown); piece.Active = isShown; }
                if (isShown && (piece.Cars != null || piece.Insides != null))
                {
                    // Cut again as the snow deepens, one a pass (a big rock's takes some 8 ms); the first cut at once,
                    // so no snow ever shows inside.
                    bool stale = piece.Own == null || piece.OwnShaped != piece.Cap.Shaped;
                    if (stale && (piece.Own == null || clipped == 0 || ModServices.SnowWorld.Priming)) { ModServices.CapClipper.Clip(piece); clipped++; piece.OwnSet = false; }
                    if (!piece.OwnSet) { piece.Object.GetComponent<MeshFilter>().sharedMesh = piece.Own; piece.OwnSet = true; }
                }
                piece.IsShown = isShown;
                if (isShown) { shown++; triangles += piece.Cap.Triangles; }
            }
            if (waiting) m_SwitchAt = Time.realtimeSinceStartup + SWITCH_SOON;
            ShownPieces = shown; ShownTriangles = triangles;
            SwitchMsMax = Math.Max(SwitchMsMax, watch.Elapsed.TotalMilliseconds);
        }

        private const float ROOF_RAY_LIFT = 1.5f;
        // Standing under a building (in a barn, a shed, a porch): no snow falls on it. Only buildings count; the
        // ray starts over the cap, so the thing's own shape is not in its way.
        private static bool UnderRoof(CapPiece piece)
        {
            Vector3 from = SnowGround.NewVector(piece.Centre.x, piece.Centre.y + Math.Min(piece.Radius, ROOF_RAY_LIFT) + 0.1f, piece.Centre.z);
            RaycastHit hit;
            if (!Physics.Raycast(from, Vector3.up, out hit, ROOF_REACH, ModServices.SnowWorld.Mask, QueryTriggerInteraction.Ignore)) return false;
            Transform transform = hit.collider != null ? hit.collider.transform : null;
            for (int level = 0; transform != null && level < 4; level++, transform = transform.parent)
                if (transform.name.StartsWith("STR_") && ModServices.SnowRoofs.IsHouse(transform.name)) return true;
            return false;
        }

        private GameObject Create(CapPiece piece)
        {
            var pieceObject = new GameObject("SeamlessOutdoors_Cap");
            pieceObject.transform.position = piece.Position;
            pieceObject.transform.rotation = piece.Rotation;
            pieceObject.transform.localScale = piece.Scale;
            pieceObject.AddComponent<MeshFilter>().sharedMesh = piece.Cap.Mesh;
            var renderer = pieceObject.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.sharedMaterial = CapMaterial(piece.Position);
            return pieceObject;
        }

        public int PieceCount => m_Pieces.Count;

        // For the drawing ahead behind the loading screen (SnowWorld.WarmUp): every made piece switched on, and back.
        public List<GameObject> AllOn()
        {
            var switched = new List<GameObject>();
            foreach (CapPiece piece in m_Pieces)
                if (piece.Object != null && !piece.Active) { piece.Object.SetActive(true); switched.Add(piece.Object); }
            return switched;
        }

        public static void BackOff(List<GameObject> switched)
        {
            foreach (var pieceObject in switched) if (pieceObject != null) pieceObject.SetActive(false);
        }
    }
}
