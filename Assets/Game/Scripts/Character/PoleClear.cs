using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Keeps a ski pole's straight shaft out of the skier: trunk, both legs and the arm that holds it, each a rounded rod as
    /// thick as what is worn there. The shaft swings about the hand until it runs past them all.
    /// </summary>
    public static class PoleClear
    {
        /// <summary>One rounded rod of the body.</summary>
        public struct Rod
        {
            public Vector3 A, B;
            public float Radius;
            /// <summary>The shaft passes it on its own side; otherwise by whichever way is nearer.</summary>
            public bool Outside;
            public Rod(Vector3 a, Vector3 b, float radius, bool outside = true) { A = a; B = b; Radius = radius; Outside = outside; }
        }

        /// <summary>The first part of the shaft lies inside the fist and cannot clear anything.</summary>
        const float Fist = 0.06f, Free = 0.2f;

        /// <summary>The deepest the shaft runs into any of the rods (m); 0 when it clears them all.</summary>
        public static float Depth(Vector3 hand, Vector3 tip, Rod[] body, int count)
        {
            float worst = 0f;
            var from = Vector3.Lerp(hand, tip, Free);
            for (int i = 0; i < count; i++)
            {
                Nearest(from, tip, body[i].A, body[i].B, out float s, out var on);
                worst = Mathf.Max(worst, body[i].Radius - Vector3.Distance(Vector3.Lerp(from, tip, s), on));
            }
            return worst;
        }

        /// <summary>The tip, swung round the hand until the shaft is clear.</summary>
        /// <param name="side">-1 for the left hand, 1 for the right.</param>
        public static Vector3 Swing(Vector3 hand, Vector3 tip, float side, Rod[] body, int count, float floor)
        {
            float length = Vector3.Distance(hand, tip);
            if (length < 1e-3f) return tip;
            for (int pass = 0; pass < 10; pass++)
            {
                float worst = 0f;
                for (int i = 0; i < count; i++)
                {
                    Nearest(hand, tip, body[i].A, body[i].B, out float t, out var on);
                    float fade = Mathf.InverseLerp(Fist, Free, t);
                    if (fade <= 0f) continue;
                    var off = Vector3.Lerp(hand, tip, t) - on;
                    float gap = off.magnitude;
                    if (gap >= body[i].Radius) continue;
                    if (body[i].Outside) off = new Vector3(side * Mathf.Max(side * off.x, 0.06f), off.y * 0.5f, off.z * 0.3f);
                    if (off.sqrMagnitude < 1e-8f) off = new Vector3(side, 0f, 0f);
                    float push = (body[i].Radius - gap) * fade;
                    worst = Mathf.Max(worst, push);
                    tip += off.normalized * (push / Mathf.Max(0.3f, t));
                    tip = RiderPoser.KeepPole(hand, tip, floor, length);
                }
                if (worst < 0.002f) break;
            }
            return tip;
        }

        /// <summary>The nearest points of two lines' lengths: how far along the first, and where on the second.</summary>
        static void Nearest(Vector3 p, Vector3 q, Vector3 a, Vector3 b, out float s, out Vector3 on)
        {
            Vector3 d = q - p, e = b - a, r = p - a;
            float dd = Vector3.Dot(d, d), ee = Vector3.Dot(e, e), f = Vector3.Dot(e, r), c = Vector3.Dot(d, r), de = Vector3.Dot(d, e);
            float t = 0f;
            s = 0f;
            if (dd < 1e-9f) { on = a; return; }
            if (ee < 1e-9f) { s = Mathf.Clamp01(-c / dd); on = a; return; }
            float denom = dd * ee - de * de;
            s = denom > 1e-9f ? Mathf.Clamp01((de * f - c * ee) / denom) : 0f;
            t = (de * s + f) / ee;
            if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / dd); }
            else if (t > 1f) { t = 1f; s = Mathf.Clamp01((de - c) / dd); }
            on = a + e * t;
        }
    }
}
