using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// When the rider counts as on the ground. Skis touch the snow or they don't: over a
    /// sharp crest or off a lip they fly. Only the tiny gaps between one facet of snow and
    /// the next are bridged, so that control doesn't flicker. Pure rules, so they can be tested.
    /// </summary>
    public static class GroundContact
    {
        public const float BridgeTime = 0.09f;      // how long a small gap may last and still count, s

        /// <summary>How big a gap under the feet still counts as touching, m.</summary>
        public static float Touch(MoveKind kind) => kind switch
        {
            MoveKind.Ski or MoveKind.Snowboard or MoveKind.Sled => 0.035f,
            MoveKind.Atv or MoveKind.Car or MoveKind.Snowmobile => 0.12f,       // sprung wheels and tracks
            _ => 0.25f                                                          // legs step down
        };

        /// <summary>
        /// Touch tolerance widened gently in deep powder so skis submerged in rough off-piste
        /// snow do not flicker airborne over small terrain facet dips. Zero powder matches Touch(kind).
        /// </summary>
        public static float Touch(MoveKind kind, float powder)
        {
            float baseTouch = Touch(kind);
            if (powder <= 0f) return baseTouch;
            return kind is MoveKind.Ski or MoveKind.Snowboard or MoveKind.Sled
                ? baseTouch + 0.055f * Mathf.Clamp01(powder)
                : baseTouch;
        }

        /// <summary>A gap this small may be bridged for a moment if it was touching just before.</summary>
        public static float Bridge(MoveKind kind) => kind switch
        {
            MoveKind.Ski or MoveKind.Snowboard or MoveKind.Sled => 0.16f,
            _ => 0.3f
        };

        /// <summary>Bridge gap widened gently in deep powder to prevent sink-depth jitter on bumpy terrain.</summary>
        public static float Bridge(MoveKind kind, float powder)
        {
            float baseBridge = Bridge(kind);
            if (powder <= 0f) return baseBridge;
            return kind is MoveKind.Ski or MoveKind.Snowboard or MoveKind.Sled
                ? baseBridge + 0.12f * Mathf.Clamp01(powder)
                : baseBridge;
        }

        public const float SettleGap = 0.2f;        // how far above the snow someone just put down already stands, m
        public const float SettleTime = 0.25f;      // how long that allowance lasts, s

        /// <summary>
        /// Whether a jump pressed a moment after leaving the snow still counts. Never for
        /// someone who was put there: they have not left anything.
        /// </summary>
        public static bool LateJump(bool grounded, float airTime, float jumpLock, bool putDown) =>
            !grounded && !putDown && airTime < 0.14f && jumpLock <= 0f;

        /// <summary>
        /// Whether skilled legs would keep the skis on the snow over this: a tiny gap off a ripple that the
        /// snow closes again at once. Off a lip or a real jump the snow drops away and this is never so.
        /// </summary>
        /// <param name="soon">How far above the snow the feet would be in a moment, m.</param>
        public static bool Hugs(float gap, float leaving, float sinceTouch, float soon) =>
            gap <= 0.3f && leaving < 2.6f && sinceTouch < 0.35f && soon < 0.28f;

        /// <param name="gap">Height of the feet above the snow along the check, m.</param>
        /// <param name="leaving">Speed away from the surface, m/s (positive = moving off it).</param>
        /// <param name="sinceTouch">Seconds since the rider last really touched.</param>
        /// <param name="wasOn">Whether the rider counted as on the ground a moment ago.</param>
        /// <param name="settling">Just put down (stood up, travelled, off a lift): not in the air.</param>
        public static bool Counts(MoveKind kind, float gap, float leaving, float sinceTouch, bool wasOn, bool settling = false)
        {
            if (settling && gap <= SettleGap && leaving <= 0.4f) return true;
            // Coming down out of the air, it only counts once the rise is over: otherwise a
            // jump up a slope would "land" on the way up and could be jumped again.
            if (!wasOn) return gap <= Touch(kind) && leaving <= 0.4f;
            // Already on the snow, passing from one facet to the next at speed looks like a
            // small push away from it; only the opening gap really means flying.
            if (gap <= Touch(kind)) return leaving < 4.5f;
            return sinceTouch <= BridgeTime && gap <= Bridge(kind) && leaving < 1.8f;
        }

        /// <summary>Powder-aware ground contact check; identical to Counts(...) when powder is 0.</summary>
        public static bool Counts(MoveKind kind, float gap, float leaving, float sinceTouch, bool wasOn, bool settling, float powder)
        {
            if (powder <= 0f) return Counts(kind, gap, leaving, sinceTouch, wasOn, settling);
            if (settling && gap <= SettleGap && leaving <= 0.4f) return true;
            float p = Mathf.Clamp01(powder);
            if (!wasOn)
            {
                float landTouch = Touch(kind) + (kind is MoveKind.Ski or MoveKind.Snowboard or MoveKind.Sled ? 0.025f * p : 0f);
                return gap <= landTouch && leaving <= 0.4f;
            }
            if (gap <= Touch(kind, p)) return leaving < 4.5f;
            return sinceTouch <= BridgeTime && gap <= Bridge(kind, p) && leaving < 1.8f;
        }
    }

    /// <summary>
    /// The rider's legs as a spring: they give under a landing or a hollow, stretch over a
    /// crest and in the air, and settle again. Pure maths.
    /// </summary>
    public struct LegSpring
    {
        public const float MostGive = 0.24f, MostStretch = 0.07f;
        const float Stiffness = 150f, Damping = 17f, GivePerG = 0.075f;

        public float Compression;       // m the hips have sunk (negative: legs stretched)
        float speed;

        /// <param name="support">How hard the ground pushes back, in body weights: 1 standing, 0 flying.</param>
        public void Step(float support, float dt)
        {
            float target = Mathf.Clamp((support - 1f) * GivePerG, -MostStretch, MostGive);
            // Small steps keep the spring steady even on a slow frame.
            for (float left = Mathf.Min(dt, 0.1f); left > 0f; left -= 0.008f)
            {
                float h = Mathf.Min(left, 0.008f);
                speed += ((target - Compression) * Stiffness - speed * Damping) * h;
                Compression += speed * h;
            }
            Compression = Mathf.Clamp(Compression, -MostStretch, MostGive);
        }

        /// <summary>A landing drives the hips down, harder the faster you come down (m/s).</summary>
        public void Hit(float impact) => speed += Mathf.Clamp(impact, 0f, 12f) * 0.68f;

        /// <summary>A jump takeoff extends the legs crisply off the lip.</summary>
        public void Pop(float strength = 1f) => speed -= Mathf.Clamp(strength, 0f, 1.5f) * 1.4f;
    }
}
