using System.Collections.Generic;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// The cover over a lift's loading place: a shallow vault of boards on curved laminated beams, a painted edge,
    /// and the snow that has settled on it, thick along the crown and thinning to a ragged line at the eaves.
    /// Built lengthways along z with the middle of the eaves at the origin; every station shares the same meshes.
    /// </summary>
    static class StationRoof
    {
        const float Half = 6.1f, Long = 4.45f, Rise = 1.15f, Boards = 0.12f;
        const int Steps = 18;
        static Mesh boards, edge, snow, beams;

        static float Arch(float x) => Rise * (1f - x * x / (Half * Half));

        public static void Build(Transform parent, Vector3 middle, Vector3 along, LiftBuilder.Look look, float postAtX, float frontZ, float backZ)
        {
            if (!boards) { boards = Vault("Station boards", -Half, Half, -Long, Long, 0f, Boards); edge = Edge(); snow = Snow(); }
            beams = Beams(frontZ, backZ);
            var turn = Quaternion.LookRotation(along);
            foreach (var (mesh, material) in new[] { (boards, look.wood), (beams, look.wood), (edge, look.paint), (snow, look.seat) })
            {
                var go = new GameObject(mesh.name);
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(middle, turn);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = material;
            }
            // Knee braces from the posts into the beams.
            foreach (float z in new[] { backZ, frontZ })
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 At(float x, float y) => middle + turn * new Vector3(x * s, y, z);
                LiftBuilder.Rod(parent, look.wood, At(postAtX, -1.15f), At(postAtX - 1.3f, Arch(postAtX - 1.3f) - 0.26f), 0.16f);
            }
        }

        sealed class Shape
        {
            readonly List<Vector3> corners = new();
            readonly List<Vector2> uvs = new();
            readonly List<int> triples = new();

            /// <summary>A four-cornered piece with corners of its own, so its edges stay crisp.</summary>
            public void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int n = corners.Count;
                corners.AddRange(new[] { a, b, c, d });
                float u = Vector3.Distance(a, b), v = Vector3.Distance(b, c);
                uvs.AddRange(new[] { new Vector2(0f, 0f), new Vector2(u, 0f), new Vector2(u, v), new Vector2(0f, v) });
                triples.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
            }

            /// <summary>A box bent along the vault: from (x0, under, z0) to (x1, over, z1), heights measured off the vault.</summary>
            public void Bent(float x0, float x1, float z0, float z1, float under, float over)
            {
                for (int i = 0; i < Steps; i++)
                {
                    float a = Mathf.Lerp(x0, x1, i / (float)Steps), b = Mathf.Lerp(x0, x1, (i + 1f) / Steps);
                    Vector3 P(float x, float lift, float z) => new(x, Arch(x) + lift, z);
                    Face(P(a, over, z0), P(a, over, z1), P(b, over, z1), P(b, over, z0));
                    Face(P(a, under, z0), P(b, under, z0), P(b, under, z1), P(a, under, z1));
                    Face(P(a, under, z0), P(a, over, z0), P(b, over, z0), P(b, under, z0));
                    Face(P(a, under, z1), P(b, under, z1), P(b, over, z1), P(a, over, z1));
                }
                foreach (var (x, flip) in new[] { (x0, false), (x1, true) })
                {
                    var low0 = new Vector3(x, Arch(x) + under, z0); var low1 = new Vector3(x, Arch(x) + under, z1);
                    var up = Vector3.up * (over - under);
                    if (flip) Face(low0, low0 + up, low1 + up, low1);
                    else Face(low1, low1 + up, low0 + up, low0);
                }
            }

            public Mesh Done(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(corners);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(triples, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        static Mesh Vault(string name, float x0, float x1, float z0, float z1, float under, float over)
        {
            var shape = new Shape();
            shape.Bent(x0, x1, z0, z1, under, over);
            return shape.Done(name);
        }

        static Mesh Beams(float frontZ, float backZ)
        {
            var shape = new Shape();
            foreach (float z in new[] { backZ, (backZ + frontZ) * 0.5f, frontZ }) shape.Bent(-Half + 0.12f, Half - 0.12f, z - 0.1f, z + 0.1f, -0.34f, 0f);
            // Purlins along the roof between them.
            foreach (float x in new[] { -5.4f, -2.7f, 0f, 2.7f, 5.4f })
            {
                float y = Arch(x);
                Vector3 a = new(x - 0.07f, y - 0.15f, -Long + 0.1f), b = new(x + 0.07f, y - 0.15f, -Long + 0.1f);
                var far = Vector3.forward * (Long * 2f - 0.2f); var up = Vector3.up * 0.15f;
                shape.Face(a, b, b + far, a + far);
                shape.Face(a, a + far, a + far + up, a + up);
                shape.Face(b + far, b, b + up, b + far + up);
                shape.Face(a, a + up, b + up, b);
                shape.Face(b + far, b + far + up, a + far + up, a + far);
            }
            return shape.Done("Station beams");
        }

        static Mesh Edge()
        {
            var shape = new Shape();
            // A board along each open end, following the curve, and a gutter board along each eave.
            shape.Bent(-Half - 0.06f, Half + 0.06f, Long, Long + 0.07f, -0.2f, Boards + 0.05f);
            shape.Bent(-Half - 0.06f, Half + 0.06f, -Long - 0.07f, -Long, -0.2f, Boards + 0.05f);
            foreach (float s in new[] { -1f, 1f })
                shape.Bent(s < 0f ? -Half - 0.1f : Half, s < 0f ? -Half : Half + 0.1f, -Long, Long, -0.16f, Boards + 0.03f);
            return shape.Done("Station edge");
        }

        static Mesh Snow()
        {
            const int Wide = 30, Deep = 22;
            var corners = new Vector3[(Wide + 1) * (Deep + 1)];
            var uvs = new Vector2[corners.Length];
            var triples = new List<int>();
            for (int j = 0; j <= Deep; j++)
            for (int i = 0; i <= Wide; i++)
            {
                float u = i / (float)Wide * 2f - 1f, v = j / (float)Deep * 2f - 1f;
                // The outline wanders: the sun and the slope have taken more of it in places.
                float nibbleX = 0.01f + 0.035f * Mathf.PerlinNoise(v * 2.3f + 5f, u > 0f ? 1f : 8f);
                float nibbleZ = 0.004f + 0.012f * Mathf.PerlinNoise(u * 3.1f + 2f, v > 0f ? 3f : 11f);
                float x = u * Half * (1f - nibbleX), z = v * Long * (1f - nibbleZ);
                float rimX = 1f - Mathf.Pow(Mathf.Abs(u), 10f), rimZ = 1f - Mathf.Pow(Mathf.Abs(v), 12f);
                float deep = Mathf.Sqrt(Mathf.Max(0f, rimX * rimZ)) * (0.34f - 0.14f * u * u + 0.1f * (Mathf.PerlinNoise(x * 0.55f + 20f, z * 0.6f + 7f) - 0.5f));
                corners[j * (Wide + 1) + i] = new Vector3(x, Arch(x) + Boards + 0.025f * Mathf.Sqrt(Mathf.Max(0f, rimX * rimZ)) + 0.016f + deep, z);
                uvs[j * (Wide + 1) + i] = new Vector2(x, z) * 0.5f;
                if (i == Wide || j == Deep) continue;
                int n = j * (Wide + 1) + i;
                triples.AddRange(new[] { n, n + Wide + 1, n + 1, n + 1, n + Wide + 1, n + Wide + 2 });
            }
            var mesh = new Mesh { name = "Station snow", vertices = corners, uv = uvs, triangles = triples.ToArray() };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
