using UnityEngine;

namespace Mountain
{
    public enum SnowKind { Tabletop, StepUp, StepDown, Hip, Spine, Rollers, Pyramid, Berms }

    /// <summary>
    /// A shaped piece of a snow park: where it begins down a run, how far from the middle line it lies, how long, how wide
    /// and how tall it is. Pure shape, added to the snow by MountainShape and dyed by ParkBuilder.
    /// </summary>
    public readonly struct SnowFeature
    {
        public readonly SnowKind Kind;
        public readonly int Piste;
        public readonly float Start, Side, Length, HalfWidth, Rise;
        public readonly Vector2 Middle;     // in the world
        public readonly float Reach;

        public SnowFeature(MapDefinition map, SnowKind kind, int piste, float start, float side, float halfWidth, float size)
        {
            Kind = kind; Piste = piste; Start = start; Side = side; HalfWidth = halfWidth;
            Length = LengthOf(kind, size);
            Rise = size * kind switch
            {
                SnowKind.Tabletop => 3.6f, SnowKind.StepUp => 3.5f, SnowKind.StepDown => 3.4f, SnowKind.Hip => 3.2f,
                SnowKind.Spine => 2.4f, SnowKind.Pyramid => 2.6f, SnowKind.Berms => 2f, _ => 1.3f
            };
            Middle = ParkPlan.On(map.Pistes[piste], start + Length * 0.5f, side);
            Reach = Length * 0.5f + halfWidth + 4f;
        }

        public static float LengthOf(SnowKind kind, float size) => kind switch
        {
            SnowKind.Tabletop => 46f, SnowKind.StepUp => 44f, SnowKind.StepDown => 48f, SnowKind.Hip => 34f,
            SnowKind.Spine => 24f, SnowKind.Pyramid => 24f, SnowKind.Berms => 72f, _ => 40f
        } * Mathf.Lerp(0.42f, 1f, size);

        /// <summary>Where the take-off edge is, as a part of the length; below zero if it has none.</summary>
        public float Lip => Kind switch { SnowKind.Tabletop => 0.32f, SnowKind.StepUp => 0.27f, SnowKind.StepDown => 0.4f, SnowKind.Hip => 0.38f, _ => -1f };
        /// <summary>Where the landing begins to fall away.</summary>
        public float Knuckle => Kind switch { SnowKind.Tabletop => 0.54f, SnowKind.StepUp => 0.63f, SnowKind.StepDown => 0.56f, SnowKind.Hip => 0.66f, _ => -1f };

        static float Ease(float from, float to, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));

        /// <summary>Extra height at t (0..1 down the feature) and so far across from its own middle.</summary>
        public float Height(float t, float across)
        {
            if (t <= 0f || t >= 1f) return 0f;
            float a = Mathf.Abs(across);
            if (a >= HalfWidth) return 0f;
            float ends = Mathf.Min(Ease(0f, 0.14f, t), 1f - Ease(0.86f, 1f, t));
            float bank = Mathf.Max(1.2f, Rise * 0.95f);                      // the shoulders, no steeper than a machine can leave them
            float sides = 1f - Ease(Mathf.Max(0f, HalfWidth - bank), HalfWidth, a);
            switch (Kind)
            {
                case SnowKind.Tabletop:
                {
                    float up = Mathf.Clamp01(t / Lip);
                    float deck = t <= Lip ? up * up : Mathf.Lerp(1f, 0.88f, Ease(Lip, Lip + 0.05f, t));
                    return Rise * deck * (1f - Ease(Knuckle, 1f, t)) * sides;
                }
                case SnowKind.StepUp:
                {
                    // Off a low lip, over a dip, up on to a higher deck.
                    float up = Mathf.Clamp01(t / Lip);
                    float shape = t <= Lip ? up * up * 0.66f
                                : Mathf.Max(0.66f * (1f - Ease(Lip, Lip + 0.1f, t)) + 0.28f * Ease(Lip, Lip + 0.1f, t), Mathf.Lerp(0.28f, 1f, Ease(Lip + 0.1f, 0.52f, t)));
                    return Rise * shape * (1f - Ease(Knuckle, 1f, t)) * sides;
                }
                case SnowKind.StepDown:
                {
                    // Up a long bank to a high lip; the landing lies well below it.
                    float up = Mathf.Clamp01(t / Lip);
                    float shape = t <= Lip ? Mathf.Pow(up, 1.7f) : Mathf.Lerp(1f, 0.42f, Ease(Lip, Knuckle, t));
                    return Rise * shape * (1f - Ease(Knuckle, 1f, t)) * sides;
                }
                case SnowKind.Hip:
                {
                    // One take-off, a landing away to either side of the ridge behind it.
                    float up = Mathf.Clamp01(t / Lip);
                    if (t <= Lip) return Rise * up * up * sides;
                    float ridge = Mathf.Lerp(sides, 1f - Ease(0f, HalfWidth, a), Ease(Lip, Lip + 0.14f, t));
                    return Rise * ridge * (1f - Ease(Knuckle, 1f, t));
                }
                case SnowKind.Spine:
                    return Rise * Mathf.Pow(1f - a / HalfWidth, 1.5f) * Mathf.Min(Ease(0f, 0.4f, t), 1f - Ease(0.6f, 1f, t));
                case SnowKind.Pyramid:
                {
                    float slope = Mathf.Min(Mathf.Min(t, 1f - t) * Length / (Rise * 2.4f), (HalfWidth - a) / (Rise * 1.25f));
                    return Rise * Mathf.SmoothStep(0f, 1f, slope);
                }
                case SnowKind.Berms:
                {
                    // Left, right, left, right: each bank climbs away from the inside of its turn.
                    float turn = Mathf.Sin(t * Mathf.PI * 4f) * across / HalfWidth;
                    float back = 1f - Ease(HalfWidth - 2.6f, HalfWidth, a);
                    return turn <= 0f ? 0f : Rise * Mathf.Pow(Mathf.Min(1f, turn * 1.35f), 1.6f) * back * ends;
                }
                default:
                {
                    float wave = 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI * 2f * Mathf.Max(2, Mathf.RoundToInt(Length / 10f)));
                    return Rise * wave * sides;
                }
            }
        }
    }
}
