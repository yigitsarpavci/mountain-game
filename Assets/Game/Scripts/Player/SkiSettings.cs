using System;
using UnityEngine;

namespace Mountain
{
    /// <summary>Tuning values for how skiing feels. Editable in the Inspector.</summary>
    [Serializable]
    public class SkiSettings
    {
        public float snowFriction = 0.056f;     // sliding friction coefficient
        public float dragUpright = 0.0112f;     // air drag, 1/m
        public float dragTuck = 0.0062f;        // air drag while tucking, 1/m
        public float edgeGrip = 16f;            // max sideways speed removed per second, m/s^2
        public float brakeGrip = 22f;
        public float carveRetention = 0.85f;    // share of gripped energy kept as forward speed (0..1)
        public float brakeDecel = 6f;           // m/s^2
        public float pushAccel = 4f;            // poling at low speed, m/s^2
        public float pushMaxSpeed = 6f;
        public float turnRateSlow = 98f;       // deg/s
        public float turnRateFast = 52f;
        public float fastSpeed = 25f;
        public float airSpinRate = 300f;
        public float flipRate = 360f;
        public float flipTolerance = 60f;       // how far from upright a flip may land, deg
        public float edgeEngageRate = 2.4f;     // how fast the skis tip onto their edges, 1/s
        public float edgeReleaseRate = 5f;
        public float carveSlip = 1f;            // sideways speed up to which a turn is a clean carve, m/s
        public float skidSlip = 5f;             // sideways speed at which it is a full skid
        public float skidRetention = 0.3f;
        public float tuckRate = 3f;             // how fast the rider crouches, 1/s
        public float tuckTurnPenalty = 0.35f;   // turning lost while fully tucked (0..1)
        public float maxLean = 52f;
        public float carveAccel = 10.5f;        // sideways acceleration a clean carve holds, m/s^2 (below edgeGrip)
        public float carveEdgeAngle = 62f;      // steepest ski edge angle, deg
        public float jumpSpeed = 3.4f;
        public float crashAngle = 55f;          // ski vs. travel direction on landing, deg
        public float crashImpact = 12.5f;       // speed into the ground on landing, m/s
        public float crashObstacleSpeed = 8f;
        public float skiWidth = 0.096f;         // waist width in metres (wider skis/boards float higher in powder)
        public float powderFloat = 1f;          // multiplier on planing floatability in deep powder

        // How much faster (>1) or slower this ski ends up than the all-mountain one, on hard groomed snow and in deep powder.
        public float hardPace = 1f, softPace = 1f;

        /// <summary>What the snow takes is scaled by this: top speed goes with the square root of it.</summary>
        public float Resistance(float powder)
        {
            float pace = Mathf.Lerp(hardPace, softPace, Mathf.Clamp01(powder));
            return 1f / Mathf.Max(0.25f, pace * pace);
        }

        public SkiSettings Copy() => (SkiSettings)MemberwiseClone();

        // Physical aerodynamics & carving geometry (devir/ajan/duet/research/fizik.md §2, §3, §8).
        public float riderMass = 80f;           // kg, reference rider + equipment mass
        public float cdaTuck = 0.24f;           // m^2, full egg tuck (0.23-0.24 measured)
        public float cdaMid = 0.53f;            // m^2, athletic knees-bent carving stance (0.51-0.55 measured)
        public float cdaUpright = 0.65f;        // m^2, tall upright / air-braking stance (0.63-0.66 measured)
        public float cdaAir = 0.80f;            // m^2, airborne arms-out posture (0.70-0.90)
        public float aeroDragScale = 2.65f;     // scales physical 0.5*rho*CdA/m to map-scale speeds while preserving ratios
        public float sidecutRadius = 16f;       // m, R_sc (16 m piste ski, 8 m snowboard, 26 m sled)

        /// <summary>A wooden sledge: sits low, slides straight, steers lazily and cannot jump by itself.</summary>
        public static SkiSettings Sled() => new()
        {
            snowFriction = 0.06f, dragUpright = 0.0125f, dragTuck = 0.0095f, edgeGrip = 8f, brakeGrip = 10f,
            carveAccel = 5.5f, carveRetention = 0.7f, turnRateSlow = 62f, turnRateFast = 34f, pushAccel = 2.2f,
            pushMaxSpeed = 1.8f, brakeDecel = 2.4f, maxLean = 16f, jumpSpeed = 0f, edgeEngageRate = 2.2f,
            airSpinRate = 45f, flipRate = 0f,
            crashAngle = 80f, crashImpact = 9f, crashObstacleSpeed = 7f,
            skiWidth = 0.14f, powderFloat = 0.9f,
            cdaTuck = 0.30f, cdaMid = 0.36f, cdaUpright = 0.42f, cdaAir = 0.50f,
            sidecutRadius = 26f
        };

        /// <summary>A snowboard: slower to push, a touch less grip, quicker to spin.</summary>
        public static SkiSettings Snowboard() => new()
        {
            snowFriction = 0.058f, dragUpright = 0.0115f, dragTuck = 0.0072f,
            edgeGrip = 15f, brakeGrip = 20f, carveAccel = 10f,
            pushAccel = 2.8f, pushMaxSpeed = 4.5f, turnRateSlow = 90f, turnRateFast = 50f,
            edgeEngageRate = 2.1f, airSpinRate = 320f, flipRate = 320f,
            skiWidth = 0.25f, powderFloat = 1.05f,
            cdaTuck = 0.30f, cdaMid = 0.48f, cdaUpright = 0.56f, cdaAir = 0.78f,
            sidecutRadius = 8f
        };
    }
}
