using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain.EditorTools
{
    /// <summary>
    /// The country beyond the edge of the map: snow that carries on from where the playable
    /// ground stops, rolling away downhill into hills and thin woods, so the world fades into
    /// the distance instead of ending at a line. Only for looking at.
    /// </summary>
    static class BeyondBuilder
    {
        const int Around = 560, Rings = 22;
        const float Reach = 2100f, Overlap = 10f;

        /// <summary>A point on the rectangular edge of the detailed ground, t going once round (0..1).</summary>
        static Vector2 EdgePoint(float t, float minX, float maxX, float minZ, float maxZ)
        {
            float s = Mathf.Repeat(t, 1f) * 4f;
            int side = (int)s;
            float f = s - side;
            return side == 0 ? new Vector2(Mathf.Lerp(minX, maxX, f), minZ)
                 : side == 1 ? new Vector2(maxX, Mathf.Lerp(minZ, maxZ, f))
                 : side == 2 ? new Vector2(Mathf.Lerp(maxX, minX, f), maxZ)
                 : new Vector2(minX, Mathf.Lerp(maxZ, minZ, f));
        }

        /// <summary>The ground a distance out from a point on the edge.</summary>
        public static Vector3 Ground(Vector2 edge, float edgeHeight, float distance, Vector2 centre = default)
        {
            var outward = (edge - centre).normalized;
            var at = edge + outward * distance;
            float grown = Mathf.SmoothStep(0f, 1f, distance / 420f);
            float hills = (Mathf.PerlinNoise(at.x * 0.0021f + 13.1f, at.y * 0.0021f + 4.7f) - 0.45f) * 150f
                          + (Mathf.PerlinNoise(at.x * 0.0083f + 91.3f, at.y * 0.0083f + 27.9f) - 0.5f) * 30f;
            // Falls away gently toward the far valleys.
            return new Vector3(at.x, edgeHeight - distance * 0.09f + hills * grown, at.y);
        }

        /// <summary>The distance out from the edge of a ring of the far ground (ring 1 is at the edge).</summary>
        static float RingDistance(int ring) => Mathf.Pow((ring - 1f) / (Rings - 2f), 1.7f) * Reach;

        /// <summary>
        /// The point of the far ground's drawn triangles at a place round the edge (in edge
        /// steps, fractions allowed) and a distance out from it.
        /// </summary>
        static Vector3 OnDrawn(Vector3[] vertices, float along, float distance)
        {
            along = Mathf.Repeat(along, Around);
            int a = Mathf.Min(Around - 1, (int)along);
            float u = along - a;
            distance = Mathf.Clamp(distance, 2f, Reach - 1f);
            int r = 1;
            while (r < Rings - 2 && RingDistance(r + 1) <= distance) r++;
            float w = Mathf.Clamp01((distance - RingDistance(r)) / (RingDistance(r + 1) - RingDistance(r)));
            int j = (a + 1) % Around;
            Vector3 v00 = vertices[r * Around + a], v10 = vertices[r * Around + j];
            Vector3 v01 = vertices[(r + 1) * Around + a], v11 = vertices[(r + 1) * Around + j];
            // The quad is drawn as two triangles, split along its v10 - v01 diagonal.
            return u + w <= 1f ? v00 + (v10 - v00) * u + (v01 - v00) * w
                               : v11 + (v01 - v11) * (1f - u) + (v10 - v11) * (1f - w);
        }

        public static void Build(string folder, Material snow, float textureTile, Material bark, Material pine, Material snowCap)
        {
            var map = MountainShape.Map;
            var centre = new Vector2((map.MinX + map.MaxX) * 0.5f, (map.MinZ + map.MaxZ) * 0.5f);
            var parent = new GameObject("Beyond").transform;

            var vertices = new Vector3[Around * Rings];
            var uvs = new Vector2[Around * Rings];
            var edges = new (Vector2 point, float height)[Around];
            for (int a = 0; a < Around; a++)
            {
                var point = EdgePoint(a / (float)Around, map.MinX, map.MaxX, map.MinZ, map.MaxZ);
                edges[a] = (point, MountainShape.Height(point.x, point.y));
            }
            for (int r = 0; r < Rings; r++)
            for (int a = 0; a < Around; a++)
            {
                var (point, height) = edges[a];
                Vector3 v;
                if (r == 0)
                {
                    // Tucked just under the detailed ground, so no crack can show between them.
                    var inside = point - (point - centre).normalized * Overlap;
                    v = new Vector3(inside.x, MountainShape.Height(inside.x, inside.y) - 0.7f, inside.y);
                }
                else
                {
                    float d = RingDistance(r);
                    v = Ground(point, height, d, centre);
                    if (r == 1) v.y -= 0.35f;
                }
                vertices[r * Around + a] = v;
                uvs[r * Around + a] = new Vector2(v.x, v.z) / textureTile;
            }
            var triangles = new List<int>();
            for (int r = 0; r + 1 < Rings; r++)
            for (int a = 0; a < Around; a++)
            {
                int i = r * Around + a, j = r * Around + (a + 1) % Around;
                triangles.AddRange(new[] { i, i + Around, j, j, i + Around, j + Around });
            }
            var mesh = new Mesh { name = "Beyond", indexFormat = IndexFormat.UInt32, vertices = vertices, uv = uvs, triangles = triangles.ToArray() };
            mesh.RecalculateNormals();
            // Face upward whichever way the ring happens to wind.
            if (mesh.normals[Around * 3].y < 0f)
            {
                var flipped = mesh.triangles;
                System.Array.Reverse(flipped);
                mesh.triangles = flipped;
                mesh.RecalculateNormals();
            }
            mesh.RecalculateBounds();
            string path = $"{folder}/Beyond.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            var land = new GameObject("Far Snow");
            land.transform.SetParent(parent, false);
            land.AddComponent<MeshFilter>().sharedMesh = mesh;
            var landRenderer = land.AddComponent<MeshRenderer>();
            landRenderer.sharedMaterial = snow;
            landRenderer.shadowCastingMode = ShadowCastingMode.Off;

            // Woods out there, in drifts; no trunks to bump into, nobody can reach them.
            var trees = AssetDatabase.LoadAssetAtPath<Mesh>($"{folder}/PineTree.asset");
            if (!trees) return;
            trees = WorldBuilder.PlainPine(trees);          // nobody ever gets close to these
            var woods = new GameObject("Far Woods").transform;
            woods.SetParent(parent, false);
            var random = new System.Random(23);
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);
            int planted = 0;
            for (int clump = 0; clump < 2600 && planted < 7000; clump++)
            {
                int a = random.Next(Around);
                float d = Mathf.Pow(Range(0f, 1f), 1.4f) * 900f + 14f;
                var (point, height) = edges[a];
                var outward = (point - centre).normalized;
                var centreAt = point + outward * d;
                if (Mathf.PerlinNoise(centreAt.x * 0.006f + 2f, centreAt.y * 0.006f + 8f) < 0.43f) continue;
                int count = random.Next(5, 20);
                for (int i = 0; i < count; i++)
                {
                    // Stood on the drawn ground itself: its rings are far apart out here, and the
                    // smooth hills between them (or the hills a step to the side) are metres off
                    // the flat triangles that are actually drawn.
                    var spot = OnDrawn(vertices, a + Range(-1.5f, 1.5f), d + Range(-22f, 22f));
                    var tree = new GameObject("Far Tree");
                    tree.transform.SetParent(woods, false);
                    tree.transform.position = spot + Vector3.down * 1.2f;
                    tree.transform.rotation = Quaternion.Euler(0f, Range(0f, 360f), 0f);
                    tree.transform.localScale = Vector3.one * Range(1.2f, 2.3f);
                    tree.AddComponent<MeshFilter>().sharedMesh = trees;
                    var renderer = tree.AddComponent<MeshRenderer>();
                    renderer.sharedMaterials = new[] { bark, pine, snowCap };
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    planted++;
                }
            }
            StaticMerger.Merge(folder, "FarWoods", woods, 600f);
            Object.DestroyImmediate(woods.gameObject);          // the fused meshes are all that is needed
        }
    }
}
