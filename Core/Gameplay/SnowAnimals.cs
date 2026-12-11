using Il2Cpp;
using MelonLoader;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Animals wading through snow break a trail as wide and deep as their bodies, in the player's trail record.
    // They are followed well past the range where trails are drawn in detail.
    internal class SnowAnimals
    {
        private static readonly AnimalBuild RABBIT = new AnimalBuild(0.07f, 0.06f, 0.5f, 0.12f), BIRD = new AnimalBuild(0.08f, 0.06f, 0.5f, 0.10f);
        private static readonly AnimalBuild WOLF = new AnimalBuild(0.18f, 0.14f, 0.7f, 10f), DEER = new AnimalBuild(0.22f, 0.16f, 0.7f, 10f);
        private static readonly AnimalBuild BIG = new AnimalBuild(0.36f, 0.2f, 0.75f, 10f);

        // A step shorter than this waits; a jump longer is the animal being put somewhere, not walking there.
        private const float STEP = 0.08f, JUMP = 3f, EVERY = 0.05f;
        // Followed this far (m); beyond the detailed range in longer, cheaper strides.
        private const float FOLLOW = 200f, FAR_STEP = 0.6f;

        private readonly Dictionary<IntPtr, Vector3> m_Last = new Dictionary<IntPtr, Vector3>();
        private float m_NextTime;
        private bool m_Failed;

        private const int MOST_TRACKED = 512;
        public void Update(Vector3 player, float hours)
        {
            if (m_Failed || Time.timeScale <= 0f || Time.realtimeSinceStartup < m_NextTime) return;
            m_NextTime = Time.realtimeSinceStartup + EVERY;
            try
            {
                var animals = BaseAiManager.m_BaseAis;
                if (animals == null) return;
                float near = SeamlessOutdoorsMod.TrailRadius.Value;
                if (m_Last.Count > MOST_TRACKED) m_Last.Clear();
                for (int index = 0; index < animals.Count; index++)
                {
                    BaseAi animal = animals[index];
                    if (animal == null) continue;
                    Vector3 position = animal.transform.position;
                    float offsetX = position.x - player.x, offsetZ = position.z - player.z;
                    float away = offsetX * offsetX + offsetZ * offsetZ;
                    if (away > FOLLOW * FOLLOW) { m_Last.Remove(animal.Pointer); continue; }
                    Vector3 from;
                    if (!m_Last.TryGetValue(animal.Pointer, out from)) { m_Last[animal.Pointer] = position; continue; }
                    float movedX = position.x - from.x, movedZ = position.z - from.z, moved = (float)Math.Sqrt(movedX * movedX + movedZ * movedZ);
                    if (moved < (away > near * near ? FAR_STEP : STEP)) continue;
                    m_Last[animal.Pointer] = position;
                    if (moved > JUMP) continue;
                    AnimalBuild build = BuildOf(animal.name);
                    ModServices.TrailWriter.Plow(from, position, build.Half, build.Rim, build.Share, build.Most, hours);
                }
            }
            catch (Exception exception)
            {
                m_Failed = true;
                MelonLogger.Warning("Animal trails off: " + exception);
            }
        }

        // Raises only what is seen (and the bones the hit boxes follow); the AI's own position is unchanged.
        // At most a third of an animal's height stays under snow; rabbits and birds stand on it.
        private const float LIFT_SPEED = 0.4f;

        private readonly Dictionary<IntPtr, AnimalBody> m_Bodies = new Dictionary<IntPtr, AnimalBody>();
        private bool m_LiftFailed;

        private const int MOST_BODIES = 256;
        // After the animator has posed them.
        public void LateUpdate()
        {
            if (m_LiftFailed) return;
            try
            {
                var animals = BaseAiManager.m_BaseAis;
                if (animals == null) return;
                bool snow = ModServices.SnowWorld.Active;
                if (m_Bodies.Count > MOST_BODIES) m_Bodies.Clear();
                for (int index = 0; index < animals.Count; index++)
                {
                    BaseAi animal = animals[index];
                    if (animal == null) continue;
                    AnimalBody body;
                    bool known = m_Bodies.TryGetValue(animal.Pointer, out body);
                    if (!known && !snow) continue;
                    if (!known) m_Bodies[animal.Pointer] = body = Look(animal);
                    AiMode mode = animal.GetAiMode();
                    // In a struggle the game's camera expects the animal on the ground. A carcass stays as it fell.
                    float target = !snow || mode == AiMode.Struggle ? 0f
                                 : mode == AiMode.Dead && known ? body.Lift
                                 : Math.Max(0f, SnowUnder(animal.transform.position) - body.Buried);
                    // Eased, so it never jumps; one just met is already where it belongs.
                    body.Lift = !known || !snow ? target : Mathf.MoveTowards(body.Lift, target, LIFT_SPEED * Time.deltaTime);
                    Raise(body);
                }
            }
            catch (Exception exception)
            {
                m_LiftFailed = true;
                MelonLogger.Warning("Animals are not raised out of the snow: " + exception);
            }
        }

        private const float MOOSE_SUNK_SHARE = 0.7f;
        private const float BIG_ANIMAL_SUNK_SHARE = 0.45f;
        private const float DEFAULT_SUNK_SHARE = 0.33f;
        // The wolf's meshes and bones hang under one rig; other animals have them straight under the root.
        private static AnimalBody Look(BaseAi animal)
        {
            Transform root = animal.transform;
            var parts = new List<Transform>();
            for (int index = 0; index < root.childCount; index++)
            {
                Transform part = root.GetChild(index);
                string partName = part.name;
                if (Has(partName, "collider") || Has(partName, "Camera") || Has(partName, "Audio") || Has(partName, "Carcass") || Has(partName, "Harvest")
                    || Has(partName, "NavMesh") || Has(partName, "velocity") || Has(partName, "GEAR_")) continue;
                parts.Add(part);
            }
            string name = animal.name;
            float buried = Has(name, "Rabbit") || Has(name, "Ptarmigan") ? 0f
                         : Has(name, "Moose") ? MOOSE_SUNK_SHARE
                         : Has(name, "Bear") || Has(name, "Stag") || Has(name, "Doe") || Has(name, "Deer") ? BIG_ANIMAL_SUNK_SHARE
                         : DEFAULT_SUNK_SHARE;
            AnimalBody body = new AnimalBody { Parts = parts.ToArray(), Buried = buried };
            body.Base = new Vector3[body.Parts.Length];
            body.Wrote = new Vector3[body.Parts.Length];
            body.Scale = Math.Max(0.01f, root.lossyScale.y);
            body.Boxes = root.GetComponentsInChildren<MatchTransform>(true);
            for (int index = 0; index < body.Parts.Length; index++) body.Base[index] = body.Wrote[index] = body.Parts[index].localPosition;
            return body;
        }

        // The animator poses most parts afresh each frame, but not all of them (the wolf's rig, or any animal it
        // has stopped animating): a part still where we left it is raised from where it was before, not again.
        private static void Raise(AnimalBody body)
        {
            for (int index = 0; index < body.Parts.Length; index++)
            {
                Transform part = body.Parts[index];
                if (part == null) continue;
                Vector3 now = part.localPosition, wrote = body.Wrote[index];
                if (now.x != wrote.x || now.y != wrote.y || now.z != wrote.z) body.Base[index] = now;
                Vector3 target = body.Base[index];
                target.y += body.Lift / body.Scale;
                if (target.x != now.x || target.y != now.y || target.z != now.z) part.localPosition = target;
                body.Wrote[index] = part.localPosition;
            }
            if (body.Lift <= 0f) return;
            foreach (MatchTransform box in body.Boxes)
                if (box != null && box.isActiveAndEnabled) box.DoLateUpdate();
        }

        private const float OFF_GROUND_HEIGHT = 0.45f;
        // The snow lying about an animal's feet, trails aside (its own would drop it back in).
        private static float SnowUnder(Vector3 position)
        {
            SnowChunk chunk = ModServices.SnowWorld.ChunkAt(SnowMath.FloorDiv(SnowState.Cell(position.x), SnowState.BLOCK), SnowMath.FloorDiv(SnowState.Cell(position.z), SnowState.BLOCK));
            // Beyond the detailed snow the far layer lies about as deep as what has fallen.
            if (chunk == null) return ModServices.SnowState.Fallen();
            float surface, ground;
            if (!chunk.OpenSurfaceAt(position.x, position.z, out surface, out ground) || position.y > ground + OFF_GROUND_HEIGHT) return 0f;
            return Math.Max(0f, surface - Math.Max(position.y, ground));
        }

        private static AnimalBuild BuildOf(string name)
        {
            if (Has(name, "Rabbit")) return RABBIT;
            if (Has(name, "Ptarmigan")) return BIRD;
            if (Has(name, "Bear") || Has(name, "Moose")) return BIG;
            if (Has(name, "Stag") || Has(name, "Doe") || Has(name, "Deer")) return DEER;
            return WOLF;
        }

        private static bool Has(string name, string part) => name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
