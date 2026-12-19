using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Climbing an ice wall with two axes, on a rope. Every few metres a screw goes into the ice and the rope
    /// is clipped to it; arms tire, and whoever hangs on too long slips and falls as far as the last screw.
    /// </summary>
    public class IceClimb
    {
        public enum Phase { Climbing, Slipping, RopingDown, ToppingOut }

        public const float Pace = 0.8f, Hurry = 1.3f, Sideways = 0.55f, RopeSpeed = 2.6f;
        public const float ScrewEvery = 3.2f, Reach = 0.45f, Stride = 1.05f, Slack = 0.9f;
        const float TiresIn = 95f, HurryTiresIn = 26f, RestsIn = 7f, TopOutTakes = 1.15f;

        public readonly IceWall Wall;
        public Phase State { get; private set; }
        public float U { get; private set; }            // across the wall, 0..1
        public float Height { get; private set; }       // m above the foot
        public float Grip { get; private set; } = 1f;   // 1 fresh, 0 the arms give out
        public float Cycle { get; private set; }        // strokes, for the limbs: one whole turn per Stride
        public bool FromTop { get; }                    // the rope is fixed above
        public bool Moving { get; private set; }
        /// <summary>Heights of the screws placed so far, and where across each is.</summary>
        public readonly List<Vector2> Screws = new();
        /// <summary>Counts up with each axe blow, for sound and flying ice.</summary>
        public int Blows { get; private set; }

        float speed, falling, top;
        Vector3 from;

        public IceClimb(IceWall wall, float u, bool fromTop)
        {
            Wall = wall;
            U = u;
            FromTop = fromTop;
            Height = fromTop ? wall.Rise(u) - 1.2f : 0.25f;
            State = fromTop ? Phase.RopingDown : Phase.Climbing;
        }

        public float Rise => Wall.Rise(U);

        /// <summary>The height a slip ends at.</summary>
        public float CaughtAt
        {
            get
            {
                if (FromTop) return Mathf.Max(0f, Height - 0.7f);
                float last = 0f;
                foreach (var s in Screws) if (s.y <= Height + 0.5f) last = Mathf.Max(last, s.y);
                return Mathf.Max(0f, last - Slack);
            }
        }

        /// <summary>Goes down the rope, or stops on it and climbs again.</summary>
        public void ToggleRope()
        {
            if (State == Phase.Climbing) State = Phase.RopingDown;
            else if (State == Phase.RopingDown) State = Phase.Climbing;
        }

        /// <summary>One step; false once the climb is over, with the place to stand at.</summary>
        public bool Step(float throttle, float steer, bool hurry, float dt, out Vector3 stand)
        {
            stand = default;
            float before = Cycle;
            switch (State)
            {
                case Phase.ToppingOut:
                    top += dt / TopOutTakes;
                    Cycle += dt * 0.7f;
                    if (top >= 1f) { stand = Wall.Crest(U); return false; }
                    break;

                case Phase.Slipping:
                    falling += 8f * dt;
                    Height -= falling * dt;
                    if (Height <= CaughtTarget)
                    {
                        Height = CaughtTarget;
                        falling = 0f;
                        Grip = Mathf.Max(Grip, 0.35f);
                        State = Phase.Climbing;
                        if (Height < 0.3f) { stand = Foot(); return false; }
                    }
                    break;

                case Phase.RopingDown:
                    Grip = Mathf.Min(1f, Grip + dt / RestsIn);
                    if (throttle > 0.1f) { State = Phase.Climbing; break; }
                    // Pushed off in easy bounds, not lowered like a sack.
                    speed = Mathf.MoveTowards(speed, -RopeSpeed, 3f * dt);
                    Height += speed * dt;
                    Moving = true;
                    if (Height <= 0.2f) { stand = Foot(); return false; }
                    break;

                default:
                    float wanted = throttle * (hurry ? Hurry : Pace);
                    // Between blows the body hangs a moment: up in pulls, not like a lift.
                    float pull = 0.55f + 0.9f * Mathf.Abs(Mathf.Sin(Cycle * Mathf.PI * 2f));
                    speed = Mathf.MoveTowards(speed, wanted, 4f * dt);
                    float up = speed * pull * dt;
                    float side = steer * Sideways * dt;
                    Moving = Mathf.Abs(throttle) > 0.1f || Mathf.Abs(steer) > 0.1f;
                    Height += up;
                    U = Mathf.Clamp(U + side / Mathf.Max(1f, Wall.width), 0.07f, 0.93f);
                    Cycle += (up + Mathf.Abs(side) * 0.9f) / Stride;
                    Grip = Moving ? Grip - dt / (hurry ? HurryTiresIn : TiresIn) : Mathf.Min(1f, Grip + dt / RestsIn);
                    if (!FromTop && Height > LastScrew + ScrewEvery && Height < Rise - 1f) Screws.Add(new Vector2(U, Height + 0.9f));
                    if (Grip <= 0f) { Grip = 0f; CaughtTarget = CaughtAt; State = Phase.Slipping; falling = speed = 0f; break; }
                    if (Height <= 0.05f && throttle < -0.1f) { stand = Foot(); return false; }
                    Height = Mathf.Max(0f, Height);
                    if (Height >= Rise - 1.15f)
                    {
                        State = Phase.ToppingOut;
                        top = 0f;
                        from = Place();
                    }
                    break;
            }
            if (Mathf.Floor(before * 2f) != Mathf.Floor(Cycle * 2f) && State == Phase.Climbing) Blows++;
            return true;
        }

        float CaughtTarget;
        float LastScrew => Screws.Count > 0 ? Screws[Screws.Count - 1].y - 0.9f : 0f;

        Vector3 Foot()
        {
            var p = Wall.At(U, Wall.FootY(U)) + Wall.outward * 0.75f;
            return p;
        }

        /// <summary>Where the climber's feet are, in the world.</summary>
        public Vector3 Place()
        {
            if (State == Phase.ToppingOut && top > 0f)
            {
                // Up first, then in over the edge.
                var to = Wall.Crest(U);
                float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(top * 1.45f)), over = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((top - 0.35f) / 0.65f));
                var p = Vector3.Lerp(from, to, over);
                p.y = Mathf.Lerp(from.y, to.y, rise);
                return p;
            }
            float y = Wall.FootY(U) + Height;
            // The face is read at the height of the hips, a little smoothed, so bulges do not jerk the body.
            var ice = (Wall.At(U, y + 0.5f) + Wall.At(U, y + 1f) + Wall.At(U, y + 1.5f)) / 3f;
            float off = Reach + (State == Phase.RopingDown ? 0.22f + 0.28f * Mathf.Abs(Mathf.Sin(Height * 0.9f)) : 0f);
            var at = ice + Wall.outward * off;
            at.y = y;
            return at;
        }

        /// <summary>How far the ice goes in for each metre up, at the climber.</summary>
        public float Tilt
        {
            get
            {
                if (State == Phase.ToppingOut) return 0.2f;
                float y = Wall.FootY(U) + Height;
                return Mathf.Clamp(Vector3.Dot(Wall.At(U, y + 0.3f) - Wall.At(U, y + 1.7f), Wall.outward) / 1.4f, -0.1f, 0.5f);
            }
        }
    }
}
