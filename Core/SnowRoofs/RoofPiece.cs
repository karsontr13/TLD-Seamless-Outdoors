using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SeamlessOutdoors
{
    // One building mesh, shared by every building drawn with it.
    internal class RoofPiece
    {
        public Mesh Original, Thick;
        public Vector3[] Rest, Rise;        // each point, and how it moves per metre of added snow
        public int[] Moving;
        public int[] Gone;                  // points of the low pieces put away (drawn all at one place)
        public readonly List<MeshFilter> Users = new List<MeshFilter>();
    }
}
