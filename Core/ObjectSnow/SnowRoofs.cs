using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Thickens the game's own roof snow with depth: only the upper side rises, so it never leaves the roof.
    // In snow-only meshes, pieces lying wholly low are hidden with the rest of the game's snow.
    internal class SnowRoofs
    {
        private const float HIGH_OVER_GROUND = 1.8f, RESHAPE_STEP = 0.01f, WELD = 1000f;
        private const float SETTLE_SECONDS = 4f, CHECK_EVERY = 2f;
        private readonly string[] m_Houses = { "Cabin", "CampOffice", "CampTrailer", "ForestryLookout", "HuntersBlind",
                                                      "Lodge", "House", "Farm", "Trailer", "barn", "Outhouse" };
        private readonly string[] m_NotRoofs = { "Steps", "SnowBottom", "Debris", "Shelter", "Icicle", "Shadow", "Interior" };

        private readonly Dictionary<IntPtr, RoofPiece> m_Roofs = new Dictionary<IntPtr, RoofPiece>();
        private readonly HashSet<IntPtr> m_NotOne = new HashSet<IntPtr>();
        private float m_CheckAt, m_ScanAt = -1f, m_Shaped = -1f;
        private int m_Lists = -1, m_Scenes = -1;
        private bool m_Failed;

        public bool IsHouse(string name)
        {
            foreach (string word in m_NotRoofs)
                if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return false;
            foreach (string word in m_Houses)
                if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        // Buildings can only vanish when art turns instanced: gone ones are dropped and studied meshes kept.
        public void Traded()
        {
            if (m_Failed) return;
            foreach (RoofPiece roof in m_Roofs.Values)
                for (int index = roof.Users.Count - 1; index >= 0; index--)
                {
                    MeshFilter user = roof.Users[index];
                    if (user != null && user.gameObject.activeInHierarchy) continue;
                    if (user != null) user.sharedMesh = roof.Original;
                    roof.Users.RemoveAt(index);
                }
            var list = RenderObjectInstance.s_RenderObjectInstanceList;
            m_Lists = list != null ? list.Count : 0;
            m_Scenes = UnityEngine.SceneManagement.SceneManager.sceneCount;
            m_ScanAt = -1f;
        }

        public void Update(float fallen)
        {
            if (m_Failed || SeamlessOutdoorsMod.RoofSnowRise.Value <= 0f) { Restore(); return; }
            try
            {
                float now = Time.realtimeSinceStartup;
                if (now >= m_CheckAt)
                {
                    m_CheckAt = now + CHECK_EVERY;
                    var list = RenderObjectInstance.s_RenderObjectInstanceList;
                    int lists = list != null ? list.Count : 0, scenes = UnityEngine.SceneManagement.SceneManager.sceneCount;
                    if (lists != m_Lists || scenes != m_Scenes) { m_Lists = lists; m_Scenes = scenes; m_ScanAt = now + SETTLE_SECONDS; }
                }
                if (m_ScanAt >= 0f && (now >= m_ScanAt || ModServices.SnowWorld.Priming)) { m_ScanAt = -1f; Scan(); m_Shaped = -1f; }

                float rise = Math.Min(Math.Max(0f, fallen), SeamlessOutdoorsMod.RoofSnowRise.Value);
                if (m_Shaped >= 0f && Math.Abs(rise - m_Shaped) < RESHAPE_STEP) return;
                m_Shaped = rise;
                foreach (RoofPiece roof in m_Roofs.Values) Shape(roof, rise);
            }
            catch (Exception exception)
            {
                m_Failed = true;
                MelonLogger.Error("Roof snow left as it is: " + exception);
                Restore();
            }
        }

        public void Restore()
        {
            PutBack();
            m_ScanAt = -1f; m_CheckAt = 0f; m_Lists = m_Scenes = -1;
        }

        private void PutBack()
        {
            foreach (RoofPiece roof in m_Roofs.Values)
            {
                foreach (var user in roof.Users)
                    if (user != null) user.sharedMesh = roof.Original;
                if (roof.Thick != null) UnityEngine.Object.Destroy(roof.Thick);
            }
            m_Roofs.Clear();
            m_NotOne.Clear();
            m_Shaped = -1f;
        }

        private void Scan()
        {
            // Everything back first, so the meshes looked at are the game's own.
            PutBack();
            var watch = Stopwatch.StartNew();
            int buildings = 0;
            foreach (var filter in UnityEngine.Object.FindObjectsOfType<MeshFilter>())
            {
                if (filter == null) continue;
                Mesh mesh = filter.sharedMesh;
                if (mesh == null) continue;
                string name = filter.gameObject.name;
                if (!(name.StartsWith("STR_") || name.StartsWith("barn") || name.IndexOf("Outhouse", StringComparison.OrdinalIgnoreCase) >= 0)
                    || !IsHouse(name)) continue;
                IntPtr key = mesh.Pointer;
                RoofPiece roof;
                if (!m_Roofs.TryGetValue(key, out roof))
                {
                    if (m_NotOne.Contains(key)) continue;
                    var renderer = filter.GetComponent<MeshRenderer>();
                    if (renderer == null) continue;
                    try { roof = Study(mesh, renderer.sharedMaterials, filter.transform); }
                    catch (Exception exception) { MelonLogger.Warning($"Roof snow of {name} left as it is: {exception.Message}"); }
                    if (roof == null) { m_NotOne.Add(key); continue; }
                    m_Roofs[key] = roof;
                }
                roof.Users.Add(filter);
                buildings++;
            }
            int put = 0;
            foreach (RoofPiece piece in m_Roofs.Values) if (piece.Gone.Length > 0) put++;
            MelonLogger.Msg($"Roof snow: {buildings} building parts, {m_Roofs.Count} meshes ({put} with low snow pieces put away), studied in {watch.Elapsed.TotalMilliseconds:F0} ms.");
        }

        // Which points of this mesh rise, and how: null if it has no roof snow.
        private static RoofPiece Study(Mesh mesh, Il2CppReferenceArray<Material> materials, Transform stands)
        {
            if (!mesh.isReadable || materials == null) return null;
            var snowParts = new List<int>();
            for (int subMeshIndex = 0; subMeshIndex < Math.Min(mesh.subMeshCount, materials.Length); subMeshIndex++)
            {
                if (materials[subMeshIndex] == null) continue;
                string material = materials[subMeshIndex].name;
                if (material.StartsWith("TRN_Snow") || material.StartsWith("TRN_GroundSnow")) snowParts.Add(subMeshIndex);
            }
            if (snowParts.Count == 0) return null;

            var points = mesh.vertices;
            int count = points.Length;
            Matrix4x4 toWorld = stands.localToWorldMatrix;
            var rest = new Vector3[count];
            var world = new Vector3[count];
            // Points in one place are one point, though the mesh holds them apart (for its shading).
            var weld = new int[count];
            var places = new Dictionary<(int, int, int), int>();
            var welded = new List<Vector3>();
            for (int index = 0; index < count; index++)
            {
                rest[index] = points[index];
                world[index] = toWorld.MultiplyPoint3x4(rest[index]);
                var place = ((int)Math.Round(world[index].x * WELD), (int)Math.Round(world[index].y * WELD), (int)Math.Round(world[index].z * WELD));
                int weldedIndex;
                if (!places.TryGetValue(place, out weldedIndex)) { places[place] = weldedIndex = welded.Count; welded.Add(world[index]); }
                weld[index] = weldedIndex;
            }

            int weldedCount = welded.Count;
            var parent = new int[weldedCount];
            for (int index = 0; index < weldedCount; index++) parent[index] = index;
            Func<int, int> find = node => { while (parent[node] != node) { parent[node] = parent[parent[node]]; node = parent[node]; } return node; };
            var inSnow = new bool[weldedCount];
            var elsewhere = new bool[weldedCount];
            var normalX = new float[weldedCount]; var normalY = new float[weldedCount]; var normalZ = new float[weldedCount];
            var edges = new Dictionary<(int, int), int>();
            // A mirrored building winds the other way round. (Worked out by hand: Matrix4x4.determinant throws
            // "invalid program" in this game.)
            Matrix4x4 matrix = toWorld;
            bool mirrored = matrix.m00 * (matrix.m11 * matrix.m22 - matrix.m12 * matrix.m21) - matrix.m01 * (matrix.m10 * matrix.m22 - matrix.m12 * matrix.m20)
                            + matrix.m02 * (matrix.m10 * matrix.m21 - matrix.m11 * matrix.m20) < 0f;
            var all = mesh.triangles;
            for (int subMeshIndex = 0; subMeshIndex < mesh.subMeshCount; subMeshIndex++)
            {
                var part = mesh.GetSubMesh(subMeshIndex);
                int from = part.indexStart, lastIndex = Math.Min(part.indexStart + part.indexCount, all.Length);
                bool snow = snowParts.Contains(subMeshIndex);
                var triangle = new int[3];
                for (int triangleStart = from; triangleStart + 2 < lastIndex; triangleStart += 3)
                {
                    for (int corner = 0; corner < 3; corner++) triangle[corner] = weld[all[triangleStart + corner]];
                    if (!snow) { for (int corner = 0; corner < 3; corner++) elsewhere[triangle[corner]] = true; continue; }
                    Vector3 cornerA = welded[triangle[0]], cornerB = welded[triangle[1]], cornerC = welded[triangle[2]];
                    float firstEdgeX = cornerB.x - cornerA.x, firstEdgeY = cornerB.y - cornerA.y, firstEdgeZ = cornerB.z - cornerA.z, secondEdgeX = cornerC.x - cornerA.x, secondEdgeY = cornerC.y - cornerA.y, secondEdgeZ = cornerC.z - cornerA.z;
                    float crossX = firstEdgeY * secondEdgeZ - firstEdgeZ * secondEdgeY, crossY = firstEdgeZ * secondEdgeX - firstEdgeX * secondEdgeZ, crossZ = firstEdgeX * secondEdgeY - firstEdgeY * secondEdgeX;
                    if (mirrored) { crossX = -crossX; crossY = -crossY; crossZ = -crossZ; }
                    for (int corner = 0; corner < 3; corner++)
                    {
                        int point = triangle[corner], nextPoint = triangle[(corner + 1) % 3];
                        inSnow[point] = true;
                        normalX[point] += crossX; normalY[point] += crossY; normalZ[point] += crossZ;
                        var edge = point < nextPoint ? (point, nextPoint) : (nextPoint, point);
                        int times;
                        edges.TryGetValue(edge, out times);
                        edges[edge] = times + 1;
                        parent[find(point)] = find(nextPoint);
                    }
                }
            }
            var open = new bool[weldedCount];
            foreach (var pair in edges)
                if (pair.Value == 1) { open[pair.Key.Item1] = true; open[pair.Key.Item2] = true; }

            // The lowest point of each piece of snow: only pieces clear of the ground are a roof's.
            var low = new Dictionary<int, Vector3>();
            for (int point = 0; point < weldedCount; point++)
            {
                if (!inSnow[point]) continue;
                int piece = find(point);
                Vector3 lowest;
                if (!low.TryGetValue(piece, out lowest) || welded[point].y < lowest.y) low[piece] = welded[point];
            }
            var high = new HashSet<int>();
            foreach (var pair in low)
                if (pair.Value.y - Ground(pair.Value) >= HIGH_OVER_GROUND) high.Add(pair.Key);
            var gone = new List<int>();
            if (SeamlessOutdoorsMod.HideGameSnow.Value && snowParts.Count == mesh.subMeshCount)
            {
                var top = new Dictionary<int, Vector3>();
                for (int point = 0; point < weldedCount; point++)
                {
                    if (!inSnow[point]) continue;
                    int piece = find(point);
                    Vector3 highest;
                    if (!top.TryGetValue(piece, out highest) || welded[point].y > highest.y) top[piece] = welded[point];
                }
                var lowPieces = new HashSet<int>();
                foreach (var pair in top)
                    if (pair.Value.y - Ground(pair.Value) < HIGH_OVER_GROUND) lowPieces.Add(pair.Key);
                for (int index = 0; index < count; index++)
                    if (inSnow[weld[index]] && lowPieces.Contains(find(weld[index]))) gone.Add(index);
            }
            if (high.Count == 0 && gone.Count == 0) return null;

            var weight = new float[weldedCount];
            for (int point = 0; point < weldedCount; point++)
            {
                if (!inSnow[point] || open[point] || elsewhere[point] || !high.Contains(find(point))) continue;
                float length = (float)Math.Sqrt(normalX[point] * normalX[point] + normalY[point] * normalY[point] + normalZ[point] * normalZ[point]);
                if (length < 1e-9f) continue;
                float slopeShare = Math.Max(0f, Math.Min(1f, (normalY[point] / length + 0.1f) / 0.5f));
                weight[point] = slopeShare * slopeShare * (3f - 2f * slopeShare);
            }

            Vector3 upAxis = stands.InverseTransformVector(Vector3.up);       // one metre up, in the mesh's own space
            var rise = new Vector3[count];
            var moving = new List<int>();
            for (int index = 0; index < count; index++)
            {
                float share = weight[weld[index]];
                if (share <= 0.01f) continue;
                rise[index] = SnowGround.NewVector(upAxis.x * share, upAxis.y * share, upAxis.z * share);
                moving.Add(index);
            }
            if (moving.Count == 0 && gone.Count == 0) return null;
            return new RoofPiece { Original = mesh, Rest = rest, Rise = rise, Moving = moving.ToArray(), Gone = gone.ToArray() };
        }

        private static float Ground(Vector3 position)
        {
            foreach (var terrain in Terrain.activeTerrains)
            {
                Vector3 origin = terrain.transform.position, size = terrain.terrainData.size;
                if (position.x >= origin.x && position.z >= origin.z && position.x <= origin.x + size.x && position.z <= origin.z + size.z)
                    return terrain.SampleHeight(position) + origin.y;
            }
            return position.y;
        }

        private static void Shape(RoofPiece roof, float depth)
        {
            if (depth <= 0f && (roof.Gone.Length == 0 || !ModServices.SnowWorld.Shown))
            {
                foreach (var user in roof.Users)
                    if (user != null) user.sharedMesh = roof.Original;
                return;
            }
            if (roof.Thick == null)
            {
                roof.Thick = UnityEngine.Object.Instantiate(roof.Original);
                roof.Thick.name = roof.Original.name;       // the same name: other looks at the building find it
            }
            var vertices = new Il2CppStructArray<Vector3>(roof.Rest.Length);
            for (int index = 0; index < roof.Rest.Length; index++) vertices[index] = roof.Rest[index];
            foreach (int index in roof.Moving)
            {
                Vector3 point = roof.Rest[index], direction = roof.Rise[index];
                vertices[index] = SnowGround.NewVector(point.x + direction.x * depth, point.y + direction.y * depth, point.z + direction.z * depth);
            }
            foreach (int index in roof.Gone) vertices[index] = vertices[roof.Gone[0]];
            roof.Thick.vertices = vertices;
            roof.Thick.RecalculateBounds();
            // Its shading is left as the game made it: remade, the building's hard edges would smear.
            foreach (var user in roof.Users)
                if (user != null) user.sharedMesh = roof.Thick;
        }
    }
}
