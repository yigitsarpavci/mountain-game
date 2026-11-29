using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Fuses the pictures of things that never move into a few big meshes, one per material
    /// and square of ground, so thousands of objects cost a few hundred draws. Colliders
    /// and everything else on the objects stay where they are.
    /// </summary>
    static class StaticMerger
    {
        public static int Merge(string folder, string name, Transform root, float cellSize)
        {
            var groups = new Dictionary<(Material, int, int, ShadowCastingMode), List<CombineInstance>>();
            var done = new List<MeshRenderer>();
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(false))
            {
                // Lettering uses its own material and font texture: leave it.
                if (renderer.GetComponent<TextMesh>()) continue;
                var filter = renderer.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh) continue;
                var at = renderer.bounds.center;
                int cx = Mathf.FloorToInt(at.x / cellSize), cz = Mathf.FloorToInt(at.z / cellSize);
                var materials = renderer.sharedMaterials;
                var shadow = renderer.shadowCastingMode;
                for (int sub = 0; sub < filter.sharedMesh.subMeshCount && sub < materials.Length; sub++)
                {
                    var key = (materials[sub], cx, cz, shadow);
                    if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<CombineInstance>();
                    list.Add(new CombineInstance { mesh = filter.sharedMesh, subMeshIndex = sub, transform = renderer.transform.localToWorldMatrix });
                }
                done.Add(renderer);
            }

            var merged = new GameObject(name + " (merged)").transform;
            string path = $"{folder}/Merged-{name}.asset";
            AssetDatabase.DeleteAsset(path);
            bool first = true;
            foreach (var pair in groups)
            {
                var mesh = new Mesh { name = $"{name} {pair.Key.Item2} {pair.Key.Item3}", indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(pair.Value.ToArray(), true, true);
                mesh.RecalculateBounds();
                if (first) AssetDatabase.CreateAsset(mesh, path);
                else AssetDatabase.AddObjectToAsset(mesh, path);
                first = false;
                var go = new GameObject(mesh.name);
                go.transform.SetParent(merged, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = pair.Key.Item1;
                mr.shadowCastingMode = pair.Key.Item4;
                go.isStatic = true;
            }

            foreach (var renderer in done)
            {
                var filter = renderer.GetComponent<MeshFilter>();
                Object.DestroyImmediate(renderer);
                Object.DestroyImmediate(filter);
            }
            return groups.Count;
        }
    }
}
