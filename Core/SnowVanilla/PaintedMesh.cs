using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace SeamlessOutdoors
{
    // A mesh whose built-in snow is drawn together: its own points kept, to give back.
    internal class PaintedMesh
    {
        public Mesh Mesh;
        public Il2CppStructArray<Vector3> Points;
    }
}
