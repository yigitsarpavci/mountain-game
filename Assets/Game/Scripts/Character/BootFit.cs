using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// A ski boot holds the shin. Its shell is hard, but the cuff hinges at the ankle: it gives forward with the knee
    /// and hardly at all to the side. So the cuff follows the shin as far as it can, and what is left over tips the
    /// whole boot (walking, hanging, sitting) or the ski under it (on skis): the leg never comes out through the side.
    /// Boot space: y up the leg, z to the toe, the origin a little below and ahead of the ankle.
    /// </summary>
    public static class BootFit
    {
        public const float Lean = 13f;                                          // deg the cuff leans forward at rest
        public static readonly Vector3 Ankle = new(0f, 0.04f, -0.04f);          // the hinge, in the boot's space
        const float Sole = -0.074f, Heel = -0.142f, Toe = 0.197f;

        /// <summary>How far the shin may lean in the boot before something else has to give, degrees.</summary>
        public readonly struct Give
        {
            public readonly float Back, Forward, Side;
            public Give(float back, float forward, float side) { Back = back; Forward = forward; Side = side; }
        }
        public static readonly Give Free = new(3f, 32f, 7f);        // nothing holds the sole: the boot goes with the leg
        public static readonly Give OnSki = new(-22f, 48f, 14f);    // the sole is clamped to the ski
        public static readonly Give OnBoard = new(-12f, 44f, 24f);  // soft boots

        /// <summary>How the shin leans in a boot: forward (x) and to its right (y), degrees.</summary>
        public static Vector2 Angles(Quaternion boot, Vector3 shin)
        {
            var q = Quaternion.Inverse(boot) * shin;
            return new Vector2(Mathf.Atan2(q.z, q.y), Mathf.Atan2(q.x, Mathf.Sqrt(q.y * q.y + q.z * q.z))) * Mathf.Rad2Deg;
        }

        static Vector3 Axis(float forward, float side)
        {
            float f = forward * Mathf.Deg2Rad, s = side * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(s), Mathf.Cos(s) * Mathf.Cos(f), Mathf.Cos(s) * Mathf.Sin(f));
        }

        /// <summary>The boot turned just far enough that the shin leans in it no more than it gives.</summary>
        public static Quaternion Follow(Quaternion boot, Vector3 shin, in Give give)
        {
            if (shin.sqrMagnitude < 1e-6f) return boot;
            var a = Angles(boot, shin);
            float f = Mathf.Clamp(a.x, give.Back, give.Forward), s = Mathf.Clamp(a.y, -give.Side, give.Side);
            if (f == a.x && s == a.y) return boot;
            return boot * Quaternion.FromToRotation(Axis(f, s), Axis(a.x, a.y));
        }

        /// <summary>How much further a ski must be rolled (degrees, + = its top to the right) to keep the shin in the boot.</summary>
        public static float RollOver(Quaternion boot, Vector3 shin, in Give give)
        {
            float side = Angles(boot, shin).y;
            return Mathf.Clamp(side - Mathf.Clamp(side, -give.Side, give.Side), -30f, 30f);
        }

        /// <summary>The cuff's turn on its hinge, in the boot's space, to lie along the shin.</summary>
        public static Quaternion Cuff(Quaternion boot, Vector3 shin)
        {
            if (shin.sqrMagnitude < 1e-6f) return Quaternion.identity;
            var a = Angles(boot, shin);
            return Quaternion.FromToRotation(Axis(Lean, 0f), Axis(Mathf.Clamp(a.x, -24f, 52f), Mathf.Clamp(a.y, -26f, 26f)));
        }

        /// <summary>How far the lowest edge of the sole lies below the ankle (m) with the boot turned this way.</summary>
        public static float Depth(Quaternion boot) =>
            -Mathf.Min((boot * (new Vector3(0f, Sole, Heel) - Ankle)).y, (boot * (new Vector3(0f, Sole, Toe) - Ankle)).y);

        /// <summary>
        /// The trouser leg goes over the cuff: from HemLow above the ankle's hinge, along the shaft, up to HemHigh the
        /// cloth stands HemRadius off its middle and nothing of the boot (strap, buckles) reaches out as far as that.
        /// </summary>
        public const float HemLow = 0.058f, HemHigh = 0.175f, HemRadius = 0.098f;
        const float Under = 0.078f, Bare = 0.115f;

        /// <summary>A point of the boot, pulled in where the trouser leg covers it.</summary>
        public static Vector3 Slim(Vector3 at)
        {
            var lean = Quaternion.Euler(Lean, 0f, 0f);
            var p = Quaternion.Inverse(lean) * (at - Ankle);
            if (p.y < HemLow - 0.02f || CuffShare(at) < 0.5f) return at;
            float most = Mathf.Lerp(Bare, Under, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(HemLow - 0.02f, HemLow + 0.02f, p.y)));
            float r = Mathf.Sqrt(p.x * p.x + p.z * p.z);
            if (r <= most) return at;
            return Ankle + lean * new Vector3(p.x * most / r, p.y, p.z * most / r);
        }

        /// <summary>A point of the trouser leg, moved out round the cuff. Ankle and up: the shin's lower end and its direction.</summary>
        public static Vector3 OverCuff(Vector3 at, Vector3 ankle, Vector3 up)
        {
            float h = Vector3.Dot(at - ankle, up);
            float most = HemRadius * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(HemHigh, HemHigh + 0.07f, h)));
            var middle = ankle + up * h;
            var off = at - middle;
            float r = off.magnitude;
            return r < most && r > 1e-4f ? middle + off * (most / r) : at;
        }

        /// <summary>The boot's shaft ends this far above the ankle, well inside the trouser leg: what nobody sees cannot come through it.</summary>
        public const float ShaftTop = HemLow + 0.055f;
        static readonly Dictionary<Mesh, Mesh> cut = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => cut.Clear();

        /// <summary>Whether a point of the boot is hidden up the trouser leg.</summary>
        public static bool Covered(Vector3 at) => (Quaternion.Inverse(Quaternion.Euler(Lean, 0f, 0f)) * (at - Ankle)).y > ShaftTop;

        /// <summary>The boot without the part the trouser leg covers; made once for each model.</summary>
        public static Mesh UnderTrousers(Mesh boot)
        {
            if (!boot || !boot.isReadable) return boot;
            if (cut.TryGetValue(boot, out var done) && done) return done;
            done = Object.Instantiate(boot);
            done.name = boot.name + " Cut";
            done.hideFlags = HideFlags.DontSave;
            var points = boot.vertices;
            var kept = new List<int>();
            for (int s = 0; s < boot.subMeshCount; s++)
            {
                var t = boot.GetTriangles(s);
                kept.Clear();
                for (int i = 0; i < t.Length; i += 3)
                    if (!(Covered(points[t[i]]) && Covered(points[t[i + 1]]) && Covered(points[t[i + 2]]))) { kept.Add(t[i]); kept.Add(t[i + 1]); kept.Add(t[i + 2]); }
                done.SetTriangles(kept, s, false);
            }
            cut[boot] = done;
            cut[done] = done;
            return done;
        }

        /// <summary>How much a point of the boot belongs to the cuff, 0 (shell) .. 1.</summary>
        public static float CuffShare(Vector3 at)
        {
            float up = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.11f, at.y));
            // The instep in front of the shaft stays with the shell.
            float ahead = at.z - (at.y - Ankle.y) * Mathf.Tan(Lean * Mathf.Deg2Rad);
            return up * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.075f, 0.13f, ahead)));
        }
    }
}
