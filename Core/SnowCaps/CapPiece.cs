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
    internal class CapPiece
    {
        public ObjectCap Cap;
        public Vector3 Position, Scale, Centre;
        public Quaternion Rotation;
        public float Radius;
        public MeshRenderer Source;     // null for instanced art, which does not come and go
        public bool HasSource;
        public GameObject Object;
        public bool IsShown, Looked, Sheltered;
        public bool Active;             // Go is switched on (kept here: asking the object cost a call each time)
        public (IntPtr, int, int, int) Taken;   // its place among the copies (see Place)
        public List<Transform> Cars;    // covered rail cars it reaches into
        public List<Hut> Insides;    // vehicles it reaches into
        public Mesh Own;                // its snow without what lies inside them
        public float OwnShaped;
        public bool OwnSet;             // Go wears Own
    }
}
