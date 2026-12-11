using HarmonyLib;
using Il2Cpp;
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SeamlessOutdoors
{
    internal class SnowItemEntry
    {
        public GearItem Gear;
        public string Key;          // by its resting place: how a dropped one is found in the mod's file
        public float BaseY, Lift, Rise, Height;
        public bool Snare;          // always on the snow, as the animals it waits for walk there
        public Vector3 Wrote;
        public List<Collider> Off;  // colliders switched off while buried
    }
}
