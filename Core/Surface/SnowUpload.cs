using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Uploads mesh data through buffers kept on the game's side, copied in one block,
    // instead of the slow element-by-element copy of managed arrays.
    internal sealed class SnowUpload
    {
        private Il2CppStructArray<Vector3> m_Vertices, m_Normals;
        private Il2CppStructArray<Vector2> m_TextureCoords;
        private Il2CppStructArray<int> m_Triangles;

        public void Vertices(Mesh mesh, Vector3[] data) => Vertices(mesh, data, data.Length);
        public void Normals(Mesh mesh, Vector3[] data) => Normals(mesh, data, data.Length);
        public void TextureCoords(Mesh mesh, Vector2[] data) => TextureCoords(mesh, data, data.Length);

        // The first count of data. A buffer used for meshes of many sizes is kept as long as the longest yet.
        public void Vertices(Mesh mesh, Vector3[] data, int count)
        {
            if (m_Vertices == null || m_Vertices.Length < count) m_Vertices = new Il2CppStructArray<Vector3>(count);
            data.AsSpan(0, count).CopyTo(m_Vertices.AsSpan());
            if (m_Vertices.Length == count) mesh.vertices = m_Vertices;
            else mesh.SetVertices(m_Vertices, 0, count);
        }

        public void Normals(Mesh mesh, Vector3[] data, int count)
        {
            if (m_Normals == null || m_Normals.Length < count) m_Normals = new Il2CppStructArray<Vector3>(count);
            data.AsSpan(0, count).CopyTo(m_Normals.AsSpan());
            if (m_Normals.Length == count) mesh.normals = m_Normals;
            else mesh.SetNormals(m_Normals, 0, count);
        }

        public void TextureCoords(Mesh mesh, Vector2[] data, int count)
        {
            if (m_TextureCoords == null || m_TextureCoords.Length < count) m_TextureCoords = new Il2CppStructArray<Vector2>(count);
            data.AsSpan(0, count).CopyTo(m_TextureCoords.AsSpan());
            if (m_TextureCoords.Length == count) mesh.uv = m_TextureCoords;
            else mesh.SetUVs(0, m_TextureCoords, 0, count);
        }

        public void Triangles(Mesh mesh, int[] data)
        {
            if (m_Triangles == null || m_Triangles.Length < data.Length) m_Triangles = new Il2CppStructArray<int>(data.Length);
            data.AsSpan().CopyTo(m_Triangles.AsSpan());
            mesh.SetTriangles(m_Triangles, 0, data.Length, 0, true, 0);
        }

        public void Triangles(Mesh mesh, List<int> data)
        {
            // Kept as long as the longest list yet: only the part in use is handed over.
            Span<int> source = CollectionsMarshal.AsSpan(data);
            if (m_Triangles == null || m_Triangles.Length < source.Length) m_Triangles = new Il2CppStructArray<int>(source.Length + source.Length / 4);
            source.CopyTo(m_Triangles.AsSpan());
            mesh.SetTriangles(m_Triangles, 0, source.Length, 0, true, 0);
        }
    }
}
