using Il2Cpp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Writes footsteps, animals, flattening and thaw into the trail record.
    internal class TrailWriter
    {
        // First walk through fresh snow: a broken path of boot holes (photo 1). Half width, rim.
        private const float PATH_HALF_WIDTH = 0.22f, PATH_RIM = 0.16f;
        // Boot hole radii along / across the step; it goes down to the ground.
        private const float BOOT_LONG = 0.17f, BOOT_WIDE = 0.085f;
        // No boot holes in snow shallower than this, where they would look like hard-edged ovals.
        private const float BOOT_FROM = 0.3f;
        // Cells looked at around the feet: the path and its rim, and a boot hole's rim beside it.
        private const float REACH = 0.5f;

        // ── Stamping ──

        private static float Hash(int x, int z, int salt)
        {
            uint hash = (uint)(x * 374761393 + z * 668265263 + salt * 1442695041);
            hash = (hash ^ (hash >> 13)) * 1274126177u;
            return ((hash ^ (hash >> 16)) & 0xffff) / 65536f;
        }

        // Smooth value noise over cells of the given size: the lumps of broken snow.
        private static float Noise(int fineColumn, int fineRow, int size, int salt)
        {
            int minX = SnowMath.FloorDiv(fineColumn, size), minZ = SnowMath.FloorDiv(fineRow, size);
            float fractionX = (fineColumn - minX * size) / (float)size, fractionZ = (fineRow - minZ * size) / (float)size;
            fractionX = fractionX * fractionX * (3f - 2f * fractionX); fractionZ = fractionZ * fractionZ * (3f - 2f * fractionZ);
            float value00 = Hash(minX, minZ, salt), value10 = Hash(minX + 1, minZ, salt), value01 = Hash(minX, minZ + 1, salt), value11 = Hash(minX + 1, minZ + 1, salt);
            return value00 + (value10 - value00) * fractionX + (value01 - value00) * fractionZ + (value00 - value10 - value01 + value11) * fractionX * fractionZ;
        }

        // Cells broken during the last RECENT metres walked. Only trodden snow outside them counts as an
        // earlier trail, which a second pass treads down to the ground.
        private const float RECENT = 3f;
        private float m_Walked, m_WalkX, m_WalkZ;
        private readonly Dictionary<long, float> m_Fresh = new Dictionary<long, float>();
        private readonly Queue<long> m_FreshOrder = new Queue<long>();

        private static long FreshKey(int fineColumn, int fineRow) => SnowMath.Key(SnowMath.FloorDiv(fineColumn, SnowFine.NODE), SnowMath.FloorDiv(fineRow, SnowFine.NODE));
        private bool Fresh(int fineColumn, int fineRow) => m_Fresh.ContainsKey(FreshKey(fineColumn, fineRow));

        private void Walked(Vector3 feet)
        {
            float movedX = feet.x - m_WalkX, movedZ = feet.z - m_WalkZ, moved = (float)Math.Sqrt(movedX * movedX + movedZ * movedZ);
            m_WalkX = feet.x; m_WalkZ = feet.z;
            if (moved < 1f) m_Walked += moved;
            while (m_FreshOrder.Count > 0 && m_Walked - m_Fresh[m_FreshOrder.Peek()] > RECENT) m_Fresh.Remove(m_FreshOrder.Dequeue());
        }

        private const float LEAST_CHANGE = 0.005f;
        // A step only ever takes more snow out.
        private void Write(int fineColumn, int fineRow, float target, float hours)
        {
            float current = ModServices.SnowFineState.Removed(fineColumn, fineRow);
            if (target > current + LEAST_CHANGE)
            {
                // Untrodden until now: broken by this walk. (An animal's trail is not the walker's.)
                if (current <= LEAST_CHANGE && !ModServices.SnowFine.m_Plowing && !Fresh(fineColumn, fineRow))
                {
                    long key = FreshKey(fineColumn, fineRow);
                    m_Fresh[key] = m_Walked;
                    m_FreshOrder.Enqueue(key);
                }
                // A first step into a block draws its patch (and hides the coarse quads under it) this frame,
                // not at the next scan half a second later.
                if (ModServices.SnowFineState.Set(fineColumn, fineRow, target, hours))
                    ModServices.SnowFine.Add(SnowMath.FloorDiv(fineColumn, SnowFine.SIDE_CELLS), SnowMath.FloorDiv(fineRow, SnowFine.SIDE_CELLS), (int)Math.Round(SnowState.BLOCK * SnowState.CELL / SnowFine.BLOCK_METRES));
                ModServices.SnowFine.Touch(fineColumn, fineRow);
                ModServices.SnowDeck.Touch(fineColumn, fineRow);
            }
        }

        private const float AHEAD_FROM = 0.35f;
        private const float AHEAD_TO = 0.8f;
        private const float AHEAD_STEP = 0.15f;
        private const float FAR_AHEAD = 0.6f;
        private const float BROKEN_SHARE = 0.35f;
        private const float LEAST_AHEAD_SNOW = 0.05f;
        private const float LEAST_PATH_SNOW = 0.02f;
        private const float EDGE_RAGGEDNESS = 0.08f;
        // One frame of walking. Fresh snow ahead: the broken path, with a boot hole where the foot came down.
        // Snow ahead already broken (an old trail): left as it is. Returns the depth that slows the player.
        public float Walk(Vector3 feet, float headingX, float headingZ, bool moving, bool boot, float bootX, float bootZ,
                                 float bootHeadingX, float bootHeadingZ, float hours, ref bool onTrail)
        {
            if (!moving) return 0f;
            Walked(feet);
            if (AtDoorway(feet)) Crush(feet, hours);
            ModServices.SnowFine.m_FeetY = feet.y;
            ModServices.SnowFine.m_OnDeck = ModServices.SnowDeck.DepthAt(feet.x, feet.z, feet.y) >= 0f;
            if (!ModServices.SnowFine.m_OnDeck && TrailDepth.AboveGround(feet)) return 0f;
            float sideX = -headingZ, sideZ = headingX;

            // Ahead, inside the path's width: how much of the snow is still there.
            float ahead = 0f, ratio = 0f, beyond = 0f; int seen = 0, seenBeyond = 0;
            for (float reachAhead = AHEAD_FROM; reachAhead <= AHEAD_TO; reachAhead += AHEAD_STEP)
                for (float sideways = -0.15f; sideways <= 0.151f; sideways += 0.15f)
                {
                    float x = feet.x + headingX * reachAhead + sideX * sideways, z = feet.z + headingZ * reachAhead + sideZ * sideways;
                    float depth = TrailDepth.DepthAt(x, z);
                    if (depth <= LEAST_AHEAD_SNOW) continue;
                    float gone = Math.Max(0f, ModServices.SnowFineState.Removed(SnowFineState.Cell(x), SnowFineState.Cell(z)));
                    ahead = Math.Max(ahead, Math.Max(0f, depth - gone));
                    float before = Fresh(SnowFineState.Cell(x), SnowFineState.Cell(z)) ? 0f : Math.Min(1f, gone / depth);
                    ratio += before; seen++;
                    // Further out, past the edge of what is being broken now.
                    if (reachAhead > FAR_AHEAD) { beyond += before; seenBeyond++; }
                }
            if (seen > 0) onTrail = ratio / seen > BROKEN_SHARE;
            AgainstThings(feet, hours);
            OneFloor(feet, hours);
            // Walking an old trail costs nothing, and treads it flat to the ground, where the game's own boot prints show.
            if (onTrail)
            {
                if (seenBeyond > 0 && beyond / seenBeyond > BROKEN_SHARE) Level(feet, hours);
                return 0f;
            }
            int centreColumn = SnowFineState.Cell(feet.x), centreRow = SnowFineState.Cell(feet.z);
            int reach = (int)Math.Ceiling(REACH / SnowFine.CELL);
            float bootSideX = -bootHeadingZ, bootSideZ = bootHeadingX;
            boot = boot && TrailDepth.DepthAt(bootX, bootZ) >= BOOT_FROM;
            ModServices.TrailDepth.Depths(centreColumn - reach, centreRow - reach, centreColumn + reach, centreRow + reach);
            for (int fineRow = centreRow - reach; fineRow <= centreRow + reach; fineRow++)
                for (int fineColumn = centreColumn - reach; fineColumn <= centreColumn + reach; fineColumn++)
                {
                    float x = fineColumn * SnowFine.CELL, z = fineRow * SnowFine.CELL;
                    float offsetX = x - feet.x, offsetZ = z - feet.z;
                    float fromFeet = (float)Math.Sqrt(offsetX * offsetX + offsetZ * offsetZ);
                    float bootDistance = 2f;
                    if (boot)
                    {
                        float fromBootX = x - bootX, fromBootZ = z - bootZ;
                        float bootAlong = (fromBootX * bootHeadingX + fromBootZ * bootHeadingZ) / BOOT_LONG, bootAcross = (fromBootX * bootSideX + fromBootZ * bootSideZ) / BOOT_WIDE;
                        bootDistance = (float)Math.Sqrt(bootAlong * bootAlong + bootAcross * bootAcross);
                    }
                    if (fromFeet > REACH && bootDistance > 1.5f) continue;
                    float depth = ModServices.TrailDepth.DepthIn(fineColumn, fineRow);
                    if (depth <= LEAST_PATH_SNOW) continue;

                    // Only smooth noise 12 to 30 cm across; per-cell noise would make needles.
                    float fineNoise = Noise(fineColumn, fineRow, 4, 1), coarseNoise = Noise(fineColumn, fineRow, 10, 2);
                    // A ragged outline: every edge is pushed in or out by the coarser noise.
                    float ragged = fromFeet + (coarseNoise - 0.5f) * EDGE_RAGGEDNESS;
                    float target = float.NaN;

                    if (ragged < PATH_HALF_WIDTH)
                        // Broken, not packed: a third to two thirds gone, in soft lumps.
                        target = depth * (0.32f + 0.3f * fineNoise + 0.08f * coarseNoise);
                    else if (ragged < PATH_HALF_WIDTH + PATH_RIM)
                        target = depth * SnowMath.Smooth((PATH_HALF_WIDTH + PATH_RIM - ragged) / PATH_RIM) * (0.3f + 0.3f * fineNoise);

                    if (bootDistance <= 1f)
                    {
                        // The boot hole: down to the ground in its middle, its sides sloping out to the rim.
                        float hole = (depth + 0.05f) * SnowMath.Smooth((1f - bootDistance) / 0.45f) * (0.9f + 0.1f * fineNoise);
                        target = float.IsNaN(target) ? hole : Math.Max(target, hole);
                    }
                    else if (bootDistance <= 1.5f)
                    {
                        float rim = depth * SnowMath.Smooth((1.5f - bootDistance) / 0.5f) * (0.25f + 0.3f * fineNoise);
                        target = float.IsNaN(target) ? rim : Math.Max(target, rim);
                    }

                    if (!float.IsNaN(target)) Write(fineColumn, fineRow, target, hours);
                }
            return ahead;
        }

        private const float FLOOR_FULL = 1.1f, FLOOR_OUT = 1.5f, FLOOR_MOVE = 0.2f;
        private const float TRODDEN = 0.2f, PACKED = 0.35f;     // share of the depth gone; share left
        private const int PACKED_CELLS = 300;                  // about 0.3 m²: less is a chance deep spot
        private float m_FloorX, m_FloorZ;
        private readonly List<float> m_Packed = new List<float>();

        private const float LEAST_REMOVED = 0.02f;
        private const float LEAST_FLOOR_SNOW = 0.05f;
        private const float LEAST_DROP = 0.01f;
        // Where a trodden floor lies near the walker, everything else trodden round it comes down to it: no ledges
        // left between once and often walked. Untouched snow stays, and so does a fresh trail with no floor yet.
        private void OneFloor(Vector3 feet, float hours)
        {
            float movedX = feet.x - m_FloorX, movedZ = feet.z - m_FloorZ;
            if (movedX * movedX + movedZ * movedZ < FLOOR_MOVE * FLOOR_MOVE) return;
            m_FloorX = feet.x; m_FloorZ = feet.z;
            int centreColumn = SnowFineState.Cell(feet.x), centreRow = SnowFineState.Cell(feet.z), reach = (int)Math.Ceiling(FLOOR_OUT / SnowFine.CELL);
            ModServices.TrailDepth.Depths(centreColumn - reach, centreRow - reach, centreColumn + reach, centreRow + reach);
            m_Packed.Clear();
            for (int fineRow = centreRow - reach; fineRow <= centreRow + reach; fineRow += 2)
                for (int fineColumn = centreColumn - reach; fineColumn <= centreColumn + reach; fineColumn += 2)
                {
                    float gone = ModServices.SnowFineState.Removed(fineColumn, fineRow);
                    if (gone <= LEAST_REMOVED || Fresh(fineColumn, fineRow)) continue;
                    float depth = ModServices.TrailDepth.DepthIn(fineColumn, fineRow);
                    if (depth > LEAST_FLOOR_SNOW && depth - gone < depth * PACKED) m_Packed.Add(Math.Max(0f, depth - gone));
                }
            if (m_Packed.Count * 4 < PACKED_CELLS) return;
            m_Packed.Sort();
            float floor = m_Packed[m_Packed.Count / 4];
            for (int fineRow = centreRow - reach; fineRow <= centreRow + reach; fineRow++)
                for (int fineColumn = centreColumn - reach; fineColumn <= centreColumn + reach; fineColumn++)
                {
                    float gone = ModServices.SnowFineState.Removed(fineColumn, fineRow);
                    if (gone <= LEAST_REMOVED || Fresh(fineColumn, fineRow)) continue;
                    float x = fineColumn * SnowFine.CELL - feet.x, z = fineRow * SnowFine.CELL - feet.z, distance = (float)Math.Sqrt(x * x + z * z);
                    if (distance >= FLOOR_OUT) continue;
                    float depth = ModServices.TrailDepth.DepthIn(fineColumn, fineRow);
                    if (depth <= LEAST_FLOOR_SNOW || gone < depth * TRODDEN || depth - gone <= floor + LEAST_DROP) continue;
                    float share = SnowMath.Smooth(Math.Min(1f, (FLOOR_OUT - distance) / (FLOOR_OUT - FLOOR_FULL)));
                    Write(fineColumn, fineRow, gone + (depth - floor - gone) * share, hours);
                }
        }

        private const int SIDE_RAYS = 16;
        private const float SIDE_REACH = 1.1f, SIDE_HALF = 0.22f, SIDE_PAST = 0.2f, SIDE_MOVE = 0.12f;
        private float m_SideX, m_SideZ;

        // A solid thing keeps the walker off the snow against it,
        // so snow between the walker and anything within arm's reach is pressed down too.
        private void AgainstThings(Vector3 feet, float hours)
        {
            float movedX = feet.x - m_SideX, movedZ = feet.z - m_SideZ;
            if (movedX * movedX + movedZ * movedZ < SIDE_MOVE * SIDE_MOVE) return;
            m_SideX = feet.x; m_SideZ = feet.z;
            for (int ray = 0; ray < SIDE_RAYS; ray++)
            {
                double angle = ray * Math.PI * 2.0 / SIDE_RAYS;
                float headingX = (float)Math.Cos(angle), headingZ = (float)Math.Sin(angle);
                float far = -1f;
                foreach (float height in new[] { 0.3f, 0.8f })
                {
                    RaycastHit hit;
                    if (!Physics.Raycast(SnowGround.NewVector(feet.x, feet.y + height, feet.z), SnowGround.NewVector(headingX, 0f, headingZ), out hit, SIDE_REACH,
                                         ModServices.SnowWorld.Mask, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.collider == null || hit.collider.attachedRigidbody != null || hit.collider.GetIl2CppType().Name == "TerrainCollider") continue;
                    far = Math.Max(far, hit.distance);
                }
                if (far < 0f) continue;
                Press(feet, headingX, headingZ, far + SIDE_PAST, hours);
            }
        }

        private const float LEAST_PRESSED_SNOW = 0.03f;
        private const float PRESS_LEFT = 0.02f;
        // The snow along one way from the feet, down to them; its sides sloping up.
        private void Press(Vector3 feet, float headingX, float headingZ, float length, float hours)
        {
            float endX = feet.x + headingX * length, endZ = feet.z + headingZ * length;
            int firstColumn = SnowFineState.Cell(Math.Min(feet.x, endX) - SIDE_HALF), lastColumn = SnowFineState.Cell(Math.Max(feet.x, endX) + SIDE_HALF);
            int firstRow = SnowFineState.Cell(Math.Min(feet.z, endZ) - SIDE_HALF), lastRow = SnowFineState.Cell(Math.Max(feet.z, endZ) + SIDE_HALF);
            ModServices.TrailDepth.Depths(firstColumn, firstRow, lastColumn, lastRow);
            for (int fineRow = firstRow; fineRow <= lastRow; fineRow++)
                for (int fineColumn = firstColumn; fineColumn <= lastColumn; fineColumn++)
                {
                    float x = fineColumn * SnowFine.CELL - feet.x, z = fineRow * SnowFine.CELL - feet.z;
                    float along = Math.Max(0f, Math.Min(length, x * headingX + z * headingZ));
                    float acrossX = x - headingX * along, acrossZ = z - headingZ * along, distance = (float)Math.Sqrt(acrossX * acrossX + acrossZ * acrossZ);
                    if (distance >= SIDE_HALF) continue;
                    float depth = ModServices.TrailDepth.DepthIn(fineColumn, fineRow);
                    if (depth <= LEAST_PRESSED_SNOW) continue;
                    Write(fineColumn, fineRow, (depth - PRESS_LEFT) * SnowMath.Smooth((SIDE_HALF - distance) / (SIDE_HALF * 0.5f)), hours);
                }
        }

        private const float LEVEL_HALF = 0.3f, LEVEL_RIM = 0.14f;

        private const float LEAST_LEVEL_SNOW = 0.02f;
        // Trodden again: one even floor, the ground itself or a deck's planks.
        private void Level(Vector3 feet, float hours)
        {
            float outer = LEVEL_HALF + LEVEL_RIM;
            int centreColumn = SnowFineState.Cell(feet.x), centreRow = SnowFineState.Cell(feet.z), reach = (int)Math.Ceiling(outer / SnowFine.CELL);
            ModServices.TrailDepth.Depths(centreColumn - reach, centreRow - reach, centreColumn + reach, centreRow + reach);
            for (int fineRow = centreRow - reach; fineRow <= centreRow + reach; fineRow++)
                for (int fineColumn = centreColumn - reach; fineColumn <= centreColumn + reach; fineColumn++)
                {
                    float offsetX = fineColumn * SnowFine.CELL - feet.x, offsetZ = fineRow * SnowFine.CELL - feet.z, distance = (float)Math.Sqrt(offsetX * offsetX + offsetZ * offsetZ);
                    if (distance >= outer) continue;
                    float depth = ModServices.TrailDepth.DepthIn(fineColumn, fineRow);
                    if (depth <= LEAST_LEVEL_SNOW) continue;
                    Write(fineColumn, fineRow, depth * SnowMath.Smooth((outer - distance) / LEVEL_RIM), hours);
                }
        }

        private const float PLOW_MARGIN = 0.04f;
        private const float PLOW_RAGGEDNESS = 0.08f;
        private const float LEAST_PLOW_SNOW = 0.02f;
        // An animal's trail along one stretch of its way: broken snow over its width, softly lumped, sloping out at
        // the rim. 'from' and 'to' are where its feet were; on a deck it is the deck's snow that is broken.
        public void Plow(Vector3 from, Vector3 target, float half, float rim, float share, float most, float hours)
        {
            float keptY = ModServices.SnowFine.m_FeetY; bool keptDeck = ModServices.SnowFine.m_OnDeck;
            ModServices.SnowFine.m_FeetY = target.y;
            ModServices.SnowFine.m_Plowing = true;
            ModServices.SnowFine.m_OnDeck = ModServices.SnowDeck.DepthAt(target.x, target.z, target.y) >= 0f;
            // Up on a rock or a trunk it leaves nothing.
            if (ModServices.SnowFine.m_OnDeck || !TrailDepth.AboveGround(target))
            {
                float reach = half + rim + PLOW_MARGIN;
                float movedX = target.x - from.x, movedZ = target.z - from.z, lengthSquared = Math.Max(1e-6f, movedX * movedX + movedZ * movedZ);
                int firstColumn = SnowFineState.Cell(Math.Min(from.x, target.x) - reach), lastColumn = SnowFineState.Cell(Math.Max(from.x, target.x) + reach);
                int firstRow = SnowFineState.Cell(Math.Min(from.z, target.z) - reach), lastRow = SnowFineState.Cell(Math.Max(from.z, target.z) + reach);
                ModServices.TrailDepth.Depths(firstColumn, firstRow, lastColumn, lastRow);
                for (int fineRow = firstRow; fineRow <= lastRow; fineRow++)
                    for (int fineColumn = firstColumn; fineColumn <= lastColumn; fineColumn++)
                    {
                        float x = fineColumn * SnowFine.CELL, z = fineRow * SnowFine.CELL;
                        float along = Math.Max(0f, Math.Min(1f, ((x - from.x) * movedX + (z - from.z) * movedZ) / lengthSquared));
                        float offsetX = x - from.x - movedX * along, offsetZ = z - from.z - movedZ * along;
                        float distance = (float)Math.Sqrt(offsetX * offsetX + offsetZ * offsetZ) + (Noise(fineColumn, fineRow, 10, 2) - 0.5f) * PLOW_RAGGEDNESS;
                        if (distance >= half + rim) continue;
                        float depth = ModServices.TrailDepth.DepthIn(fineColumn, fineRow);
                        if (depth <= LEAST_PLOW_SNOW) continue;
                        float taken = Math.Min(most, depth * share) * (0.85f + 0.3f * Noise(fineColumn, fineRow, 4, 1));
                        if (distance > half) taken *= SnowMath.Smooth((half + rim - distance) / rim);
                        Write(fineColumn, fineRow, Math.Min(taken, depth), hours);
                    }
            }
            ModServices.SnowFine.m_FeetY = keptY; ModServices.SnowFine.m_OnDeck = keptDeck; ModServices.SnowFine.m_Plowing = false;
        }

        private const float DOOR_RAY_LIFT = 0.3f;
        private const float DOOR_RAY_LENGTH = 0.6f;
        // By a fishing hut's door or its ramp (not its walls), or up on the floor of a house the snow runs through.
        private static bool AtDoorway(Vector3 feet)
        {
            foreach (var collider in Physics.OverlapSphere(SnowGround.NewVector(feet.x, feet.y + 0.5f, feet.z), DOOR_NEAR, ModServices.SnowWorld.Mask, QueryTriggerInteraction.Ignore))
                if (collider != null && ((collider.name.StartsWith("STR_FishingCabin") && (collider.name.Contains("Door") || collider.name.Contains("Ramp")))
                                  || collider.name.StartsWith("OBJ_RailCarA2_Door") || collider.name == "INTERACTIVE_CrewSpeederDoor")) return true;
            RaycastHit hit;
            return Physics.Raycast(SnowGround.NewVector(feet.x, feet.y + DOOR_RAY_LIFT, feet.z), Vector3.down, out hit, DOOR_RAY_LENGTH, ModServices.SnowWorld.Mask, QueryTriggerInteraction.Ignore)
                && ModServices.GroundBuildings.Shell(hit.collider);
        }

        private const float CRUSH_ABOVE_FEET = 0.02f;
        private const float LEAST_CRUSH = 0.02f;
        // Walking through, whatever stands higher than the feet is crushed down to them, all the way at once, so no
        // wall of snow is left standing in a doorway; round the edge it slopes up again.
        private void Crush(Vector3 feet, float hours)
        {
            int centreColumn = SnowFineState.Cell(feet.x), centreRow = SnowFineState.Cell(feet.z);
            int reach = (int)Math.Ceiling(CRUSH_OUT / SnowFine.CELL);
            for (int fineRow = centreRow - reach; fineRow <= centreRow + reach; fineRow++)
                for (int fineColumn = centreColumn - reach; fineColumn <= centreColumn + reach; fineColumn++)
                {
                    float x = fineColumn * SnowFine.CELL, z = fineRow * SnowFine.CELL;
                    float distance = (float)Math.Sqrt((x - feet.x) * (x - feet.x) + (z - feet.z) * (z - feet.z));
                    if (distance >= CRUSH_OUT) continue;
                    float surface, ground;
                    if (!SnowFine.SurfaceAnywhere(x, z, out surface, out ground)) continue;
                    float over = surface - Math.Max(ground, feet.y + CRUSH_ABOVE_FEET);
                    if (over <= LEAST_CRUSH) continue;
                    float share = SnowMath.Smooth((CRUSH_OUT - distance) / (CRUSH_OUT - CRUSH_FULL));
                    Write(fineColumn, fineRow, over * share, hours);
                }
        }

        private const float FLAT_ABOVE = 0.01f;
        private const float LEAST_FLAT = 0.02f;
        // Something large set down on the snow presses it down to its base, over its own outline (a rounded box,
        // 'along' its long side), and slopes up again round it.
        public void Flatten(Vector3 position, float alongX, float alongZ, float halfLong, float halfWide, float hours)
        {
            int centreColumn = SnowFineState.Cell(position.x), centreRow = SnowFineState.Cell(position.z);
            halfLong += FLAT_MARGIN; halfWide += FLAT_MARGIN;     // the thing's own edges stand clear
            int reach = (int)Math.Ceiling((Math.Max(halfLong, halfWide) * 1.42f + FLAT_EDGE) / SnowFine.CELL);
            for (int fineRow = centreRow - reach; fineRow <= centreRow + reach; fineRow++)
                for (int fineColumn = centreColumn - reach; fineColumn <= centreColumn + reach; fineColumn++)
                {
                    float x = fineColumn * SnowFine.CELL, z = fineRow * SnowFine.CELL, offsetX = x - position.x, offsetZ = z - position.z;
                    float pastEnd = Math.Max(0f, Math.Abs(offsetX * alongX + offsetZ * alongZ) - halfLong);
                    float pastSide = Math.Max(0f, Math.Abs(offsetZ * alongX - offsetX * alongZ) - halfWide);
                    float distance = (float)Math.Sqrt(pastEnd * pastEnd + pastSide * pastSide);
                    if (distance >= FLAT_EDGE) continue;
                    float surface, ground;
                    if (!SnowFine.SurfaceAnywhere(x, z, out surface, out ground)) continue;
                    float over = surface - Math.Max(ground, position.y + FLAT_ABOVE);
                    if (over <= LEAST_FLAT) continue;
                    Write(fineColumn, fineRow, over * SnowMath.Smooth((FLAT_EDGE - distance) / FLAT_EDGE), hours);
                }
        }

        private const float FLAT_EDGE = 0.45f, FLAT_MARGIN = 0.25f;

        private const float THAW_ABOVE = 0.01f;
        private const float LEAST_THAW = 0.02f;
        private const float THAW_HIGHEST_GROUND = 1.5f;
        // A fire's warmth: the snow gone to the ground within 'radius', sloping up again over 'slope' past it.
        public void Thaw(Vector3 position, float radius, float slope, float hours)
        {
            int centreColumn = SnowFineState.Cell(position.x), centreRow = SnowFineState.Cell(position.z);
            int reach = (int)Math.Ceiling((radius + slope) / SnowFine.CELL);
            for (int fineRow = centreRow - reach; fineRow <= centreRow + reach; fineRow++)
                for (int fineColumn = centreColumn - reach; fineColumn <= centreColumn + reach; fineColumn++)
                {
                    float x = fineColumn * SnowFine.CELL, z = fineRow * SnowFine.CELL;
                    float distance = (float)Math.Sqrt((x - position.x) * (x - position.x) + (z - position.z) * (z - position.z));
                    if (distance >= radius + slope) continue;
                    float surface, ground;
                    if (!SnowFine.SurfaceAnywhere(x, z, out surface, out ground)) continue;
                    // Snow far over or under the fire (another floor, down a bank) is out of its reach.
                    float over = surface - Math.Max(ground, position.y + THAW_ABOVE);
                    if (over <= LEAST_THAW || ground > position.y + THAW_HIGHEST_GROUND) continue;
                    Write(fineColumn, fineRow, over * SnowMath.Smooth((radius + slope - distance) / slope), hours);
                }
        }

        private const float DOOR_NEAR = 1f, CRUSH_FULL = 0.35f, CRUSH_OUT = 0.75f;
    }
}
