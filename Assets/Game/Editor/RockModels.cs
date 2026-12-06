using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Real rocks: Poly Haven photogrammetry scans (CC0, see Models/Scanned/LICENSE.md) cut
    /// down to a few thousand triangles by vertex clustering, so hundreds can stand in the
    /// world. The scanned stone texture is laid on by the Surface shader, which needs no UVs.
    /// </summary>
    public static class RockModels
    {
        const string Root = "Assets/Game/Models/Scanned";
        static readonly string[] Names = { "rock_07", "rock_09", "rock_face_01", "stone_01" };
        const int Cells = 20;       // clusters across the longest side: about 1.5k to 3k triangles

        /// <summary>The decimated scanned rocks, saved under the folder; empty if the models are missing.</summary>
        public static Mesh[] Load(string folder)
        {
            var result = new List<Mesh>();
            foreach (var name in Names)
            {
                string path = $"{Root}/{name}.fbx";
                if (!File.Exists(path)) continue;
                if (AssetImporter.GetAtPath(path) is ModelImporter importer && !importer.isReadable)
                {
                    importer.isReadable = true;
                    importer.SaveAndReimport();
                }
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!model) continue;
                var combine = new List<CombineInstance>();
                foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
                    if (filter.sharedMesh)
                        combine.Add(new CombineInstance { mesh = filter.sharedMesh, transform = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix });
                if (combine.Count == 0) continue;
                var whole = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                whole.CombineMeshes(combine.ToArray(), true, true);
                var small = Decimate(whole, name);
                if (small == null) continue;
                string asset = $"{folder}/Rock_{name}.asset";
                AssetDatabase.DeleteAsset(asset);
                AssetDatabase.CreateAsset(small, asset);
                Debug.Log($"[RockModels] {name}: {whole.triangles.Length / 3} -> {small.triangles.Length / 3} triangles");
                result.Add(small);
            }
            return result.ToArray();
        }

        static Mesh Decimate(Mesh source, string name)
        {
            var v = source.vertices;
            var t = source.triangles;
            if (v.Length == 0) return null;
            var bounds = source.bounds;
            // Up is the model's tallest-needed axis: a scan lies as it was lit, so find the flattest axis.
            float cell = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)) / Cells;
            var cluster = new Dictionary<Vector3Int, int>();
            var sum = new List<Vector3>();
            var count = new List<int>();
            var map = new int[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var key = Vector3Int.FloorToInt((v[i] - bounds.min) / cell);
                if (!cluster.TryGetValue(key, out int id))
                {
                    id = sum.Count;
                    cluster[key] = id;
                    sum.Add(Vector3.zero);
                    count.Add(0);
                }
                sum[id] += v[i];
                count[id]++;
                map[i] = id;
            }
            var points = new Vector3[sum.Count];
            for (int i = 0; i < points.Length; i++) points[i] = sum[i] / count[i];
            var tris = new List<int>();
            var seen = new HashSet<(int, int, int)>();
            for (int i = 0; i < t.Length; i += 3)
            {
                int a = map[t[i]], b = map[t[i + 1]], c = map[t[i + 2]];
                if (a == b || b == c || a == c) continue;
                var sorted = new[] { a, b, c };
                System.Array.Sort(sorted);
                if (!seen.Add((sorted[0], sorted[1], sorted[2]))) continue;
                tris.Add(a); tris.Add(b); tris.Add(c);
            }
            // Centred, a unit across, sitting a little into the ground (the builders sink it further).
            var box = new Bounds(points[0], Vector3.zero);
            foreach (var p in points) box.Encapsulate(p);
            float scale = 2f / Mathf.Max(box.size.x, box.size.z);
            for (int i = 0; i < points.Length; i++)
            {
                var p = points[i] - new Vector3(box.center.x, box.min.y, box.center.z);
                points[i] = new Vector3(p.x * scale, p.y * scale - 0.45f, p.z * scale);
            }
            var mesh = new Mesh { name = "Rock " + name };
            mesh.vertices = points;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
