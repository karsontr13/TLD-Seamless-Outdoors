using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using MelonLoader.Utils;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace SeamlessOutdoors
{
    // F11: writes the region's drawn pieces and their meshes to UserData\SeamlessOutdoorsExport\<region>\,
    // for baking snow caps outside the game. A few meshes a frame; works in any region.
    internal class SnowExport
    {
        private const double MS_PER_FRAME = 25.0;
        private const int MOST_POINTS = 60000;
        private const float SETTLE_SECONDS = 1f;
        private readonly string[] m_NotWanted = { "_LOD1", "_LOD2", "_LOD3", "Shadow", "Collision", "Collider", "SeamlessOutdoors" };

        private string m_Folder, m_Region;
        private Dictionary<string, ExportMesh> m_Meshes;
        private List<string> m_Keys;
        private StringBuilder m_Table;
        private int m_NextMesh, m_Written, m_FromGpu, m_Failed, m_Pieces;
        private float m_StartAt;
        private Stopwatch m_Clock;
        private bool m_Gathered;

        public bool Running { get; private set; }

        public void Start()
        {
            if (Running) return;
            string region = GameManager.m_ActiveScene;
            if (string.IsNullOrEmpty(region) || GameManager.GetPlayerTransform() == null)
            {
                MelonLogger.Msg("[EXPORT] No region loaded.");
                return;
            }
            Weather weather = GameManager.GetWeatherComponent();
            if (weather != null && weather.IsIndoorEnvironment())
            {
                MelonLogger.Msg("[EXPORT] Go outdoors first: only the open region is written down.");
                return;
            }
            m_Region = region;
            m_Folder = Path.Combine(MelonEnvironment.UserDataDirectory, "SeamlessOutdoorsExport", region);
            Running = true;
            m_Gathered = false;
            // The mod hides some of the game's snow by changing meshes and matrices: everything is given back first
            // (SnowVanilla does while an export runs), and a moment is let pass.
            m_StartAt = Time.realtimeSinceStartup + SETTLE_SECONDS;
            m_Clock = Stopwatch.StartNew();
            MelonLogger.Msg($"[EXPORT] {region}: starting, stand still for a moment...");
        }

        public void Update()
        {
            if (!Running || Time.realtimeSinceStartup < m_StartAt) return;
            try
            {
                if (!m_Gathered) { Gather(); m_Gathered = true; return; }
                var frame = Stopwatch.StartNew();
                while (m_NextMesh < m_Keys.Count && frame.Elapsed.TotalMilliseconds < MS_PER_FRAME) WriteMesh(m_Keys[m_NextMesh++]);
                if (m_NextMesh < m_Keys.Count) return;
                File.WriteAllText(Path.Combine(m_Folder, "meshes.tsv"), m_Table.ToString(), new UTF8Encoding(false));
                MelonLogger.Msg($"[EXPORT] {m_Region} done in {m_Clock.Elapsed.TotalSeconds:F0} s: {m_Pieces} pieces, {m_Written} meshes "
                              + $"({m_FromGpu} read back from the GPU), {m_Failed} could not be read. {m_Folder}");
                Finish();
            }
            catch (Exception exception)
            {
                MelonLogger.Error("[EXPORT] failed: " + exception);
                Finish();
            }
        }

        private void Finish()
        {
            Running = false;
            m_Meshes = null; m_Keys = null; m_Table = null;
        }

        private static string Number(float x) => x.ToString("R", CultureInfo.InvariantCulture);

        private static string Three(Vector3 vector) => Number(vector.x) + " " + Number(vector.y) + " " + Number(vector.z);

        private static string Twelve(Matrix4x4 matrix) =>
            string.Join(" ", Number(matrix.m00), Number(matrix.m01), Number(matrix.m02), Number(matrix.m03), Number(matrix.m10), Number(matrix.m11),
                        Number(matrix.m12), Number(matrix.m13), Number(matrix.m20), Number(matrix.m21), Number(matrix.m22), Number(matrix.m23));

        private static string MaterialNames(Il2CppReferenceArray<Material> materials)
        {
            var names = new StringBuilder();
            for (int index = 0; materials != null && index < materials.Length; index++)
                names.Append(materials[index] == null ? "" : materials[index].name.Replace(" (Instance)", "")).Append(';');
            return names.ToString();
        }

        private const int MATRIX_BYTES = 64;
        // Every drawn piece goes into pieces.tsv; every mesh worth reading is noted for the frames after.
        private void Gather()
        {
            Directory.CreateDirectory(Path.Combine(m_Folder, "meshes"));
            m_Meshes = new Dictionary<string, ExportMesh>();
            var table = new StringBuilder("kind\tname\tmesh\tverts\tmatrix\tmats\tcentre\tsize\n");
            m_Pieces = 0;

            foreach (var filter in UnityEngine.Object.FindObjectsOfType<MeshFilter>())
            {
                if (filter == null) continue;
                Mesh mesh = filter.sharedMesh;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (mesh == null || renderer == null || !renderer.enabled) continue;
                string name = filter.gameObject.name;
                if (name.StartsWith("SeamlessOutdoors")) continue;
                string path = name;
                Transform ancestor = filter.transform.parent;
                for (int index = 0; index < 3 && ancestor != null; index++, ancestor = ancestor.parent) path = ancestor.name + "/" + path;
                var materials = renderer.sharedMaterials;
                Bounds box = mesh.bounds;
                table.Append("GO\t").Append(path.Replace('\t', ' ')).Append('\t').Append(mesh.name).Append('\t').Append(mesh.vertexCount)
                     .Append('\t').Append(Twelve(filter.transform.localToWorldMatrix)).Append('\t').Append(MaterialNames(materials))
                     .Append('\t').Append(Three(box.center)).Append('\t').Append(Three(box.size)).Append('\n');
                m_Pieces++;
                Want(name, mesh, materials);
            }

            var drawn = RenderObjectInstance.s_RenderObjectInstanceList;
            for (int listIndex = 0; drawn != null && listIndex < drawn.Count; listIndex++)
            {
                try
                {
                    var batches = drawn[listIndex] != null ? drawn[listIndex].m_Batches : null;
                    if (batches == null || batches.m_Names == null) continue;
                    var buffer = batches.m_Objects.m_InstancedMatrices;
                    if (buffer == null || buffer.count == 0) continue;
                    var matrices = new Il2CppStructArray<Matrix4x4>(buffer.count);
                    buffer.InternalGetData(new Il2CppSystem.Array(matrices.Pointer), 0, 0, buffer.count, MATRIX_BYTES);
                    for (int nameIndex = 0; nameIndex < batches.m_Names.Count; nameIndex++)
                    {
                        string name = batches.m_Names[nameIndex];
                        var renderInfo = batches.m_Batches.m_RenderInfos[nameIndex];
                        if (name == null || renderInfo == null || renderInfo.m_Mesh == null) continue;
                        Mesh mesh = renderInfo.m_Mesh;
                        Bounds box = mesh.bounds;
                        string materialNames = MaterialNames(renderInfo.m_Materials), centre = Three(box.center), size = Three(box.size);
                        int from = batches.m_Batches.m_StartIndexes[nameIndex], count = batches.m_Batches.m_ObjectCounts[nameIndex], seen = 0;
                        for (int instanceIndex = from; instanceIndex < from + count && instanceIndex < matrices.Length; instanceIndex++)
                        {
                            Matrix4x4 matrix = matrices[instanceIndex];
                            if (!(Math.Abs(matrix.m33 - 1f) < 0.01f)) continue;
                            table.Append("INST\t").Append(name).Append('\t').Append(mesh.name).Append('\t').Append(mesh.vertexCount)
                                 .Append('\t').Append(Twelve(matrix)).Append('\t').Append(materialNames).Append('\t').Append(centre).Append('\t').Append(size).Append('\n');
                            m_Pieces++;
                            seen++;
                        }
                        if (seen > 0) Want(name, mesh, renderInfo.m_Materials);
                    }
                }
                catch (Exception exception) { MelonLogger.Warning("[EXPORT] some instanced art not read: " + exception.Message); }
            }

            File.WriteAllText(Path.Combine(m_Folder, "pieces.tsv"), table.ToString(), new UTF8Encoding(false));
            m_Keys = new List<string>(m_Meshes.Keys);
            m_Keys.Sort(StringComparer.Ordinal);
            m_Table = new StringBuilder();
            m_NextMesh = m_Written = m_FromGpu = m_Failed = 0;
            MelonLogger.Msg($"[EXPORT] {m_Pieces} pieces listed, reading {m_Keys.Count} meshes...");
        }

        // A mesh is told apart by its name, its points and its size: two of one name and count may differ in size.
        private void Want(string piece, Mesh mesh, Il2CppReferenceArray<Material> materials)
        {
            foreach (string word in m_NotWanted)
                if (piece.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0 || mesh.name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return;
            int points = mesh.vertexCount;
            if (points < 4 || points > MOST_POINTS) return;
            Vector3 size = mesh.bounds.size;
            string key = string.Format(CultureInfo.InvariantCulture, "{0}#{1}@{2:0.###}_{3:0.###}_{4:0.###}", mesh.name, points, size.x, size.y, size.z);
            if (m_Meshes.ContainsKey(key)) return;
            var shaders = new string[mesh.subMeshCount];
            for (int subMeshIndex = 0; subMeshIndex < shaders.Length; subMeshIndex++)
                shaders[subMeshIndex] = materials != null && subMeshIndex < materials.Length && materials[subMeshIndex] != null && materials[subMeshIndex].shader != null ? materials[subMeshIndex].shader.name : "";
            m_Meshes[key] = new ExportMesh { Mesh = mesh, Shaders = shaders };
        }

        // meshes.tsv: key, file, and per part "indices:shader" (which parts are the game's built-in snow).
        private void WriteMesh(string key)
        {
            ExportMesh wanted = m_Meshes[key];
            Mesh mesh = wanted.Mesh;
            if (mesh == null) { m_Failed++; return; }
            try
            {
                Vector3[] points;
                int[] indices;
                var parts = new StringBuilder();
                if (mesh.isReadable)
                {
                    var meshVertices = mesh.vertices;
                    var meshTriangles = mesh.triangles;
                    points = new Vector3[meshVertices.Length];
                    for (int index = 0; index < points.Length; index++) points[index] = meshVertices[index];
                    indices = new int[meshTriangles.Length];
                    for (int index = 0; index < indices.Length; index++) indices[index] = meshTriangles[index];
                    for (int subMeshIndex = 0; subMeshIndex < mesh.subMeshCount; subMeshIndex++)
                        parts.Append(mesh.GetSubMesh(subMeshIndex).indexCount).Append(':').Append(wanted.Shaders[subMeshIndex]).Append(';');
                }
                else
                {
                    if (!FromGpu(mesh, wanted.Shaders, out points, out indices, parts)) { m_Failed++; return; }
                    m_FromGpu++;
                }
                if (points.Length == 0 || indices.Length < 3) { m_Failed++; return; }
                string file = "m" + m_Written.ToString("D5") + ".bin";
                using (var writer = new BinaryWriter(File.Create(Path.Combine(m_Folder, "meshes", file))))
                {
                    writer.Write(points.Length);
                    writer.Write(indices.Length / 3);
                    foreach (var point in points) { writer.Write(point.x); writer.Write(point.y); writer.Write(point.z); }
                    for (int index = 0; index < indices.Length / 3 * 3; index++) writer.Write(indices[index]);
                }
                m_Table.Append(key).Append('\t').Append(file).Append('\t').Append(parts).Append('\n');
                m_Written++;
            }
            catch (Exception exception)
            {
                m_Failed++;
                MelonLogger.Msg($"[EXPORT] {key} not read: {exception.Message}");
            }
        }

        // A mesh the game marked unreadable, read back from the GPU (as Seamless Interiors does); accepted only when
        // its points span exactly its bounds. The parts' triangles come out one after another.
        private static bool FromGpu(Mesh mesh, string[] shaders, out Vector3[] points, out int[] indices, StringBuilder parts)
        {
            points = null; indices = null;
            GraphicsBuffer vertexBuffer = null, indexBuffer = null;
            try
            {
                vertexBuffer = mesh.GetVertexBuffer(0);
                if (vertexBuffer == null) return false;
                int count = vertexBuffer.count, stride = vertexBuffer.stride;
                if (count <= 0 || stride < 12) return false;
                byte[] raw = ReadBuffer(vertexBuffer, count * stride);
                if (raw == null) return false;
                points = new Vector3[count];
                Vector3 low = default(Vector3), high = default(Vector3);
                for (int index = 0; index < count; index++)
                {
                    int offset = index * stride;
                    var point = SnowGround.NewVector(BitConverter.ToSingle(raw, offset), BitConverter.ToSingle(raw, offset + 4), BitConverter.ToSingle(raw, offset + 8));
                    points[index] = point;
                    low = index == 0 ? point : Vector3.Min(low, point);
                    high = index == 0 ? point : Vector3.Max(high, point);
                }
                Bounds box = mesh.bounds;
                if ((low - box.min).sqrMagnitude > 0.0001f || (high - box.max).sqrMagnitude > 0.0001f) return false;

                indexBuffer = mesh.GetIndexBuffer();
                if (indexBuffer == null) return false;
                int total = indexBuffer.count, size = indexBuffer.stride;
                if (total < 3 || (size != 2 && size != 4)) return false;
                byte[] rawIndices = ReadBuffer(indexBuffer, total * size);
                if (rawIndices == null) return false;
                var list = new List<int>();
                for (int subMeshIndex = 0; subMeshIndex < mesh.subMeshCount; subMeshIndex++)
                {
                    var part = mesh.GetSubMesh(subMeshIndex);
                    int added = 0;
                    for (int index = part.indexStart; index < part.indexStart + part.indexCount && index < total; index++, added++)
                    {
                        int vertexIndex = (size == 2 ? BitConverter.ToUInt16(rawIndices, index * 2) : BitConverter.ToInt32(rawIndices, index * 4)) + part.baseVertex;
                        if (vertexIndex < 0 || vertexIndex >= count) return false;
                        list.Add(vertexIndex);
                    }
                    parts.Append(added).Append(':').Append(subMeshIndex < shaders.Length ? shaders[subMeshIndex] : "").Append(';');
                }
                indices = list.ToArray();
                return indices.Length >= 3;
            }
            finally
            {
                if (vertexBuffer != null) vertexBuffer.Release();
                if (indexBuffer != null) indexBuffer.Release();
            }
        }

        private static byte[] ReadBuffer(GraphicsBuffer buffer, int wanted)
        {
            var request = AsyncGPUReadback.Request(buffer, null);
            request.WaitForCompletion();
            if (request.hasError || request.layerDataSize < wanted) return null;
            IntPtr pointer = request.GetDataRaw(0);
            if (pointer == IntPtr.Zero) return null;
            var bytes = new byte[wanted];
            Marshal.Copy(pointer, bytes, 0, wanted);
            return bytes;
        }
    }
}
