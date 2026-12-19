using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain.EditorTools
{
    /// <summary>
    /// The country beyond the edge of the playable map: valley snow and forested foothills that
    /// carry on smoothly from the terrain edge, transitioning into the surrounding 3–15 km alpine
    /// mountain ranges built by FarRangeBuilder. Visual only (no colliders, shadows off).
    /// </summary>
    static class BeyondBuilder
    {
        const int Around = 640, Rings = 28;
        const float Reach = 1950f, Overlap = 10f;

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

        /// <summary>
        /// The foothill & valley ground a distance out from a point on the map edge: carves
        /// natural glacial valleys and forested spurs instead of uniform bumps, sloping cleanly
        /// toward the base of the surrounding alpine ranges.
        /// </summary>
        public static Vector3 Ground(Vector2 edge, float edgeHeight, float distance, Vector2 centre = default)
        {
            var outward = (edge - centre).normalized;
            var at = edge + outward * distance;
            float grown = Mathf.SmoothStep(0f, 1f, distance / 380f);

            // Domain-warped valley spurs & eroded hollows so the foothills look alpine, not blobby.
            float ridge = TerrainNoise.WarpedRidged(at.x, at.y, 0.0011f, 3, 0.55f, 0.45f, 9.1f);
            float gully = TerrainNoise.WarpedRidged(at.x, at.y, 0.0028f, 2, 0.45f, 0.55f, 21.4f);
            float foothills = (TerrainNoise.ErosionShape(ridge, gully) - 0.42f) * 165f
                            + TerrainNoise.Fbm(at.x * 0.0045f + 41.3f, at.y * 0.0045f + 17.9f, 2) * 24f;

            // Gentle descent into the surrounding valley floor before the far ranges climb out of it.
            float valleyDrop = distance * 0.105f + Mathf.Max(0f, distance - 950f) * 0.06f;
            return new Vector3(at.x, edgeHeight - valleyDrop + foothills * grown, at.y);
        }

        /// <summary>The distance out from the edge of a ring of the far ground (ring 1 is at the edge).</summary>
        static float RingDistance(int ring) => Mathf.Pow((ring - 1f) / (Rings - 2f), 1.65f) * Reach;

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

        static Vector3 DrawnNormal(Vector3[] vertices, float along, float distance)
        {
            var c = OnDrawn(vertices, along, distance);
            var a = OnDrawn(vertices, along + 0.35f, distance);
            var b = OnDrawn(vertices, along, Mathf.Min(Reach - 1f, distance + 18f));
            var n = Vector3.Cross(a - c, b - c);
            if (n.y < 0f) n = -n;
            return n.sqrMagnitude > 1e-6f ? n.normalized : Vector3.up;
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

            // Real surrounding alpine mountain ranges (3–15 km), single material, no colliders, shadows off.
            FarRangeBuilder.Build(folder, parent);

            // Lower-valley conifer woods across the near foothills, respecting slope and treeline altitude.
            var trees = AssetDatabase.LoadAssetAtPath<Mesh>($"{folder}/PineTree.asset");
            if (!trees) return;
            trees = WorldBuilder.PlainPine(trees);          // nobody ever gets close to these
            var woods = new GameObject("Far Woods").transform;
            woods.SetParent(parent, false);
            var random = new System.Random(23);
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);
            float treeLineMaxY = -120f;
            int planted = 0;
            for (int clump = 0; clump < 3000 && planted < 8200; clump++)
            {
                int a = random.Next(Around);
                float d = Mathf.Pow(Range(0f, 1f), 1.35f) * 1050f + 16f;
                var (point, _) = edges[a];
                var outward = (point - centre).normalized;
                var centreAt = point + outward * d;
                if (ForestCover.Patchiness(centreAt.x, centreAt.y) < 0.44f) continue;
                int count = random.Next(5, 22);
                for (int i = 0; i < count; i++)
                {
                    float al = a + Range(-1.6f, 1.6f);
                    float dd = d + Range(-24f, 24f);
                    var spot = OnDrawn(vertices, al, dd);
                    // Keep trees below the alpine treeline and off steep rocky valley walls.
                    if (spot.y > treeLineMaxY + TerrainNoise.SNoise(spot.x * 0.002f, spot.z * 0.002f) * 55f) continue;
                    if (DrawnNormal(vertices, al, dd).y < 0.72f) continue;
                    var tree = new GameObject("Far Tree");
                    tree.transform.SetParent(woods, false);
                    tree.transform.position = spot + Vector3.down * 1.2f;
                    tree.transform.rotation = Quaternion.Euler(0f, Range(0f, 360f), 0f);
                    tree.transform.localScale = Vector3.one * Range(1.15f, 2.35f);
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
