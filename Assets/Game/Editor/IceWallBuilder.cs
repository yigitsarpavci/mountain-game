using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Glacier ice on one side of the taller cliffs: a curtain that follows the cliff's own face from the snow
    /// below to the snow above, ribbed and bulging, with broken seracs lying round its foot.
    /// </summary>
    static class IceWallBuilder
    {
        /// <summary>Which cliffs carry ice, and where across them: to one side, so the jump in the middle stays free.</summary>
        public static List<(float at, float half)> On(in Cliff cliff)
        {
            var places = new List<(float, float)>();
            if (cliff.Height < 8f) return places;
            float half = Mathf.Min(5.6f, cliff.HalfWidth * 0.42f), side = (cliff.Seed * 10f) % 2f < 1f ? -1f : 1f;
            places.Add((side * (cliff.HalfWidth - half * 0.75f), half));
            // The tall bands have a narrower one at the other end as well.
            if (cliff.Height >= 14f) places.Add((-side * (cliff.HalfWidth - half * 0.5f), half * 0.72f));
            return places;
        }

        /// <summary>Whether something this wide, this far across, would stand in the ice.</summary>
        public static bool Covers(List<(float at, float half)> places, float u, float reach)
        {
            foreach (var (at, half) in places) if (Mathf.Abs(u - at) < half + reach) return true;
            return false;
        }

        static Material Ice(string folder)
        {
            string path = $"{folder}/GlacierIce.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m)
            {
                m = new Material(Shader.Find("Mountain/GlacierIce")) { enableInstancing = true };
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_Shallow", new Color(0.74f, 0.87f, 0.93f));
            m.SetColor("_Deep", new Color(0.24f, 0.50f, 0.64f));
            m.SetFloat("_FrostCover", 0.62f);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Height of the ice off the cliff at a place: fluted columns, shelves, thin at the sides.</summary>
        static float Thickness(float u, float y, float seed, float f, float g)
        {
            // No two columns alike: their width drifts across the face, and each swells and dies out on the way down.
            float drift = u * 1.2f + 2.6f * Mathf.PerlinNoise(u * 0.37f + seed * 5f, y * 0.06f) + Mathf.Sin(y * 0.33f + seed) * 0.7f;
            float flutes = Mathf.Abs(Mathf.Sin(drift + seed)) * Mathf.Lerp(0.25f, 1.35f, Mathf.PerlinNoise(u * 0.8f - seed, y * 0.17f + seed * 4f));
            float swell = Mathf.PerlinNoise(u * 0.42f + seed * 3f, y * 0.24f + seed);
            float lumps = Mathf.PerlinNoise(u * 1.5f + seed, y * 0.85f - seed * 2f);
            float rim = Mathf.Min(f, 1f - f);
            // Its sides run back into the cliff, at a place that wanders up the face, so there is no cut edge.
            float wander = 0.07f * Mathf.PerlinNoise(y * 0.55f + seed, f < 0.5f ? 3.1f : 9.7f) + 0.03f * Mathf.PerlinNoise(y * 1.9f, f < 0.5f ? 1.3f : 6.2f);
            float edge = Mathf.SmoothStep(0f, 1f, (rim - wander) * 7f);
            float sunk = 1.5f * Mathf.SmoothStep(0f, 1f, 1f - Mathf.Clamp01(rim / Mathf.Max(wander + 0.02f, 0.02f)));
            float top = Mathf.SmoothStep(0f, 1f, (1f - g) * 5f);
            return 0.16f - sunk + (0.22f + flutes * 0.42f + swell * 0.7f + lumps * 0.26f) * edge * Mathf.Lerp(0.15f, 1f, top) + (1f - g) * (1f - g) * 0.35f * edge;
        }

        public static void Build(Transform parent, string folder, in Cliff cliff, float centre, float half, Mesh[] boulders, System.Random random)
        {
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);
            var outward = new Vector3(cliff.Direction.x, 0f, cliff.Direction.y);
            float span = Cliffs.FaceSpan(cliff);
            var def = cliff;
            var material = Ice(folder);

            // Where the snow of the cliff is at a place across and a height: searched for along the fall line.
            Vector3 OnCliff(float u, float y, float from, float to)
            {
                const int steps = 60;
                var last = Cliffs.LipPoint(def, u, from);
                for (int i = 1; i <= steps; i++)
                {
                    var at = Cliffs.LipPoint(def, u, Mathf.Lerp(from, to, i / (float)steps));
                    float h = MountainShape.Height(at.x, at.y);
                    if (h >= y)
                    {
                        float before = MountainShape.Height(last.x, last.y);
                        var p = Vector2.Lerp(last, at, Mathf.InverseLerp(before, h, y));
                        return new Vector3(p.x, y, p.y);
                    }
                    last = at;
                }
                return new Vector3(last.x, y, last.y);
            }

            float Drawn(float x, float z)
            {
                float most = MountainShape.Height(x, z);
                for (int i = 0; i < 4; i++) most = Mathf.Max(most, MountainShape.Height(x + (i % 2 == 0 ? 0.45f : -0.45f), z + (i < 2 ? 0.45f : -0.45f)));
                return most;
            }

            Vector3 Point(float f, float g)
            {
                float u = centre + Mathf.Lerp(-half, half, f);
                var lip = Cliffs.LipPoint(def, u, -0.15f);
                var foot = Cliffs.LipPoint(def, u, span + 0.5f);
                float high = MountainShape.Height(lip.x, lip.y) - 0.04f, low = MountainShape.Height(foot.x, foot.y);
                float y = Mathf.LerpUnclamped(low, high, g);
                var p = OnCliff(u, y, span + 1.6f, -0.2f) + outward * Thickness(u, y, def.Seed, f, g);
                // The snow is drawn in one-metre pieces and cuts the corners of a steep face: out until clear of it.
                float rim = Mathf.Min(f, 1f - f);
                for (int i = 0; i < 12 && rim > 0.08f && Drawn(p.x, p.z) > p.y - 0.1f && g > 0.02f && g < 0.97f; i++) p += outward * 0.2f;
                return p;
            }

            const int columns = 45, rows = 76;
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            for (int r = -1; r <= rows + 1; r++)
            for (int c = 0; c < columns; c++)
            {
                float f = c / (columns - 1f), g = Mathf.Clamp01(r / (float)rows);
                var p = Point(f, g);
                // Its foot goes on into the snow, its top bends back over the edge and under the snow there.
                if (r < 0) p += Vector3.down * 1.2f + outward * 0.15f;
                if (r > rows) p += -outward * 1.1f + Vector3.down * 0.12f;
                vertices.Add(p);
                uv.Add(new Vector2((f - 0.5f) * half * 2f, p.y));
            }
            int tall = rows + 3;
            for (int r = 0; r < tall - 1; r++)
            for (int c = 0; c < columns - 1; c++)
            {
                int a = r * columns + c;
                triangles.AddRange(new[] { a, a + columns, a + 1, a + 1, a + columns, a + columns + 1 });
            }
            var origin = Cliffs.LipPoint(cliff, centre, span);
            var middle = new Vector3(origin.x, MountainShape.Height(origin.x, origin.y), origin.y);
            for (int i = 0; i < vertices.Count; i++) vertices[i] -= middle;
            // The winding follows which way the columns run as seen from in front.
            if (Vector3.Dot(Vector3.Cross(vertices[columns * 30] - vertices[columns * 29], vertices[columns * 29 + 1] - vertices[columns * 29]), outward) < 0f)
                for (int i = 0; i < triangles.Count; i += 3) (triangles[i + 1], triangles[i + 2]) = (triangles[i + 2], triangles[i + 1]);
            var mesh = new Mesh { name = "Ice Wall" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            string path = $"{folder}/IceWall-{Mathf.RoundToInt(cliff.Position.x)}-{Mathf.RoundToInt(cliff.Position.y)}{(centre < 0f ? "L" : "R")}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);

            var go = new GameObject("Ice Wall");
            go.transform.SetParent(parent, false);
            go.transform.position = middle;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.AddComponent<Barrier>();     // it stops people, but is no ground to stand on

            var wall = go.AddComponent<IceWall>();
            wall.title = cliff.Name;
            wall.outward = outward;
            // The climbing stays on the thick of it, off the thin edges.
            float Inside(int c) => Mathf.Lerp(0.16f, 0.84f, c / (IceWall.Across - 1f));
            wall.width = half * 2f * 0.68f;
            wall.face = new Vector3[IceWall.Across * IceWall.Up];
            wall.crest = new Vector3[IceWall.Across];
            for (int r = 0; r < IceWall.Up; r++)
            for (int c = 0; c < IceWall.Across; c++)
                wall.face[r * IceWall.Across + c] = Point(Inside(c), r / (IceWall.Up - 1f));
            for (int c = 0; c < IceWall.Across; c++)
            {
                var back = Cliffs.LipPoint(cliff, centre + Mathf.Lerp(-half, half, Inside(c)), -1.9f);
                wall.crest[c] = MountainShape.OnSnow(back);
            }

            // Seracs: blocks broken off it, half sunk in the snow at the foot and along the outer side.
            float outer = Mathf.Sign(centre);
            for (int i = 0; i < 9; i++)
            {
                bool beside = i < 5;
                float u = beside ? centre + outer * (half + Range(0.6f, 6f)) : centre + Range(-half, half) * 1.1f;
                float along = beside ? Range(-0.5f, span + 5f) : span + Range(4.5f, 11f);
                var at = Cliffs.LipPoint(cliff, u, along);
                float s = beside ? Range(1.3f, 3.1f) : Range(0.45f, 1.2f);
                var block = new GameObject("Serac");
                block.transform.SetParent(parent, false);
                block.transform.SetPositionAndRotation(MountainShape.OnSnow(at) - Vector3.up * (s * 0.2f), Quaternion.Euler(Range(-16f, 16f), Range(0f, 360f), Range(-16f, 16f)));
                block.transform.localScale = new Vector3(s * Range(0.7f, 1.1f), s * Range(1f, 1.6f), s * Range(0.7f, 1.1f));
                var shape = boulders[random.Next(boulders.Length)];
                block.AddComponent<MeshFilter>().sharedMesh = shape;
                block.AddComponent<MeshRenderer>().sharedMaterial = material;
                if (s < 1f) continue;
                var solid = block.AddComponent<MeshCollider>();
                solid.sharedMesh = shape;
                solid.convex = true;
                block.AddComponent<Barrier>();
            }
        }
    }
}
