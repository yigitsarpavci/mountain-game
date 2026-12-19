using UnityEngine;

namespace Mountain
{
    /// <summary>Pressed or lip-style move performed while sliding a rail or box.</summary>
    public enum LipTrickKind : byte { None, NosePress, TailPress, LipSlide }

    /// <summary>
    /// Inverted-pendulum balance simulation for sliding a rail or box. Pure maths, zero allocation.
    /// Offset runs in [-1, 1]; reaching |Offset| >= 1 marks FellOff so the rider bails off that side.
    /// </summary>
    public struct RailBalance
    {
        public float Offset;        // -1..+1 lateral balance error (0 = centered)
        public float Velocity;      // rate of change of Offset, 1/s
        public float Wobble;        // -1..+1 visual sway driving hips and balance arms
        public float Instability;   // 0..1 closeness to tipping off
        public bool FellOff;
        public float FallSide;      // -1 left or +1 right when FellOff triggers

        float clock;

        public void Reset(float initialTilt = 0f)
        {
            Offset = Mathf.Clamp(initialTilt, -0.35f, 0.35f);
            Velocity = 0f;
            Wobble = Offset;
            Instability = Mathf.Abs(Offset);
            FellOff = false;
            FallSide = 0f;
            clock = 0f;
        }

        /// <summary>Adds a balance jolt (e.g. switch-up or hard kink).</summary>
        public void Kick(float impulse) => Velocity += impulse;

        /// <param name="steer">-1..1 steering input (counter-steers to recover, or pushes off if held with the lean).</param>
        /// <param name="press">-1..1 nose/tail press amount (presses make balance trickier on narrow rails).</param>
        /// <param name="stability">0..1 rail forgiveness (1 = wide box, ~0.44 = kinked tube).</param>
        /// <param name="kinkPerturb">Slope curvature deg/m (kinks and rainbow crests nudge balance).</param>
        /// <param name="speed">Current sliding speed along the rail, m/s.</param>
        public void Step(float steer, float press, float stability, float kinkPerturb, float speed, float dt)
        {
            if (FellOff || dt <= 1e-5f) return;
            clock += dt;
            stability = Mathf.Clamp01(stability);
            float difficulty = 1.15f - stability;       // ~0.15 on wide box, ~0.71 on kinked rail
            float pressFactor = 1f + Mathf.Abs(press) * 0.45f;

            // Gentle natural rail wobble + kink/crest perturbation.
            float microWave = Mathf.Sin(clock * 4.7f) * 0.55f + Mathf.Sin(clock * 8.3f + 1.2f) * 0.35f;
            float kinkKick = kinkPerturb > 2.5f
                ? Mathf.Sin(clock * 11f) * Mathf.Clamp01((kinkPerturb - 2.5f) / 10f) * 0.9f * difficulty
                : 0f;

            // On a wide box balance gently self-centers; on a thin tube leaning off-center drifts faster.
            float restore = stability >= 0.85f ? -Offset * 2.4f : Offset * (0.75f * difficulty * pressFactor);
            // Steering pushes the body weight; counter-steering against Offset pulls back toward center.
            float control = steer * Mathf.Lerp(1.65f, 0.95f, stability);
            float damp = -Velocity * Mathf.Lerp(2.4f, 4.5f, stability);

            float accel = restore + control + damp + kinkKick + microWave * 0.16f * difficulty * Mathf.Clamp01(speed / 6f);
            Velocity = Mathf.Clamp(Velocity + accel * dt, -3.5f, 3.5f);
            Offset += Velocity * dt;

            // Visual wobble blends the real lean with subtle active micro-corrections.
            Wobble = Mathf.Clamp(Offset + microWave * (0.12f + 0.14f * difficulty), -1f, 1f);
            Instability = Mathf.Clamp01(Mathf.Abs(Offset));

            if (Mathf.Abs(Offset) >= 1f)
            {
                Offset = Mathf.Sign(Offset);
                FellOff = true;
                FallSide = Mathf.Sign(Offset);
            }
        }
    }

    /// <summary>Sliding along one rail: how fast, how far, balance, switch-ups, lip tricks and how the skis are turned on it.</summary>
    public class GrindState
    {
        const float CatchSideways = 0.50f, CatchBelow = 0.34f, CatchAbove = 0.55f, MinimumSpeed = 2f;
        const float Friction = 0.08f;       // ski or board base on steel: sliding friction coefficient
        const float SwitchCooldown = 0.42f, SwitchAnimDuration = 0.28f;

