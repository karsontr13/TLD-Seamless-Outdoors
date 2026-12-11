using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace SeamlessOutdoors
{
    // A run of instanced copies, with the matrices they were drawn with.
    internal class HiddenInstanceRun
    {
        public ComputeBuffer Buffer;
        public int Start;
        public Matrix4x4[] Matrices;
    }
}
