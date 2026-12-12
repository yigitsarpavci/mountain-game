using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Real rocks: Poly Haven photogrammetry scans (CC0, see Models/Scanned/LICENSE.md) cut
    /// at one of their own levels of detail (about two thousand vertices), so hundreds can
    /// stand in the world. The scanned stone texture is laid on by the Surface shader, which needs no UVs.
    /// </summary>
    public static class RockModels
    {
        const string Root = "Assets/Game/Models/Scanned";
        // rock_face_01 is left out: it is an open shell (a cliff face scanned from the front),
        // and seen from the side or behind it was a black sheet hanging in the air.
        static readonly string[] Names = { "rock_07", "rock_09", "stone_01" };
        const int WantedVertices = 1800;     // each scan holds four levels of detail; take the one nearest this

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
                // One level of detail only. All four used to be merged into one mesh, four shells
                // inside each other, and then clustered: that tore the surface into folded black shards.
                MeshFilter pick = null;
                foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
                    if (filter.sharedMesh && (!pick || Mathf.Abs(filter.sharedMesh.vertexCount - WantedVertices) < Mathf.Abs(pick.sharedMesh.vertexCount - WantedVertices)))
                        pick = filter;
                if (!pick) continue;
                var whole = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                whole.CombineMeshes(new[] { new CombineInstance { mesh = pick.sharedMesh, transform = model.transform.worldToLocalMatrix * pick.transform.localToWorldMatrix } }, true, true);
                var small = Normalise(whole, name);
                if (small == null) continue;
                string asset = $"{folder}/Rock_{name}.asset";
                AssetDatabase.DeleteAsset(asset);
                AssetDatabase.CreateAsset(small, asset);
                Debug.Log($"[RockModels] {name}: {whole.triangles.Length / 3} -> {small.triangles.Length / 3} triangles");
                result.Add(small);
            }
            return result.ToArray();
        }

        /// <summary>Centred, two units across, sitting a little into the ground (the builders sink it further).</summary>
        static Mesh Normalise(Mesh source, string name)
        {
            var points = source.vertices;
            if (points.Length == 0) return null;
            var tris = new List<int>(source.triangles);
            var box = new Bounds(points[0], Vector3.zero);
            foreach (var p in points) box.Encapsulate(p);
            float scale = 2f / Mathf.Max(box.size.x, box.size.z);
            // Sunk by part of its own height: a flat slab sunk a fixed 0.45 m vanished.
            float sink = Mathf.Min(0.45f, box.size.y * scale * 0.3f);
            for (int i = 0; i < points.Length; i++)
            {
                var p = points[i] - new Vector3(box.center.x, box.min.y, box.center.z);
                points[i] = new Vector3(p.x * scale, p.y * scale - sink, p.z * scale);
            }
            var mesh = new Mesh { name = "Rock " + name };
            mesh.vertices = points;
            mesh.triangles = tris.ToArray();
            var normals = source.normals;
            if (normals.Length == points.Length) mesh.normals = normals;       // the scan's own, smooth across its UV seams
            else mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
