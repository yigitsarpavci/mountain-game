using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// What it really takes to go up a hill on snow. A skate step only works on the flat
    /// and the gentlest rise; steeper, skis go up in slow herringbone steps; steeper still
    /// they slide back. A board or a sledge can't be pushed uphill at all, and engines lose
    /// speed as the slope rises. Pure maths, so it can be tested.
    /// </summary>
    public static class Uphill
    {
        public const float SkateGivesOut = 8f;         // deg: no more skating above this
        public const float HerringboneFrom = 3.5f, HerringboneLimit = 28f;     // deg
        public const float HerringboneStopBelow = 2.3f, HerringboneStopAbove = 29f;     // deg hysteresis
        public const float HerringboneEnterSpeedMargin = 0.55f, HerringboneExitSpeedMargin = 1.15f;

        /// <summary>The rise along the way the skis point, degrees (negative downhill).</summary>
        public static float Angle(Vector3 forward) => Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg;

        /// <summary>How much of the flat-ground skating push is left on a rise, 0..1.</summary>
        public static float SkatePower(float uphill) => 1f - Mathf.InverseLerp(0f, SkateGivesOut, uphill);

        /// <summary>Climbing with the tips apart: its speed in m/s, or 0 where it can't be done.</summary>
        public static float HerringboneSpeed(float uphill)
        {
            if (uphill < HerringboneFrom || uphill > HerringboneLimit) return 0f;
            return uphill < 20f ? Mathf.Lerp(1.25f, 0.8f, Mathf.InverseLerp(HerringboneFrom, 20f, uphill))
                                : Mathf.Lerp(0.8f, 0.35f, Mathf.InverseLerp(20f, HerringboneLimit, uphill));
        }

        /// <summary>Without poles skis go up side on, one ski's width of ladder at a time, and hold on steeper snow than a V does.</summary>
        public const float SideStepLimit = 36f;
        /// <summary>How far up (m) one step of both skis takes them.</summary>
        public const float SideStepStride = 0.36f;

        /// <summary>Climbing side on: its speed in m/s at a given rhythm, or 0 where it can't be done.</summary>
        public static float SideStepSpeed(float uphill, float cyclesPerSecond) =>
            uphill < HerringboneStopBelow || uphill > SideStepLimit + 1f ? 0f : SideStepStride * cyclesPerSecond;

        /// <summary>Whether skis without poles should climb side on.</summary>
        public static bool ShouldSideStep(bool active, float uphill, float speed) =>
            uphill >= (active ? HerringboneStopBelow : HerringboneFrom) && uphill <= SideStepLimit + (active ? 1f : 0f)
            && speed < (active ? 1.6f : 0.95f);

        /// <summary>
        /// Where each ski stands beside its usual place during a side step (m, + = uphill), and how far it is lifted 0..1.
        /// The body rises steadily; whichever ski is down keeps its place on the snow.
        /// </summary>
        public static void SideStep(float phase, out float upper, out float lower, out float upperLift, out float lowerLift)
        {
            phase = Mathf.Repeat(phase, 1f);
            float a = Mathf.Clamp01(phase / 0.46f), b = Mathf.Clamp01((phase - 0.5f) / 0.46f);
            upper = SideStepStride * (Mathf.SmoothStep(0f, 1f, a) - phase);
            lower = SideStepStride * (Mathf.SmoothStep(0f, 1f, b) - phase);
            upperLift = Mathf.Sin(a * Mathf.PI);
            lowerLift = Mathf.Sin(b * Mathf.PI);
        }

        /// <summary>
        /// Whether skis should climb in herringbone, with slope and speed hysteresis so undulating
        /// terrain around 3.5 degrees or transition speed never flickers between skate and climb.
        /// </summary>
        public static bool ShouldHerringbone(bool active, float uphill, float speed)
        {
            float minAngle = active ? HerringboneStopBelow : HerringboneFrom;
            float maxAngle = active ? HerringboneStopAbove : HerringboneLimit;
            if (uphill < minAngle || uphill > maxAngle) return false;
            float pace = HerringboneSpeed(Mathf.Clamp(uphill, HerringboneFrom, HerringboneLimit));
            float margin = active ? HerringboneExitSpeedMargin : HerringboneEnterSpeedMargin;
            return pace > 0f && speed < pace + margin;
        }

        /// <summary>The steepest snow each machine can drive up, degrees.</summary>
        public static float Steepest(MoveKind kind) => kind switch
        {
            MoveKind.Car => 26f, MoveKind.Atv => 34f, MoveKind.Snowmobile => 38f, _ => 36f
        };

        /// <summary>The share of its flat top speed a machine can hold up a rise, 0..1.</summary>
        public static float PaceKept(MoveKind kind, float uphill)
        {
            if (uphill <= 0f) return 1f;
            float left = 1f - Mathf.Clamp01(uphill / Steepest(kind));
            return Mathf.Lerp(0.12f, 1f, left * Mathf.Sqrt(left));
        }
    }
}
