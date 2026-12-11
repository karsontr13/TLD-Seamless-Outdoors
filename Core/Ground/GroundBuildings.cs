using Il2Cpp;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Finds house shells, huts and openings the ground snow must respect.
    internal class GroundBuildings
    {
        // Snow-free cells this close behind a wall (1 m) are the building, not an edge.
        // A roof this small (m²) is a hut; a floor this far over the ground is its inside.
        private const float SMALL_ROOF_M2 = 40f, FLOOR_RISE = 0.08f;
        // A hut's wall line lies this far inside its collider box (the eaves; a fishing hut's matched to the
        // centimetre live), and snow comes under the eaves this far out from it.
        private const float CAR_INSET = 0.1f;     // half a rail car wall
        private const float SPEEDER_HALF_WIDE = 2.23f, SPEEDER_HALF_LONG = 5.28f;
        private const float CAB_BACK = -0.48f, CAB_FRONT = 2.68f, CAB_HALF = 1.03f;     // the railway truck's closed part
        internal const float HUT_INSET = 0.25f, HUT_EAVES = 0.8f, HUT_MIN_HEIGHT = 1.8f;

        // Shells of houses entered through a loading screen, found by the game's door triggers.
        // Ground snow runs through them as through a rock.
        private readonly HashSet<IntPtr> m_Shells = new HashSet<IntPtr>();
        private const float SHELL_BY_DOOR = 1f;

        internal bool Shell(Collider collider) => collider != null && m_Shells.Contains(collider.Pointer);

        // Looking for the doors goes through every object (0.1 to 0.7 s): done once after scenes have come in,
        // behind the game's loading screen when it can be.
        public bool ShellsStale = true;

        // Cave and mine mouths and the other passages out (not houses' doors): the snow lies down to the ground
        // before them, as if trodden, and rises to its full depth over a few metres.
        private const float MOUTH_FLAT = 8f, MOUTH_FULL = 14f, MOUTH_HIGH = 10f;
        private List<Vector3> m_Mouths = new List<Vector3>();

        // The share of the snow's depth that lies at a point: 0 right before a mouth, 1 away from them all.
        internal float Mouth(float x, float z, float y)
        {
            float share = 1f;
            for (int index = 0; index < m_Mouths.Count; index++)
            {
                Vector3 mouth = m_Mouths[index];
                float offsetX = x - mouth.x, offsetZ = z - mouth.z, far = offsetX * offsetX + offsetZ * offsetZ;
                if (far >= MOUTH_FULL * MOUTH_FULL || Math.Abs(y - mouth.y) > MOUTH_HIGH) continue;
                share = Math.Min(share, SnowMath.Smooth(((float)Math.Sqrt(far) - MOUTH_FLAT) / (MOUTH_FULL - MOUTH_FLAT)));
            }
            return share;
        }

        // Looked for again as scenes come in; true when the set changed.
        public bool FindShells()
        {
            if (!ShellsStale) return false;
            ShellsStale = false;
            var found = new HashSet<IntPtr>();
            var mouths = new List<Vector3>();
            bool newMouth = false;
            // Scene objects only: asking Resources for them went through everything loaded (0.85 s, against 0.09).
            foreach (var door in UnityEngine.Object.FindObjectsOfType<LoadScene>(true))
            {
                if (door == null || !door.gameObject.scene.IsValid()) continue;
                if (door.name == "TransitionContact")
                {
                    Vector3 position = door.transform.position;
                    mouths.Add(position);
                    bool known = false;
                    foreach (var mouth in m_Mouths) known |= (mouth - position).sqrMagnitude < 1f;
                    newMouth |= !known;
                    continue;
                }
                if (door.name != "InteriorLoadTrigger") continue;
                foreach (var collider in Physics.OverlapSphere(door.transform.position, SHELL_BY_DOOR))
                    if (collider != null && !collider.isTrigger && collider.name.StartsWith("STR_")) found.Add(collider.Pointer);
            }
            // Houses that are only gone do not rebuild the ground snow, which stays correct as it is.
            m_Mouths = mouths;
            if (newMouth) MelonLoader.MelonLogger.Msg($"Passages the snow lies low before: {mouths.Count}.");
            if (found.IsSubsetOf(m_Shells)) { m_Shells.IntersectWith(found); return newMouth; }
            MelonLoader.MelonLogger.Msg($"Houses newly known: {found.Count - System.Linq.Enumerable.Count(found, m_Shells.Contains)} of {found.Count}.");
            m_Shells.Clear();
            m_Shells.UnionWith(found);
            ModServices.SnowGround.m_Natural.Clear();
            MelonLoader.MelonLogger.Msg($"Houses behind a loading screen: {m_Shells.Count} shells, the ground's snow runs through them.");
            return true;
        }

        private const int MOST_REMEMBERED = 20000;
        internal bool Natural(Collider collider)
        {
            if (collider == null) return false;
            if (m_Shells.Contains(collider.Pointer)) return true;
            bool natural;
            if (ModServices.SnowGround.m_Natural.TryGetValue(collider.Pointer, out natural)) return natural;
            string name = collider.name, rootName = collider.transform.root != null ? collider.transform.root.name : "";
            // Fallen limbs and stumps too (INTERACTIVE_LimbA_Big): read as a deck, the ground's snow lay draped over them.
            natural = name.StartsWith("TRN_") || name.IndexOf("Rock", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Cliff", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Limb", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Stump", StringComparison.OrdinalIgnoreCase) >= 0
                || rootName.IndexOf("Rock", StringComparison.OrdinalIgnoreCase) >= 0;
            if (ModServices.SnowGround.m_Natural.Count > MOST_REMEMBERED) ModServices.SnowGround.m_Natural.Clear();
            ModServices.SnowGround.m_Natural[collider.Pointer] = natural;
            return natural;
        }

        private const float SMALLEST_HUT_HALF = 0.75f;
        internal List<Hut> FindHuts(List<Collider> colliders, int mask)
        {
            var huts = new List<Hut>();
            foreach (var collider in colliders)
            {
                if (collider == null || Natural(collider)) continue;
                // Only things known to be closed with their interior in this scene are cut out of the snow;
                // size and roof tests would also catch debris and leave walls of snow round it.
                string name = collider.name;
                // The railway truck: one box over cab and engine bay, in the truck's own space,
                // from the rear glass to the grille, inside the door skins.
                if (name.StartsWith("OBJ_CarRailwayTruckBase"))
                {
                    Transform truck = collider.transform;
                    double turn = truck.eulerAngles.y * Math.PI / 180.0;
                    Bounds around = collider.bounds;
                    huts.Add(new Hut
                    {
                        PivotX = truck.position.x, PivotZ = truck.position.z, Cos = (float)Math.Cos(turn), Sin = (float)Math.Sin(turn),
                        CentreX = 0f, CentreZ = (CAB_BACK + CAB_FRONT) * 0.5f, HalfWidth = CAB_HALF, HalfDepth = (CAB_FRONT - CAB_BACK) * 0.5f,
                        MinX = around.min.x - HUT_EAVES, MaxX = around.max.x + HUT_EAVES,
                        MinZ = around.min.z - HUT_EAVES, MaxZ = around.max.z + HUT_EAVES,
                    });
                    continue;
                }
                // Sedans, truck cabs and the cab tractor have floors below deep snow.
                // Boxes are in each one's own space, from glass and interior out to the body's skin.
                float carHalf = 0f, carBack = 0f, carFront = 0f;
                if (name == "OBJ_CarSedanBase_Prefab") { carHalf = 1.08f; carBack = -1.75f; carFront = 1.55f; }
                else if (name == "OBJ_CarTruckInterior_A_Prefab") { carHalf = 1.07f; carBack = -0.32f; carFront = 1.46f; }
                else if (name == "OBJ_TractorA_Prefab") { carHalf = 0.86f; carBack = -1.4f; carFront = 0.42f; }
                if (carHalf > 0f)
                {
                    Transform car = collider.transform;
                    double turn = car.eulerAngles.y * Math.PI / 180.0;
                    Bounds around = collider.bounds;
                    huts.Add(new Hut
                    {
                        PivotX = car.position.x, PivotZ = car.position.z, Cos = (float)Math.Cos(turn), Sin = (float)Math.Sin(turn),
                        CentreX = 0f, CentreZ = (carBack + carFront) * 0.5f, HalfWidth = carHalf, HalfDepth = (carFront - carBack) * 0.5f,
                        MinX = around.min.x - HUT_EAVES - 1f, MaxX = around.max.x + HUT_EAVES + 1f,
                        MinZ = around.min.z - HUT_EAVES - 1f, MaxZ = around.max.z + HUT_EAVES + 1f,
                    });
                    continue;
                }
                // A covered rail car's floor is below the outside snow; the box is the floor itself,
                // with its edge hidden in the side walls.
                if (name == "FloorCol" && collider.transform.parent != null && collider.transform.parent.name.StartsWith("OBJ_RailCarA2"))
                {
                    Transform floorTransform = collider.transform;
                    double turn = floorTransform.eulerAngles.y * Math.PI / 180.0;
                    Vector3 size = floorTransform.lossyScale;
                    BoxCollider floor = collider.TryCast<BoxCollider>();
                    if (floor == null) continue;
                    Bounds around = collider.bounds;
                    huts.Add(new Hut
                    {
                        PivotX = floorTransform.position.x, PivotZ = floorTransform.position.z, Cos = (float)Math.Cos(turn), Sin = (float)Math.Sin(turn),
                        CentreX = floor.center.x * size.x, CentreZ = floor.center.z * size.z,
                        HalfWidth = Math.Abs(floor.size.x * size.x) * 0.5f - CAR_INSET, HalfDepth = Math.Abs(floor.size.z * size.z) * 0.5f - CAR_INSET,
                        MinX = around.min.x - HUT_EAVES, MaxX = around.max.x + HUT_EAVES,
                        MinZ = around.min.z - HUT_EAVES, MaxZ = around.max.z + HUT_EAVES,
                    });
                    continue;
                }
                // The crew speeder's cabin, in its own space (walls' outer skin at 2.20 across, 5.25 along).
                // The cut lies just outside the skin so the snow's edge never shows inside.
                if (name == "OBJ_CrewSpeeder_LOD0" || name == "ENCAMPMENT_CrewSpeeder")
                {
                    Transform speeder = collider.transform;
                    double turn = speeder.eulerAngles.y * Math.PI / 180.0;
                    Bounds around = collider.bounds;
                    huts.Add(new Hut
                    {
                        PivotX = speeder.position.x, PivotZ = speeder.position.z, Cos = (float)Math.Cos(turn), Sin = (float)Math.Sin(turn),
                        CentreX = 0f, CentreZ = 0f, HalfWidth = SPEEDER_HALF_WIDE, HalfDepth = SPEEDER_HALF_LONG,
                        MinX = around.min.x - HUT_EAVES, MaxX = around.max.x + HUT_EAVES,
                        MinZ = around.min.z - HUT_EAVES, MaxZ = around.max.z + HUT_EAVES,
                    });
                    continue;
                }
                // A mine entrance with a see-through gate: its box runs from just inside the gate to the back wall.
                if (name.StartsWith("STR_MineEntranceABase"))
                {
                    Transform mine = collider.transform;
                    double turn = mine.eulerAngles.y * Math.PI / 180.0;
                    Bounds around = collider.bounds;
                    huts.Add(new Hut
                    {
                        PivotX = mine.position.x, PivotZ = mine.position.z, Cos = (float)Math.Cos(turn), Sin = (float)Math.Sin(turn),
                        CentreX = 0.1f, CentreZ = 0.55f, HalfWidth = 2.2f, HalfDepth = 2.6f,
                        MinX = around.min.x - HUT_EAVES, MaxX = around.max.x + HUT_EAVES,
                        MinZ = around.min.z - HUT_EAVES, MaxZ = around.max.z + HUT_EAVES,
                    });
                    continue;
                }
                if (!name.StartsWith("STR_FishingCabin") && name.IndexOf("Outhouse", StringComparison.Ordinal) < 0) continue;
                const float inset = HUT_INSET;
                Bounds local;
                var meshCollider = collider.TryCast<MeshCollider>();
                var boxCollider = meshCollider == null ? collider.TryCast<BoxCollider>() : null;
                if (meshCollider != null && meshCollider.sharedMesh != null) local = meshCollider.sharedMesh.bounds;
                else if (boxCollider != null) local = new Bounds(boxCollider.center, boxCollider.size);
                else continue;

                Transform transform = collider.transform;
                Vector3 angles = transform.eulerAngles, scale = transform.lossyScale, extents = local.extents, localCentre = local.center;
                // Upright only: a toppled box is no building.
                if (Math.Min(Math.Abs(angles.x), Math.Abs(360f - angles.x)) > 3f || Math.Min(Math.Abs(angles.z), Math.Abs(360f - angles.z)) > 3f) continue;
                float halfWidth = Math.Abs(extents.x * scale.x), halfDepth = Math.Abs(extents.z * scale.z), height = Math.Abs(local.size.y * scale.y);
                if (height < HUT_MIN_HEIGHT || halfWidth < SMALLEST_HUT_HALF || halfDepth < SMALLEST_HUT_HALF || 4f * halfWidth * halfDepth > SMALL_ROOF_M2) continue;

                // Roofed: something built at least SHELTER_GAP over the ground at its middle.
                Bounds worldBounds = collider.bounds;
                Vector3 middle = worldBounds.center;
                float ground;
                if (!ModServices.GroundTerrains.TerrainHeight(middle.x, middle.z, out ground)) continue;
                RaycastHit hit;
                if (!Physics.Raycast(SnowGround.NewVector(middle.x, worldBounds.max.y + 1f, middle.z), Vector3.down, out hit, worldBounds.size.y + 2f, mask, QueryTriggerInteraction.Ignore)
                    || hit.point.y - ground < SnowGround.SHELTER_GAP || Natural(hit.collider)) continue;

                Vector3 position = transform.position;
                double yaw = angles.y * Math.PI / 180.0;
                huts.Add(new Hut
                {
                    PivotX = position.x, PivotZ = position.z, Cos = (float)Math.Cos(yaw), Sin = (float)Math.Sin(yaw),
                    CentreX = localCentre.x * scale.x, CentreZ = localCentre.z * scale.z, HalfWidth = halfWidth - inset, HalfDepth = halfDepth - inset,
                    MinX = worldBounds.min.x - HUT_EAVES, MaxX = worldBounds.max.x + HUT_EAVES, MinZ = worldBounds.min.z - HUT_EAVES, MaxZ = worldBounds.max.z + HUT_EAVES,
                });
            }
            // Vehicles, by their mesh: those reaching into the ground these colliders cover.
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var collider in colliders)
            {
                if (collider == null) continue;
                Bounds covered = collider.bounds;
                minX = Math.Min(minX, covered.min.x); maxX = Math.Max(maxX, covered.max.x);
                minZ = Math.Min(minZ, covered.min.z); maxZ = Math.Max(maxZ, covered.max.z);
            }
            foreach (Hut vehicle in ModServices.SnowVehicles.All())
                if (vehicle.MaxX >= minX && vehicle.MinX <= maxX && vehicle.MaxZ >= minZ && vehicle.MinZ <= maxZ) huts.Add(vehicle);
            return huts;
        }
    }
}
