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
    internal class ObjectCap
    {
        public string Name, MeshName;
        public int MeshVertices, Triangles;
        public Vector3 UpAxis, Scale, Centre, MeshSize;
        public float Radius;
        public float[] Depths = new float[3];
        public int[] Indices;           // these two only while the cap is in use (Unpack)
        public float[][] Stages = new float[3][];
        public int Points;
        public float Step;              // the packed points' step (m)
        public byte[] Packed;
        public int[] From;          // for each point of the drawn mesh, the baked point it stands at
        public int[] Mapped;        // the drawn mesh's triangles, over its points
        public float[] Places;      // each drawn point's place on its texture, in metres (two values)
        // Unpacked and mapped (on a worker thread, out of the frame): ready to be shaped.
        public volatile bool Prepared;
        public bool Queued;
        public Mesh Mesh;
        public float Shaped = -1f;
        public bool Visible, Near;
        public int Placed;
    }
}
