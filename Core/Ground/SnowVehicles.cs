using System;
using System.Collections.Generic;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Vehicle interiors, by mesh name, where ground snow must not come through.
    // Boxes are floor plans in each mesh's own units; the vertical span is not used.
    internal class SnowVehicles
    {
        private static VehicleBox Cut(float minX, float maxX, float minZ, float maxZ) => new VehicleBox { MinX = minX, MaxX = maxX, MinZ = minZ, MaxZ = maxZ, Floor = float.NaN };
        private static VehicleBox Plan(float minX, float maxX, float minY, float maxY, float minZ, float maxZ) => new VehicleBox { MinX = minX, MaxX = maxX, MinY = minY, MaxY = maxY, MinZ = minZ, MaxZ = maxZ, Floor = float.NaN };
        private static VehicleBox Roofed(float roof, VehicleBox box) { box.Roof = roof; return box; }
        private static VehicleBox Interior() => new VehicleBox { Whole = true, Floor = float.NaN };
        private static VehicleBox Under(float minX, float maxX, float minZ, float maxZ, float floor) => new VehicleBox { MinX = minX, MaxX = maxX, MinZ = minZ, MaxZ = maxZ, Floor = floor };

        private readonly Dictionary<string, VehicleBox[]> m_Table = new Dictionary<string, VehicleBox[]>
        {
            // Cars and pickups (cab only; the bed and the bonnet are outside).
            { "OBJ_CarSedanBase_LOD0", new[] { Roofed(1.45f, Cut(-1.08f, 1.08f, -1.75f, 1.55f)) } },
            { "OBJ_CarSedanBaseDamagedB", new[] { Roofed(1.45f, Cut(-1.08f, 1.08f, -1.75f, 1.55f)) } },
            { "CarSedanBaseMesh_Atlased", new[] { Roofed(1.45f, Cut(-1.04f, 1.04f, -1.75f, 1.55f)) } },
            { "OBJ_CarTruckBaseMesh_A_LOD0", new[] { Roofed(1.6f, Cut(-1.05f, 1.05f, -0.35f, 1.45f)) } },
            { "OBJ_CarTruckBaseMesh_B_LOD0", new[] { Roofed(1.6f, Cut(-1.05f, 1.05f, -0.35f, 1.45f)) } },
            { "OBJ_CarTruckBaseDamagedA", new[] { Roofed(1.6f, Cut(-1.05f, 1.05f, -0.35f, 1.45f)) } },
            { "OBJ_CarTruck_BlackrockBase", new[] { Roofed(1.6f, Cut(-1.05f, 1.05f, -0.35f, 1.45f)) } },
            // Buses.
            { "OBJ_PrisonBus_Complete_mainBody", new[] { Roofed(2.7f, Cut(-1.45f, 1.45f, -5.9f, 4.6f)) } },
            { "OBJ_PrisonBus_Atlased", new[] { Roofed(2.9f, Cut(-1.38f, 1.38f, -5.75f, 4.6f)) } },
            { "OBJ_PrisonBusRearBase_LOD0", new[] { Cut(-1.26f, 1.26f, -2.92f, 2.62f) } },
            // Camp trailers (without the gas bottle at one end and the steps).
            { "STR_CampTrailerA_LOD0", new[] { Cut(-5.1f, 6.4f, -1.75f, 1.75f) } },
            { "STR_CampTrailerB_LOD0", new[] { Cut(-5.1f, 6.4f, -1.75f, 1.75f) } },
            { "STR_CampTrailerC_LOD0", new[] { Cut(-5.15f, 6.2f, -1.75f, 1.75f) } },
            { "STR_CampTrailerBBurnt_LOD0", new[] { Cut(-4.9f, 6.9f, -1.8f, 1.8f) } },
            // Containers standing on the ground.
            { "OBJ_CargoContainer_A1_LOD0", new[] { Cut(-1.9f, 1.72f, -6.4f, 6.78f) } },
            { "OBJ_CargoContainer_B1_LOD0", new[] { Cut(-1.9f, 1.72f, -6.4f, 6.78f) } },
            // Semi trailers: fallen ones are open to the ground, standing ones keep the snow under their floor.
            { "OBJ_TruckB_Dam_LOD0", new[] { Plan(-1.6f, 1.6f, -1.98f, 1.62f, -7.7f, 9.5f) } },
            { "OBJ_Trailer_LOD0", new[] { Under(-1.9f, 1.7f, -6.5f, 6.9f, 1.9f) } },
            { "OBJ_CargoContainer_A_LOD0", new[] { Under(-1.9f, 1.72f, -6.4f, 6.78f, 1.6f) } },
            { "OBJ_CargoContainer_B_LOD0", new[] { Under(-1.9f, 1.72f, -6.4f, 6.78f, 1.6f) } },
            // Helicopters.
            { "OBJ_Helicopter_A2_BodyMain_A_LOD0", new[] { Roofed(2.45f, Cut(-0.93f, 0.93f, -3.15f, 1.8f)) } },
            { "OBJ_Helicopter_A2_BodyMain_A_Dmg_LOD0", new[] { Roofed(2.45f, Cut(-0.93f, 0.93f, -3.15f, 1.8f)) } },
            { "OBJ_Helicopter_B_Ex_MainBody_LOD0", new[] { Roofed(3.6f, Cut(-1.4f, 1.4f, -8.1f, 5.2f)) } },
            // Light planes: their interior meshes.
            { "OBJ_PlaneBeaver_INT_A_LOD0", new[] { Interior() } },
            { "OBJ_PlaneBeaver_INT_A_DAM_LOD0", new[] { Interior() } },
            { "OBJ_PlaneBeaver_INT_A_Main_LOD0", new[] { Interior() } },
            // The airliner's broken fuselage (cabin and nose).
            { "OBJ_PlaneMainBody_LOD0", new[] { Cut(-3.4f, 3.4f, -24f, 1.5f), Cut(-2.2f, 2.2f, -30f, -24f) } },
            { "OBJ_PlaneMidBody_LOD0", new[] { Cut(-3.0f, 3.0f, -2.8f, 7.8f) } },
            { "OBJ_PlaneTailBody_LOD0", new[] { Plan(-3f, 3f, 0.4f, 5.6f, -1.5f, 8f) } },
        };

        private List<Hut> m_Found;

        public void Forget() { m_Found = null; }

        // Scenes loaded later bring their own: true when the count changed, and the ground is to be built again.
        public bool LookAgain()
        {
            if (m_Found == null) return false;
            int before = m_Found.Count;
            m_Found = null;
            return All().Count != before;
        }

        // All the loaded region's vehicles, looked up once.
        public List<Hut> All()
        {
            if (m_Found != null) return m_Found;
            m_Found = new List<Hut>();
            var filters = UnityEngine.Object.FindObjectsOfType<MeshFilter>();
            // Each mesh's name read once (the region's 9000 filters share a few hundred meshes): read for every
            // filter, the look took 200 ms.
            var known = new Dictionary<IntPtr, VehicleBox[]>();
            for (int index = 0; index < filters.Length; index++)
            {
                MeshFilter filter = filters[index];
                Mesh mesh = filter != null ? filter.sharedMesh : null;
                if (mesh == null) continue;
                VehicleBox[] boxes;
                if (!known.TryGetValue(mesh.Pointer, out boxes))
                {
                    if (!m_Table.TryGetValue(mesh.name, out boxes)) boxes = null;
                    known[mesh.Pointer] = boxes;
                }
                if (boxes == null) continue;
                foreach (VehicleBox box in boxes) Add(filter.transform, mesh, box);
            }
            MelonLoader.MelonLogger.Msg("vehicle interiors kept clear of snow: " + m_Found.Count);
            return m_Found;
        }

        private static Vector3 WithAxes(Vector3 centre, int firstAxis, float firstValue, int secondAxis, float secondValue)
        {
            Vector3 point = centre;
            point[firstAxis] = firstValue; point[secondAxis] = secondValue;
            return point;
        }

        private void Add(Transform transform, Mesh mesh, VehicleBox box)
        {
            Vector3 low, high;
            Bounds own = mesh.bounds;
            if (box.Whole) { low = own.min; high = own.max; }
            else
            {
                low = SnowGround.NewVector(box.MinX, box.MinY, box.MinZ);
                high = SnowGround.NewVector(box.MaxX, box.MaxY, box.MaxZ);
                // No vertical span given: the mesh's own.
                if (box.MinY == 0f && box.MaxY == 0f) { low.y = own.min.y; high.y = own.max.y; }
            }

            // The mesh's most upright axis; the other two span the floor plan (some meshes lie on their side).
            Matrix4x4 world = transform.localToWorldMatrix;
            int upAxis = 1;
            float best = -1f;
            for (int axis = 0; axis < 3; axis++)
            {
                Vector4 column = world.GetColumn(axis);
                float length = (float)Math.Sqrt(column.x * column.x + column.y * column.y + column.z * column.z);
                float upright = length > 0f ? Math.Abs(column.y) / length : 0f;
                if (upright > best) { best = upright; upAxis = axis; }
            }
            int sideAxis = upAxis == 0 ? 1 : 0, otherAxis = upAxis == 2 ? 1 : 2;

            // A trailer or its container thrown on its side has no floor to keep the snow under: its closed part
            // (above the floor in its own space) is cut like any other inside.
            float floorAt = box.Floor;
            if (!float.IsNaN(floorAt) && (upAxis != 1 || best < 0.9f)) { low.y = floorAt; floorAt = float.NaN; }

            Vector3 centre = (low + high) * 0.5f;
            Vector3 middle = transform.TransformPoint(centre);
            Vector3 along = transform.TransformPoint(WithAxes(centre, sideAxis, high[sideAxis], otherAxis, centre[otherAxis])) - middle;
            float flat = (float)Math.Sqrt(along.x * along.x + along.z * along.z);
            if (flat < 0.05f) return;

            Hut hut = new Hut
            {
                PivotX = middle.x, PivotZ = middle.z, Cos = along.x / flat, Sin = -along.z / flat,
                MinX = float.MaxValue, MaxX = float.MinValue, MinZ = float.MaxValue, MaxZ = float.MinValue,
                Floor = float.NaN,
            };
            for (int corner = 0; corner < 4; corner++)
            {
                Vector3 point = transform.TransformPoint(WithAxes(centre, sideAxis, (corner & 1) == 0 ? low[sideAxis] : high[sideAxis], otherAxis, (corner & 2) == 0 ? low[otherAxis] : high[otherAxis]));
                float localX, localZ;
                hut.ToLocal(point.x, point.z, out localX, out localZ);
                hut.HalfWidth = Math.Max(hut.HalfWidth, Math.Abs(localX)); hut.HalfDepth = Math.Max(hut.HalfDepth, Math.Abs(localZ));
                hut.MinX = Math.Min(hut.MinX, point.x - SnowGround.HutEaves); hut.MaxX = Math.Max(hut.MaxX, point.x + SnowGround.HutEaves);
                hut.MinZ = Math.Min(hut.MinZ, point.z - SnowGround.HutEaves); hut.MaxZ = Math.Max(hut.MaxZ, point.z + SnowGround.HutEaves);
            }
            if (!float.IsNaN(floorAt))
            {
                Vector3 floor = centre; floor.y = floorAt;
                hut.Floor = transform.TransformPoint(floor).y;
            }
            if (box.Roof > 0f && upAxis == 1 && best >= 0.9f)
            {
                Vector3 roof = centre; roof.y = box.Roof;
                hut.RoofAt = transform.TransformPoint(roof).y;
            }
            m_Found.Add(hut);
        }
    }
}
