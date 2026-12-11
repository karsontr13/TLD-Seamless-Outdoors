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
    // Loads the baked caps from the mod's resource.
    internal static class CapLibrary
    {
        // ---- The baked caps (caps.bin, built into the mod; written by the export_caps.py tool).

        // Read at game start, so entering a region does not stall.
        public static void Preload()
        {
            try { if (ModServices.SnowCaps.m_Caps == null) Load(); }
            catch (Exception exception) { ModServices.SnowCaps.m_Failed = true; MelonLogger.Error("Object snow off: " + exception); }
        }

        internal static void Load()
        {
            var caps = new List<ObjectCap>();
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("caps.bin"))
            using (var reader = new BinaryReader(stream))
            {
                if (new string(reader.ReadChars(4)) != "SCAP" || reader.ReadInt32() != 4) throw new InvalidDataException("caps.bin: unknown format");
                int count = reader.ReadInt32();
                for (int capIndex = 0; capIndex < count; capIndex++)
                {
                    ObjectCap cap = new ObjectCap { Name = reader.ReadString(), MeshName = reader.ReadString(), MeshVertices = reader.ReadInt32() };
                    cap.MeshSize = ReadVector(reader);
                    cap.UpAxis = ReadVector(reader);
                    cap.Scale = ReadVector(reader);
                    for (int index = 0; index < 3; index++) cap.Depths[index] = reader.ReadSingle();
                    cap.Points = reader.ReadInt32();
                    cap.Triangles = reader.ReadInt32();
                    cap.Centre = ReadVector(reader);
                    cap.Radius = reader.ReadSingle();
                    cap.Step = reader.ReadSingle();
                    cap.Packed = reader.ReadBytes(reader.ReadInt32());
                    // None on the rails themselves: draped over the sleepers it read as a toothed ladder with dark slots.
                    // The buffer stop at a track's end is a thing of its own and keeps its snow.
                    if (cap.MeshName.StartsWith("OBJ_RailTrack") && !cap.MeshName.StartsWith("OBJ_RailTrackStop")) continue;
                    caps.Add(cap);
                }
            }
            ModServices.SnowCaps.m_Caps = caps;
            MelonLogger.Msg($"Object snow: {caps.Count} baked caps loaded.");
        }

        private static Vector3 ReadVector(BinaryReader reader)
        {
            float x = reader.ReadSingle(), y = reader.ReadSingle(), z = reader.ReadSingle();
            return SnowGround.NewVector(x, y, z);
        }
    }
}
