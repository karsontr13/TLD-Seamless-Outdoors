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
    // Cuts away the parts of a cap that reach inside vehicles and rail cars.
    internal class CapClipper
    {
        private const float CAR_HEIGHT = 3.5f;       // over a rail car's floor: its inside, under the roof
        // A rail car's floor collider stands on this layer (CharacterControllerCollideOnly), which the snow's own
        // queries leave out: asked for alone, the search for one is a few colliders, not every rock about.
        private const int CAR_FLOOR_LAYER = 26;

        // Parts that make up an inside (a cab, a cabin, what stands in it) get no snow of ours.
        private static readonly string[] INSIDE_PARTS = { "Interior", "_Int_", "_INT_", "_IntMain", "_IntDetail", "_IntContainer", "Helicopter_A2_Container_" };
        internal static bool InsidePart(string meshName)
        {
            foreach (var part in INSIDE_PARTS)
                if (meshName.IndexOf(part, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        // The vehicles this piece reaches into: the body's own snow was baked with its floor and shelves too.
        internal static List<Hut> InsidesInReach(CapPiece piece)
        {
            List<Hut> found = null;
            foreach (Hut hut in ModServices.SnowVehicles.All())
            {
                if (float.IsNaN(hut.RoofAt)) continue;
                float offsetX = piece.Centre.x - hut.PivotX, offsetZ = piece.Centre.z - hut.PivotZ, reach = piece.Radius + hut.HalfWidth + hut.HalfDepth;
                if (offsetX * offsetX + offsetZ * offsetZ > reach * reach) continue;
                if (found == null) found = new List<Hut>();
                found.Add(hut);
            }
            return found;
        }

        private const float INSIDE_DEEP = 3f;       // from under the roof down past any floor
        private static bool InInside(List<Hut> insides, Vector3 point)
        {
            foreach (Hut hut in insides)
            {
                float localX, localZ;
                hut.ToLocal(point.x, point.z, out localX, out localZ);
                if (Math.Abs(localX) <= hut.HalfWidth && Math.Abs(localZ) <= hut.HalfDepth && point.y < hut.RoofAt && point.y > hut.RoofAt - INSIDE_DEEP) return true;
            }
            return false;
        }

        // Things reaching into a covered rail car wear their own mesh, without the part inside the car.
        internal static List<Transform> CarsInReach(CapPiece piece)
        {
            // The car's own snow was cleared of its inside when it was baked.
            if (piece.Cap.MeshName.IndexOf("RailCarA2", StringComparison.Ordinal) >= 0) return null;
            List<Transform> cars = null;
            foreach (var collider in Physics.OverlapSphere(piece.Centre, piece.Radius, 1 << CAR_FLOOR_LAYER, QueryTriggerInteraction.Ignore))
            {
                if (collider == null || collider.name != "FloorCol" || collider.transform.parent == null || !collider.transform.parent.name.StartsWith("OBJ_RailCarA2")) continue;
                if (cars == null) cars = new List<Transform>();
                cars.Add(collider.transform);
            }
            return cars;
        }

        internal void Clip(CapPiece piece)
        {
            if (piece.Own != null && piece.OwnShaped == piece.Cap.Shaped) return;
            if (piece.Own != null) UnityEngine.Object.Destroy(piece.Own);
            piece.Own = UnityEngine.Object.Instantiate(piece.Cap.Mesh);
            piece.OwnShaped = piece.Cap.Shaped;
            // Read in one block, and the cars' spaces asked once: point by point through the game it took 20 ms a rock.
            var held = piece.Own.vertices;
            Span<Vector3> vertices = held.AsSpan();
            int[] triangles = piece.Cap.Mapped;
            Matrix4x4 matrix = piece.Object.transform.localToWorldMatrix;
            m_CarSpaces.Clear();
            if (piece.Cars != null)
                foreach (var car in piece.Cars)
                    if (car != null) m_CarSpaces.Add((car.worldToLocalMatrix, car.lossyScale.y));
            CapShaper.Grow(ref m_Inside, vertices.Length);
            bool[] inside = m_Inside;
            for (int index = 0; index < vertices.Length; index++)
            {
                Vector3 position = matrix.MultiplyPoint3x4(vertices[index]);
                inside[index] = InCar(position) || (piece.Insides != null && InInside(piece.Insides, position));
            }
            var kept = m_Kept;
            kept.Clear();
            for (int index = 0; index < triangles.Length; index += 3)
            {
                int cornerA = triangles[index], cornerB = triangles[index + 1], cornerC = triangles[index + 2];
                if (inside[cornerA] || inside[cornerB] || inside[cornerC]) continue;
                kept.Add(cornerA); kept.Add(cornerB); kept.Add(cornerC);
            }
            ModServices.SnowCaps.m_Upload.Triangles(piece.Own, kept);
        }

        private readonly List<(Matrix4x4, float)> m_CarSpaces = new List<(Matrix4x4, float)>();
        private readonly List<int> m_Kept = new List<int>();
        private bool[] m_Inside;

        // In one of the cars asked about in Clip. The car's floor collider is a unit box, so its own space gives its
        // outline; heights are taken in metres.
        private bool InCar(Vector3 point)
        {
            foreach (var (toLocal, height) in m_CarSpaces)
            {
                Vector3 local = toLocal.MultiplyPoint3x4(point);
                float over = local.y * height;
                if (Math.Abs(local.x) < 0.5f && Math.Abs(local.z) < 0.5f && over > -0.5f && over < CAR_HEIGHT) return true;
            }
            return false;
        }
    }
}
