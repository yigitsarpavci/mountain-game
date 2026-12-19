using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// What the snow under the skis is like, and what that does to them. Groomed corduroy
    /// holds an edge; steep groomed runs freeze to ice on a cold morning; untracked snow off
    /// the runs is soft and pushes back the faster you go; sun-softened afternoon snow is
    /// heavy. Pure maths, so it can be tested.
    /// </summary>
    public static partial class SnowConditions
    {
        public struct Feel
        {
            public float Grip;          // multiplies edge grip and the carve a ski can hold
            public float Friction;      // multiplies sliding friction
            public float Plough;        // extra slowing that grows with speed, 1/s
            public float Ice;           // 0..1, for sound and spray
            public float Soft;          // 0..1, for sound and spray
            public float Powder;        // 0..1, deep powder coverage
            public float Depth;         // uncompressed powder snowpack depth, m (0 on groomed snow)
            public float WindCrust;     // 0..1, wind-packed / breakable ridge crust
            public float Slush;         // 0..1, wet sun-softened snow
            public float Mogul;         // 0..1, steep-run / glade mogul bump intensity
            public float TreeWell;      // 0..1, deep soft hollow around a spruce trunk
            public float FrictionMu;    // physical kinetic friction coefficient (fizik.md)
            public SnowType Type;       // dominant snow condition at this spot
        }

        /// <summary>
        /// Uncompressed deep-powder snowpack depth in metres (0 on groomed pistes).
        /// Cold soft snow lies deeper than sun-crust or frozen snow.
        /// </summary>
        public static float PackDepth(float powder, float hardness)
        {
            powder = Mathf.Clamp01(powder);
            if (powder <= 0f) return 0f;
            hardness = Mathf.Clamp01(hardness);
            // Fades in over the first 5 % so a groomed run (powder 0, or a rounding crumb of it) has exactly no depth.
            return Mathf.Pow(powder, 0.75f) * Mathf.Lerp(0.74f, 0.54f, hardness) * Mathf.SmoothStep(0f, 1f, powder / 0.05f);
        }

        /// <param name="groomed">How fully the spot is on a groomed run, 0..1.</param>
        /// <param name="powder">Deep backcountry powder, 0..1.</param>
        /// <param name="slopeDegrees">Steepness of the ground.</param>
        /// <param name="hardness">0 soft, wet snow .. 1 frozen hard (time of day and weather).</param>
        public static Feel At(float groomed, float powder, float slopeDegrees, float hardness)
        {
            groomed = Mathf.Clamp01(groomed);
            powder = Mathf.Clamp01(powder);
            hardness = Mathf.Clamp01(hardness);
            float loose = Mathf.Clamp01(1f - groomed - powder);

            // Ice: scraped-off groomed snow on steep pitches, frozen hard.
            float steep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(20f, 34f, slopeDegrees));
            float ice = groomed * steep * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.9f, hardness));
            // Slush: soft, wet snow late in a sunny day.
            float slush = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.1f, hardness)) * (1f - powder);

            var f = new Feel
            {
                Grip = (1f - 0.42f * ice) * Mathf.Lerp(1f, 0.82f, loose) * Mathf.Lerp(1f, 0.54f, powder) * (1f - 0.1f * slush),
                Friction = (1f - 0.25f * ice) * (1f + 0.18f * loose * (1f - hardness)) * (1f + 0.16f * slush),
                Plough = loose * (1f - 0.7f * hardness) * 0.05f + powder * 0.095f + slush * 0.02f,
                Ice = ice,
                Soft = Mathf.Max(powder, Mathf.Max(slush, loose * (1f - hardness))),
                Powder = powder,
                Depth = PackDepth(powder, hardness),
                Slush = slush,
                Type = Classify(ice, slush, 0f, powder, 0f, 0f)
            };
            f.FrictionMu = MuGroomed * f.Friction;
            return f;
        }

        /// <summary>Speed after the snow has pushed back for dt. Never reverses.</summary>
        public static float Plough(float speed, float plough, float dt) =>
            Mathf.MoveTowards(speed, 0f, plough * Mathf.Abs(speed) * dt);
    }
}
