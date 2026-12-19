using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Pure, frame-rate-independent push stroke state for skis (double-pole / skate and
    /// herringbone), snowboards (back-foot kick) and sledges. Every push plays as a complete
    /// motion from reach through planted drive to glide recovery, with speed hysteresis and
    /// longer glides near the push ceiling so holding forward on flat snow never chatters.
    /// </summary>
    public struct PushStroker
    {
        // Speed hysteresis (share of the slope-adjusted push ceiling): a new stroke only starts
        // once forward speed drops to StartFraction of the ceiling, and once started it finishes
        // smoothly to Phase = 1 while applying thrust along the visible drive window.
        public const float StartFraction = 0.86f;
        public const float FastDuration = 0.88f, SlowDuration = 1.22f;
        public const float MinGlideSlow = 0.14f, MinGlideCruise = 0.60f;
        public const float MinEffort = 0.46f;
        public const float DriveStart = 0.14f, DriveEnd = 0.74f;
        public const float EnvelopeEdge = 0.12f;
        public const float AbortFadeRate = 10f;
        public const float HerringboneCyclesPerSecond = 1.05f;

        // Tuck speed hysteresis (multiples of pushMaxSpeed) so gliding between strokes on flat
        // snow never dips into an aerodynamic tuck.
        public const float TuckEnterFlatFactor = 1.20f;
        public const float TuckEnterDownhillFactor = 1.08f;
        public const float TuckExitFactor = 0.96f;

        public bool Active { get; private set; }
        public float Phase { get; private set; }            // 0..1 through the current stroke
        public float Weight { get; private set; }           // 0..1 visual blend weight
        public float Effort { get; private set; }           // 0..1 strength locked at stroke start
        public float GlideTime { get; private set; }        // seconds spent gliding since last stroke ended
        public bool Herringbone { get; private set; }       // true during a herringbone climbing step
        public bool HerringboneDrive { get; private set; }  // true while actively pushing up in herringbone
        public bool Tucking { get; private set; }           // true when speed is past pushing into a tuck
        public float Thrust { get; private set; }           // normalized thrust multiplier for this step
        public int CompletedStrokes { get; private set; }   // strokes that reached a clean boundary
        public int TruncatedStrokes { get; private set; }   // strokes cut short by jump, brake or fall

        float duration;
        float prevPhase, endPhase;
        float prevWeight;
        float abortStartWeight;
        bool initialized;

        /// <summary>Normalized thrust curve across a stroke (0..1); unit integral over [0, 1].</summary>
        public static float ThrustShape(float phase)
        {
            if (phase <= DriveStart || phase >= DriveEnd) return 0f;
            float u = (phase - DriveStart) / (DriveEnd - DriveStart);
            float s = Mathf.Sin(u * Mathf.PI);
            // Integral of sin^2(pi*u) over [0, 1] is 0.5; dividing by 0.5 * width gives unit mean.
            return s * s / (0.5f * (DriveEnd - DriveStart));
        }

        /// <summary>Smooth 0..1 visual weight envelope for a normal stroke (0 at boundaries, 1 through drive).</summary>
        public static float StrokeEnvelope(float phase)
        {
            float fadeIn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(phase / EnvelopeEdge));
            float fadeOut = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - phase) / EnvelopeEdge));
            return fadeIn * fadeOut;
        }

        /// <summary>Minimum glide pause before the next stroke, s: brief from rest, longer near cruise speed.</summary>
        public static float MinimumGlide(float speedRatio) =>
            Mathf.Lerp(MinGlideSlow, MinGlideCruise, Mathf.InverseLerp(0.25f, StartFraction, Mathf.Clamp01(speedRatio)));

        /// <summary>Duration of one complete push stroke, s: brisk from rest, slower near top push speed.</summary>
        public static float StrokeDuration(float speedRatio) =>
            Mathf.Lerp(FastDuration, SlowDuration, Mathf.Clamp01(speedRatio));

        /// <summary>Strength locked at the start of a stroke: full from standstill, lighter near cruise speed.</summary>
        public static float StrokeEffort(float speedRatio) =>
            Mathf.Lerp(1f, MinEffort, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(speedRatio / StartFraction)));

        /// <summary>Speed ceiling for pushing on a given slope (m/s).</summary>
        public static float SpeedCap(float pushMaxSpeed, float power) =>
            pushMaxSpeed * Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(power));

        /// <summary>Interpolated stroke phase between the last two steps (alpha 0..1).</summary>
        public float PhaseAt(float alpha) => Mathf.Lerp(prevPhase, endPhase, Mathf.Clamp01(alpha));

        /// <summary>Interpolated visual weight between the last two steps (alpha 0..1).</summary>
        public float WeightAt(float alpha) => Mathf.Lerp(prevWeight, Weight, Mathf.Clamp01(alpha));

        public void Reset()
        {
            Active = Herringbone = HerringboneDrive = Tucking = false;
            Phase = prevPhase = endPhase = 0f;
            Weight = prevWeight = abortStartWeight = 0f;
            Effort = Thrust = 0f;
            duration = FastDuration;
            GlideTime = 10f;
            initialized = true;
        }

        /// <summary>
        /// Advances one simulation step. Once started, a push stroke finishes smoothly even if
        /// forward input is released or speed rises past the cap; only jumping, braking or falling
        /// interrupts it, and even then visual weight blends out smoothly without snapping phase.
        /// </summary>
        public void Step(bool wantsForward, bool grounded, bool braking, bool crashed,
                         float forwardSpeed, float pushMaxSpeed, float rise, bool allowHerringbone, float dt, bool sideStep = false)
        {
            if (!initialized)
            {
                GlideTime = 10f;
                duration = FastDuration;
                initialized = true;
            }
            if (dt <= 0f) return;

            prevPhase = Phase;
            prevWeight = Weight;
            endPhase = Phase;
            Thrust = 0f;

            bool interrupt = !grounded || braking || crashed;
            if (interrupt)
            {
                if (Active)
                {
                    Active = false;
                    TruncatedStrokes++;
                }
                Herringbone = false;
                HerringboneDrive = false;
                Tucking = false;
                GlideTime = 0f;
                DecayAbortedWeight(dt);
                return;
            }

            float speed = Mathf.Max(0f, forwardSpeed);
            float power = Uphill.SkatePower(rise);
            float cap = SpeedCap(pushMaxSpeed, power);
            float ratio = cap > 0.01f ? Mathf.Clamp01(speed / cap) : 1f;

            // Active herringbone step: stay in herringbone while climbing, or finish the current
            // half-step cleanly (0.5 or 1.0) so neither ski freezes lifted in mid-air.
            if (Active && Herringbone)
            {
                bool keepClimbing = wantsForward && allowHerringbone && (sideStep ? Uphill.ShouldSideStep(true, rise, speed) : Uphill.ShouldHerringbone(true, rise, speed));
                HerringboneDrive = keepClimbing;
                float step = HerringboneCyclesPerSecond * dt;
                float next = Phase + step;
                if (keepClimbing)
                {
                    if (next >= 1f)
                    {
                        CompletedStrokes++;
                        endPhase = 1f;
                        Phase = next - 1f;
                    }
                    else
                    {
                        Phase = endPhase = next;
                    }
                    Weight = Mathf.MoveTowards(Weight, 1f, dt / EnvelopeEdge);
                }
                else
                {
                    float boundary = Phase < 0.5f ? 0.5f : 1f;
                    if (next >= boundary)
                    {
                        endPhase = boundary;
                        Phase = 0f;
                        Weight = 0f;
                        Active = false;
                        Herringbone = false;
                        HerringboneDrive = false;
                        CompletedStrokes++;
                        GlideTime = (next - boundary) / HerringboneCyclesPerSecond;
                    }
                    else
                    {
                        Phase = endPhase = next;
                        float fadeOut = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((boundary - Phase) / EnvelopeEdge));
                        Weight = Mathf.Min(Weight, fadeOut);
                    }
                }
                Tucking = false;
                return;
            }

            // Active push stroke (ski double-pole/skate, snowboard kick, sled push):
            // always plays through to Phase = 1 unless interrupted by jump, brake or fall.
            if (Active)
            {
                float step = dt / Mathf.Max(0.2f, duration);
                float next = Phase + step;
                if (next >= 1f)
                {
                    float used = (1f - Phase) / step;
                    float mid = 0.5f * (Phase + 1f);
                    Thrust = Effort * ThrustShape(mid) * used;
                    endPhase = 1f;
                    Phase = 0f;
                    Weight = 0f;
                    Active = false;
                    CompletedStrokes++;
                    GlideTime = dt * (1f - used);
                }
                else
                {
                    float mid = 0.5f * (Phase + next);
                    Thrust = Effort * ThrustShape(mid);
                    Phase = endPhase = next;
                    Weight = StrokeEnvelope(Phase);
                }
                Tucking = false;
                return;
            }

            // Not in a stroke: fade out any leftover weight from an earlier abort, and glide.
            if (Weight > 0f || prevWeight > 0f) DecayAbortedWeight(dt);
            GlideTime = Mathf.Min(10f, GlideTime + dt);

            // Start herringbone climbing on skis (only once any aborted stroke has faded out).
            if (wantsForward && allowHerringbone && Weight < 0.05f && (sideStep ? Uphill.ShouldSideStep(false, rise, speed) : Uphill.ShouldHerringbone(false, rise, speed)))
            {
                Active = true;
                Herringbone = true;
                HerringboneDrive = true;
                GlideTime = 0f;
                Effort = 1f;
                Phase = prevPhase = 0f;
                float next = Mathf.Min(0.99f, HerringboneCyclesPerSecond * dt);
                Phase = endPhase = next;
                Weight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(next / EnvelopeEdge));
                Tucking = false;
                return;
            }

            // Start a new full push stroke once speed is within the hysteresis ceiling and the
            // minimum glide pause has elapsed.
            bool readyForStroke = wantsForward && !Tucking && power > 0f && cap > 0.05f
                                  && speed <= StartFraction * cap
                                  && GlideTime >= MinimumGlide(ratio)
                                  && Weight < 0.05f;
            if (readyForStroke)
            {
                Active = true;
                Herringbone = false;
                HerringboneDrive = false;
                duration = StrokeDuration(ratio);
                Effort = StrokeEffort(ratio);
                GlideTime = 0f;
                Phase = prevPhase = 0f;
                float step = dt / duration;
                float next = Mathf.Min(1f, step);
                Thrust = Effort * ThrustShape(0.5f * next);
                Phase = endPhase = next;
                Weight = StrokeEnvelope(Phase);
                Tucking = false;
                return;
            }

            // Gliding: only enter an aerodynamic tuck once speed is well clear of pushing speed.
            bool canTuck = wantsForward && forwardSpeed > 0f && rise < Uphill.HerringboneFrom;
            if (!canTuck)
            {
                Tucking = false;
            }
            else
            {
                float downhillBlend = Mathf.InverseLerp(-1f, -5f, rise);
                float enterSpeed = pushMaxSpeed * Mathf.Lerp(TuckEnterFlatFactor, TuckEnterDownhillFactor, downhillBlend);
                float exitSpeed = pushMaxSpeed * TuckExitFactor;
                if (!Tucking && speed >= enterSpeed) Tucking = true;
                else if (Tucking && speed < exitSpeed) Tucking = false;
            }
        }

        void DecayAbortedWeight(float dt)
        {
            Weight *= Mathf.Exp(-AbortFadeRate * dt);
            if (Weight < 0.002f) Weight = 0f;
            if (Weight == 0f && prevWeight == 0f) Phase = prevPhase = endPhase = 0f;
        }
    }
}
