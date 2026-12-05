using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Small lumpy low-poly snow clods for mesh particles: an icosphere pushed in and out by noise,
    /// some squashed or split-looking, so kicked-up snow reads as real broken pieces, not dots.
    /// Built once at runtime and shared.
    /// </summary>
    public static class SnowClumpMesh
    {
        static Mesh[] variants;

        /// <summary>Four shared clump shapes, about one unit across.</summary>
        public static Mesh[] Variants
        {
            get
            {
                if (variants != null && variants[0]) return variants;
                variants = new Mesh[4];
                for (int i = 0; i < variants.Length; i++) variants[i] = Build(i);
                return variants;
            }
        }

        static Mesh Build(int seed)
        {
            // Icosahedron, split once: 42 vertices, 80 faces. Enough for a lumpy silhouette.
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var v = new System.Collections.Generic.List<Vector3>
            {
                new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
                new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
                new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1)
            };
            int[] f =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
            };
            var mid = new System.Collections.Generic.Dictionary<long, int>();
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (mid.TryGetValue(key, out int at)) return at;
                v.Add((v[a] + v[b]) * 0.5f);
                return mid[key] = v.Count - 1;
            }
            var tris = new int[f.Length * 4];
            for (int i = 0, o = 0; i < f.Length; i += 3)
            {
                int a = f[i], b = f[i + 1], c = f[i + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                tris[o++] = a; tris[o++] = ab; tris[o++] = ca;
                tris[o++] = b; tris[o++] = bc; tris[o++] = ab;
                tris[o++] = c; tris[o++] = ca; tris[o++] = bc;
                tris[o++] = ab; tris[o++] = bc; tris[o++] = ca;
            }

            // Lumps from 3D noise; each variant gets its own squash so a handful never look cloned.
            var squash = seed switch
            {
                0 => new Vector3(1f, 0.8f, 1f),
                1 => new Vector3(1.2f, 0.7f, 0.9f),
                2 => new Vector3(0.9f, 1f, 0.85f),
                _ => new Vector3(1.15f, 0.55f, 1.1f)    // a flat slab broken off the crust
            };
            float off = seed * 7.31f;
            var verts = new Vector3[v.Count];
            for (int i = 0; i < v.Count; i++)
            {
                var n = v[i].normalized;
                float lump = Noise(n * 1.7f + Vector3.one * off) * 0.55f + Noise(n * 4.1f + Vector3.one * (off + 3f)) * 0.22f;
                // A sharp facet on one side for slabs and crust bits.
                if (seed >= 2 && Vector3.Dot(n, new Vector3(0.3f, 0.9f, 0.2f).normalized) > 0.55f) lump -= 0.25f;
                verts[i] = Vector3.Scale(n * (0.42f + 0.16f * lump), squash);
            }

            var mesh = new Mesh { name = "SnowClump" + seed, vertices = verts, triangles = tris };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Cheap 3D value-ish noise in [-1, 1] from Unity's 2D Perlin.
        static float Noise(Vector3 p)
        {
            float a = Mathf.PerlinNoise(p.x + 11.3f, p.y + 2.7f);
            float b = Mathf.PerlinNoise(p.y + 5.1f, p.z + 19.9f);
            float c = Mathf.PerlinNoise(p.z + 31.7f, p.x + 8.3f);
            return (a + b + c) * (2f / 3f) - 1f;
        }
    }
}
