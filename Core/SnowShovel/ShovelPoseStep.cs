using Il2Cpp;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace SeamlessOutdoors
{
    internal sealed class ShovelPoseStep
    {
        public readonly List<Vector3> Places = new();
        public readonly List<Quaternion> Turns = new();
        public Vector3 Place;
        public Quaternion Turn;
    }
}
