using Il2Cpp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Snow beyond the detailed chunks: 2 m layer to MidRadius, 8 m layer to the horizon, from terrain heights.
    // Each is sunk under the finer one and cut away where that one lies.
    internal class SnowFar
    {
        public readonly FarLayer Mid, Horizon;

        public SnowFar()
        {
            // The 2 m layer looks down once per point for buildings, so house floors stay clear from far off,
            // and it shows the trails beyond the detailed chunks.
            Mid = new FarLayer("Far", 2f, 0.09f, true, true,
                () => SeamlessOutdoorsMod.MidRadius.Value,
                (x, z) => ModServices.SnowWorld.InCore(x, z),
                () => ModServices.SnowWorld.CoreVersion,
                (centreX, centreZ, tile) => Near(centreX, centreZ, ModServices.SnowWorld.RingX, ModServices.SnowWorld.RingZ, SeamlessOutdoorsMod.NearRadius.Value + tile));

            Horizon = new FarLayer("Horizon", 8f, 0.25f, false, false,
                () => SeamlessOutdoorsMod.HorizonRadius.Value,
                (x, z) => Mid.Covers(x, z),
                () => Mid.Version,
                (centreX, centreZ, tile) => Near(centreX, centreZ, Mid.LastX, Mid.LastZ, SeamlessOutdoorsMod.MidRadius.Value + tile * 2f));
        }

        private static bool Near(float x, float z, float originX, float originZ, float reach)
        {
            float offsetX = x - originX, offsetZ = z - originZ;
            return offsetX * offsetX + offsetZ * offsetZ < reach * reach;
        }

        public void Update(Vector3 position, bool mayBuild)
        {
            bool mid = SeamlessOutdoorsMod.MidRadius.Value > SeamlessOutdoorsMod.NearRadius.Value;
            if (mid) Mid.Update(position, mayBuild); else Mid.DropAll();
            if (mid && SeamlessOutdoorsMod.HorizonRadius.Value > SeamlessOutdoorsMod.MidRadius.Value) Horizon.Update(position, mayBuild); else Horizon.DropAll();
        }

        public void DropAll() { Mid.DropAll(); Horizon.DropAll(); }

        public bool Pending => Mid.Pending || Horizon.Pending;

        public void DropOver(float minX, float minZ, float maxX, float maxZ) { Mid.DropOver(minX, minZ, maxX, maxZ); Horizon.DropOver(minX, minZ, maxX, maxZ); }
    }
}