        public readonly LiftPath Path;
        public readonly RailKind Kind;
        public float Along { get; private set; }
        public float Speed { get; private set; }        // negative = sliding back uphill
        public float Distance { get; private set; }
        public float MostSideways { get; private set; }  // 0..90 degrees across the rail

        // Balance, switch-ups and lip/press tricks.
        RailBalance balance;
        float switchTimer, switchCooldown, lastCrossSign;
        public float Balance => balance.Offset;
        public float Wobble => balance.Wobble;
        public float Instability => balance.Instability;
        public bool FellOff => balance.FellOff;
        public float FallSide => balance.FallSide;
        public int SwitchUps { get; private set; }
        public float SwitchUpAnim => switchTimer > 0f ? 1f - Mathf.Clamp01(switchTimer / SwitchAnimDuration) : 0f;
        public float Press { get; private set; }
        public float PressTime { get; private set; }
        public LipTrickKind LipTrick { get; private set; }

        GrindState(LiftPath path, RailKind kind, float along, float speed, float entryOffset = 0f, bool lipEntry = false)
        {
            Path = path;
            Kind = kind;
            Along = along;
            Speed = speed;
            balance.Reset(entryOffset);
            if (lipEntry) LipTrick = LipTrickKind.LipSlide;
        }

        /// <summary>
        /// Starts a grind if the rider is on top of the rail, or very nearly, while travelling
        /// along it. From the snow it takes a hop: only the low box can be ridden straight on.
        /// </summary>
        public static GrindState TryCatch(LiftPath path, RailKind kind, Vector3 position, Vector3 velocity)
        {
            if ((path.PointAt(path.Length * 0.5f) - position).sqrMagnitude > path.Length * path.Length) return null;
            float along = RailLayout.Nearest(path, position, out float sideways, out float above);
            if (sideways > CatchSideways || above < -CatchBelow || above > CatchAbove) return null;
            if (velocity.y > 2.5f) return null;             // still on the way up
            var dir = path.DirectionAt(along);
            float speed = Vector3.Dot(velocity, dir);
            if (Mathf.Abs(speed) < MinimumSpeed) return null;
            var flatVel = new Vector2(velocity.x, velocity.z);
            var flatDir = new Vector2(dir.x, dir.z);
            float align = 1f;
            if (flatVel.sqrMagnitude > 0.25f && flatDir.sqrMagnitude > 1e-4f)
            {
                align = Mathf.Abs(Vector2.Dot(flatVel.normalized, flatDir.normalized));
                if (align < 0.55f) return null;      // must align within ~56 deg in plan view
            }
            // Not at the very end that is about to be left.
            if (speed > 0f ? along > path.Length - 1.2f : along < 1.2f) return null;
            var right = Vector3.Cross(Vector3.up, dir).normalized;
            float signedSide = Vector3.Dot(position - path.PointAt(along), right);
            float initialOffset = Mathf.Clamp(signedSide / Mathf.Max(0.2f, CatchSideways) * 0.22f, -0.25f, 0.25f);
            bool lipEntry = align < 0.82f || RailLayout.IsLipSection(path, along);
            return new GrindState(path, kind, along, speed, initialOffset, lipEntry);
        }

        /// <summary>Which way across: +1 turns the tips to the right of travel, -1 to the left, 0 straight.</summary>
        public float Across { get; set; }

        /// <summary>The way the rider should be facing, in degrees.</summary>
        public float HeadingFor(float across, float swivel)
        {
            var d = Path.DirectionAt(Along) * (Speed >= 0f ? 1f : -1f);
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg + across * 90f + swivel;
        }

        public Vector3 Position => Path.PointAt(Along);
        public Vector3 Velocity => Path.DirectionAt(Along) * Speed;
        public bool Finished => Along <= 0f || Along >= Path.Length || balance.FellOff;

        /// <summary>Triggers a 180-degree side-to-side switch-up on the rail when steering opposite the current slide.</summary>
        public bool TrySwitchUp(float steer)
        {
            if (switchCooldown > 0f || balance.FellOff || Mathf.Abs(steer) < 0.45f) return false;
            if (Across != 0f)
            {
                if (Mathf.Sign(steer) * Mathf.Sign(Across) >= 0f) return false;
                Across = -Across;
            }
            SwitchUps++;
            switchTimer = SwitchAnimDuration;
            switchCooldown = SwitchCooldown;
            balance.Kick(Mathf.Sign(steer) * 0.35f);
            return true;
        }

