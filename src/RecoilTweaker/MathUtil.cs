using System;

namespace RecoilTweaker
{
    /// <summary>
    /// Managed replacements for the UnityEngine.Mathf helpers used by the mod. Mathf methods
    /// live in the native IL2CPP runtime through interop, so calling them per shot boxes
    /// arguments and crosses the boundary; these are plain managed code instead and behave the
    /// same for the values the mod works with.
    /// </summary>
    internal static class MathUtil
    {
        internal static float Clamp01(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }

        internal static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        internal static int ClampInt(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        internal static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * Clamp01(t);
        }

        internal static float InverseLerp(float a, float b, float value)
        {
            if (a == b) return 0f;
            return Clamp01((value - a) / (b - a));
        }

        internal static float Max(float a, float b)
        {
            return a > b ? a : b;
        }

        internal static float Abs(float value)
        {
            return value < 0f ? -value : value;
        }

        internal static float Sqrt(float value)
        {
            return value <= 0f ? 0f : MathF.Sqrt(value);
        }

        internal static int RoundToInt(float value)
        {
            return (int)MathF.Round(value);
        }
    }
}
