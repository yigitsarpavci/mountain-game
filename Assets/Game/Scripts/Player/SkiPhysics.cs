using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Pure ski maths: no scene, no components, so it can be unit tested.
    /// Velocities are expressed along the skis: x = sideways, y = forward.
    /// Gravity is not here; Unity's physics engine applies it.
    /// </summary>
    public static class SkiPhysics
    {
        /// <summary>How fast a spin gets going or stops in the air, deg/s per second.</summary>
        public const float AirSpinEase = 900f;

        /// <summary>
        /// Edges resist sideways motion. Part of the removed sideways energy turns into
        /// forward speed (carving). Total speed never increases because retention is at most 1.
        /// </summary>
        public static Vector2 ApplyEdgeGrip(Vector2 v, float grip, float retention, float dt)
        {
            float side = Mathf.MoveTowards(v.x, 0f, grip * dt);
            float freed = v.x * v.x - side * side;
            float forward = Mathf.Sqrt(v.y * v.y + freed * Mathf.Clamp01(retention));
            // Skis can run backwards too; keep the direction they were already going.
            return new Vector2(side, v.y < 0f ? -forward : forward);
        }

        /// <summary>Share of full grip: some even on flat skis, all of it once they are on edge.</summary>
        public static float EdgeBite(float edge) => Mathf.Lerp(0.5f, 1f, Mathf.Clamp01(Mathf.Abs(edge) * 1.6f));

        /// <summary>How much of a stop is a sideways hockey stop (1) rather than a plough (0).</summary>
        public static float HockeyShare(float speed) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, 5.5f, speed));

        /// <summary>
        /// Braking force builds with how far the edges are set, and bites harder at speed
        /// where the skis throw more snow.
        /// </summary>
        public static float BrakeDeceleration(SkiSettings s, float amount, float speed) =>
            amount * amount * (s.brakeDecel * 0.65f + Mathf.Min(speed, 22f) * 0.2f);

        /// <summary>Snow friction, braking and air drag. Slows toward zero, never reverses.</summary>
        public static float ApplyResistance(float speed, float friction, float normalAccel,
                                            float drag, float brake, float dt)
        {
            float decel = friction * normalAccel + drag * speed * speed + brake;
            return Mathf.MoveTowards(speed, 0f, decel * dt);
        }

        public static float TurnRate(SkiSettings s, float speed) =>
            Mathf.Lerp(s.turnRateSlow, s.turnRateFast, Mathf.InverseLerp(0f, s.fastSpeed, speed));

        /// <summary>The edges tip in gradually and flatten faster than they engage.</summary>
        public static float UpdateEdge(float edge, float steer, float engageRate, float releaseRate, float dt)
        {
            bool engaging = Mathf.Abs(steer) > Mathf.Abs(edge) && edge * steer >= 0f;
            return Mathf.MoveTowards(edge, steer, (engaging ? engageRate : releaseRate) * dt);
        }

        /// <summary>A clean carve keeps its speed; the more the skis skid, the more is lost.</summary>
        public static float SlipRetention(SkiSettings s, float slip) =>
            Mathf.Lerp(s.carveRetention, s.skidRetention,
                       Mathf.InverseLerp(s.carveSlip, s.skidSlip, Mathf.Abs(slip)));

        /// <summary>
        /// Energy kept when edges redirect sideways motion. Engaged, clean carving holds nearly
        /// all of its speed; skidding wide or washing out flat loses far more.
        /// </summary>
        public static float SlipRetention(SkiSettings s, float slip, float edge, float speed)
        {
            float absSlip = Mathf.Abs(slip);
            float ratio = absSlip / Mathf.Max(speed, 3f);
            float skid = Mathf.Max(Mathf.InverseLerp(s.carveSlip, s.skidSlip, absSlip),
                                   Mathf.InverseLerp(0.10f, 0.38f, ratio));
            float engaged = Mathf.InverseLerp(0.2f, 0.85f, Mathf.Abs(edge)) * (1f - skid);
            float carve = Mathf.Lerp(s.carveRetention, 0.96f, engaged);
            return Mathf.Lerp(carve, s.skidRetention, skid);
        }

        /// <summary>Extra scraping deceleration when skidding sideways beyond a clean carve, m/s^2.</summary>
        public static float SkidDeceleration(SkiSettings s, float slipSpeed, float edge, float speed)
        {
            float excess = Mathf.Max(0f, Mathf.Abs(slipSpeed) - s.carveSlip);
            if (excess <= 0f) return 0f;
            float skid = Mathf.Clamp01(excess / Mathf.Max(0.5f, s.skidSlip - s.carveSlip));
            float flatFactor = Mathf.Lerp(1.15f, 0.85f, Mathf.Clamp01(Mathf.Abs(edge)));
            return skid * Mathf.InverseLerp(2f, 14f, speed) * 2.1f * flatFactor;
        }

        /// <summary>
        /// Subtle ski flutter (deg/s yaw oscillation) at very high speed on flat bases.
        /// Setting an edge settles the skis at once; ice amplifies the chatter slightly.
        /// </summary>
        public static float SpeedWobble(float speed, float edge, float time, float ice = 0f)
        {
            float high = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(20f, 34f, speed));
            if (high <= 0f) return 0f;
            float flat = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.08f, 0.35f, Mathf.Abs(edge)));
            if (flat <= 0f) return 0f;
            float wave = Mathf.Sin(time * 13.7f) * 0.65f + Mathf.Sin(time * 21.3f + 1.1f) * 0.35f;
            return wave * high * flat * (1f + 0.35f * Mathf.Clamp01(ice)) * 4.5f;
        }

        /// <summary>Reference waist width (m) for standard all-mountain skis.</summary>
        public const float DefaultSkiWidth = 0.096f;

        /// <summary>Floatability multiplier from ski/board waist width (1 at standard ski width, higher for fat skis/boards).</summary>
        public static float WidthFloat(float skiWidth) =>
            Mathf.Clamp(Mathf.Pow(Mathf.Max(0.04f, skiWidth) / DefaultSkiWidth, 0.34f), 0.78f, 1.42f);

        /// <summary>How well the skis are planing on top of deep powder, 0 (sunk) .. 1 (floating).</summary>
        public static float PowderFloat(float speed, float powder) =>
            PowderFloat(speed, powder, DefaultSkiWidth);

        /// <summary>How well skis or a board of a given width are planing in deep powder, 0 (sunk) .. 1 (floating).</summary>
        public static float PowderFloat(float speed, float powder, float skiWidth)
        {
            float effectiveSpeed = Mathf.Max(0f, speed) * WidthFloat(skiWidth);
            return Mathf.Clamp01(powder) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4f, 17.5f, effectiveSpeed));
        }

        /// <summary>Powder friction multiplier: boggy when slow, eased once the skis rise onto plane.</summary>
        public static float PowderDragScale(float speed, float powder) =>
            PowderDragScale(speed, powder, DefaultSkiWidth);

        /// <summary>Powder friction multiplier accounting for ski/board width.</summary>
        public static float PowderDragScale(float speed, float powder, float skiWidth)
        {
            float p = Mathf.Clamp01(powder);
            return 1f + p * Mathf.Lerp(1.05f, 0.32f, PowderFloat(speed, p, skiWidth));
        }

        /// <summary>Multiplier on powder plough resistance: planing speed sheds some of the snow pushback.</summary>
        public static float PowderPloughScale(float speed, float powder) =>
            PowderPloughScale(speed, powder, DefaultSkiWidth);

        /// <summary>Multiplier on powder plough resistance accounting for ski/board width.</summary>
        public static float PowderPloughScale(float speed, float powder, float skiWidth) =>
            1f - 0.45f * PowderFloat(speed, powder, skiWidth);

        /// <summary>Normalized turn compression pressure (0..1) from centripetal load and edge engagement.</summary>
        public static float PowderTurnPressure(float speed, float yawRateDeg, float edge)
        {
            float gLoad = Mathf.Abs(speed * yawRateDeg * Mathf.Deg2Rad) / 9.81f;
            return Mathf.Clamp01(gLoad * 0.65f + Mathf.Abs(edge) * 0.35f);
        }

        /// <summary>
        /// Target sink depth (m) below the snow surface in deep powder. Zero on groomed snow;
        /// knee-to-thigh deep when stopped or slow, rising onto shin/boot plane at speed, and
        /// pushed deeper by turns and braking.
        /// </summary>
        public static float PowderTargetSink(float packDepth, float speed, float skiWidth,
                                             float turnPressure, float braking, float floatScale = 1f)
        {
            if (packDepth <= 1e-4f) return 0f;
            float wFloat = WidthFloat(skiWidth) * Mathf.Clamp(floatScale, 0.5f, 2f);
            float staticFactor = Mathf.Clamp(1f / Mathf.Pow(wFloat, 0.42f), 0.72f, 1.15f);
            // Planing: full depth below ~4 m/s, ~35 % at 12 m/s, ~20 % at 20 m/s, a small floor beyond (never 0).
            float eff = Mathf.Max(0f, speed) * wFloat;
            float plane = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3.5f, 18.5f, eff));
            float share = eff <= 12f
                ? Mathf.Lerp(1f, 0.35f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4f, 12f, eff)))
                : Mathf.Lerp(0.35f, 0.20f, Mathf.InverseLerp(12f, 20f, eff));
            if (eff > 20f) share = Mathf.Lerp(0.20f, 0.17f, Mathf.InverseLerp(20f, 30f, eff));
            float baseShare = staticFactor * share;
            float push = (Mathf.Clamp01(turnPressure) * 0.26f + Mathf.Clamp01(braking) * 0.22f) * (1f - 0.25f * plane);
            float maxDepth = Mathf.Min(0.78f, packDepth * 1.18f);
            return Mathf.Clamp(packDepth * (baseShare + push), 0f, maxDepth);
        }

        /// <summary>
        /// Extra deceleration (m/s^2) from pushing legs and skis through deep snowpack.
        /// Heavy when sunk deep and slow (requiring a fall-line); lightens as skis plane up.
        /// </summary>
        public static float PowderSinkDecel(float speed, float sinkDepth, float powder)
        {
            float p = Mathf.Clamp01(powder);
            if (p <= 0f || sinkDepth <= 0.01f) return 0f;
            float sinkNorm = Mathf.Clamp01(sinkDepth / 0.55f);
            float absSpeed = Mathf.Abs(speed);
            float lowSpeedBog = Mathf.Lerp(0.6f, 0.30f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3f, 15f, absSpeed)));
            return p * sinkNorm * (lowSpeedBog + 0.045f * absSpeed);
        }

        /// <summary>Poling and skating efficiency (0.35..1) when sunk in deep snow; 1 on groomed pistes.</summary>
        public static float PowderPushScale(float sinkDepth, float powder) =>
            1f - 0.65f * Mathf.Clamp01(powder) * Mathf.Clamp01(sinkDepth / 0.50f);

        /// <summary>Slow forward pace (m/s) a skier can still pole and shuffle to on flat deep powder, breaking trail.</summary>
        public static float PowderShuffleSpeed(float sinkDepth) =>
            Mathf.Lerp(1.7f, 1.1f, Mathf.Clamp01(sinkDepth / 0.55f));

        /// <summary>Boot sink depth (m) while walking through deep powder.</summary>
        public static float PowderWalkSink(float packDepth, float speed) =>
            packDepth <= 1e-4f ? 0f : packDepth * Mathf.Lerp(0.54f, 0.42f, Mathf.InverseLerp(0.5f, 4.5f, Mathf.Max(0f, speed)));

        /// <summary>How deeply a fallen body settles into deep powder snow (m, 0 on groomed snow).</summary>
        public static float CrashBuryDepth(float powder, float speed)
        {
            float p = Mathf.Clamp01(powder);
            if (p <= 0.01f) return 0f;
            return p * Mathf.Lerp(0.18f, 0.28f, Mathf.InverseLerp(2f, 16f, Mathf.Max(0f, speed)));
        }

        /// <summary>
        /// Jump speed with timed takeoff pop: springing off a rising lip or out of loaded leg
        /// compression / crouch adds crisp lift; a flat upright hop keeps base jump speed.
        /// </summary>
        public static float JumpPopSpeed(SkiSettings s, float upwardSpeed, float legCompression, float tuck)
        {
            if (s.jumpSpeed <= 0f) return 0f;
            float lip = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 5.5f, upwardSpeed));
            float preload = Mathf.Max(Mathf.InverseLerp(0.02f, 0.16f, legCompression),
                                      Mathf.Clamp01(tuck) * 0.65f);
            float boost = 1f + lip * 0.26f + preload * 0.12f;
            return s.jumpSpeed * Mathf.Min(boost, 1.35f);
        }

        /// <summary>
        /// Speed scrubbed along the snow on landing (m/s). Aligned touchdowns on a steep hill
        /// keep their speed; hard flat hits and crooked angles dig in and cost momentum, with
        /// soft powder cushioning part of the vertical drop.
        /// </summary>
        public static float LandingSpeedLoss(SkiSettings s, float impact, float misalignment, float speed, float softSnow = 0f)
        {
            float cushion = 1f - 0.25f * Mathf.Clamp01(softSnow);
            float dropLoss = Mathf.Clamp(impact - 1.5f, 0f, 12f) * 0.14f * cushion;
            float badAngle = Mathf.InverseLerp(12f, Mathf.Max(20f, s.crashAngle), Mathf.Abs(misalignment));
            float angleLoss = Mathf.Max(0f, speed) * badAngle * badAngle * 0.28f;
            return Mathf.Min(Mathf.Max(0f, speed), dropLoss + angleLoss);
        }

        /// <summary>Effective impact load driving leg compression and body shock on landing.</summary>
        public static float LandingImpactLoad(float impact, float misalignment, float speed)
        {
            float badAngle = Mathf.InverseLerp(12f, 55f, Mathf.Abs(misalignment));
            float fast = Mathf.InverseLerp(4f, 20f, speed);
            return Mathf.Clamp(Mathf.Max(0f, impact) + badAngle * fast * 4.5f, 0f, 12f);
        }

        /// <summary>
        /// Turn rate on the snow. A carving ski can only turn as tightly as its edges can
        /// hold, so the faster you go the wider the arc. Braking breaks the skis loose and
        /// allows the full (skidding) turn rate.
        /// </summary>
        public static float GroundTurnRate(SkiSettings s, float speed, bool skidding)
        {
            float free = TurnRate(s, speed);
            // A stopped sled cannot spin in place.
            if (s.jumpSpeed <= 0f)
            {
                // At speed its runners hold no tighter an arc than they can.
                if (!skidding && speed >= 1.5f) return Mathf.Min(free, s.carveAccel / speed * Mathf.Rad2Deg);
                return free * Mathf.InverseLerp(0.2f, 1.5f, speed);
            }
            if (skidding) return free * Mathf.Lerp(0.35f, 1f, Mathf.InverseLerp(0.1f, 1.8f, speed));
            if (speed < 1.8f) return Mathf.Lerp(32f, free, Mathf.InverseLerp(0.1f, 1.8f, speed));
            return Mathf.Min(free, s.carveAccel / speed * Mathf.Rad2Deg);
        }

        /// <summary>How far the body leans into a turn, in degrees (positive = to the right).</summary>
        public static float LeanAngle(float speed, float yawRateDeg, float maxLean) =>
            Mathf.Clamp(Mathf.Atan(speed * yawRateDeg * Mathf.Deg2Rad / 9.81f) * Mathf.Rad2Deg, -maxLean, maxLean);

        /// <summary>
        /// Angle between where the skis point and where the rider is travelling, 0..90.
        /// Landing backwards counts as aligned.
        /// </summary>
        public static float Misalignment(Vector3 skiForward, Vector3 velocity)
        {
            var a = Vector3.ProjectOnPlane(skiForward, Vector3.up);
            var b = Vector3.ProjectOnPlane(velocity, Vector3.up);
            if (a.sqrMagnitude < 1e-4f || b.sqrMagnitude < 1e-4f) return 0f;
            float angle = Vector3.Angle(a, b);
            return Mathf.Min(angle, 180f - angle);
        }

        public const float HopSpinRate = 70f;       // deg/s you can turn the skis on a little unplanned hop
        public const float HopAirTime = 0.8f;       // s: shorter than this, an unplanned lift-off is only a hop

        /// <summary>
        /// How fast the body can spin in the air. A real jump can be wound up; skimming off a
        /// bump with a key held for turning must not swing the skis sideways.
        /// </summary>
        public static float AirTurnRate(SkiSettings s, bool jumped) => jumped ? s.airSpinRate : HopSpinRate;

        /// <summary>Coming down from a bump you never meant to jump forgives far more than a jump does.</summary>
        public static bool IsCrashLanding(SkiSettings s, float misalignment, float speed, float impact, bool jumped, float airTime)
        {
            if (jumped || airTime >= HopAirTime) return IsCrashLanding(s, misalignment, speed, impact);
            return impact > s.crashImpact || (speed > 6f && misalignment > Mathf.Max(s.crashAngle, 75f));
        }

        public static bool IsCrashLanding(SkiSettings s, float misalignment, float speed, float impact) =>
            impact > s.crashImpact || (speed > 6f && misalignment > s.crashAngle);

        // ---- Section G: Physical aerodynamics, altitude density, sidecut carving, ice over-edging, wet suction & flat-light bumps ----

        public const float SeaLevelAirDensity = 1.225f;     // kg/m^3 at sea level (fizik.md §2)
        public const float ReferenceAirDensity = 1.0065f;   // kg/m^3 at 2000 m (~1.0 in fizik.md §2 & §8)
        public const float DefaultRiderMass = 80f;          // kg (fizik.md §2)

        /// <summary>Outcome of evaluating ski/board sidecut geometry against snow edge-grip limits.</summary>
        public struct CarveResult
        {
            public float EdgeAngleDeg;      // ski base angle relative to snow, deg
            public float CarveRadius;       // geometric sidecut carve radius R_turn = R_sc * cos(edgeAngle), m
            public float DemandLatAccel;    // centripetal acceleration demanded by the arc, m/s^2
            public float MaxGripAccel;      // peak lateral grip k_snow * normalAccel before breakaway, m/s^2
            public float SkidFactor;        // 0 clean locked carve .. 1 washed-out over-edged skid
            public float LateralGrip;       // effective lateral bite passed to ApplyEdgeGrip, m/s^2
            public float YawRateDeg;        // resulting ski yaw rate magnitude (deg/s)
        }

        /// <summary>
        /// Standard ISA tropospheric air density rho (kg/m^3) at a given real-world altitude in metres.
        /// Sea level = 1.225 kg/m^3, 2000 m = 1.007 kg/m^3 (~1.0 in fizik.md), 3000 m = 0.909 kg/m^3.
        /// </summary>
        public static float AirDensity(float altitudeMetres)
        {
            float h = Mathf.Clamp(altitudeMetres, 0f, 9000f);
            return SeaLevelAirDensity * Mathf.Pow(1f - 2.25577e-5f * h, 4.25588f);
        }

        /// <summary>
        /// Aerodynamic drag area multiplier from clothing looseness (fizik.md §2: baggy +10..20%).
        /// Regular fit = 1.00, tight = 0.96, baggy = 1.12, oversized = 1.20 (+0.04 with backpack).
        /// </summary>
        public static float ClothingDragMultiplier(ClothingFit jacketFit, ClothingFit pantsFit, bool backpack = false)
        {
            float j = FitDragScale(jacketFit);
            float p = FitDragScale(pantsFit);
            return j * 0.6f + p * 0.4f + (backpack ? 0.04f : 0f);
        }

        static float FitDragScale(ClothingFit fit) => fit switch
        {
            ClothingFit.Tight => 0.96f,
            ClothingFit.Regular => 1.00f,
            ClothingFit.Baggy => 1.12f,
            _ => 1.20f
        };

        /// <summary>
        /// Effective aerodynamic drag area CdA (m^2) by rider stance (fizik.md §2 & §8):
        /// upright (0.65) -> athletic mid crouch (0.53) -> full egg tuck (0.24),
        /// or airborne arms-out (0.80) compacting on tuck/grab, scaled by clothing fit.
        /// </summary>
        public static float StanceCdA(SkiSettings s, float tuck, float athleticCrouch, float braking = 0f,
                                      bool airborne = false, bool grabbing = false, float clothingScale = 1f)
        {
            tuck = Mathf.Clamp01(tuck);
            athleticCrouch = Mathf.Clamp01(athleticCrouch);
            braking = Mathf.Clamp01(braking);
            float fit = Mathf.Clamp(clothingScale, 0.85f, 1.35f);

            float baseCda;
            if (airborne)
            {
                float compact = Mathf.Clamp01(tuck * 0.7f + (grabbing ? 0.55f : 0f));
                baseCda = Mathf.Lerp(s.cdaAir, Mathf.Lerp(s.cdaMid, s.cdaTuck, 0.45f), compact);
            }
            else
            {
                float stanceMid = Mathf.Lerp(s.cdaUpright, s.cdaMid, athleticCrouch * (1f - braking * 0.85f));
                baseCda = Mathf.Lerp(stanceMid, s.cdaTuck, tuck);
            }
            return baseCda * fit;
        }

        /// <summary>True SI aerodynamic deceleration factor 0.5 * rho * CdA / m (1/m).</summary>
        public static float PhysicalDragCoeff(float cda, float airDensity, float massKg = DefaultRiderMass) =>
            0.5f * Mathf.Max(0.1f, airDensity) * Mathf.Max(0.05f, cda) / Mathf.Max(20f, massKg);

        /// <summary>Map-scaled aerodynamic deceleration factor (1/m) preserving all physical CdA and rho ratios.</summary>
        public static float EffectiveDragCoeff(SkiSettings s, float cda, float airDensity) =>
            PhysicalDragCoeff(cda, airDensity, s.riderMass) * Mathf.Max(0.5f, s.aeroDragScale);

        /// <summary>
        /// Applies wind-relative aerodynamic drag along the snow plane (x = right, y = forward).
        /// Relative airflow v_rel = v_ground - v_wind: headwind increases drag quadratically,
        /// tailwind eases drag (or pushes gently if wind outpaces the rider), and crosswind adds
        /// lateral push plus induced drag. Never overshoots the wind velocity.
        /// </summary>
        public static Vector2 ApplyAeroDrag(Vector2 localVel, Vector2 localWind, float dragCoeff,
                                            float windPushDragCoeff, float dt)
        {
            if (dt <= 0f || dragCoeff <= 0f) return localVel;
            var rel = localVel - localWind;
            float relSpeed = rel.magnitude;
            if (relSpeed <= 1e-5f) return localVel;

            float forwardRel = rel.y;
            bool tailwindPush = forwardRel * localVel.y < 0f
                                || (Mathf.Abs(localVel.y) < 0.1f && Mathf.Abs(localWind.y) > 0.1f);
            float ky = tailwindPush ? Mathf.Max(0f, windPushDragCoeff) : dragCoeff;
            float kx = Mathf.Max(0f, windPushDragCoeff);

            float nextY = localVel.y - ky * relSpeed * forwardRel * dt;
            if ((localVel.y - localWind.y) * (nextY - localWind.y) < 0f) nextY = localWind.y;
            float nextX = localVel.x - kx * relSpeed * rel.x * dt;
            if ((localVel.x - localWind.x) * (nextX - localWind.x) < 0f) nextX = localWind.x;
            return new Vector2(nextX, nextY);
        }

        /// <summary>Geometric sidecut radius R_sc ≈ L_c^2 / (8 * d) from ski widths and effective edge length (fizik.md §3).</summary>
        public static float SidecutRadiusFromGeometry(float tipWidthM, float waistWidthM, float tailWidthM, float effectiveEdgeM)
        {
            float d = 0.5f * (tipWidthM + tailWidthM) - waistWidthM;
            if (d <= 1e-4f || effectiveEdgeM <= 0.1f) return 100f;
            return (effectiveEdgeM * effectiveEdgeM) / (8f * d);
        }

        /// <summary>
        /// Pure-carve turn radius R_turn = R_sc * cos(edgeAngle) (fizik.md §3).
        /// Steeper edge angles flex the ski's sidecut into a tighter arc.
        /// </summary>
        public static float CarveRadius(float sidecutRadius, float edgeAngleDeg)
        {
            float rad = Mathf.Clamp(Mathf.Abs(edgeAngleDeg), 0f, 82f) * Mathf.Deg2Rad;
            return Mathf.Max(1.5f, Mathf.Max(2f, sidecutRadius) * Mathf.Cos(rad));
        }

        /// <summary>
        /// Evaluates sidecut carve radius, lateral acceleration demand, and snow edge-grip breakaway (fizik.md §3 & §8).
        /// On corduroy within grip limits the skis rail cleanly on their sidecut arc; when over-edged at speed
        /// (especially on hard ice where k_snow ≈ 0.55 and mu_skid ≈ 0.20), the edge washes out into a skid.
        /// </summary>
        public static CarveResult EvaluateCarve(SkiSettings s, float speed, float absEdge, float normalAccel,
                                                in SnowConditions.Feel snow, float loadScale = 1f,
                                                float hardpackLock = 1f, float powderBite = 1f,
                                                bool braking = false, bool isSled = false)
        {
            absEdge = Mathf.Clamp01(absEdge);
            float absSpeed = Mathf.Max(0f, speed);
            float nAccel = Mathf.Max(1f, normalAccel);
            float edgeAngleDeg = absEdge * s.carveEdgeAngle;

            // Soft wet snow and deep powder yield under the edge, widening the effective carve radius (fizik.md §3).
            float effSidecut = s.sidecutRadius * (1f + 0.22f * snow.Slush + 0.18f * snow.Powder);
            float pureRadius = CarveRadius(effSidecut, edgeAngleDeg);
            float engage = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.48f, absEdge));
            float effRadius = engage > 1e-4f ? pureRadius / engage : 1e5f;
            float demandLat = engage > 1e-4f ? (absSpeed * absSpeed) / effRadius : 0f;

            // Maximum lateral grip F_grip_max / m = k_snow * N (fizik.md §3 & §8: groomed 1.2, ice 0.55, powder 0.7).
            float kSnow = SnowConditions.GripGroomed * Mathf.Clamp(snow.Grip, 0.25f, 1.25f);
            // Past what a fully leaning rider can hold (about 4 g on good snow) the skis do not let go:
            // the arc just opens up. Only on ice does a too-tight line break into a skid.
            float holdable = kSnow * nAccel * 4f * Mathf.Clamp(loadScale, 0.55f, 1.55f) * 0.95f;
            if (snow.Ice < 0.25f && demandLat > holdable && absSpeed > 0.5f)
            {
                demandLat = holdable;
                effRadius = absSpeed * absSpeed / holdable;
            }
            // A carving rider leans into the turn, so the edge is loaded by gravity AND the turn:
            // N = sqrt(g_n^2 + a_lat^2) (up to ~4 g, what racers pull). Using the slope normal
            // alone capped grip near 1.2 g, so any real carve above ~12 m/s washed into a skid and
            // bled speed even on corduroy. kSnow < 1 (ice) still loses the edge at any lean.
            float leanLoad = Mathf.Min(4f, Mathf.Sqrt(1f + (demandLat / nAccel) * (demandLat / nAccel)));
            float maxGrip = kSnow * nAccel * leanLoad * Mathf.Clamp(loadScale, 0.55f, 1.55f);

            // On hard ice, steep over-edging (>30 deg) chatters on a narrow steel strip and breaks free sooner.
            float iceOverEdge = snow.Ice * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(28f, 56f, edgeAngleDeg));
            float gripThreshold = maxGrip * (1f - 0.30f * iceOverEdge);

            float skid = 0f;
            if (!braking && !isSled && absSpeed > 3f && absEdge > 0.05f)
            {
                float ratio = demandLat / Mathf.Max(0.5f, gripThreshold);
                float breakStart = Mathf.Lerp(1.05f, 0.88f, snow.Ice);
                float breakEnd = Mathf.Lerp(1.85f, 1.30f, snow.Ice);
                skid = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(breakStart, breakEnd, ratio));
                if (snow.Ice > 0.25f)
                    skid = Mathf.Max(skid, iceOverEdge * Mathf.InverseLerp(5f, 12f, absSpeed) * 0.78f);
            }

            // Clean carve grip vs kinetic skid limit mu_skid * N (fizik.md §3 & §8: groomed 0.45, ice 0.20).
            float carveBite = (braking ? s.brakeGrip : s.edgeGrip * EdgeBite(absEdge) * hardpackLock * loadScale * powderBite) * snow.Grip;
            float muSkid = Mathf.Lerp(SnowConditions.SkidFriction(snow.Type), 0.20f, snow.Ice);
            float skidBite = muSkid * nAccel * Mathf.Clamp(loadScale, 0.55f, 1.55f);
            float lateralGrip = braking ? carveBite : Mathf.Lerp(carveBite, skidBite, skid);

            float freeYaw = TurnRate(s, absSpeed);
            float yawRateDeg;
            if (braking || isSled)
            {
                yawRateDeg = absEdge * GroundTurnRate(s, absSpeed, braking)
                             * Mathf.Lerp(1f, snow.Grip, Mathf.InverseLerp(3.5f, 14f, absSpeed));
            }
            else
            {
                float slowYaw = absEdge * GroundTurnRate(s, absSpeed, false);
                float geomYaw = (absSpeed / effRadius) * Mathf.Rad2Deg;
                float heldYaw = (maxGrip / Mathf.Max(absSpeed, 1f)) * Mathf.Rad2Deg;
                float cleanYaw = Mathf.Min(freeYaw, Mathf.Min(geomYaw, heldYaw));
                // While washing out, skis yaw slightly ahead of the low-grip trajectory, opening a real slip angle.
                float skidYaw = Mathf.Min(freeYaw, Mathf.Lerp(heldYaw, (maxGrip * 1.15f / Mathf.Max(absSpeed, 1f)) * Mathf.Rad2Deg, 0.6f)
                                          * Mathf.Lerp(1f, 0.76f, snow.Ice));
                float carveYaw = Mathf.Lerp(cleanYaw, skidYaw, skid);
                float carveBlend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.5f, 5.5f, absSpeed));
                yawRateDeg = Mathf.Lerp(slowYaw, carveYaw, carveBlend);
            }

            return new CarveResult
            {
                EdgeAngleDeg = edgeAngleDeg,
                CarveRadius = pureRadius,
                DemandLatAccel = demandLat,
                MaxGripAccel = maxGrip,
                SkidFactor = skid,
                LateralGrip = lateralGrip,
                YawRateDeg = yawRateDeg
            };
        }

        /// <summary>
        /// Speed- and temperature-calibrated sliding friction mu(v, T) (fizik.md §1 & §8):
        /// stickier below 5 m/s (+0.012 per m/s), fast on cold dry snow (-2..-12 C),
        /// sandy on extreme cold (-18 C), and slow/sticky on wet snow (> 0 C).
        /// </summary>
        public static float KineticSnowFriction(float muBase, float speed, float airTempC, float slush = 0f)
        {
            float baseWithSpeed = SnowConditions.KineticFriction(muBase, speed);
            float tempScale = Mathf.Lerp(SnowConditions.TemperatureFrictionMultiplier(airTempC), 1f, Mathf.Clamp01(slush) * 0.8f);
            return Mathf.Clamp(baseWithSpeed * tempScale, 0.018f, 0.22f);
        }

        /// <summary>
        /// Capillary suction deceleration (m/s^2) on wet spring/afternoon slush (fizik.md §1).
        /// Flat bases experience maximum suction; tipping onto an edge reduces base contact area
        /// and cuts through wet snow more cleanly. Zero on cold dry snow.
        /// </summary>
        public static float WetSnowSuctionDecel(float speed, float slush, float absEdge)
        {
            float w = Mathf.Clamp01(slush);
            float absSpeed = Mathf.Abs(speed);
            if (w <= 0.01f || absSpeed <= 0.05f) return 0f;
            float contactArea = Mathf.Lerp(1f, 0.65f, Mathf.Clamp01(absEdge));
            float speedTerm = 0.22f + 0.028f * Mathf.Min(absSpeed, 22f);
            return w * w * contactArea * speedTerm;
        }

        /// <summary>
        /// Effective flat-light blindness [0..1]: overcast/snow/fog flattens terrain shadows;
        /// contrast-enhancing amber/rose goggle lenses recover part of the bump readability.
        /// </summary>
        public static float EffectiveFlatLight(float flatLight, bool contrastLens) =>
            Mathf.Clamp01(flatLight) * (contrastLens ? 0.65f : 1f);

        /// <summary>
        /// Surprise bump shock [0..1] when hitting unseen terrain rollers/compressions in flat light.
        /// Returns 0 in clear sun (bumps anticipated cleanly); in shadowless flat light at speed,
        /// abrupt slope or load spikes catch the rider stiff-legged, briefly reducing edge grip,
        /// scrubbing speed, and adding subtle yaw deflection.
        /// </summary>
        public static float FlatLightBumpShock(float effectiveFlatLight, float normalRateDegPerSec,
                                               float loadDeviation, float speed,
                                               out float gripPenalty, out float speedScrub, out float yawJitterDeg)
        {
            float flat = Mathf.Clamp01(effectiveFlatLight);
            float fast = Mathf.InverseLerp(4.5f, 16f, Mathf.Abs(speed));
            float bump = Mathf.Max(Mathf.InverseLerp(22f, 95f, Mathf.Abs(normalRateDegPerSec)),
                                   Mathf.InverseLerp(0.18f, 0.65f, Mathf.Abs(loadDeviation)));
            float shock = Mathf.Clamp01(flat * fast * bump);
            gripPenalty = shock * 0.28f;
            speedScrub = shock * (0.35f + 0.04f * Mathf.Min(Mathf.Abs(speed), 24f));
            yawJitterDeg = shock * 7.5f;
            return shock;
        }
    }

    /// <summary>
    /// Spring-damped powder sink depth (m below the snow surface). Compresses smoothly into deep
    /// snow on turns and landings, floats upward with a natural bounce rhythm between turns, and
    /// returns cleanly to 0 on groomed pistes or in the air. Pure maths, sub-stepped for stability.
    /// </summary>
    public struct PowderSink
    {
        public const float MaxSink = 0.78f;
        const float PowderStiffness = 28f, PowderDamping = 6.6f;
        const float ExitStiffness = 46f, ExitDamping = 14f;
        const float AirRiseRate = 3.2f;

        public float Depth;         // m below snow surface (>= 0)
        public float Velocity;      // m/s (+ sinking deeper, - floating upward)

        public void Step(float target, float maxDepth, bool grounded, float dt)
        {
            if (dt <= 0f) return;
            // A single NaN (bad snow sample, a zero-length step upstream) would otherwise stick forever,
            // because every clamp below passes NaN through.
            if (float.IsNaN(Depth) || float.IsNaN(Velocity) || float.IsInfinity(Depth) || float.IsInfinity(Velocity)) Reset();
            if (float.IsNaN(target) || float.IsNaN(maxDepth)) target = 0f;
            if (!grounded)
            {
                Depth = Mathf.MoveTowards(Depth, 0f, AirRiseRate * dt);
                Velocity = 0f;
                return;
            }
            float limit = Mathf.Clamp(maxDepth, 0f, MaxSink);
            target = Mathf.Clamp(target, 0f, limit);
            if (target <= 1e-4f && Depth <= 0.002f && Mathf.Abs(Velocity) < 0.02f)
            {
                Depth = Velocity = 0f;
                return;
            }
            bool exiting = target <= 1e-4f;
            float stiffness = exiting ? ExitStiffness : PowderStiffness;
            float damping = exiting ? ExitDamping : PowderDamping;
            for (float left = Mathf.Min(dt, 0.1f); left > 0f; left -= 0.008f)
            {
                float h = Mathf.Min(left, 0.008f);
                Velocity += ((target - Depth) * stiffness - Velocity * damping) * h;
                Depth += Velocity * h;
                if (Depth < 0f) { Depth = 0f; if (Velocity < 0f) Velocity = 0f; }
                else if (Depth > limit) { Depth = limit; if (Velocity > 0f) Velocity = 0f; }
            }
        }

        /// <summary>Landing in powder drives the skis deeper into the cushion before floating back up.</summary>
        public void Hit(float impact, float powder) =>
            Velocity += Mathf.Clamp(impact, 0f, 12f) * 0.2f * Mathf.Clamp01(powder);

        /// <summary>Unweighting out of a loaded powder turn creates an upward float impulse.</summary>
        public void Rebound(float strength) =>
            Velocity -= Mathf.Clamp(strength, 0f, 1.5f) * 1.05f;

        public void Reset() => Depth = Velocity = 0f;
    }
}