        public void Step(Vector3 skiForward, float dt)
        {
            var direction = Path.DirectionAt(Along);
            Speed += Vector3.Dot(Physics.gravity, direction) * dt;
            // Friction grows with how hard the rider presses on the rail: less on a steep one.
            float pressing = Physics.gravity.magnitude * Mathf.Sqrt(Mathf.Max(0f, 1f - direction.y * direction.y));
            Speed = Mathf.MoveTowards(Speed, 0f, Friction * pressing * dt);
            Along = Mathf.Clamp(Along + Speed * dt, 0f, Path.Length);
            Distance += Mathf.Abs(Speed) * dt;
            float misalign = SkiPhysics.Misalignment(skiForward, direction);
            MostSideways = Mathf.Max(MostSideways, misalign);

            if (switchTimer > 0f) switchTimer = Mathf.Max(0f, switchTimer - dt);
            if (switchCooldown > 0f) switchCooldown = Mathf.Max(0f, switchCooldown - dt);

            // Detect organic switch-ups when skis/board rotate cleanly from one side of the rail to the other.
            var right = Vector3.Cross(Vector3.up, direction).normalized;
            float sideDot = Vector3.Dot(skiForward, right);
            if (Mathf.Abs(sideDot) > 0.65f)
            {
                float sign = Mathf.Sign(sideDot);
                if (lastCrossSign != 0f && sign != lastCrossSign && switchCooldown <= 0f)
                {
                    SwitchUps++;
                    switchTimer = SwitchAnimDuration;
                    switchCooldown = SwitchCooldown;
                }
                lastCrossSign = sign;
            }
        }

        /// <summary>Updates rail balance, nose/tail press lip tricks and switch-ups.</summary>
        public void StepBalance(float steer, float press, bool switchUpInput, float dt)
        {
            if (balance.FellOff || dt <= 1e-5f) return;
            if (switchUpInput) TrySwitchUp(steer);
            Press = Mathf.MoveTowards(Press, Mathf.Clamp(press, -1f, 1f), 6f * dt);
            if (Mathf.Abs(Press) > 0.35f)
            {
                PressTime += dt;
                if (PressTime >= 0.25f)
                    LipTrick = Press > 0f ? LipTrickKind.NosePress : LipTrickKind.TailPress;
            }
            float stability = RailLayout.Stability(Kind);
            float kink = RailLayout.CurvatureAt(Path, Along);
            balance.Step(steer, Press, stability, kink, Mathf.Abs(Speed), dt);
        }

        /// <summary>Full rail step combining motion, balance, switch-ups and lip/press tricks.</summary>
        public void Step(Vector3 skiForward, float steer, float press, bool switchUpInput, float dt)
        {
            Step(skiForward, dt);
            StepBalance(steer, press, switchUpInput, dt);
        }

        /// <summary>Longer is worth more, and turned across the rail is worth half as much again.</summary>
        public static TrickResult Score(RailKind kind, float distance, float sideways, bool skis = false)
        {
            if (distance < 2f) return new TrickResult("", 0);
            bool across = sideways > 55f;
            int points = Mathf.RoundToInt(distance * (across ? 30f : 20f) / 10f) * 10;
            string move = !across ? "50-50" : skis ? "slayt" : "boardslide";
            return new TrickResult($"{RailLayout.Name(kind)} {move}", points);
        }

        /// <summary>Extended rail scoring including switch-ups, nose/tail press lip tricks and bail-offs.</summary>
        public static TrickResult Score(RailKind kind, float distance, float sideways, bool skis,
                                        int switchUps, float pressTime, LipTrickKind lipTrick, bool fellOff = false)
        {
            if (fellOff || distance < 2f) return new TrickResult("", 0);
            bool across = sideways > 55f;
            int points = Mathf.RoundToInt(distance * (across ? 30f : 20f) / 10f) * 10;
            string move = lipTrick == LipTrickKind.LipSlide && across
                ? "lipslide"
                : !across ? "50-50" : skis ? "slayt" : "boardslide";
            string label = $"{RailLayout.Name(kind)} {move}";
            if (lipTrick == LipTrickKind.LipSlide && across) points += 60;
            if (pressTime >= 0.35f && (lipTrick == LipTrickKind.NosePress || lipTrick == LipTrickKind.TailPress))
            {
                label += lipTrick == LipTrickKind.NosePress ? " + Nose press" : " + Tail press";
                points += 80 + Mathf.RoundToInt(Mathf.Min(pressTime, 2f) * 5f) * 10;
            }
            if (switchUps > 0)
            {
                label += switchUps == 1 ? " + Switch-up" : $" + {switchUps}x Switch-up";
                points += 120 * switchUps;
            }
            return new TrickResult(label, points);
        }
    }
}
