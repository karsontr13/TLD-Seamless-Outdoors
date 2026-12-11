using Il2Cpp;
using MelonLoader;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SeamlessOutdoors
{
    internal class AnimalBody
    {
        public Transform[] Parts;
        public Vector3[] Base, Wrote;
        public float Lift, Buried;
        // The animal's size: a part's own metre is this many of the world's (a rabbit 1.5, a doe 0.8).
        public float Scale;
        // What lays the hit boxes on the bones; the game has run them before we raise the bones.
        public MatchTransform[] Boxes;
    }
}
