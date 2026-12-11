using HarmonyLib;
using Il2Cpp;
using System;
using UnityEngine;

namespace SeamlessOutdoors
{
    // What late and deep winter's snow does to whoever walks in it: slower (SnowSpeedPatch), colder and wetter.
    internal class SnowHardship
    {
        // Snow underfoot (m) from which it starts to tell, and from which it tells in full (about the knee).
        private const float DEPTH_FELT_FROM = 0.08f, DEPTH_FELT_FULL = 0.5f;
        private Vector3 m_LastFeet;
        private float m_LastHour, m_Walked, m_NextHour;
        // Wetness is handed to the clothes in steps this long (game hours).
        private const float STEP_HOURS = 0.02f;

        // 0..1: how much the snow underfoot tells.
        public static float Depth() => Math.Max(0f, Math.Min(1f, (SeamlessOutdoorsMod.WadingDepth - DEPTH_FELT_FROM) / (DEPTH_FELT_FULL - DEPTH_FELT_FROM)));

        private const float CHILL_LATE = 3f;
        private const float CHILL_DEEP = 7f;
        // Degrees taken off the air felt while standing in snow.
        public static float Chill() => ModServices.SnowSeason.Hard(0f, CHILL_LATE, CHILL_DEEP) * SnowSettings.ColdScale * Depth();

        private const float LONGEST_STEP_SECONDS = 0.5f;
        private const float WET_LATE = 25f;
        private const float WET_DEEP = 60f;
        // Once a frame, outdoors: walking in snow wets what is on legs and feet.
        public void Update(Vector3 feet)
        {
            TimeOfDay timeOfDay = GameManager.GetTimeOfDayComponent();
            if (timeOfDay == null) return;
            float now = timeOfDay.GetHoursPlayedNotPaused(), passed = now - m_LastHour;
            float movedX = feet.x - m_LastFeet.x, movedZ = feet.z - m_LastFeet.z, moved = movedX * movedX + movedZ * movedZ;
            m_LastHour = now; m_LastFeet = feet;
            if (passed <= 0f || passed > LONGEST_STEP_SECONDS || moved < 0.000004f || moved > 1f) return;
            // Percent wet per game hour of walking knee deep: late winter 25, deep winter 60.
            m_Walked += passed * ModServices.SnowSeason.Hard(0f, WET_LATE, WET_DEEP) * SnowSettings.WetScale * Depth();
            if (now < m_NextHour && now > m_NextHour - 1f) return;
            m_NextHour = now + STEP_HOURS;
            if (m_Walked <= 0f) return;
            Wet(ClothingRegion.Legs, m_Walked);
            Wet(ClothingRegion.Feet, m_Walked);
            m_Walked = 0f;
        }

        private const float WATERPROOF_SHARE = 0.7f;
        private static void Wet(ClothingRegion region, float percent)
        {
            PlayerManager player = GameManager.GetPlayerManagerComponent();
            if (player == null) return;
            for (int layer = 0; layer < (int)ClothingLayer.NumLayers; layer++)
            {
                GearItem gear = player.GetClothingInSlot(region, (ClothingLayer)layer);
                ClothingItem clothing = gear == null ? null : gear.m_ClothingItem;
                if (clothing == null) continue;
                // Waterproof clothing takes less of it.
                clothing.IncreaseWetnessPercent(percent * (1f - WATERPROOF_SHARE * Math.Max(0f, Math.Min(1f, clothing.m_Waterproofness))));
            }
        }
    }
}
