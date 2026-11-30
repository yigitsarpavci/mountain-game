using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Timing that never ticks like a metronome. Time is cut into slots, and in each one
    /// something happens once, at its own moment and in its own way. It depends only on the
    /// clock and a seed, so nothing has to be remembered and nothing is allocated.
    /// </summary>
    public static class Rhythm
    {
        /// <summary>A fixed scatter, 0..1, for a pair of numbers.</summary>
        public static float Hash(int a, int b = 0)
        {
            unchecked
            {
                uint h = (uint)a * 374761393u + (uint)b * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777216f;
            }
        }

        /// <summary>
        /// Seconds since this slot's event began: negative before it, and past its length
        /// once it is over. The event always fits inside its slot.
        /// </summary>
        /// <param name="index">Which slot this is; with the seed it picks what happens.</param>
        public static float Since(float time, int seed, float slot, float length, out int index)
        {
            float shifted = time + Hash(seed, 91) * slot;
            index = Mathf.FloorToInt(shifted / slot);
            return shifted - index * slot - Hash(index, seed) * Mathf.Max(0f, slot - length);
        }
    }
}
