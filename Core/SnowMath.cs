using System;

namespace SeamlessOutdoors
{
    // Game-free arithmetic shared by the snow systems (run by Tests/).
    internal static class SnowMath
    {
        // 0..1 smoothstep, clamped at both ends.
        internal static float Smooth(float x) { x = x < 0f ? 0f : x > 1f ? 1f : x; return x * x * (3f - 2f * x); }

        // One dictionary key for a block's two indices.
        internal static long Key(int blockX, int blockZ) => ((long)blockX << 32) ^ (uint)blockZ;

        // Integer division rounding down, also below zero.
        internal static int FloorDiv(int value, int divisor) => value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
    }
}
