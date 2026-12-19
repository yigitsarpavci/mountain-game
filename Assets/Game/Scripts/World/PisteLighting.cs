using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>Where the floodlight posts stand and how much light reaches the snow.</summary>
    public static class PisteLighting
    {
        public const float Spacing = 36f, PostHeight = 7.5f, Reach = 34f;
        public const float LampFadeStart = 0.05f, LampFadeFull = 0.85f;

        static readonly Color WarmUpTint = new(1f, 0.78f, 0.48f);
        static readonly Color FullLampTint = new(1f, 0.86f, 0.62f);

        /// <summary>Post foot and the point on the run the lamp is aimed at. Sides alternate.</summary>
        public static List<(Vector3 foot, Vector3 aim)> Posts()
        {
            var posts = new List<(Vector3, Vector3)>();
            var fences = LiftFence.All();
            for (int p = 0; p < MountainShape.Pistes.Length; p++)
            {
                var piste = MountainShape.Pistes[p];
                if (!piste.Lit) continue;
                int index = 0;
                for (float s = 30f; s < piste.Length - 15f; s += Spacing, index++)
                {
                    var centre = piste.PointAt(s);
                    var d = piste.DirectionAt(s);
                    var across = new Vector2(d.y, -d.x);
                    var at = centre + across * ((index % 2 == 0 ? 1f : -1f) * (piste.HalfWidth + 1.5f));
                    // Never a post standing in another run.
                    int other = MountainShape.PisteAt(at.x, at.y, out float weight);
                    if (other >= 0 && other != p && weight > 0.95f) continue;
                    if (LiftFence.Fenced(fences, at, 2.5f) || MountainShape.VillageGround(at.x, at.y) > 0.4f) continue;
                    if (LiftLayout.OnRunCentre(at, 5f) || NearLift(at, 5.5f)) continue;
                    bool crowded = false;
                    foreach (var (foot, _) in posts)
                        if ((new Vector2(foot.x, foot.z) - at).sqrMagnitude < 100f) { crowded = true; break; }
                    if (crowded) continue;
                    posts.Add((MountainShape.OnSnow(at), MountainShape.OnSnow(centre)));
                }
            }
            return posts;
        }

        /// <summary>Whether a point is within reach of a lift's ropes.</summary>
        public static bool NearLift(Vector2 at, float within)
        {
            foreach (var lift in MountainShape.Lifts)
            {
                var ab = lift.Top - lift.Bottom;
                float t = Mathf.Clamp01(Vector2.Dot(at - lift.Bottom, ab) / ab.sqrMagnitude);
                if ((at - lift.Bottom - ab * t).sqrMagnitude < within * within) return true;
            }
            return false;
        }

        /// <summary>Brightness 0..1 at a distance from the middle of a lamp's pool of light.</summary>
        public static float Falloff(float distance)
        {
            float t = Mathf.Clamp01(1f - distance / Reach);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Smooth 0..1 floodlight and headlamp fade driven by continuous darkness (SkyState.Night).</summary>
        public static float LampGlow(float darkness) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(LampFadeStart, LampFadeFull, darkness));

        /// <summary>Floodlight tint: warmer amber as lamps come up at twilight, warm white at full night.</summary>
        public static Color LampColor(float glow) => Color.Lerp(WarmUpTint, FullLampTint, Mathf.Clamp01(glow));
    }
}
