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
    // F9: frame times with the object snow hidden and shown, taking turns, wherever the player stands and looks.
    internal class SnowBench
    {
        private const int TURNS = 6;
        private const float TURN_SECONDS = 4f, SKIP_SECONDS = 1f;

        private int m_Turn = -1, m_PreviousVSync, m_PreviousFrameRate;
        private float m_TurnStart;
        private readonly List<float> m_With = new List<float>(), m_Without = new List<float>();
        private int m_Pieces, m_Triangles;

        public bool Running => m_Turn >= 0;

        public void Start()
        {
            if (Running) return;
            m_With.Clear(); m_Without.Clear();
            m_Pieces = m_Triangles = 0;
            // A frame cap would hide any difference.
            m_PreviousVSync = QualitySettings.vSyncCount; m_PreviousFrameRate = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            m_Turn = 0;
            Begin();
            MelonLogger.Msg($"[BENCH] started: {TURNS * TURN_SECONDS:F0} s, stand still and do not turn.");
        }

        private void Begin()
        {
            m_TurnStart = Time.realtimeSinceStartup;
            ModServices.SnowCaps.Hidden = m_Turn % 2 == 0;
            ModServices.SnowCaps.ShowNow();
        }

        public void Update()
        {
            if (!Running) return;
            float elapsed = Time.realtimeSinceStartup - m_TurnStart;
            if (elapsed > SKIP_SECONDS && Time.timeScale > 0f)
            {
                (ModServices.SnowCaps.Hidden ? m_Without : m_With).Add(Time.unscaledDeltaTime * 1000f);
                if (!ModServices.SnowCaps.Hidden) { m_Pieces = ModServices.SnowCaps.ShownPieces; m_Triangles = ModServices.SnowCaps.ShownTriangles; }
            }
            if (elapsed < TURN_SECONDS) return;
            if (++m_Turn < TURNS) { Begin(); return; }
            m_Turn = -1;
            ModServices.SnowCaps.Hidden = false;
            ModServices.SnowCaps.ShowNow();
            QualitySettings.vSyncCount = m_PreviousVSync; Application.targetFrameRate = m_PreviousFrameRate;
            if (m_With.Count == 0 || m_Without.Count == 0) { MelonLogger.Msg("[BENCH] no frames measured (game paused?)."); return; }
            string with = Summary(m_With, out float withMedian), without = Summary(m_Without, out float withoutMedian);
            MelonLogger.Msg($"[BENCH] {m_Pieces} of {ModServices.SnowCaps.PieceCount} caps shown, {m_Triangles} triangles. Without: {without}. With: {with}. "
                          + $"Cost {withMedian - withoutMedian:+0.00;-0.00} ms per frame. Longest cap reshape {ModServices.SnowCaps.ReshapeMsMax:F2} ms, show/hide pass {ModServices.SnowCaps.SwitchMsMax:F2} ms.");
        }

        private static string Summary(List<float> frames, out float median)
        {
            frames.Sort();
            median = frames[frames.Count / 2];
            float worst = frames[Math.Min(frames.Count - 1, (int)(frames.Count * 0.99f))];
            return $"{median:F2} ms median ({1000f / median:F0} FPS), 99% under {worst:F2} ms, {frames.Count} frames";
        }
    }
}
