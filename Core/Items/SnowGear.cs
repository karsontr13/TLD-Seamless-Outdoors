using HarmonyLib;
using Il2Cpp;
using System;
using UnityEngine;

namespace SeamlessOutdoors
{
    // The mod's two items (added through ModComponent, SeamlessOutdoorsItems.modcomponent): the snow shovel in the
    // hands and the snowshoes worn.
    internal static class SnowGear
    {
        private const string SHOVEL = "GEAR_SnowShovel", SHOES = "GEAR_Snowshoes";
        // The shovel against the dig key: this much faster, enough to clear deep snow at a walk.
        public const float SHOVEL_SPEED = 8f;

        public static GearItem Held()
        {
            PlayerManager player = GameManager.GetPlayerManagerComponent();
            GearItem held = player == null ? null : player.m_ItemInHands;
            return held != null && held.name.StartsWith(SHOVEL) ? held : null;
        }

        public static bool WearingSnowshoes()
        {
            PlayerManager player = GameManager.GetPlayerManagerComponent();
            if (player == null) return false;
            for (int layer = 0; layer < (int)ClothingLayer.NumLayers; layer++)
            {
                GearItem gear = player.GetClothingInSlot(ClothingRegion.Accessory, (ClothingLayer)layer);
                if (gear != null && gear.name.StartsWith(SHOES)) return true;
            }
            return false;
        }

        // The shovel in the hands and the left button held, with no menu open.
        public static bool Shovelling()
        {
            if (!Input.GetMouseButton(0) || InterfaceManager.IsOverlayActiveImmediate()) return false;
            return Held() != null;
        }
    }
}
