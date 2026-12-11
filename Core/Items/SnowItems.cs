using HarmonyLib;
using Il2Cpp;
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Items outdoors: buried under later snow (default) or riding on top of it, by the player's setting.
    // Game saves keep the snowless height; the dropped height is kept in the mod's own file.
    internal class SnowItems
    {
        private const float EVERY = 0.25f, RANGE = 60f, NEW_RANGE = 4f, SETTLE_SECONDS = 5f;
        // Only what lies on the ground itself rides up (this far over it at most): not what is on a table or a shelf.
        private const float ON_GROUND = 0.4f, OF_THE_GROUND = 1.5f;
        private const float COVER = 0.01f;

        private readonly Dictionary<IntPtr, SnowItemEntry> m_Items = new Dictionary<IntPtr, SnowItemEntry>();
        private readonly HashSet<IntPtr> m_Carried = new HashSet<IntPtr>();
        private float m_NextTime, m_Since = -1f;

        // Campfires known, by whether they have pressed the snow down once.
        private readonly HashSet<IntPtr> m_Fires = new HashSet<IntPtr>();
        private float m_FireAt;
        private const float FIRE_EVERY = 1f, FIRE_HALF = 0.4f, FIRE_HIGH = 2f;
        // Burning: bare ground this far round at first, wider with every game hour it burns, up to the most.
        private const float THAW_FIRST = 1f, THAW_PER_HOUR = 0.8f, THAW_MOST = 1.8f, THAW_SLOPE = 0.7f;

        // A burning campfire thaws the snow round it; one just built presses the snow down even before it burns.
        // Out, it is snowed over like anything else.
        private void Campfires(Vector3 player, float real)
        {
            if (real < m_FireAt) return;
            m_FireAt = real + FIRE_EVERY;
            // The fires the game set up itself (barrels and the like) thaw as a campfire does.
            var fires = FireManager.m_Fires;
            for (int index = 0; fires != null && index < fires.Count; index++)
            {
                Fire other = fires[index];
                if (other == null || !other.gameObject.activeInHierarchy || !other.IsBurning() || other.GetComponent<Campfire>() != null) continue;
                Vector3 position = other.transform.position;
                float offsetX = position.x - player.x, offsetZ = position.z - player.z;
                if (offsetX * offsetX + offsetZ * offsetZ <= RANGE * RANGE) Thaw(other, position);
            }
            var all = FireManager.m_Campfires;
            if (all == null) return;
            for (int index = 0; index < all.Count; index++)
            {
                Campfire camp = all[index];
                if (camp == null || !camp.gameObject.activeInHierarchy || camp.m_IsBeingPlaced) continue;
                Vector3 position = camp.transform.position;
                float offsetX = position.x - player.x, offsetZ = position.z - player.z, away = offsetX * offsetX + offsetZ * offsetZ;
                if (away > RANGE * RANGE) continue;
                bool isNew = m_Fires.Add(camp.Pointer) && away < NEW_RANGE * NEW_RANGE && real - m_Since > SETTLE_SECONDS;
                Fire fire = camp.GetComponent<Fire>();
                if (fire != null && fire.IsBurning()) Thaw(fire, position);
                else if (isNew) ModServices.TrailWriter.Flatten(position, 1f, 0f, FIRE_HALF, FIRE_HALF, ModServices.SnowClock.Hours);
            }
        }

        private static void Thaw(Fire fire, Vector3 position)
        {
            float radius = Math.Min(THAW_MOST, THAW_FIRST + Math.Max(0f, fire.GetMinutesBurning()) / 60f * THAW_PER_HOUR);
            // A barrel's or a grill's fire burns well over its foot (1.3 m on a grill): the snow is melted down to
            // the ground under it, not just to the height of the flames.
            float surface, ground;
            if (SnowFine.SurfaceAnywhere(position.x, position.z, out surface, out ground) && position.y > ground && position.y - ground < FIRE_HIGH) position.y = ground;
            ModServices.TrailWriter.Thaw(position, radius, THAW_SLOPE, ModServices.SnowClock.Hours);
        }

        // What is set on a campfire (its cooking places and stones) stays exactly where the game put it.
        private const float ON_FIRE = 1f;
        private static bool OnCampfire(Vector3 position)
        {
            var all = FireManager.m_Campfires;
            if (all == null) return false;
            for (int index = 0; index < all.Count; index++)
            {
                Campfire camp = all[index];
                if (camp == null || camp.m_IsBeingPlaced || !camp.gameObject.activeInHierarchy) continue;
                Vector3 firePosition = camp.transform.position;
                float offsetX = position.x - firePosition.x, offsetZ = position.z - firePosition.z;
                if (offsetX * offsetX + offsetZ * offsetZ < ON_FIRE * ON_FIRE && Math.Abs(position.y - firePosition.y) < 1f) return true;
            }
            return false;
        }

        private const float DEFAULT_HALF_SIZE = 0.4f;
        private const float MOST_HALF_LENGTH = 1.5f;
        // A large thing's outline on the ground, from its meshes in its own frame turned only about the upright.
        private static void Press(GearItem gear)
        {
            Transform root = gear.transform;
            Vector3 forward = root.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude < 0.01f ? Vector3.forward : forward.normalized;
            Vector3 side = new Vector3(forward.z, 0f, -forward.x), position = root.position;
            float minForward = float.MaxValue, maxForward = float.MinValue, minSide = float.MaxValue, maxSide = float.MinValue;
            foreach (var filter in gear.GetComponentsInChildren<MeshFilter>())
            {
                Renderer drawn = filter.GetComponent<Renderer>();
                if (filter.sharedMesh == null || drawn == null || !drawn.enabled) continue;
                Bounds box = filter.sharedMesh.bounds;
                for (int cornerIndex = 0; cornerIndex < 8; cornerIndex++)
                {
                    Vector3 corner = box.center + Vector3.Scale(box.extents, new Vector3((cornerIndex & 1) * 2 - 1, (cornerIndex & 2) - 1, ((cornerIndex & 4) >> 1) - 1));
                    Vector3 from = filter.transform.TransformPoint(corner) - position;
                    float forwardOffset = Vector3.Dot(from, forward), sideOffset = Vector3.Dot(from, side);
                    minForward = Math.Min(minForward, forwardOffset); maxForward = Math.Max(maxForward, forwardOffset); minSide = Math.Min(minSide, sideOffset); maxSide = Math.Max(maxSide, sideOffset);
                }
            }
            if (minForward > maxForward) { minForward = -DEFAULT_HALF_SIZE; maxForward = DEFAULT_HALF_SIZE; minSide = -DEFAULT_HALF_SIZE; maxSide = DEFAULT_HALF_SIZE; }      // skinned only: a plain square
            Vector3 middle = position + forward * ((minForward + maxForward) * 0.5f) + side * ((minSide + maxSide) * 0.5f);
            ModServices.TrailWriter.Flatten(middle, forward.x, forward.z, Math.Min(MOST_HALF_LENGTH, (maxForward - minForward) * 0.5f), Math.Min(MOST_HALF_LENGTH, (maxSide - minSide) * 0.5f), ModServices.SnowClock.Hours);
        }

        // ---- The shape being placed is seen on the snow, not under it: a picture of it drawn up there. The thing
        // itself is not moved - the game checks where it stands (a campfire's stones against the ground).
        private MaterialPropertyBlock m_Tint;

        // No campfire and no bedroll on the ground in snow deeper than this; dug away, the place will do.
        private const float TOO_DEEP = 0.2f, TELL_EVERY = 4f;
        private float m_ToldAt;

        public static bool TooDeepToPlace(PlayerManager hands)
        {
            if (!ModServices.SnowWorld.Active || !ModServices.SnowWorld.Shown || !hands.IsInPlacementMode()) return false;
            GameObject placing = hands.GetObjectToPlace();
            if (placing == null || (placing.GetComponent<Campfire>() == null && placing.GetComponent<Bed>() == null)) return false;
            if (GameManager.GetWeatherComponent().IsIndoorEnvironment()) return false;
            Vector3 position = placing.transform.position;
            float surface, ground;
            if (!Snow(position, position.y, out surface, out ground)) return false;
            // On a floor or a table well over the ground there is no snow to speak of.
            return surface - ground > TOO_DEEP && position.y - ground < ON_GROUND;
        }

        public void TellTooDeep()
        {
            float real = Time.realtimeSinceStartup;
            if (real < m_ToldAt) return;
            m_ToldAt = real + TELL_EVERY;
            HUDMessage.AddMessage($"The snow is too deep here (over {TOO_DEEP * 100f:F0} cm). Dig it away first.");
        }

        private const float LEAST_ITEM_SNOW = 0.02f;
        public void LateUpdate()
        {
            if (!ModServices.SnowWorld.Active) return;
            PlayerManager hands = GameManager.GetPlayerManagerComponent();
            if (hands == null || !hands.IsInPlacementMode()) return;
            GameObject placing = hands.GetObjectToPlace();
            if (placing == null) return;
            Vector3 position = placing.transform.position;
            float surface, ground;
            if (!Snow(position, position.y, out surface, out ground) || surface - ground < LEAST_ITEM_SNOW) return;
            if (position.y - ground > ON_GROUND || position.y - ground < -ON_GROUND) return;
            if (placing.GetComponent<GearItem>() != null && OnCampfire(position)) return;
            Matrix4x4 raise = Matrix4x4.Translate(Vector3.up * (surface - ground));
            if (m_Tint == null) m_Tint = new MaterialPropertyBlock();
            foreach (var filter in placing.GetComponentsInChildren<MeshFilter>())
            {
                MeshRenderer drawn = filter.GetComponent<MeshRenderer>();
                Mesh mesh = filter.sharedMesh;
                if (mesh == null || drawn == null || !drawn.enabled) continue;
                var materials = drawn.sharedMaterials;
                Matrix4x4 place = raise * filter.transform.localToWorldMatrix;
                drawn.GetPropertyBlock(m_Tint);
                for (int materialIndex = 0; materialIndex < materials.Length; materialIndex++)
                    if (materials[materialIndex] != null)
                        Graphics.DrawMesh(mesh, place, materials[materialIndex], filter.gameObject.layer, null, Math.Min(materialIndex, mesh.subMeshCount - 1), m_Tint);
            }
        }

        private const float LIFT_STEP = 0.005f;
        public void Update(Vector3 player)
        {
            float real = Time.realtimeSinceStartup;
            if (m_Since < 0f) m_Since = real;
            if (real < m_NextTime && !ModServices.SnowWorld.Priming) return;
            m_NextTime = real + EVERY;

            var all = GearManager.m_Gear;
            if (all == null) return;
            PlayerManager hands = GameManager.GetPlayerManagerComponent();
            // Both of these keep naming the last item after the look or the placing is over.
            GameObject placing = hands != null && hands.IsInPlacementMode() ? hands.GetObjectToPlace() : null;
            GearItem looked = hands != null && hands.IsInspectModeActive() ? hands.GearItemBeingInspected() : null;
            RegionState region = ModServices.SnowSave.RegionOf(ModServices.SnowWorld.Region);
            Campfires(player, real);
            for (int index = 0; index < all.Count; index++)
            {
                GearItem gear = all[index];
                if (gear == null) continue;
                IntPtr gearId = gear.Pointer;
                // In the hands for a look, or being placed: left alone. Put back where it was, nothing changed.
                if (!gear.m_InPlayerInventory && ((placing != null && gear.gameObject == placing) || (looked != null && looked.Pointer == gearId)))
                {
                    if (m_Items.TryGetValue(gearId, out SnowItemEntry shown)) Uncover(shown);
                    m_Carried.Add(gearId);
                    continue;
                }
                if (gear.m_InPlayerInventory)
                {
                    SnowItemEntry held;
                    if (m_Items.TryGetValue(gearId, out held)) { Uncover(held); region.Items.Remove(held.Key); m_Items.Remove(gearId); }
                    m_Carried.Add(gearId);
                    continue;
                }
                if (!gear.gameObject.activeInHierarchy) continue;
                Transform transform = gear.transform;
                Vector3 position = transform.position;
                float offsetX = position.x - player.x, offsetZ = position.z - player.z, away = offsetX * offsetX + offsetZ * offsetZ;
                if (away > RANGE * RANGE) continue;
                // Still flying (a thrown stone): looked at once it lies.
                Rigidbody body = gear.GetComponent<Rigidbody>();
                if (body != null && !body.isKinematic) continue;

                SnowItemEntry item;
                if (m_Items.TryGetValue(gearId, out item) && (position - item.Wrote).sqrMagnitude > 0.0004f)
                {
                    // Moved by the game since: taken as lying anew where it is now.
                    Uncover(item); region.Items.Remove(item.Key); m_Items.Remove(gearId); item = null;
                    m_Carried.Add(gearId);
                }

                float surface, ground;
                if (!Snow(position, item != null ? item.BaseY : position.y, out surface, out ground)) continue;
                float depth = surface - ground;

                if (item == null)
                {
                    item = new SnowItemEntry { Gear = gear, BaseY = position.y, Height = HeightOf(gear, position.y), Key = KeyOf(gear, position), Wrote = position };
                    float rise;
                    // Just put down by the player: out of the pack, or a part split off a stack beside them.
                    // (Never what was not the player's: the game's own items stay where it put them, under the snow.)
                    bool carried = m_Carried.Remove(gearId);
                    bool dropped = gear.m_BeenInPlayerInventory
                                   && (carried || (away < NEW_RANGE * NEW_RANGE && real - m_Since > SETTLE_SECONDS && !region.Items.ContainsKey(item.Key)));
                    item.Snare = gear.GetComponent<SnareItem>() != null;
                    // A bedroll is not left lying on the snow: it presses its place down to the ground.
                    bool large = gear.GetComponent<Bed>() != null;
                    if (dropped && large && !SnowSettings.ItemsOnTop && position.y - ground < ON_GROUND) Press(gear);
                    if (dropped && !large && !item.Snare && position.y - ground < ON_GROUND)
                    {
                        item.Rise = depth;
                        if (depth > 0f) region.Items[item.Key] = depth;
                    }
                    else if (region.Items.TryGetValue(item.Key, out rise)) item.Rise = rise;
                    m_Items[gearId] = item;
                }

                bool onGround = item.BaseY - ground < ON_GROUND && item.BaseY - ground > -OF_THE_GROUND;
                if (OnCampfire(position)) onGround = false;
                float lift = !onGround ? 0f : SnowSettings.ItemsOnTop || item.Snare ? depth : Math.Min(item.Rise, depth);
                if (Math.Abs(lift - item.Lift) > LIFT_STEP) Place(item, lift);

                // Wholly under the snow: nothing there to aim at.
                bool buried = !SnowSettings.ItemsOnTop && !item.Snare && item.BaseY - ground > -OF_THE_GROUND && item.BaseY + item.Lift + item.Height < surface - COVER;
                if (buried && item.Off == null) Cover(item);
                else if (!buried && item.Off != null) Uncover(item);
            }
        }

        // The drawn snow surface (less trodden and dug) and the ground under a point; false if not built yet.
        // 'restY' is the snowless resting height, which tells a deck's planks from the ground.
        private static bool Snow(Vector3 position, float restY, out float surface, out float ground)
        {
            surface = ground = 0f;
            float onDeck = ModServices.SnowDeck.DepthAt(position.x, position.z, restY);
            if (onDeck >= 0f)
            {
                ground = restY;
                surface = restY + Math.Max(0f, onDeck - Math.Max(0f, ModServices.SnowFineState.Removed(SnowFineState.Cell(position.x), SnowFineState.Cell(position.z))));
                return true;
            }
            SnowChunk chunk = ModServices.SnowWorld.ChunkAt(SnowMath.FloorDiv(SnowState.Cell(position.x), SnowState.BLOCK), SnowMath.FloorDiv(SnowState.Cell(position.z), SnowState.BLOCK));
            if (chunk == null) return false;
            if (!chunk.OpenSurfaceAt(position.x, position.z, out surface, out ground)) { surface = ground = position.y; return true; }     // no snow here (a hut's floor)
            surface -= Math.Max(0f, ModServices.SnowFineState.Removed(SnowFineState.Cell(position.x), SnowFineState.Cell(position.z)));
            surface = Math.Max(surface, ground);
            return true;
        }

        private static float HeightOf(GearItem gear, float baseY)
        {
            float top = baseY + 0.05f;
            foreach (var renderer in gear.GetComponentsInChildren<Renderer>())
                if (renderer != null && renderer.enabled) top = Math.Max(top, renderer.bounds.max.y);
            return Math.Min(top - baseY, 2f);
        }

        private static string KeyOf(GearItem gear, Vector3 position)
        {
            string name = gear.name;
            int cut = name.IndexOfAny(new[] { ' ', '(' });
            if (cut > 0) name = name.Substring(0, cut);
            return string.Format(CultureInfo.InvariantCulture, "{0}|{1:F1}|{2:F1}|{3:F1}", name, position.x, position.y, position.z);
        }

        private static void Place(SnowItemEntry item, float lift)
        {
            Transform transform = item.Gear.transform;
            Vector3 point = transform.position;
            point.y = item.BaseY + lift;
            transform.position = point;
            item.Lift = lift;
            item.Wrote = transform.position;
        }

        private static void Cover(SnowItemEntry item)
        {
            item.Off = new List<Collider>();
            foreach (var collider in item.Gear.GetComponentsInChildren<Collider>())
                if (collider != null && collider.enabled) { collider.enabled = false; item.Off.Add(collider); }
        }

        private static void Uncover(SnowItemEntry item)
        {
            if (item.Off == null) return;
            foreach (var collider in item.Off) if (collider != null) collider.enabled = true;
            item.Off = null;
        }

        public int Lifted { get { int index = 0; foreach (SnowItemEntry item in m_Items.Values) if (item.Lift != 0f) index++; return index; } }

        // While the game writes its save the items stand where they would without us.
        public void Lower()
        {
            foreach (SnowItemEntry item in m_Items.Values)
                if (item.Gear != null && item.Lift != 0f) { Vector3 point = item.Gear.transform.position; point.y = item.BaseY; item.Gear.transform.position = point; }
        }

        public void Raise()
        {
            foreach (SnowItemEntry item in m_Items.Values)
                if (item.Gear != null && item.Lift != 0f) { Vector3 point = item.Gear.transform.position; point.y = item.BaseY + item.Lift; item.Gear.transform.position = point; }
        }

        // The snow goes: every item back as the game has it.
        public void DropAll()
        {
            foreach (SnowItemEntry item in m_Items.Values)
            {
                if (item.Gear == null) continue;
                Uncover(item);
                if (item.Lift != 0f) Place(item, 0f);
            }
            m_Items.Clear();
            m_Carried.Clear();
            m_Fires.Clear();
            m_Since = -1f;
        }
    }
}
