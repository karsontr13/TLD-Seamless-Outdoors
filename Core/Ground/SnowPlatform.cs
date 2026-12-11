using Il2Cpp;
using MelonLoader;
using System;
using UnityEngine;

namespace SeamlessOutdoors
{
    // The floor under snowshoes: the snow has nothing to stand on, so on snowshoes a small unseen surface lies on the
    // snow round the player and goes with them. Kept small and made again only when it must be (a few hundred points).
    internal class SnowPlatform
    {
        // The game's own layer for what only the player's body meets.
        public const int LAYER = 26;
        private const int POINTS_PER_SIDE = 17;
        private const float CELL = 0.5f, HALF_WIDTH = (POINTS_PER_SIDE - 1) * CELL / 2f;
        // Made again once the player is this far off its middle, or this long after the last (s).
        private const float MOVE_BEFORE_RELAY = 1.5f, RELAY_SECONDS = 1f;
        // The shoes sink this far; the floor rises or settles at this share a second; a body below it is raised this fast (m/s).
        private const float SINK = 0.06f, RISE = 0.7f, PUSH = 1.5f;

        private readonly Vector3[] m_Points = new Vector3[POINTS_PER_SIDE * POINTS_PER_SIDE];
        private Mesh m_Mesh;
        private MeshCollider m_Collider;
        private GameObject m_Object;
        private CharacterController m_Body;
        private float m_Share, m_Made, m_MadeShare, m_CentreX, m_CentreZ, m_Under;
        private bool m_Failed;

        // Where the feet would be on the ground under the floor: what asks about the snow stood on goes by this.
        public Vector3 Below(Vector3 feet) { feet.y -= m_Under; return feet; }

        private const float REMAKE_SHARE_STEP = 0.04f;
        // Once a frame; 'wanted' on snowshoes outdoors.
        public void Update(bool wanted, bool indoors, float deltaTime)
        {
            if (m_Failed) return;
            try
            {
                if (indoors) { Off(); return; }
                if (!wanted && m_Share <= 0f) { Off(); return; }
                Transform player = GameManager.GetPlayerTransform();
                if (m_Body == null) m_Body = player.GetComponent<CharacterController>();
                if (m_Body == null) return;
                Vector3 position = player.position;
                float surface, ground;
                // Already up on the snow (a game saved there): the floor is there at once, not risen under them.
                if (wanted && m_Share == 0f && Ground(position.x, position.z, out surface, out ground) && surface - ground > 0.3f && position.y > ground + 0.3f) m_Share = 1f;
                m_Share = Mathf.MoveTowards(m_Share, wanted ? 1f : 0f, RISE * deltaTime);
                if (m_Object == null) Make();
                if (!m_Object.activeSelf) { m_Object.SetActive(true); m_Made = 0f; }
                if (Math.Abs(position.x - m_CentreX) > MOVE_BEFORE_RELAY || Math.Abs(position.z - m_CentreZ) > MOVE_BEFORE_RELAY || Time.time - m_Made > RELAY_SECONDS
                    || Math.Abs(m_Share - m_MadeShare) > REMAKE_SHARE_STEP || (m_Share != m_MadeShare && (m_Share == 0f || m_Share == 1f)))
                    Lay(position);

                m_Under = 0f;
                if (!Ground(position.x, position.z, out surface, out ground)) return;
                float floor = Height(surface, ground);
                if (floor <= ground) return;
                float bottom = position.y + m_Body.center.y - m_Body.height * 0.5f;
                if (bottom < ground - 0.5f) return;                 // under it all: a cellar, a mine
                m_Under = Math.Max(0f, Math.Min(bottom, floor) - ground);
                // A floor that comes up through a body does not carry it: the body is moved.
                if (m_Body.enabled && bottom < floor - 0.02f) m_Body.Move(new Vector3(0f, Math.Min(floor - bottom, PUSH * deltaTime), 0f));
            }
            catch (Exception exception) { m_Failed = true; Off(); MelonLogger.Warning("Snowshoe floor off: " + exception); }
        }

        public void Off()
        {
            m_Share = 0f; m_Under = 0f;
            if (m_Object != null && m_Object.activeSelf) m_Object.SetActive(false);
        }

        private const float LEAST_SNOW = 0.02f;
        private const float HIDDEN_BELOW = 0.3f;
        private float Height(float surface, float ground)
        {
            float snow = surface - ground - SINK;
            return snow > LEAST_SNOW ? ground + snow * m_Share : ground - HIDDEN_BELOW;
        }

        private static bool Ground(float x, float z, out float surface, out float ground)
        {
            surface = ground = 0f;
            SnowChunk chunk = ModServices.SnowWorld.ChunkAt(SnowMath.FloorDiv(SnowState.Cell(x), SnowState.BLOCK), SnowMath.FloorDiv(SnowState.Cell(z), SnowState.BLOCK));
            return chunk != null && chunk.SurfaceAt(x, z, out surface, out ground);
        }

        private const float STEP_UP_LIMIT = 1.2f;
        private const float DROPPED_BELOW = 3f;
        private void Lay(Vector3 position)
        {
            m_Made = Time.time; m_MadeShare = m_Share;
            // Points on a world grid, so what is under the player is the same surface after it is laid again.
            m_CentreX = (float)Math.Round(position.x / CELL) * CELL; m_CentreZ = (float)Math.Round(position.z / CELL) * CELL;
            for (int row = 0; row < POINTS_PER_SIDE; row++)
                for (int column = 0; column < POINTS_PER_SIDE; column++)
                {
                    float x = m_CentreX - HALF_WIDTH + column * CELL, z = m_CentreZ - HALF_WIDTH + row * CELL, surface, ground;
                    float y = Ground(x, z, out surface, out ground) ? Height(surface, ground) : position.y - DROPPED_BELOW;
                    // Snow lying on something well above the player is not to wall them in.
                    if (y > position.y + STEP_UP_LIMIT) y = position.y - DROPPED_BELOW;
                    m_Points[row * POINTS_PER_SIDE + column] = new Vector3(x, y, z);
                }
            m_Mesh.vertices = m_Points;
            m_Mesh.RecalculateBounds();
            m_Collider.sharedMesh = null;
            m_Collider.sharedMesh = m_Mesh;
        }

        private void Make()
        {
            var triangles = new int[(POINTS_PER_SIDE - 1) * (POINTS_PER_SIDE - 1) * 6];
            int triangleIndex = 0;
            for (int row = 0; row < POINTS_PER_SIDE - 1; row++)
                for (int column = 0; column < POINTS_PER_SIDE - 1; column++)
                {
                    int corner = row * POINTS_PER_SIDE + column, above = corner + POINTS_PER_SIDE;
                    triangles[triangleIndex++] = corner; triangles[triangleIndex++] = above; triangles[triangleIndex++] = corner + 1;
                    triangles[triangleIndex++] = corner + 1; triangles[triangleIndex++] = above; triangles[triangleIndex++] = above + 1;
                }
            m_Mesh = new Mesh();
            m_Mesh.vertices = m_Points;
            m_Mesh.triangles = triangles;
            UnityEngine.Object.DontDestroyOnLoad(m_Mesh);
            m_Object = new GameObject("SnowshoeFloor") { layer = LAYER };
            UnityEngine.Object.DontDestroyOnLoad(m_Object);
            m_Collider = m_Object.AddComponent<MeshCollider>();
        }
    }
}
