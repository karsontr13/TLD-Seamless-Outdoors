using Il2Cpp;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace SeamlessOutdoors
{
    // The shovel in the hands: first-person arms are posed after the animator from shovel_pose.txt (first step
    // is the hold, last the scrape). Breathing and pushing are added here.
    internal class SnowShovel
    {
        private const float DRAW_SECONDS = 0.45f, REACH_SECONDS = 0.35f, PUSH_SECONDS = 1.1f;

        private List<ShovelPoseStep> m_Steps;
        private readonly List<string> m_Paths = new();
        private Transform[] m_Bones;
        private Transform m_Root, m_Shoulders, m_Prop;
        private GameObject m_Model;
        private float m_Drawn, m_Reach, m_Push;
        private bool m_Held, m_Failed;
        private PlayerAnimation.CameraBasedHandPositioningMode m_ModeBefore;

        private const float DOWN_REACH = 0.7f;
        // The blade is down at the snow, or nearly.
        public bool Down => !m_Held || m_Reach > DOWN_REACH;

        public void LateUpdate()
        {
            if (m_Failed) return;
            try
            {
                GearItem held = SnowGear.Held();
                PlayerAnimation arms = GameManager.GetPlayerAnimationComponent();
                if (held == null || arms == null || arms.m_Animator == null || GameManager.IsMainMenuActive()) { Release(arms); return; }
                if (!Bind(arms)) return;
                if (m_Model == null) MakeModel(arms, held);
                Pose(arms);
            }
            catch (Exception exception)
            {
                m_Failed = true;
                MelonLogger.Warning("Shovel in the hands failed, left to the game: " + exception);
            }
        }

        private void Load()
        {
            m_Steps = new List<ShovelPoseStep>();
            using Stream stream = typeof(SnowShovel).Assembly.GetManifestResourceStream("shovel_pose.txt");
            using var reader = new StreamReader(stream);
            ShovelPoseStep step = null;
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                string[] parts = line.Split(' ');
                if (parts[0] == "step") { m_Steps.Add(step = new ShovelPoseStep()); continue; }
                float Number(int index) => float.Parse(parts[index], CultureInfo.InvariantCulture);
                var place = new Vector3(Number(2), Number(3), Number(4));
                var turn = new Quaternion(Number(5), Number(6), Number(7), Number(8));
                if (parts[0] == "shovel") { step.Place = place; step.Turn = turn; continue; }
                if (m_Steps.Count == 1) m_Paths.Add(parts[1]);
                step.Places.Add(place);
                step.Turns.Add(turn);
            }
        }

        private bool Bind(PlayerAnimation arms)
        {
            Transform root = arms.m_Animator.transform;
            if (m_Bones != null && m_Root == root && m_Shoulders != null && m_Prop != null) return true;
            if (m_Steps == null) Load();
            if (m_Model != null) UnityEngine.Object.Destroy(m_Model);
            m_Model = null;
            m_Root = root;
            m_Bones = new Transform[m_Paths.Count];
            m_Shoulders = m_Prop = null;
            int found = 0;
            for (int index = 0; index < m_Paths.Count; index++)
            {
                Transform bone = root.Find(m_Paths[index]);
                m_Bones[index] = bone;
                if (bone == null) continue;
                found++;
                if (m_Paths[index].EndsWith("/Camera_Weapon_Offset/Shoulder_Joint")) m_Shoulders = bone;
                if (m_Paths[index].EndsWith("/right_prop_point")) m_Prop = bone;
            }
            MelonLogger.Msg($"Shovel: {found} of {m_Paths.Count} arm bones found.");
            if (m_Shoulders != null && m_Prop != null) return true;
            m_Failed = true;
            MelonLogger.Warning("Shovel: the arms are not as expected, not posed.");
            return false;
        }

        private void MakeModel(PlayerAnimation arms, GearItem held)
        {
            MeshFilter source = held.GetComponentInChildren<MeshFilter>(true);
            MeshRenderer painted = source == null ? null : source.GetComponent<MeshRenderer>();
            if (painted == null) return;
            m_Model = new GameObject("SnowShovelInHands");
            m_Model.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
            m_Model.AddComponent<MeshRenderer>().sharedMaterials = painted.sharedMaterials;
            // Drawn by the camera that draws the hands.
            m_Model.layer = arms.m_HandsMesh != null ? arms.m_HandsMesh.layer : m_Root.gameObject.layer;
            m_Model.transform.SetParent(m_Prop, false);
            Bounds bounds = source.sharedMesh.bounds;
            MelonLogger.Msg($"Shovel model: size {bounds.size}, centre {bounds.center}, shader {painted.sharedMaterial?.shader?.name}.");
        }

        private void Pose(PlayerAnimation arms)
        {
            if (!m_Held)
            {
                m_Held = true;
                m_Drawn = 0f; m_Reach = 0f; m_Push = 0f;
                m_ModeBefore = arms.GetCameraBasedPositioningMode();
            }
            // As while aiming, the arms turn with the view as one: the poses were made so.
            if (arms.GetCameraBasedPositioningMode() != PlayerAnimation.CameraBasedHandPositioningMode.Aiming)
                arms.SetCameraBasedHandPositioningMode(PlayerAnimation.CameraBasedHandPositioningMode.Aiming);
            if (arms.m_HandsMesh != null && !arms.m_HandsMesh.activeInHierarchy) arms.ShowHands();

            float deltaTime = Time.deltaTime;
            bool scraping = SnowGear.Shovelling();
            m_Drawn = Mathf.MoveTowards(m_Drawn, 1f, deltaTime / DRAW_SECONDS);
            m_Reach = Mathf.MoveTowards(m_Reach, scraping ? 1f : 0f, deltaTime / REACH_SECONDS);
            m_Push = scraping && m_Reach >= 1f ? m_Push + deltaTime : 0f;

            float way = Mathf.SmoothStep(0f, 1f, m_Reach) * (m_Steps.Count - 1);
            int stepIndex = Math.Min((int)way, m_Steps.Count - 2);
            float part = way - stepIndex;
            ShovelPoseStep fromStep = m_Steps[stepIndex], toStep = m_Steps[stepIndex + 1];
            for (int index = 0; index < m_Bones.Length; index++)
            {
                Transform bone = m_Bones[index];
                if (bone == null) continue;
                bone.localPosition = Vector3.Lerp(fromStep.Places[index], toStep.Places[index], part);
                bone.localRotation = Quaternion.Slerp(fromStep.Turns[index], toStep.Turns[index], part);
            }
            if (m_Model != null)
            {
                m_Model.transform.localPosition = Vector3.Lerp(fromStep.Place, toStep.Place, part);
                m_Model.transform.localRotation = Quaternion.Slerp(fromStep.Turn, toStep.Turn, part);
            }

            // Breathing in the hold, pushing in the scrape, and coming up from below as it is taken out.
            float time = Time.time, breath = time * Mathf.PI * 2f / 4f;
            float still = 1f - m_Reach;
            float push = 0.5f - 0.5f * Mathf.Cos(m_Push * Mathf.PI * 2f / PUSH_SECONDS);
            float shake = m_Push > 0f ? 0.002f * Mathf.Sin(time * 31f) : 0f;
            float low = 1f - Mathf.SmoothStep(0f, 1f, m_Drawn);
            float x = 0.002f * Mathf.Sin(breath - 0.9f) * still;
            float y = 0.006f * Mathf.Sin(breath) * still - 0.02f * push + shake - 0.45f * low;
            float z = 0.003f * Mathf.Sin(breath - 0.9f) * still + 0.09f * push;
            Camera viewCamera = arms.m_WeaponCamera;
            if (viewCamera == null) return;
            Transform view = viewCamera.transform;
            // Set from the pose above each frame, so this never adds up.
            m_Shoulders.position += view.right * x + view.up * y + view.forward * z;
        }

        private void Release(PlayerAnimation arms)
        {
            if (!m_Held) return;
            m_Held = false;
            if (m_Model != null) UnityEngine.Object.Destroy(m_Model);
            m_Model = null;
            if (arms == null) return;
            arms.SetCameraBasedHandPositioningMode(m_ModeBefore);
            PlayerManager player = GameManager.GetPlayerManagerComponent();
            if (player != null && player.m_ItemInHands == null) arms.HideHands();
        }
    }
}
