using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace SeamlessOutdoors
{
    // Snowshoe prints on top of the snow: only a picture laid on the surface, as the game's own prints are (the snow
    // itself is not touched). All of them are one mesh, made again only when a step adds one.
    internal class SnowshoePrints
    {
        // Kept (the oldest goes first, far behind by then), each a grid of points laid on the snow.
        private const int KEPT = 200, COLUMNS = 3, ROWS = 5, POINTS = COLUMNS * ROWS;
        private const float LENGTH = 0.84f, WIDTH = 0.36f, STRIDE = 0.75f, SIDE = 0.18f, ABOVE = 0.012f;

        // The picture: the print lit from DIRS sides (columns), crisp when fresh and ever fainter (rows).
        private const int SUN_DIRECTIONS = 16, STAGES = 4, TILE_WIDTH = 96, TILE_HEIGHT = 192;
        // New snow (m) that takes a print one stage on; after the last it is covered.
        private const float STAGE_SNOW = 0.01f, REFRESH_EVERY = 0.25f;
        private const int REFRESHED = 12;

        private readonly Vector3[] m_Points = new Vector3[KEPT * POINTS];
        private readonly Vector2[] m_TextureCoords = new Vector2[KEPT * POINTS];
        // When each was laid (snow fallen and melted till then), which way the light came, how faded; -1: none.
        private readonly float[] m_Hours = new float[KEPT], m_Melt = new float[KEPT];
        private readonly int[] m_SunDirection = new int[KEPT], m_Stage = new int[KEPT];
        private readonly bool[] m_Lain = new bool[KEPT];
        private readonly Vector2[] m_Middle = new Vector2[KEPT];
        private Mesh m_Mesh;
        private GameObject m_Object;
        private int m_Next, m_Look;
        private float m_Walked, m_Side = 1f, m_LookAt;
        private Vector3 m_Last;
        private bool m_Failed;

        private const float LEAST_STEP = 0.002f;
        private const float LEAST_PRINT_DEPTH = 0.03f;
        // Once a frame on snowshoes, outdoors.
        public void Update(Vector3 feet)
        {
            if (m_Failed) return;
            float movedX = feet.x - m_Last.x, movedZ = feet.z - m_Last.z, moved = (float)Math.Sqrt(movedX * movedX + movedZ * movedZ);
            m_Last = feet;
            if (moved < LEAST_STEP || moved > 1f) return;
            m_Walked += moved;
            if (m_Walked < STRIDE) return;
            m_Walked = 0f;
            try
            {
                if (TrailDepth.Under(feet) < LEAST_PRINT_DEPTH) return;
                // The toes point where the body faces, not where it goes: walking backwards or aside they do not turn.
                Vector3 facing = GameManager.GetPlayerTransform().forward;
                float length = (float)Math.Sqrt(facing.x * facing.x + facing.z * facing.z);
                if (length < 0.1f) return;
                Lay(feet, facing.x / length, facing.z / length);
            }
            catch (Exception exception) { m_Failed = true; MelonLogger.Warning("Snowshoe prints off: " + exception); }
        }

        private const float MOST_PRINT_LOSS = 0.03f;
        // Falling snow fills the prints in: they grow faint, rising with the snow, and at last are gone. A few are
        // looked at each time.
        public void Age()
        {
            if (m_Mesh == null || m_Failed || Time.realtimeSinceStartup < m_LookAt) return;
            m_LookAt = Time.realtimeSinceStartup + REFRESH_EVERY;
            bool moved = false, faded = false;
            for (int step = 0; step < REFRESHED; step++)
            {
                m_Look = (m_Look + 1) % KEPT;
                int print = m_Look, first = print * POINTS;
                if (!m_Lain[print]) continue;
                float fallen = Math.Max(0f, ModServices.SnowClock.Hours - m_Hours[print]) * SeamlessOutdoorsMod.DepthPerSnowHour.Value;
                int stage = (int)(fallen / STAGE_SNOW);
                // Covered, or melted down with the snow it was in.
                // Or broken since (an animal's trail through it).
                bool broken = ModServices.SnowFineState.Removed(SnowFineState.Cell(m_Middle[print].x), SnowFineState.Cell(m_Middle[print].y)) > MOST_PRINT_LOSS;
                if (broken || stage >= STAGES || ModServices.SnowClock.Melt - m_Melt[print] > MOST_PRINT_LOSS) { Drop(print); moved = true; continue; }
                if (stage != m_Stage[print]) { m_Stage[print] = stage; Picture(print); faded = true; }
                for (int index = 0; index < POINTS; index++)
                {
                    Vector3 point = m_Points[first + index];
                    float surface;
                    if (SurfaceAt(point.x, point.z, out surface, out _) && Math.Abs(surface + ABOVE - point.y) > 0.003f)
                    {
                        m_Points[first + index] = new Vector3(point.x, surface + ABOVE, point.z);
                        moved = true;
                    }
                }
            }
            if (moved) m_Mesh.vertices = m_Points;
            if (faded) m_Mesh.uv = m_TextureCoords;
        }

        private const float PRINT_REACH = 0.3f;
        // The snow here was trodden or dug: what was printed on it is gone with it.
        public void Trodden(float x, float z, float radius)
        {
            if (m_Mesh == null) return;
            bool any = false;
            float reach = (radius + PRINT_REACH) * (radius + PRINT_REACH);
            for (int print = 0; print < KEPT; print++)
            {
                if (!m_Lain[print]) continue;
                float offsetX = m_Middle[print].x - x, offsetZ = m_Middle[print].y - z;
                if (offsetX * offsetX + offsetZ * offsetZ > reach) continue;
                Drop(print);
                any = true;
            }
            if (any) m_Mesh.vertices = m_Points;
        }

        public void Clear()
        {
            Array.Clear(m_Points, 0, m_Points.Length);
            Array.Clear(m_Lain, 0, KEPT);
            m_Next = 0;
            if (m_Mesh != null) m_Mesh.vertices = m_Points;
        }

        private void Drop(int print)
        {
            Array.Clear(m_Points, print * POINTS, POINTS);
            m_Lain[print] = false;
        }

        private static bool SurfaceAt(float x, float z, out float surface, out float ground)
        {
            surface = ground = 0f;
            SnowChunk chunk = ModServices.SnowWorld.ChunkAt(SnowMath.FloorDiv(SnowState.Cell(x), SnowState.BLOCK), SnowMath.FloorDiv(SnowState.Cell(z), SnowState.BLOCK));
            return chunk != null && chunk.SurfaceAt(x, z, out surface, out ground);
        }

        // The part of the picture a print shows.
        private void Picture(int print)
        {
            for (int index = 0; index < POINTS; index++)
            {
                float across = index % COLUMNS / (float)(COLUMNS - 1), along = index / COLUMNS / (float)(ROWS - 1);
                m_TextureCoords[print * POINTS + index] = new Vector2((m_SunDirection[print] + across) / SUN_DIRECTIONS, (m_Stage[print] + along) / STAGES);
            }
        }

        private void Lay(Vector3 feet, float facingX, float facingZ)
        {
            if (m_Object == null) Make();
            m_Side = -m_Side;
            float sideX = facingZ, sideZ = -facingX;
            float centreX = feet.x + sideX * SIDE * m_Side, centreZ = feet.z + sideZ * SIDE * m_Side;
            int first = m_Next * POINTS;
            for (int row = 0; row < ROWS; row++)
                for (int column = 0; column < COLUMNS; column++)
                {
                    float along = (row / (float)(ROWS - 1) - 0.55f) * LENGTH, across = (column / (float)(COLUMNS - 1) - 0.5f) * WIDTH;
                    float x = centreX + facingX * along + sideX * across, z = centreZ + facingZ * along + sideZ * across;
                    float surface, ground;
                    // Off the snow (or under a floor the player stands on): no print at all.
                    if (!SurfaceAt(x, z, out surface, out ground) || feet.y > ground + 0.5f)
                    {
                        Drop(m_Next);
                        m_Mesh.vertices = m_Points;
                        return;
                    }
                    m_Points[first + row * COLUMNS + column] = new Vector3(x, surface + ABOVE, z);
                }
            // The light on it, as it lies: which way it comes, seen from the print.
            Light sun = RenderSettings.sun;
            Vector3 sunDirection = sun != null ? -sun.transform.forward : new Vector3(-0.8f, 0.5f, 0.6f);
            double side = Math.Atan2(sunDirection.x * facingX + sunDirection.z * facingZ, sunDirection.x * sideX + sunDirection.z * sideZ);       // 0: from the right
            m_SunDirection[m_Next] = ((int)Math.Round(side / (2 * Math.PI) * SUN_DIRECTIONS) % SUN_DIRECTIONS + SUN_DIRECTIONS) % SUN_DIRECTIONS;
            m_Stage[m_Next] = 0;
            m_Hours[m_Next] = ModServices.SnowClock.Hours;
            m_Melt[m_Next] = ModServices.SnowClock.Melt;
            m_Lain[m_Next] = true;
            m_Middle[m_Next] = new Vector2(centreX - facingX * 0.04f, centreZ - facingZ * 0.04f);
            Picture(m_Next);
            m_Next = (m_Next + 1) % KEPT;
            m_Mesh.uv = m_TextureCoords;
            m_Mesh.vertices = m_Points;
            m_Mesh.bounds = new Bounds(feet, new Vector3(600f, 200f, 600f));
        }

        private void Make()
        {
            var normals = new Vector3[KEPT * POINTS];
            var triangles = new int[KEPT * (COLUMNS - 1) * (ROWS - 1) * 6];
            int triangleIndex = 0;
            for (int print = 0; print < KEPT; print++)
            {
                int first = print * POINTS;
                for (int index = 0; index < POINTS; index++)
                {
                    normals[first + index] = Vector3.up;
                }
                for (int row = 0; row < ROWS - 1; row++)
                    for (int column = 0; column < COLUMNS - 1; column++)
                    {
                        int corner = first + row * COLUMNS + column, nextRow = corner + COLUMNS;
                        triangles[triangleIndex++] = corner; triangles[triangleIndex++] = nextRow; triangles[triangleIndex++] = corner + 1;
                        triangles[triangleIndex++] = corner + 1; triangles[triangleIndex++] = nextRow; triangles[triangleIndex++] = nextRow + 1;
                    }
            }
            m_Mesh = new Mesh();
            m_Mesh.vertices = m_Points;
            m_Mesh.uv = m_TextureCoords;
            m_Mesh.normals = normals;
            m_Mesh.triangles = triangles;
            UnityEngine.Object.DontDestroyOnLoad(m_Mesh);

            Shader shader = Shader.Find("Legacy Shaders/Transparent/Diffuse");
            bool lit = shader != null;
            if (!lit) shader = Shader.Find("Sprites/Default");
            MelonLogger.Msg($"Snowshoe prints drawn with '{(shader == null ? "none" : shader.name)}'.");
            var material = new Material(shader) { mainTexture = Atlas(), renderQueue = 2450 };
            if (!lit) material.color = new Color(0.7f, 0.75f, 0.85f, 1f);

            m_Object = new GameObject("SnowshoePrints");
            UnityEngine.Object.DontDestroyOnLoad(m_Object);
            m_Object.AddComponent<MeshFilter>().sharedMesh = m_Mesh;
            var renderer = m_Object.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        // The print as a hollow pressed into the snow (worked out as items/prints/preview.py does), shaded for each
        // side the light may come from: dark where its side turns away, bright where it faces the light.
        private static Texture2D Atlas()
        {
            const int WIDTH_PIXELS = TILE_WIDTH, HEIGHT_PIXELS = TILE_HEIGHT, ATLAS_WIDTH = WIDTH_PIXELS * SUN_DIRECTIONS, ATLAS_HEIGHT = HEIGHT_PIXELS * STAGES;
            float[] knots = { 0f, 0.12f, 0.28f, 0.45f, 0.62f, 0.78f, 0.9f, 0.97f, 1f };
            float[] half = { 0.05f, 0.09f, 0.27f, 0.56f, 0.78f, 0.82f, 0.66f, 0.40f, 0f };
            var pixels = new Color32[ATLAS_WIDTH * ATLAS_HEIGHT];
            var depth = new float[WIDTH_PIXELS * HEIGHT_PIXELS];
            var soft = new float[WIDTH_PIXELS * HEIGHT_PIXELS];
            for (int y = 0; y < HEIGHT_PIXELS; y++)
                for (int x = 0; x < WIDTH_PIXELS; x++)
                {
                    float across = (x / (WIDTH_PIXELS - 1f) - 0.5f) * WIDTH, lengthShare = y / (HEIGHT_PIXELS - 1f);
                    across += (Noise(x, y, 7) - 0.5f) * 0.012f + (Noise(x, y, 3) - 0.5f) * 0.004f;
                    lengthShare += (Noise(x, y, 9) - 0.5f) * 0.012f / LENGTH;
                    float wide = 0f;
                    for (int index = 1; index < knots.Length; index++)
                        if (lengthShare <= knots[index]) { wide = Mathf.Lerp(half[index - 1], half[index], Mathf.Clamp01((lengthShare - knots[index - 1]) / (knots[index] - knots[index - 1]))); break; }
                    float edgeDistance = Math.Min(wide * WIDTH / 2f - Math.Abs(across), Math.Min(lengthShare - 0.03f, 0.98f - lengthShare) * LENGTH);
                    float along = lengthShare * LENGTH, inner = Smooth(0.03f, 0.045f, edgeDistance);
                    // cm: the shoe pressed in, the frame deepest, the weave, the crossbars, under the foot, the lip.
                    float height = 1.1f * Smooth(-0.02f, 0.03f, edgeDistance) + 1.1f * Bell((edgeDistance - 0.022f) / 0.014f);
                    for (int slant = -1; slant <= 1; slant += 2)
                    {
                        float phase = (across + slant * along) / 0.062f;
                        height += 0.5f * inner * Bell((phase - (float)Math.Floor(phase) - 0.5f) / 0.13f);
                    }
                    height += 0.8f * inner * (Bell((lengthShare - 0.40f) * LENGTH / 0.014f) + Bell((lengthShare - 0.73f) * LENGTH / 0.014f));
                    height += Bell(across / 0.05f) * Bell((lengthShare - 0.60f) * LENGTH / 0.11f);
                    height -= 0.35f * Bell((edgeDistance + 0.022f) / 0.012f);
                    height += Smooth(-0.03f, 0.01f, edgeDistance) * ((Noise(x, y, 5) - 0.5f) * 0.16f + (Noise(x, y, 13) - 0.5f) * 0.3f);
                    depth[y * WIDTH_PIXELS + x] = height / 100f;
                }
            for (int stage = 0; stage < STAGES; stage++)
            {
                // Crisp when fresh; filling in, it softens and fades.
                int passes = stage == 0 ? 2 : stage * 9;
                float strength = stage == 0 ? 1f : stage == 1 ? 0.72f : stage == 2 ? 0.46f : 0.22f;
                Array.Copy(depth, soft, depth.Length);
                for (int pass = 0; pass < passes; pass++)
                    for (int y = 1; y < HEIGHT_PIXELS - 1; y++)
                        for (int x = 1; x < WIDTH_PIXELS - 1; x++)
                        {
                            int pixel = y * WIDTH_PIXELS + x;
                            soft[pixel] = (soft[pixel] + soft[pixel - 1] + soft[pixel + 1] + soft[pixel - WIDTH_PIXELS] + soft[pixel + WIDTH_PIXELS]) / 5f;
                        }
                for (int y = 1; y < HEIGHT_PIXELS - 1; y++)
                    for (int x = 1; x < WIDTH_PIXELS - 1; x++)
                    {
                        int pixel = y * WIDTH_PIXELS + x;
                        float slopeAcross = (soft[pixel + 1] - soft[pixel - 1]) / (2f * WIDTH / (WIDTH_PIXELS - 1)), slopeAlong = (soft[pixel + WIDTH_PIXELS] - soft[pixel - WIDTH_PIXELS]) / (2f * LENGTH / (HEIGHT_PIXELS - 1));
                        float normalLength = (float)Math.Sqrt(slopeAcross * slopeAcross + slopeAlong * slopeAlong + 1f);
                        float sunk = Mathf.Clamp01(soft[pixel] * 100f / 3f);
                        for (int direction = 0; direction < SUN_DIRECTIONS; direction++)
                        {
                            double angle = direction * 2 * Math.PI / SUN_DIRECTIONS;
                            float lightAcross = (float)Math.Cos(angle) * 0.854f, lightAlong = (float)Math.Sin(angle) * 0.854f, lightUp = 0.52f;
                            float shade = (slopeAcross * lightAcross + slopeAlong * lightAlong + lightUp) / normalLength - lightUp;
                            float dark = Mathf.Clamp(-shade * 1.5f, 0f, 0.66f) + sunk * 0.18f;
                            float lit = Mathf.Clamp(shade * 1.25f - sunk * 0.08f, 0f, 0.55f);
                            bool shaded = dark >= lit;
                            float alpha = Mathf.Clamp01(shaded ? dark - lit * 0.5f : lit - dark * 0.5f) * strength;
                            Color32 color = shaded ? new Color32(84, 88, 90, 0) : new Color32(234, 235, 236, 0);
                            color.a = (byte)(alpha * 255f);
                            pixels[(stage * HEIGHT_PIXELS + y) * ATLAS_WIDTH + direction * WIDTH_PIXELS + x] = color;
                        }
                    }
            }
            var data = new Il2CppStructArray<Color32>(pixels.Length);
            for (int index = 0; index < pixels.Length; index++) data[index] = pixels[index];
            var picture = new Texture2D(ATLAS_WIDTH, ATLAS_HEIGHT, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            picture.SetPixels32(data);
            picture.Apply(true);
            UnityEngine.Object.DontDestroyOnLoad(picture);
            return picture;
        }

        private static float Smooth(float lower, float upper, float x)
        {
            float share = Mathf.Clamp01((x - lower) / (upper - lower));
            return share * share * (3f - 2f * share);
        }

        private static float Bell(float x) => (float)Math.Exp(-x * x);

        private static float Noise(int x, int y, int cell)
        {
            int cellX = x / cell, cellY = y / cell;
            float fractionX = x % cell / (float)cell, fractionY = y % cell / (float)cell;
            return Mathf.Lerp(Mathf.Lerp(Hash(cellX, cellY, cell), Hash(cellX + 1, cellY, cell), fractionX), Mathf.Lerp(Hash(cellX, cellY + 1, cell), Hash(cellX + 1, cellY + 1, cell), fractionX), fractionY);
        }

        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint hash = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                hash = (hash ^ (hash >> 13)) * 1274126177u;
                return (hash ^ (hash >> 16)) / (float)uint.MaxValue;
            }
        }
    }
}
