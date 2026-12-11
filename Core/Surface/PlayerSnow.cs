using Il2Cpp;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SeamlessOutdoors
{
    // What the player does to the snow grid: trampling, ploughing and digging.
    internal class PlayerSnow
    {
        private const float PACKED_DEPTH = 0.06f, DIG_RADIUS = 0.6f, DIG_REACH = 3.2f;
        // First pass through fresh snow: a narrow broken trail of boot holes (half width, stride, hole radius).
        // A leg plunged into deep snow leaves a hole wider than the boot (radii along / across the walk).
        private const float PATH_HALF = 0.3f, STRIDE = 0.65f, BOOT_LONG = 0.22f, BOOT_WIDE = 0.13f, BOOT_SIDE = 0.13f;
        private bool m_OnTrail;

        private static SnowChunk Owner(int column, int row)
        {
            SnowChunk chunk;
            ModServices.SnowWorld.m_Chunks.TryGetValue(SnowMath.Key(SnowMath.FloorDiv(column, SnowState.BLOCK), SnowMath.FloorDiv(row, SnowState.BLOCK)), out chunk);
            return chunk != null && !chunk.Dead ? chunk : null;
        }

        // Every loaded chunk whose apron holds this cell has to redraw.
        private static void Touch(int column, int row)
        {
            int apron = SnowGround.APRON;
            for (int offsetZ = -1; offsetZ <= 1; offsetZ++)
                for (int offsetX = -1; offsetX <= 1; offsetX++)
                {
                    int chunkX = SnowMath.FloorDiv(column + offsetX * apron, SnowState.BLOCK), chunkZ = SnowMath.FloorDiv(row + offsetZ * apron, SnowState.BLOCK);
                    SnowChunk chunk;
                    if (ModServices.SnowWorld.m_Chunks.TryGetValue(SnowMath.Key(chunkX, chunkZ), out chunk)) chunk.DirtyCell(column, row);
                    else if (ModServices.SnowWorld.m_Making != null && ModServices.SnowWorld.m_MakingKey == SnowMath.Key(chunkX, chunkZ)) ModServices.SnowWorld.m_Making.DirtyCell(column, row);
                }
        }

        private static void Set(int column, int row, float depth, float hours)
        {
            ModServices.SnowState.Set(column, row, depth, hours);
            Touch(column, row);
        }

        // Stable per-cell noise in [0, 1), a different stream per salt.
        private static float Hash(int x, int z, int salt)
        {
            uint hash = (uint)(x * 374761393 + z * 668265263 + salt * 1442695041);
            hash = (hash ^ (hash >> 13)) * 1274126177u;
            return ((hash ^ (hash >> 16)) & 0xffff) / 65536f;
        }

        // The game's footprints: read (never patched) from the player's trail, each used once.
        private readonly HashSet<long> m_UsedPrints = new HashSet<long>();
        private float m_PrintScanAt;
        private bool m_PrintsFailed;

        private const float PRINT_SCAN_SECONDS = 0.05f;
        private const int NEWEST_PRINTS = 64;
        private const float PRINT_NEAR = 1.2f;
        private const int MOST_USED_PRINTS = 4096;
        private bool GameFootprint(Vector3 feet, out Vector3 position, out float angle, out bool flip)
        {
            position = default(Vector3); angle = 0f; flip = false;
            if (m_PrintsFailed || Time.realtimeSinceStartup < m_PrintScanAt) return false;
            m_PrintScanAt = Time.realtimeSinceStartup + PRINT_SCAN_SECONDS;
            try
            {
                var manager = FootstepTrailManager.m_Instance;
                var trail = manager != null ? manager.m_ActivePlayerTrail : null;
                var list = trail != null ? trail.m_Footsteps : null;
                if (list == null) return false;
                int count = list.Count;
                // Newest prints sit by the feet; anything further than a stride away is old.
                for (int index = count - 1; index >= 0 && index >= count - NEWEST_PRINTS; index--)
                {
                    SnowImprint imprint = list[index];
                    Vector3 imprintPosition = imprint.Position;
                    float offsetX = imprintPosition.x - feet.x, offsetZ = imprintPosition.z - feet.z;
                    if (offsetX * offsetX + offsetZ * offsetZ > PRINT_NEAR * PRINT_NEAR) continue;
                    long key = ((long)SnowState.Cell(imprintPosition.x) << 32) ^ (uint)SnowState.Cell(imprintPosition.z);
                    if (!m_UsedPrints.Add(key)) continue;
                    if (m_UsedPrints.Count > MOST_USED_PRINTS) m_UsedPrints.Clear();
                    position = imprintPosition; angle = imprint.Angle; flip = imprint.Flip;
                    return true;
                }
            }
            catch (Exception exception)
            {
                m_PrintsFailed = true;
                MelonLogger.Warning("Game footprints not readable, using strides: " + exception.Message);
            }
            return false;
        }

        private const float LEAST_MOVE = 0.002f;
        private const float BOOT_AHEAD = 0.15f;
        // A first walk breaks a narrow trail with boot holes; walking it again widens it into a packed channel.
        // Returns the depth that slows the player (fresh snow only).
        internal float Trample(Vector3 feet, float hours)
        {
            float movedX = feet.x - ModServices.SnowWorld.m_LastFeet.x, movedZ = feet.z - ModServices.SnowWorld.m_LastFeet.z;
            ModServices.SnowWorld.m_LastFeet = feet;
            float moved = (float)Math.Sqrt(movedX * movedX + movedZ * movedZ);
            bool moving = moved > LEAST_MOVE && moved < 1f;
            if (moving) { ModServices.SnowWorld.m_HeadingX = movedX / moved; ModServices.SnowWorld.m_HeadingZ = movedZ / moved; }
            if (ModServices.SnowWorld.m_HeadingX == 0f && ModServices.SnowWorld.m_HeadingZ == 0f) ModServices.SnowWorld.m_HeadingX = 1f;
            float forwardX = ModServices.SnowWorld.m_HeadingX, forwardZ = ModServices.SnowWorld.m_HeadingZ, sideX = -forwardZ, sideZ = forwardX;

            // A boot hole where the game itself put a footprint (its own place, heading and foot); without
            // one for a stride and a half, one every stride, alternating sides, just ahead of the body.
            bool boot = false, flip = false;
            float bootX = 0f, bootZ = 0f, bootForwardX = forwardX, bootForwardZ = forwardZ;
            if (moving)
            {
                ModServices.SnowWorld.m_StrideLeft -= moved;
                Vector3 print; float angle;
                if (GameFootprint(feet, out print, out angle, out flip))
                {
                    boot = true;
                    bootX = print.x; bootZ = print.z;
                    bootForwardX = (float)Math.Sin(angle * Math.PI / 180.0); bootForwardZ = (float)Math.Cos(angle * Math.PI / 180.0);
                    ModServices.SnowWorld.m_StrideLeft = STRIDE * 1.5f;
                }
                else if (ModServices.SnowWorld.m_StrideLeft <= 0f)
                {
                    ModServices.SnowWorld.m_StrideLeft += STRIDE;
                    ModServices.SnowWorld.m_BootSide = -ModServices.SnowWorld.m_BootSide;
                    boot = true;
                    flip = ModServices.SnowWorld.m_BootSide < 0f;
                    bootX = feet.x + forwardX * BOOT_AHEAD + sideX * BOOT_SIDE * ModServices.SnowWorld.m_BootSide;
                    bootZ = feet.z + forwardZ * BOOT_AHEAD + sideZ * BOOT_SIDE * ModServices.SnowWorld.m_BootSide;
                }
            }
            return ModServices.TrailWriter.Walk(feet, forwardX, forwardZ, moving, boot, bootX, bootZ, bootForwardX, bootForwardZ, hours, ref m_OnTrail);
        }

        private const float PLOUGH_FROM = 0.55f;
        private const float PLOUGH_TO = 1.5f;
        private const float PLOUGH_STEP = 0.4f;
        // The shovel pushed along: the snow just ahead of the feet goes, whichever way one looks, so walking with
        // it leaves a cleared path.
        internal static void Plough(Vector3 feet, float deltaTime, float hours)
        {
            Camera viewCamera = GameManager.GetMainCamera();
            if (viewCamera == null) return;
            Vector3 forward = viewCamera.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) return;
            forward.Normalize();
            for (float ahead = PLOUGH_FROM; ahead < PLOUGH_TO; ahead += PLOUGH_STEP)
                Scoop(feet.x + forward.x * ahead, feet.z + forward.z * ahead, deltaTime, hours);
        }

        private const float DIG_FROM = 0.3f;
        private const float DIG_STEP = 0.05f;
        private const float DIG_ABOVE_SNOW = 0.03f;
        internal static void Dig(float deltaTime, float hours)
        {
            Camera viewCamera = GameManager.GetMainCamera();
            if (viewCamera == null) return;
            Transform view = viewCamera.transform;
            Vector3 origin = view.position, forward = view.forward;
            for (float reach = DIG_FROM; reach <= DIG_REACH; reach += DIG_STEP)
            {
                float x = origin.x + forward.x * reach, y = origin.y + forward.y * reach, z = origin.z + forward.z * reach;
                int column = SnowState.Cell(x), row = SnowState.Cell(z);
                SnowChunk chunk = Owner(column, row);
                if (chunk == null) continue;
                int localIndex = chunk.Local(column, row);
                if (!chunk.ValidAt(localIndex) || y > chunk.GroundAt(localIndex) + chunk.ShownAt(localIndex) + DIG_ABOVE_SNOW) continue;
                Scoop(x, z, deltaTime, hours);
                return;
            }
        }

        private static void Scoop(float x, float z, float deltaTime, float hours)
        {
            ModServices.SnowshoePrints.Trodden(x, z, DIG_RADIUS);
            int centreColumn = SnowState.Cell(x), centreRow = SnowState.Cell(z);
            int reach = (int)Math.Ceiling(DIG_RADIUS / SnowState.CELL);
            float rate = SeamlessOutdoorsMod.DigRate.Value * deltaTime;
            for (int row = centreRow - reach; row <= centreRow + reach; row++)
                for (int column = centreColumn - reach; column <= centreColumn + reach; column++)
                {
                    float offsetX = column * SnowState.CELL - x, offsetZ = row * SnowState.CELL - z;
                    float share = (float)Math.Sqrt(offsetX * offsetX + offsetZ * offsetZ) / DIG_RADIUS;
                    if (share > 1f) continue;
                    float depth = ModServices.SnowState.Depth(column, row);
                    if (depth <= 0f) continue;
                    Set(column, row, Math.Max(0f, depth - rate * (1f - SnowMath.Smooth(share))), hours);
                }
        }
    }
}
