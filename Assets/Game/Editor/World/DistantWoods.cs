using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain.EditorTools
{
    /// <summary>
    /// The third picture of a wood. Near, every spruce is whole; past a couple of hundred metres a sparse one stands
    /// in; and from the next mountainside a tree is a few pixels tall, so a whole stretch of forest becomes two
    /// meshes of plain snowy cones instead of sixty meshes with branches cut out of a texture.
    /// </summary>
    static class DistantWoods
    {
        const int Across = 4;               // cells of the woods to a side
        const float Beyond = 620f;          // m, from the nearest side of the stretch

        struct Tree { public Matrix4x4 at; public Bounds shape; public int seed; }

        static readonly Dictionary<(int, int), List<Tree>> stretches = new();
        static Material green, white;
        static float cell;

        /// <summary>Notes where every spruce stands; call before the woods are fused.</summary>
        public static void Gather(Transform woods, float cellSize)
        {
            stretches.Clear();
            green = white = null;
            cell = cellSize;
            foreach (var renderer in woods.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!WorldBuilder.IsInstancedTree(renderer)) continue;
                foreach (var material in renderer.sharedMaterials)
                {
                    if (!material) continue;
                    if (material.name == "Pine") green = material;
                    else if (material.name == "TreeSnow") white = material;
                }
                var middle = renderer.bounds.center;
                var key = (Mathf.FloorToInt(Mathf.Floor(middle.x / cell) / Across), Mathf.FloorToInt(Mathf.Floor(middle.z / cell) / Across));
                if (!stretches.TryGetValue(key, out var list)) stretches[key] = list = new List<Tree>();
                list.Add(new Tree { at = renderer.localToWorldMatrix, shape = renderer.GetComponent<MeshFilter>().sharedMesh.bounds, seed = list.Count });
            }
        }

        /// <summary>Builds the far stretches and ties each to the fused cells it takes the place of.</summary>
        public static int Build(string folder)
        {
            if (!green || !white || stretches.Count == 0) return 0;
            var fused = GameObject.Find("Trees (merged)");
            if (!fused) return 0;
            var covered = new Dictionary<(int, int), List<Renderer>>();
            foreach (var renderer in fused.GetComponentsInChildren<MeshRenderer>(true))
            {
                var name = renderer.name.Split(' ');        // "Trees far <x> <z>"
                if (name.Length != 4 || name[1] != "far") continue;
                var key = (Mathf.FloorToInt(int.Parse(name[2]) / (float)Across), Mathf.FloorToInt(int.Parse(name[3]) / (float)Across));
                if (!covered.TryGetValue(key, out var list)) covered[key] = list = new List<Renderer>();
                list.Add(renderer);
            }

            string path = $"{folder}/DistantWoods.asset";
            AssetDatabase.DeleteAsset(path);
            var parent = new GameObject("Distant Woods").transform;
            bool first = true;
            int made = 0;
            foreach (var pair in stretches)
            {
                if (!covered.TryGetValue(pair.Key, out var covers)) continue;
                var bounds = covers[0].bounds;
                foreach (var renderer in covers) bounds.Encapsulate(renderer.bounds);
                var drawn = new List<Renderer>();
                foreach (bool snow in new[] { false, true })
                {
                    var mesh = Cones(pair.Value, snow);
                    mesh.name = $"Distant {(snow ? "snow" : "woods")} {pair.Key.Item1} {pair.Key.Item2}";
                    MeshUtility.SetMeshCompression(mesh, ModelImporterMeshCompression.Low);
                    if (first) AssetDatabase.CreateAsset(mesh, path);
                    else AssetDatabase.AddObjectToAsset(mesh, path);
                    first = false;
                    var go = new GameObject(mesh.name) { isStatic = true };
                    go.transform.SetParent(parent, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var picture = go.AddComponent<MeshRenderer>();
                    picture.sharedMaterial = snow ? white : green;
                    picture.shadowCastingMode = ShadowCastingMode.Off;
                    picture.enabled = false;        // until the culler has looked
                    drawn.Add(picture);
                    made++;
                }
                StaticMerger.Stretch(bounds, Beyond, drawn, covers);
            }
            stretches.Clear();
            return made;
        }

        /// <summary>Two tiers of boughs to a tree, or the snow lying on them.</summary>
        static Mesh Cones(List<Tree> trees, bool snow)
        {
            const int Sides = 5;
            var corners = new List<Vector3>(trees.Count * 12);
            var normals = new List<Vector3>(trees.Count * 12);
            var triples = new List<int>(trees.Count * 30);
            foreach (var tree in trees)
            {
                float top = tree.shape.max.y, wide = Mathf.Min(tree.shape.extents.x, tree.shape.extents.z) * 0.86f;
                for (int tier = 0; tier < 2; tier++)
                {
                    float low = top * (tier == 0 ? 0.13f : 0.46f), high = top * (tier == 0 ? 0.74f : 1f);
                    float radius = wide * (tier == 0 ? 1f : 0.62f);
                    if (snow)
                    {
                        // Lies on the upper part of the tier, a little proud of it.
                        low = Mathf.Lerp(low, high, 0.36f);
                        high += top * 0.012f;
                        radius *= 0.69f;
                    }
                    int start = corners.Count;
                    float slope = radius / Mathf.Max(0.1f, high - low);
                    for (int i = 0; i < Sides; i++)
                    {
                        float a = (i + tier * 0.5f + tree.seed * 0.37f) * Mathf.PI * 2f / Sides;
                        var way = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                        corners.Add(tree.at.MultiplyPoint3x4(way * radius + Vector3.up * (low + (i % 2 == 0 ? -0.03f : 0.02f) * top)));
                        normals.Add(tree.at.MultiplyVector(way + Vector3.up * slope).normalized);
                    }
                    corners.Add(tree.at.MultiplyPoint3x4(Vector3.up * high));
                    normals.Add(Vector3.up);
                    for (int i = 0; i < Sides; i++)
                    {
                        triples.Add(start + i);
                        triples.Add(start + Sides);
                        triples.Add(start + (i + 1) % Sides);
                    }
                }
            }
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(corners);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triples, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
