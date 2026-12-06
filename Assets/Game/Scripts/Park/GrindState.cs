using UnityEngine;

namespace Mountain
{
    /// <summary>Sliding along one rail: how fast, how far, and how the skis are turned on it.</summary>
    public class GrindState
    {
        const float CatchSideways = 0.50f, CatchBelow = 0.34f, CatchAbove = 0.55f, MinimumSpeed = 2f;
        const float Friction = 0.08f;       // ski or board base on steel: sliding friction coefficient

        public readonly LiftPath Path;
        public readonly RailKind Kind;
        public float Along { get; private set; }
        public float Speed { get; private set; }        // negative = sliding back uphill
        public float Distance { get; private set; }
        public float MostSideways { get; private set; }  // 0..90 degrees across the rail

        GrindState(LiftPath path, RailKind kind, float along, float speed)
        {
            Path = path;
            Kind = kind;
            Along = along;
            Speed = speed;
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
            if (flatVel.sqrMagnitude > 0.25f && flatDir.sqrMagnitude > 1e-4f)
            {
                float align = Mathf.Abs(Vector2.Dot(flatVel.normalized, flatDir.normalized));
                if (align < 0.55f) return null;      // must align within ~56 deg in plan view
            }
            // Not at the very end that is about to be left.
            if (speed > 0f ? along > path.Length - 1.2f : along < 1.2f) return null;
            return new GrindState(path, kind, along, speed);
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
        public bool Finished => Along <= 0f || Along >= Path.Length;

        public void Step(Vector3 skiForward, float dt)
        {
            var direction = Path.DirectionAt(Along);
            Speed += Vector3.Dot(Physics.gravity, direction) * dt;
            // Friction grows with how hard the rider presses on the rail: less on a steep one.
            float pressing = Physics.gravity.magnitude * Mathf.Sqrt(Mathf.Max(0f, 1f - direction.y * direction.y));
            Speed = Mathf.MoveTowards(Speed, 0f, Friction * pressing * dt);
            Along = Mathf.Clamp(Along + Speed * dt, 0f, Path.Length);
            Distance += Mathf.Abs(Speed) * dt;
            MostSideways = Mathf.Max(MostSideways, SkiPhysics.Misalignment(skiForward, direction));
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
    }
}
