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
    // Unpacks caps and reshapes their shared meshes to the snow depth.
    internal class CapShaper
    {
        private const float SHAPE_BUDGET_MS = 2f;    // cap meshes shaped per frame

        // ---- The shared meshes at the snow's depth.

        internal void Reshape(float depth)
        {
            var watch = Stopwatch.StartNew();
            foreach (ObjectCap cap in ModServices.SnowCaps.m_Caps)
            {
                if (cap.Placed == 0) continue;
                bool visible = depth >= cap.Depths[0] * SnowCaps.SHOW_AT;
                if (visible != cap.Visible) { cap.Visible = visible; ModServices.SnowCaps.m_SwitchAt = 0f; }
                if (!visible || !cap.Near || (!ModServices.SnowWorld.Priming && watch.Elapsed.TotalMilliseconds > SHAPE_BUDGET_MS)) continue;
                float wanted = Math.Max(cap.Depths[0], Math.Min(depth, cap.Depths[2]));
                bool atEnd = wanted == cap.Depths[0] || wanted == cap.Depths[2];
                if (cap.Mesh != null && (cap.Shaped == wanted || (!atEnd && Math.Abs(cap.Shaped - wanted) < SnowCaps.RESHAPE_STEP))) continue;
                if (!cap.Prepared)
                {
                    // Behind the loading screen everything is made at once; after it, out of the frame.
                    if (ModServices.SnowWorld.Priming) { Prepare(cap); }
                    else { if (!cap.Queued) { cap.Queued = true; System.Threading.Tasks.Task.Run(() => PrepareAside(cap)); } continue; }
                }
                bool first = cap.Mesh == null;
                var one = Stopwatch.StartNew();
                Shape(cap, wanted);
                double took = one.Elapsed.TotalMilliseconds;
                ModServices.SnowCaps.ReshapeMsMax = Math.Max(ModServices.SnowCaps.ReshapeMsMax, took);
                if (first) ModServices.SnowCaps.m_SwitchAt = Math.Min(ModServices.SnowCaps.m_SwitchAt, Time.realtimeSinceStartup + SnowCaps.SWITCH_SOON);
            }
        }

        // Unpacks a cap's points and triangles and builds the drawn mesh data on a worker thread.
        // The result is handed over whole (Prepared), so the frame never waits.
        private static void PrepareAside(ObjectCap cap)
        {
            try { Prepare(cap); }
            catch (Exception exception) { ModServices.SnowCaps.m_PrepareError = exception; }
        }

        private static void Prepare(ObjectCap cap)
        {
            int[] indices;
            float[][] stages;
            Unpack(cap, out indices, out stages);
            int[] from, mapped;
            float[] places;
            Mapping(cap, indices, stages[2], out from, out mapped, out places);
            cap.Indices = indices;
            cap.Stages[0] = stages[0]; cap.Stages[1] = stages[1]; cap.Stages[2] = stages[2];
            cap.From = from; cap.Mapped = mapped; cap.Places = places;
            cap.Prepared = true;
        }

        private static void Unpack(ObjectCap cap, out int[] indexList, out float[][] stages)
        {
            int indices = cap.Triangles * 3, values = cap.Points * 9;
            var raw = new byte[(indices + values) * 2];
            using (var packed = new DeflateStream(new MemoryStream(cap.Packed), CompressionMode.Decompress))
            {
                int filled = 0, read;
                while (filled < raw.Length && (read = packed.Read(raw, filled, raw.Length - filled)) > 0) filled += read;
                if (filled != raw.Length) throw new InvalidDataException("caps.bin: a cap cut short");
            }
            indexList = new int[indices];
            short running = 0;
            for (int index = 0; index < indices; index++)
            {
                running = unchecked((short)(running + (short)(raw[index] | (raw[indices + index] << 8))));
                indexList[index] = (ushort)running;
            }
            int low = indices * 2, high = low + values, stage = cap.Points * 3;
            var quantised = new short[values];
            for (int index = 0; index < values; index++) quantised[index] = (short)(raw[low + index] | (raw[high + index] << 8));
            for (int index = 3; index < stage; index++) quantised[index] = unchecked((short)(quantised[index] + quantised[index - 3]));
            for (int index = stage; index < values; index++) quantised[index] = unchecked((short)(quantised[index] + quantised[index - stage]));
            float scaleX = cap.Step / Math.Abs(cap.Scale.x), scaleY = cap.Step / Math.Abs(cap.Scale.y), scaleZ = cap.Step / Math.Abs(cap.Scale.z);
            stages = new float[3][];
            for (int stageIndex = 0; stageIndex < 3; stageIndex++)
            {
                var flat = stages[stageIndex] = new float[stage];
                for (int index = 0; index < stage; index += 3)
                {
                    flat[index] = cap.Centre.x + quantised[stageIndex * stage + index] * scaleX; flat[index + 1] = cap.Centre.y + quantised[stageIndex * stage + index + 1] * scaleY; flat[index + 2] = cap.Centre.z + quantised[stageIndex * stage + index + 2] * scaleZ;
                }
            }
        }

        // Kept from one cap to the next: the mesh is handed its own copy.
        private float[] m_Points, m_NormalSums;
        private Vector3[] m_Vertices, m_Normals;
        private Vector2[] m_TextureCoords;

        internal static void Grow<TElement>(ref TElement[] buffer, int count)
        {
            if (buffer == null || buffer.Length < count) buffer = new TElement[count];
        }

        private readonly long[] m_Marks = new long[6];

        private void Shape(ObjectCap cap, float depth)
        {
            m_Marks[0] = Stopwatch.GetTimestamp();
            int from = depth <= cap.Depths[1] ? 0 : 1;
            float share = (depth - cap.Depths[from]) / Math.Max(1e-4f, cap.Depths[from + 1] - cap.Depths[from]);
            share = Math.Max(0f, Math.Min(1f, share));
            float[] lower = cap.Stages[from], upper = cap.Stages[from + 1];
            int length = lower.Length;
            Grow(ref m_Points, length);
            float[] points = m_Points;
            for (int index = 0; index < length; index++) points[index] = lower[index] + (upper[index] - lower[index]) * share;
            float[] smooth = Normals(cap.Indices, points, length);

            int count = cap.From.Length;
            Grow(ref m_Vertices, count); Grow(ref m_Normals, count);
            for (int index = 0; index < count; index++)
            {
                int pointIndex = cap.From[index] * 3;
                m_Vertices[index] = SnowGround.NewVector(points[pointIndex], points[pointIndex + 1], points[pointIndex + 2]);
                m_Normals[index] = SnowGround.NewVector(smooth[pointIndex], smooth[pointIndex + 1], smooth[pointIndex + 2]);
            }

            m_Marks[1] = Stopwatch.GetTimestamp();
            if (cap.Mesh == null)
            {
                cap.Mesh = new Mesh { name = "SeamlessOutdoors_Cap_" + cap.Name };
                cap.Mesh.MarkDynamic();
                ModServices.SnowCaps.m_Upload.Vertices(cap.Mesh, m_Vertices, count);
                // The texture at the region's tiling.
                Grow(ref m_TextureCoords, count);
                for (int index = 0; index < count; index++)
                {
                    var spot = default(Vector2);
                    spot.x = cap.Places[index * 2] / ModServices.SnowCaps.m_Look.TileX;
                    spot.y = cap.Places[index * 2 + 1] / ModServices.SnowCaps.m_Look.TileZ;
                    m_TextureCoords[index] = spot;
                }
                ModServices.SnowCaps.m_Upload.TextureCoords(cap.Mesh, m_TextureCoords, count);
                ModServices.SnowCaps.m_Upload.Triangles(cap.Mesh, cap.Mapped);
                foreach (CapPiece piece in ModServices.SnowCaps.m_Pieces)
                    if (piece.Cap == cap && piece.Object != null) { piece.Object.GetComponent<MeshFilter>().sharedMesh = cap.Mesh; piece.OwnSet = false; }
            }
            else ModServices.SnowCaps.m_Upload.Vertices(cap.Mesh, m_Vertices, count);
            m_Marks[2] = Stopwatch.GetTimestamp();
            ModServices.SnowCaps.m_Upload.Normals(cap.Mesh, m_Normals, count);
            m_Marks[3] = Stopwatch.GetTimestamp();
            cap.Mesh.RecalculateTangents();
            m_Marks[4] = Stopwatch.GetTimestamp();
            cap.Mesh.RecalculateBounds();
            m_Marks[5] = Stopwatch.GetTimestamp();
            cap.Shaped = depth;
        }

        // Smooth normals over the baked points. Unity's own would crease the shading wherever the drawn mesh has a
        // point twice (one for each side the texture is laid on from).
        private float[] Normals(int[] triangles, float[] points, int length)
        {
            Grow(ref m_NormalSums, length);
            var sum = m_NormalSums;
            Array.Clear(sum, 0, length);
            for (int index = 0; index < triangles.Length; index += 3)
            {
                int cornerA = triangles[index] * 3, cornerB = triangles[index + 1] * 3, cornerC = triangles[index + 2] * 3;
                float firstX = points[cornerB] - points[cornerA], firstY = points[cornerB + 1] - points[cornerA + 1], firstZ = points[cornerB + 2] - points[cornerA + 2];
                float secondX = points[cornerC] - points[cornerA], secondY = points[cornerC + 1] - points[cornerA + 1], secondZ = points[cornerC + 2] - points[cornerA + 2];
                float crossX = firstY * secondZ - firstZ * secondY, crossY = firstZ * secondX - firstX * secondZ, crossZ = firstX * secondY - firstY * secondX;
                sum[cornerA] += crossX; sum[cornerA + 1] += crossY; sum[cornerA + 2] += crossZ;
                sum[cornerB] += crossX; sum[cornerB + 1] += crossY; sum[cornerB + 2] += crossZ;
                sum[cornerC] += crossX; sum[cornerC + 1] += crossY; sum[cornerC + 2] += crossZ;
            }
            for (int index = 0; index < length; index += 3)
            {
                double size = Math.Sqrt((double)sum[index] * sum[index] + (double)sum[index + 1] * sum[index + 1] + (double)sum[index + 2] * sum[index + 2]);
                if (size < 1e-20) { sum[index] = 0f; sum[index + 1] = 1f; sum[index + 2] = 0f; continue; }
                float scale = (float)(1.0 / size);
                sum[index] *= scale; sum[index + 1] *= scale; sum[index + 2] *= scale;
            }
            return sum;
        }

        // Maps the ground snow texture per triangle from the axis it faces most, so steep faces do not streak.
        // A point shared by triangles mapped from different sides is doubled.
        private const float FROM_ABOVE = 0.65f;    // the upward part of a triangle's normal from which it is laid from above

        private static void Mapping(ObjectCap cap, int[] capIndices, float[] points, out int[] fromList, out int[] indices, out float[] placeList)
        {
            float upX = cap.UpAxis.x, upY = cap.UpAxis.y, upZ = cap.UpAxis.z;
            // two level directions of the baked piece, in true metres
            float sideX = Math.Abs(upX) < 0.9f ? 1f : 0f, sideY = 0f, sideZ = 1f - sideX;
            float dot = sideX * upX + sideZ * upZ;
            sideX -= upX * dot; sideY -= upY * dot; sideZ -= upZ * dot;
            float length = (float)Math.Sqrt(sideX * sideX + sideY * sideY + sideZ * sideZ);
            sideX /= length; sideY /= length; sideZ /= length;
            float otherX = upY * sideZ - upZ * sideY, otherY = upZ * sideX - upX * sideZ, otherZ = upX * sideY - upY * sideX;

            var metres = new float[points.Length];
            for (int index = 0; index < points.Length; index += 3)
            {
                metres[index] = points[index] * cap.Scale.x; metres[index + 1] = points[index + 1] * cap.Scale.y; metres[index + 2] = points[index + 2] * cap.Scale.z;
            }

            var made = new Dictionary<int, int>();
            var from = new List<int>();
            var places = new List<float>();
            indices = new int[capIndices.Length];
            for (int index = 0; index < capIndices.Length; index += 3)
            {
                int cornerA = capIndices[index] * 3, cornerB = capIndices[index + 1] * 3, cornerC = capIndices[index + 2] * 3;
                float firstX = metres[cornerB] - metres[cornerA], firstY = metres[cornerB + 1] - metres[cornerA + 1], firstZ = metres[cornerB + 2] - metres[cornerA + 2];
                float secondX = metres[cornerC] - metres[cornerA], secondY = metres[cornerC + 1] - metres[cornerA + 1], secondZ = metres[cornerC + 2] - metres[cornerA + 2];
                float crossX = firstY * secondZ - firstZ * secondY, crossY = firstZ * secondX - firstX * secondZ, crossZ = firstX * secondY - firstY * secondX;
                float size = Math.Max((float)Math.Sqrt(crossX * crossX + crossY * crossY + crossZ * crossZ), 1e-12f);
                float above = Math.Abs(crossX * upX + crossY * upY + crossZ * upZ) / size;
                float alongA = Math.Abs(crossX * sideX + crossY * sideY + crossZ * sideZ) / size, alongB = Math.Abs(crossX * otherX + crossY * otherY + crossZ * otherZ) / size;
                int side = above >= FROM_ABOVE ? 0 : alongA >= alongB ? 1 : 2;
                for (int corner = 0; corner < 3; corner++)
                {
                    int point = capIndices[index + corner];
                    int key = point * 3 + side, vertexIndex;
                    if (!made.TryGetValue(key, out vertexIndex))
                    {
                        vertexIndex = from.Count;
                        made[key] = vertexIndex;
                        from.Add(point);
                        float pointX = metres[point * 3], pointY = metres[point * 3 + 1], pointZ = metres[point * 3 + 2];
                        float alongSide = pointX * sideX + pointY * sideY + pointZ * sideZ, alongOther = pointX * otherX + pointY * otherY + pointZ * otherZ, height = pointX * upX + pointY * upY + pointZ * upZ;
                        if (side == 0) { places.Add(alongSide); places.Add(alongOther); }
                        else if (side == 1) { places.Add(alongOther); places.Add(height); }
                        else { places.Add(alongSide); places.Add(height); }
                    }
                    indices[index + corner] = vertexIndex;
                }
            }
            fromList = from.ToArray();
            placeList = places.ToArray();
        }
    }
}
