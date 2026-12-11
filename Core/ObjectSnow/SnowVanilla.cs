using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Hides the game's own snow while ours is on: snow-only meshes, and snow built into capped objects' meshes.
    // Building pieces (STR_), icicles and textures stay; everything returns when our snow thins or on leaving.
    internal class SnowVanilla
    {
        private const float SETTLE_SECONDS = 3.5f, CHECK_EVERY = 2f;
        // The game's snow goes only once ours covers it, and comes back a little lower,
        // so a depth hovering at the threshold does not switch it to and fro.
        private const float HIDE_AT = 0.07f, BACK_UNDER = 0.055f;
        private bool m_Covered;
        // Barns' and outhouses' snow is roof snow, which SnowRoofs thickens.
        private readonly string[] m_Kept = { "Shelter", "Shoe", "Cave", "Hatch", "Icicle", "barn", "Outhouse" };

        private readonly List<MeshRenderer> m_Renderers = new List<MeshRenderer>();
        private readonly List<HiddenInstanceRun> m_Runs = new List<HiddenInstanceRun>();

        private const string SNOW_SHADER = "TLD_StandardSnow";
        private const float WELD = 5000f;     // points this fine a share of the mesh's size apart are one
        private readonly List<PaintedMesh> m_Painted = new List<PaintedMesh>();
        private readonly HashSet<IntPtr> m_Looked = new HashSet<IntPtr>();
        private float m_CheckAt, m_ScanAt = -1f;
        private int m_Lists = -1, m_Scenes = -1;
        private bool m_Failed;
        private const double SLICE_MS = 4.0, WARM_SLICE_MS = 20.0;
        private System.Collections.Generic.IEnumerator<object> m_Job;
        private readonly System.Diagnostics.Stopwatch m_Slice = new System.Diagnostics.Stopwatch();

        public void Update()
        {
            float depth = Math.Min(ModServices.SnowState.Fallen(), ModServices.SnowRegionDepth.Max);
            m_Covered = depth >= (m_Covered ? BACK_UNDER : HIDE_AT);
            // The game keeps its own snow during an export, before ours covers things,
            // and when snow on objects is turned off.
            if (m_Failed || !SeamlessOutdoorsMod.HideGameSnow.Value || !SeamlessOutdoorsMod.CapSnow.Value || ModServices.SnowExport.Running || !ModServices.SnowWorld.Shown || !m_Covered) { Restore(); return; }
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
                if (m_ScanAt >= 0f && (now >= m_ScanAt || ModServices.SnowWorld.Priming)) { m_ScanAt = -1f; m_Job = Hide(ModServices.SnowCaps.Families); }
                // Works for a few milliseconds a frame to avoid a stall.
                if (m_Job != null)
                {
                    m_Slice.Restart();
                    double budget = ModServices.SnowWorld.Priming ? double.MaxValue : ModServices.SnowWorld.Warming ? WARM_SLICE_MS : SLICE_MS;
                    while (m_Job != null && m_Slice.Elapsed.TotalMilliseconds < budget)
                        if (!m_Job.MoveNext()) m_Job = null;
                }
            }
            catch (Exception exception)
            {
                m_Failed = true;
                MelonLogger.Error("The game's own snow left as it is: " + exception);
                Restore();
            }
        }

        public bool Pending => m_Job != null;

        public void Rescan() => m_ScanAt = 0f;

        public void Restore()
        {
            m_Job = null;
            PutBack();
            m_ScanAt = -1f; m_CheckAt = 0f; m_Lists = m_Scenes = -1;
        }

        private void PutBack()
        {
            foreach (PaintedMesh painted in m_Painted)
                if (painted.Mesh != null) SetPoints(painted.Mesh, painted.Points);
            m_Painted.Clear();
            m_Looked.Clear();
            foreach (var renderer in m_Renderers) if (renderer != null) renderer.forceRenderingOff = false;
            m_Renderers.Clear();
            foreach (HiddenInstanceRun run in m_Runs)
            {
                // The batch may be gone with its scene.
                try { Write(run.Buffer, run.Start, run.Matrices); }
                catch (Exception) { }
            }
            m_Runs.Clear();
        }

        private bool SnowName(string name)
        {
            if (name == null || name.IndexOf("Snow", StringComparison.OrdinalIgnoreCase) < 0) return false;
            if (name.StartsWith("SeamlessOutdoors") || name.StartsWith("STR_")) return false;
            foreach (string kept in m_Kept)
                if (name.IndexOf(kept, StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return true;
        }

        // Every material a snow one: a mesh with any other (rock, wood, metal) is the thing itself.
        private static bool AllSnow(Il2CppReferenceArray<Material> materials)
        {
            if (materials == null || materials.Length == 0) return false;
            int snow = 0;
            foreach (var material in materials)
            {
                if (material == null) continue;
                string name = material.name;
                if (!name.StartsWith("TRN_Snow") && !name.StartsWith("TRN_GroundSnow")) return false;
                snow++;
            }
            return snow > 0;
        }

        // A mesh's name without its detail level: all levels of one thing.
        public static string Family(string name)
        {
            name = name.Replace(" Instance", "");
            int suffixStart = name.LastIndexOf("_LOD", StringComparison.Ordinal);
            if (suffixStart > 0)
            {
                int position = suffixStart + 4;
                while (position < name.Length && char.IsDigit(name[position])) position++;
                if (position == name.Length) return name.Substring(0, suffixStart);
            }
            return name;
        }

        private void Strip(Mesh mesh, Il2CppReferenceArray<Material> materials, HashSet<string> families)
        {
            if (mesh == null || materials == null || !m_Looked.Add(mesh.Pointer)) return;
            string name = mesh.name;
            if (name.StartsWith("STR_") || !families.Contains(Family(name))) return;
            int parts = Math.Min(mesh.subMeshCount, materials.Length);
            var snowParts = new HashSet<int>();
            for (int subMeshIndex = 0; subMeshIndex < parts; subMeshIndex++)
                if (materials[subMeshIndex] != null && materials[subMeshIndex].shader != null && materials[subMeshIndex].shader.name.EndsWith(SNOW_SHADER)) snowParts.Add(subMeshIndex);
            if (snowParts.Count == 0 || snowParts.Count == mesh.subMeshCount) return;
            if (!mesh.isReadable) { MelonLogger.Msg($"Built-in snow of {name} stays: the mesh cannot be read."); return; }

            var points = mesh.vertices;
            var all = mesh.triangles;
            var isSnow = new bool[points.Length];
            var isThing = new bool[points.Length];
            var snowIndices = new List<int>();
            var thingIndices = new List<int>();
            for (int subMeshIndex = 0; subMeshIndex < mesh.subMeshCount; subMeshIndex++)
            {
                var part = mesh.GetSubMesh(subMeshIndex);
                bool snow = snowParts.Contains(subMeshIndex);
                int end = Math.Min(part.indexStart + part.indexCount, all.Length);
                for (int index = part.indexStart; index < end; index++)
                {
                    int vertex = all[index];
                    (snow ? isSnow : isThing)[vertex] = true;
                    (snow ? snowIndices : thingIndices).Add(vertex);
                }
            }
            for (int vertex = 0; vertex < points.Length; vertex++)
                if (isSnow[vertex] && isThing[vertex]) { MelonLogger.Msg($"Built-in snow of {name} stays: it shares points with the thing."); return; }
            if (SnowClosesTheThing(mesh, points, thingIndices, snowIndices))
            {
                MelonLogger.Msg($"Built-in snow of {name} stays: it is a part of the thing's surface.");
                return;
            }

            var kept = new Il2CppStructArray<Vector3>(points.Length);
            var drawn = new Il2CppStructArray<Vector3>(points.Length);
            int first = -1;
            for (int vertex = 0; vertex < points.Length; vertex++)
            {
                Vector3 point = points[vertex];
                kept[vertex] = point;
                if (isSnow[vertex] && first < 0) first = vertex;
                drawn[vertex] = isSnow[vertex] ? kept[first] : point;
            }
            SetPoints(mesh, drawn);
            m_Painted.Add(new PaintedMesh { Mesh = mesh, Points = kept });
        }

        // The mesh's box is left as it was: it is how SnowCaps knows the mesh.
        private static void SetPoints(Mesh mesh, Il2CppStructArray<Vector3> points)
        {
            Bounds box = mesh.bounds;
            mesh.vertices = points;
            mesh.bounds = box;
        }

        // Do open edges of the thing end on the snow? Then the snow closes it, and without it there is a hole.
        private static bool SnowClosesTheThing(Mesh mesh, Il2CppStructArray<Vector3> points, List<int> thing, List<int> snow)
        {
            Vector3 size = mesh.bounds.size;
            float step = Math.Max(Math.Max(size.x, Math.Max(size.y, size.z)) / WELD, 1e-5f);
            var places = new Dictionary<(int, int, int), int>();
            var weld = new int[points.Length];
            for (int index = 0; index < points.Length; index++)
            {
                Vector3 point = points[index];
                var place = ((int)Math.Round(point.x / step), (int)Math.Round(point.y / step), (int)Math.Round(point.z / step));
                int weldedIndex;
                if (!places.TryGetValue(place, out weldedIndex)) places[place] = weldedIndex = places.Count;
                weld[index] = weldedIndex;
            }
            Dictionary<(int, int), int> Edges(List<int> indices)
            {
                var edges = new Dictionary<(int, int), int>();
                for (int triangleStart = 0; triangleStart + 2 < indices.Count; triangleStart += 3)
                    for (int corner = 0; corner < 3; corner++)
                    {
                        int cornerPlace = weld[indices[triangleStart + corner]], nextPlace = weld[indices[triangleStart + (corner + 1) % 3]];
                        if (cornerPlace == nextPlace) continue;
                        var edge = cornerPlace < nextPlace ? (cornerPlace, nextPlace) : (nextPlace, cornerPlace);
                        int count;
                        edges.TryGetValue(edge, out count);
                        edges[edge] = count + 1;
                    }
                return edges;
            }
            var ofSnow = Edges(snow);
            int closed = 0;
            foreach (var pair in Edges(thing))
                if (pair.Value == 1 && ofSnow.ContainsKey(pair.Key)) closed++;
            return closed >= 6;
        }

        private const int PER_SLICE = 64;
        private const int MATRIX_BYTES = 64;
        private const int INSTANCES_PER_SLICE = 256;
        // Snow already hidden stays hidden; only new things are examined.
        private System.Collections.Generic.IEnumerator<object> Hide(HashSet<string> families)
        {
            int handled = 0;

            if (families != null)
            {
                foreach (var filter in UnityEngine.Object.FindObjectsOfType<MeshFilter>())
                {
                    if (++handled % PER_SLICE == 0) yield return null;
                    if (filter == null || filter.sharedMesh == null) continue;
                    var renderer = filter.GetComponent<MeshRenderer>();
                    if (renderer == null) continue;
                    try { Strip(filter.sharedMesh, renderer.sharedMaterials, families); }
                    catch (Exception exception) { MelonLogger.Warning($"Built-in snow of {filter.sharedMesh.name} stays: {exception.Message}"); }
                }
                var drawn = RenderObjectInstance.s_RenderObjectInstanceList;
                for (int listIndex = 0; drawn != null && listIndex < drawn.Count; listIndex++)
                {
                    var batches = drawn[listIndex] != null ? drawn[listIndex].m_Batches : null;
                    if (batches == null || batches.m_Names == null) continue;
                    for (int nameIndex = 0; nameIndex < batches.m_Names.Count; nameIndex++)
                    {
                        if (++handled % PER_SLICE == 0) yield return null;
                        if (drawn[listIndex] == null) break;
                        var renderInfo = batches.m_Batches.m_RenderInfos[nameIndex];
                        if (renderInfo == null || renderInfo.m_Mesh == null) continue;
                        try { Strip(renderInfo.m_Mesh, renderInfo.m_Materials, families); }
                        catch (Exception exception) { MelonLogger.Warning($"Built-in snow of {renderInfo.m_Mesh.name} stays: {exception.Message}"); }
                    }
                }
            }

            yield return null;
            foreach (var renderer in UnityEngine.Object.FindObjectsOfType<MeshRenderer>())
            {
                if (++handled % INSTANCES_PER_SLICE == 0) yield return null;
                if (renderer == null || renderer.forceRenderingOff || !SnowName(renderer.gameObject.name) || !AllSnow(renderer.sharedMaterials)) continue;
                renderer.forceRenderingOff = true;
                m_Renderers.Add(renderer);
            }

            // The instanced art in one frame: back first, so the matrices read are the real ones.
            yield return null;
            foreach (HiddenInstanceRun run in m_Runs)
            {
                try { Write(run.Buffer, run.Start, run.Matrices); }
                catch (Exception) { }
            }
            m_Runs.Clear();
            int instanced = 0;
            var list = RenderObjectInstance.s_RenderObjectInstanceList;
            for (int listIndex = 0; list != null && listIndex < list.Count; listIndex++)
            {
                try
                {
                    var batches = list[listIndex] != null ? list[listIndex].m_Batches : null;
                    if (batches == null || !batches.m_IsUsingProceduralInstancing || batches.m_Names == null) continue;
                    var buffer = batches.m_Objects.m_InstancedMatrices;
                    if (buffer == null || buffer.count == 0) continue;
                    Il2CppStructArray<Matrix4x4> all = null;
                    for (int nameIndex = 0; nameIndex < batches.m_Names.Count; nameIndex++)
                    {
                        if (!SnowName(batches.m_Names[nameIndex])) continue;
                        var renderInfo = batches.m_Batches.m_RenderInfos[nameIndex];
                        if (renderInfo == null || !AllSnow(renderInfo.m_Materials)) continue;
                        if (all == null)
                        {
                            all = new Il2CppStructArray<Matrix4x4>(buffer.count);
                            buffer.InternalGetData(new Il2CppSystem.Array(all.Pointer), 0, 0, buffer.count, MATRIX_BYTES);
                        }
                        int start = batches.m_Batches.m_StartIndexes[nameIndex];
                        int count = Math.Min(batches.m_Batches.m_ObjectCounts[nameIndex], all.Length - start);
                        if (count <= 0) continue;
                        HiddenInstanceRun run = new HiddenInstanceRun { Buffer = buffer, Start = start, Matrices = new Matrix4x4[count] };
                        for (int index = 0; index < count; index++) run.Matrices[index] = all[start + index];
                        // A zero matrix draws the instance as nothing.
                        Write(buffer, start, new Matrix4x4[count]);
                        m_Runs.Add(run);
                        instanced += count;
                    }
                }
                catch (Exception exception) { MelonLogger.Warning("The game's own snow, instanced art not read: " + exception.Message); }
            }
            MelonLogger.Msg($"The game's own snow models put away: {m_Renderers.Count} objects, {instanced} instanced entries, "
                          + $"built-in snow of {m_Painted.Count} meshes.");
        }

        private static void Write(ComputeBuffer buffer, int start, Matrix4x4[] matrices)
        {
            var pinned = GCHandle.Alloc(matrices, GCHandleType.Pinned);
            try { buffer.InternalSetNativeData(pinned.AddrOfPinnedObject(), 0, start, matrices.Length, MATRIX_BYTES); }
            finally { pinned.Free(); }
        }
    }
}
