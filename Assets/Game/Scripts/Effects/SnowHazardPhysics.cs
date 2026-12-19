using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Pure-C# data structures, spatial indexing, procedural cornice geometry, sluff kinematics
    /// and procedural sound clips for Section B alpine snow realism (tree wells, branch snow bombs,
    /// small sluffs, collapsible lee cornices). Zero per-frame allocations and directly unit-testable.
    /// </summary>
    public static class SnowHazardPhysics
    {
        public struct SpruceEntry
        {
            public float X, Y, Z;
            public float Scale;
            public float CanopyRadius;
            public float Height;
            public int Id;
        }

        /// <summary>
        /// Lightweight 24 m spatial hash indexing every instanced spruce on the mountain once per scene load.
        /// Queries reuse caller-provided lists so runtime queries allocate zero heap memory.
        /// </summary>
        public class SpruceSpatialGrid
        {
            const float CellSize = 24f;
            const float InvCell = 1f / CellSize;

            readonly Dictionary<long, List<SpruceEntry>> cells = new(512);
            public int Count { get; private set; }

            static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

            public void Clear()
            {
                cells.Clear();
                Count = 0;
            }

            public void Add(float x, float y, float z, float scale)
            {
                float s = Mathf.Clamp(scale, 0.45f, 2.2f);
                int cx = Mathf.FloorToInt(x * InvCell);
                int cz = Mathf.FloorToInt(z * InvCell);
                long k = Key(cx, cz);
                if (!cells.TryGetValue(k, out var list))
                {
                    list = new List<SpruceEntry>(8);
                    cells[k] = list;
                }
                list.Add(new SpruceEntry
                {
                    X = x,
                    Y = y,
                    Z = z,
                    Scale = s,
                    CanopyRadius = Mathf.Lerp(1.35f, 2.55f, Mathf.InverseLerp(0.6f, 1.6f, s)),
                    Height = Mathf.Lerp(5.5f, 12.5f, Mathf.InverseLerp(0.6f, 1.6f, s)),
                    Id = Count
                });
                Count++;
            }

            public void PopulateFrom(TreeInstancer[] instancers)
            {
                Clear();
                if (instancers == null) return;
                for (int t = 0; t < instancers.Length; t++)
                {
                    var inst = instancers[t];
                    if (!inst || inst.batches == null) continue;
                    for (int b = 0; b < inst.batches.Length; b++)
                    {
                        var batch = inst.batches[b];
                        if (batch == null || batch.cells == null) continue;
                        for (int c = 0; c < batch.cells.Length; c++)
                        {
                            var mats = batch.cells[c].matrices;
                            if (mats == null) continue;
                            for (int m = 0; m < mats.Length; m++)
                            {
                                var mat = mats[m];
                                float x = mat.m03, y = mat.m13, z = mat.m23;
                                float sx = new Vector3(mat.m00, mat.m10, mat.m20).magnitude;
                                float sy = new Vector3(mat.m01, mat.m11, mat.m21).magnitude;
                                float scale = (sx + sy) * 0.5f;
                                Add(x, y, z, scale > 0.1f ? scale : 1f);
                            }
                        }
                    }
                }
            }

            public void QueryWithin(float x, float z, float radius, List<SpruceEntry> results)
            {
                results.Clear();
                if (Count == 0 || radius <= 0f) return;
                float r2 = radius * radius;
                int x0 = Mathf.FloorToInt((x - radius) * InvCell);
                int x1 = Mathf.FloorToInt((x + radius) * InvCell);
                int z0 = Mathf.FloorToInt((z - radius) * InvCell);
                int z1 = Mathf.FloorToInt((z + radius) * InvCell);
                for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    if (!cells.TryGetValue(Key(cx, cz), out var list)) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        var e = list[i];
                        float dx = e.X - x, dz = e.Z - z;
                        if (dx * dx + dz * dz <= r2) results.Add(e);
                    }
                }
            }

            public bool Nearest(float x, float z, float maxDist, out SpruceEntry best, out float bestDist)
            {
                best = default;
                bestDist = maxDist;
                if (Count == 0 || maxDist <= 0f) return false;
                float best2 = maxDist * maxDist;
                bool found = false;
                int x0 = Mathf.FloorToInt((x - maxDist) * InvCell);
                int x1 = Mathf.FloorToInt((x + maxDist) * InvCell);
                int z0 = Mathf.FloorToInt((z - maxDist) * InvCell);
                int z1 = Mathf.FloorToInt((z + maxDist) * InvCell);
                for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    if (!cells.TryGetValue(Key(cx, cz), out var list)) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        var e = list[i];
                        float dx = e.X - x, dz = e.Z - z;
                        float d2 = dx * dx + dz * dz;
                        if (d2 < best2)
                        {
                            best2 = d2;
                            best = e;
                            found = true;
                        }
                    }
                }
                if (found) bestDist = Mathf.Sqrt(best2);
                return found;
            }
        }

        /// <summary>State of a small loose-snow sluff cascading down a steep off-piste slope.</summary>
        public struct SluffState
        {
            public bool Active;
            public Vector3 Position;
            public Vector3 Velocity;
            public float Width;
            public float Strength;
            public float Travelled;
            public float MaxDistance;
            public float Age;
        }

        /// <summary>
        /// Steps a point-release loose-snow sluff along the fall line.
        /// Accelerates on steep faces (> 24 deg), widens into an inverted-V fan, and slows/stops on gentle runouts.
        /// Returns false once the sluff has run out and settled.
        /// </summary>
        public static bool StepSluff(ref SluffState sluff, Vector3 groundNormal, float dt)
        {
            if (!sluff.Active || dt <= 0f) return false;
            sluff.Age += dt;

            // Steepest descent vector along the slope surface.
            var fall = Vector3.ProjectOnPlane(Vector3.down, groundNormal);
            float sinSlope = fall.magnitude;
            float slopeDeg = Mathf.Acos(Mathf.Clamp01(groundNormal.y)) * Mathf.Rad2Deg;

            if (sinSlope > 1e-4f)
            {
                var fallDir = fall / sinSlope;
                float accel = Mathf.Max(0f, sinSlope - 0.24f) * 9.81f * 0.72f;
                float drag = slopeDeg < 18f ? 3.2f : 0.65f;
                sluff.Velocity = Vector3.Lerp(sluff.Velocity, fallDir * sluff.Velocity.magnitude, 1f - Mathf.Exp(-4.5f * dt));
                sluff.Velocity += fallDir * (accel * dt);
                float speed = Mathf.MoveTowards(sluff.Velocity.magnitude, 0f, drag * dt);
                speed = Mathf.Min(speed, 11.5f);
                sluff.Velocity = sluff.Velocity.sqrMagnitude > 1e-5f ? sluff.Velocity.normalized * speed : Vector3.zero;
            }
            else
            {
                sluff.Velocity = Vector3.MoveTowards(sluff.Velocity, Vector3.zero, 4.5f * dt);
            }

            float step = sluff.Velocity.magnitude * dt;
            sluff.Position += sluff.Velocity * dt;
            sluff.Travelled += step;
            sluff.Width = Mathf.Min(5.8f, sluff.Width + step * 0.14f);

            if (sluff.Travelled >= sluff.MaxDistance || sluff.Velocity.magnitude < 0.75f || sluff.Age > 9f)
            {
                sluff.Active = false;
                return false;
            }
            return true;
        }

        /// <summary>
        /// Builds a sculpted overhanging wave-lip snow cornice mesh (local +Z points out over the lee drop,
        /// X spans along the ridge crest). Shared across pooled cornice instances.
        /// </summary>
        public static Mesh BuildCorniceMesh(float length = 6.5f, float depth = 2.6f, float height = 1.05f)
        {
            const int segX = 10, segZ = 7;
            var verts = new Vector3[(segX + 1) * (segZ + 1)];
            var tris = new int[segX * segZ * 6];

            for (int iz = 0; iz <= segZ; iz++)
            {
                float vz = iz / (float)segZ; // 0 = windward anchor, 0.72 = curled lip crest, 1.0 = undercut underside
                for (int ix = 0; ix <= segX; ix++)
                {
                    float ux = ix / (float)segX;
                    float x = (ux - 0.5f) * length;
                    // Taper ends cleanly into the ridge snow.
                    float endTaper = Mathf.Sin(ux * Mathf.PI);
                    endTaper = Mathf.Pow(Mathf.Clamp01(endTaper), 0.55f);
                    float wave = 1f + 0.16f * Mathf.Sin(ux * Mathf.PI * 3f + 0.5f);

                    float z, y;
                    if (vz <= 0.68f)
                    {
                        float t = vz / 0.68f;
                        z = Mathf.Lerp(-depth * 0.45f, depth * 0.62f, t) * (0.4f + 0.6f * endTaper) * wave;
                        // Smooth windward rise curving up to the overhanging lip.
                        y = Mathf.Sin(t * Mathf.PI * 0.65f) * height * endTaper * wave - 0.12f;
                    }
                    else
                    {
                        float t = (vz - 0.68f) / 0.32f;
                        // Undercut curl tucking back beneath the overhanging lip.
                        z = Mathf.Lerp(depth * 0.62f, depth * 0.08f, t * t) * (0.4f + 0.6f * endTaper) * wave;
                        y = Mathf.Lerp(Mathf.Sin(0.65f * Mathf.PI) * height, -0.45f * height, t) * endTaper * wave - 0.12f;
                    }
                    verts[iz * (segX + 1) + ix] = new Vector3(x, y, z);
                }
            }

            int ti = 0;
            for (int iz = 0; iz < segZ; iz++)
            for (int ix = 0; ix < segX; ix++)
            {
                int a = iz * (segX + 1) + ix;
                int b = a + 1;
                int c = a + (segX + 1);
                int d = c + 1;
                tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
            }

            var mesh = new Mesh { name = "SnowCorniceLip" };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---- Cached procedural audio clips (zero external downloads) ----
        static AudioClip crackClip, bombThumpClip, sluffRushClip;

        public static AudioClip CorniceCrackClip()
        {
            if (crackClip) return crackClip;
            const int rate = 22050;
            int n = (int)(rate * 0.55f);
            var data = new float[n];
            var rng = new System.Random(107);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float raw = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Crisp fracture snap followed by low hollow snow-slab collapse rumble.
                float snap = Mathf.Exp(-t * 36f) * raw * 0.9f;
                lp = Mathf.Lerp(lp, raw, 0.045f);
                float rumble = Mathf.Exp(-t * 4.5f) * lp * 1.4f;
                float crackle = t < 0.14f && rng.NextDouble() < 0.03 ? raw * 0.6f : 0f;
                data[i] = Mathf.Clamp((snap + rumble + crackle) * 0.8f, -1f, 1f);
            }
            crackClip = AudioClip.Create("SnowCorniceCrack", n, 1, rate, false);
            crackClip.SetData(data, 0);
            return crackClip;
        }

        public static AudioClip SnowBombThumpClip()
        {
            if (bombThumpClip) return bombThumpClip;
            const int rate = 22050;
            int n = (int)(rate * 0.34f);
            var data = new float[n];
            var rng = new System.Random(211);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float raw = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, raw, 0.06f);
                float thud = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(115f, 44f, Mathf.Clamp01(t * 6f))) * Mathf.Exp(-t * 14f) * 0.65f;
                float poof = lp * Mathf.Exp(-t * 8.5f) * 0.85f;
                data[i] = Mathf.Clamp(thud + poof, -1f, 1f);
            }
            bombThumpClip = AudioClip.Create("SnowBombThump", n, 1, rate, false);
            bombThumpClip.SetData(data, 0);
            return bombThumpClip;
        }

        public static AudioClip SluffRushClip()
        {
            if (sluffRushClip) return sluffRushClip;
            const int rate = 22050;
            int n = rate * 2;
            var data = new float[n];
            var rng = new System.Random(307);
            float lp1 = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float raw = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp1 = Mathf.Lerp(lp1, raw, 0.14f);
                lp2 = Mathf.Lerp(lp2, lp1, 0.04f);
                // Band-passed granular sliding hiss.
                float s = (lp1 - lp2 * 0.65f) * 1.35f;
                // Seamless loop fade at edges.
                float edge = Mathf.Min(1f, Mathf.Min(i, n - 1 - i) / (rate * 0.08f));
                data[i] = Mathf.Clamp(s * edge, -1f, 1f);
            }
            sluffRushClip = AudioClip.Create("SnowSluffRush", n, 1, rate, false);
            sluffRushClip.SetData(data, 0);
            return sluffRushClip;
        }
    }
}
