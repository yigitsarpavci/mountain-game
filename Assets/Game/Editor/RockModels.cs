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
        // Freestanding boulders only use closed scans; rock_face_01 is an open front-scanned cliff
        // shell loaded separately via LoadCliffFace so it is embedded only into cliff faces.
        static readonly string[] Names = { "rock_07", "rock_09", "stone_01", "boulder_01" };
        const string CliffFaceName = "rock_face_01";
        const int FarCells = 5;              // the far stand-in: a 5x5x5 grid of corners (Zirve has some 13k rocks)
        const int WantedVertices = 2600;     // each scan holds four levels of detail; take the crisp desktop LOD

        static Mesh LoadSingle(string name)
        {
            string path = $"{Root}/{name}.fbx";
            if (!File.Exists(path)) return null;
            if (AssetImporter.GetAtPath(path) is ModelImporter importer && !importer.isReadable)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!model) return null;
            // One level of detail only. All four used to be merged into one mesh, four shells
            // inside each other, and then clustered: that tore the surface into folded black shards.
            MeshFilter pick = null;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
                if (filter.sharedMesh && (!pick || Mathf.Abs(filter.sharedMesh.vertexCount - WantedVertices) < Mathf.Abs(pick.sharedMesh.vertexCount - WantedVertices)))
                    pick = filter;
            if (!pick) return null;
            var whole = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            whole.CombineMeshes(new[] { new CombineInstance { mesh = pick.sharedMesh, transform = model.transform.worldToLocalMatrix * pick.transform.localToWorldMatrix } }, true, true);
            return whole;
        }

        static readonly Dictionary<Mesh, Mesh> farOf = new();

        /// <summary>The plain stand-in drawn for a rock beyond a couple of hundred metres (the rock itself if it has none).</summary>
        public static Mesh Far(Mesh near) => farOf.TryGetValue(near, out var far) && far ? far : near;

        /// <summary>
        /// Vertex clustering: every vertex in one cell of a coarse grid becomes one, so a scan of
        /// thousands of triangles turns into a few hundred with the same outline. Nobody sees a
        /// rock's pits from this far, but 1300 of them at full detail were over five million triangles.
        /// </summary>
        public static Mesh Cluster(Mesh source, int cells)
        {
            var points = source.vertices;
            var normals = source.normals;
            var uvs = source.uv;
            bool haveN = normals.Length == points.Length, haveUv = uvs.Length == points.Length;
            var box = source.bounds;
            var key = new Dictionary<(int, int, int), int>();
            var map = new int[points.Length];
            var sum = new List<Vector3>();
            var sumN = new List<Vector3>();
            var sumUv = new List<Vector2>();
            var count = new List<int>();
            var inv = new Vector3(1f / Mathf.Max(1e-4f, box.size.x), 1f / Mathf.Max(1e-4f, box.size.y), 1f / Mathf.Max(1e-4f, box.size.z));
            for (int i = 0; i < points.Length; i++)
            {
                var rel = Vector3.Scale(points[i] - box.min, inv);
                var cell = (Mathf.Min(cells - 1, (int)(rel.x * cells)), Mathf.Min(cells - 1, (int)(rel.y * cells)), Mathf.Min(cells - 1, (int)(rel.z * cells)));
                if (!key.TryGetValue(cell, out int id)) { key[cell] = id = sum.Count; sum.Add(Vector3.zero); sumN.Add(Vector3.zero); sumUv.Add(Vector2.zero); count.Add(0); }
                map[i] = id;
                sum[id] += points[i];
                if (haveN) sumN[id] += normals[i];
                if (haveUv) sumUv[id] += uvs[i];
                count[id]++;
            }
            var vertices = new Vector3[sum.Count];
            var outNormals = new Vector3[sum.Count];
            var outUv = new Vector2[sum.Count];
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = sum[i] / count[i];
                outNormals[i] = sumN[i].sqrMagnitude > 1e-8f ? sumN[i].normalized : Vector3.up;
                outUv[i] = sumUv[i] / count[i];
            }
            var mesh = new Mesh { name = source.name + " far", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.normals = outNormals;
            if (haveUv) mesh.uv = outUv;
            mesh.subMeshCount = source.subMeshCount;
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                var tris = source.GetTriangles(sub);
                var kept = new List<int>();
                var seen = new HashSet<(int, int, int)>();
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    int x = map[tris[i]], y = map[tris[i + 1]], z = map[tris[i + 2]];
                    if (x == y || y == z || x == z) continue;
                    var sorted = new[] { x, y, z };
                    System.Array.Sort(sorted);
                    if (!seen.Add((sorted[0], sorted[1], sorted[2]))) continue;
                    kept.Add(x); kept.Add(y); kept.Add(z);
                }
                mesh.SetTriangles(kept, sub);
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// A plainer stand-in for a heavy modelled piece (snow along an eave, a clump of icicles):
        /// clustered as finely as it takes to keep an eighth (a third of the smaller ones) of its triangles. Plain meshes
        /// come back as they are, and the smallest ones as null (left out).
        /// </summary>
        public static Mesh Plainer(Mesh mesh, int minTriangles = 120)
        {
            int total = 0;
            for (int sub = 0; sub < mesh.subMeshCount; sub++) total += (int)(mesh.GetIndexCount(sub) / 3);
            // Knobs, bulbs and trim under about 40 cm are a pixel or two across from this far: not drawn at all.
            if (mesh.bounds.size.magnitude < 0.55f) return null;
            if (total < minTriangles || !mesh.isReadable) return mesh;
            return Thin(mesh, total, total >= 600 ? 0.08f : 0.3f);
        }

        /// <summary>The mesh with about this share of its triangles left (clustered); unchanged if it has few or can't be read.</summary>
        public static Mesh Reduced(Mesh mesh, float share)
        {
            if (!mesh || !mesh.isReadable) return mesh;
            int total = 0;
            for (int sub = 0; sub < mesh.subMeshCount; sub++) total += (int)(mesh.GetIndexCount(sub) / 3);
            if (total < 400) return mesh;
            var thin = Thin(mesh, total, share);
            thin.name = mesh.name + " reduced";
            return thin;
        }

        static Mesh Thin(Mesh mesh, int total, float share)
        {
            Mesh best = null;
            for (int cells = 3; cells <= 40; cells++)
            {
                var candidate = Cluster(mesh, cells);
                int left = 0;
                for (int sub = 0; sub < candidate.subMeshCount; sub++) left += (int)(candidate.GetIndexCount(sub) / 3);
                if (best) Object.DestroyImmediate(best);
                best = candidate;
                if (left >= total * share) break;
            }
            return best;
        }

        /// <summary>The decimated scanned rocks, saved under the folder; empty if the models are missing.</summary>
        public static Mesh[] Load(string folder)
        {
            var result = new List<Mesh>();
            foreach (var name in Names)
            {
                var whole = LoadSingle(name);
                if (!whole) continue;
                var small = Normalise(whole, name);
                if (small == null) continue;
                string asset = $"{folder}/Rock_{name}.asset";
                AssetDatabase.DeleteAsset(asset);
                AssetDatabase.CreateAsset(small, asset);
                var far = Cluster(small, FarCells);
                AssetDatabase.AddObjectToAsset(far, asset);
                farOf[small] = far;
                Debug.Log($"[RockModels] {name}: {whole.triangles.Length / 3} -> {small.triangles.Length / 3} triangles, far {far.triangles.Length / 3}");
                result.Add(small);
            }
            return result.ToArray();
        }

        /// <summary>
        /// Loads rock_face_01.fbx oriented upright facing +Z (width 2, height 2, back embedded
        /// at -0.55 and craggy front protruding to +0.45) for dressing jumpable cliff walls.
        /// Returns null if the scan file is missing.
        /// </summary>
        public static Mesh LoadCliffFace(string folder)
        {
            var whole = LoadSingle(CliffFaceName);
            if (!whole) return null;
            var face = NormaliseCliffFace(whole, CliffFaceName);
            if (face == null) return null;
            string asset = $"{folder}/Rock_{CliffFaceName}.asset";
            AssetDatabase.DeleteAsset(asset);
            AssetDatabase.CreateAsset(face, asset);
            Debug.Log($"[RockModels] {CliffFaceName}: {face.triangles.Length / 3} triangles (cliff face)");
            return face;
        }

        // Open scanned wall shells used to dress cliff faces (first one that exists is the "main" face).
        static readonly string[] CliffFaceNames = { "rock_face_01", "rock_face_02", "namaqualand_cliff_01", "namaqualand_cliff_02" };

        /// <summary>
        /// All available scanned cliff-wall meshes (rock_face_01/02, namaqualand_cliff_01/02), each
        /// normalised like <see cref="LoadCliffFace"/>. Empty if no scan file exists.
        /// </summary>
        public static Mesh[] LoadCliffFaces(string folder)
        {
            var result = new List<Mesh>();
            foreach (var name in CliffFaceNames)
            {
                var whole = LoadSingle(name);
                if (!whole) continue;
                var face = NormaliseCliffFace(whole, name);
                if (face == null) continue;
                string asset = $"{folder}/Rock_{name}.asset";
                AssetDatabase.DeleteAsset(asset);
                AssetDatabase.CreateAsset(face, asset);
                result.Add(face);
            }
            return result.ToArray();
        }

        static Mesh NormaliseCliffFace(Mesh source, string name)
        {
            var points = source.vertices;
            var tris = source.triangles;
            if (points.Length == 0 || tris.Length < 3) return null;

            // Area-weighted average triangle normal points straight out of the scanned front face.
            var avgN = Vector3.zero;
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                var v0 = points[tris[i]];
                var v1 = points[tris[i + 1]];
                var v2 = points[tris[i + 2]];
                avgN += Vector3.Cross(v1 - v0, v2 - v0);
            }
            if (avgN.sqrMagnitude < 1e-6f) avgN = Vector3.forward;
            avgN.Normalize();

            bool wasFlat = Mathf.Abs(avgN.y) >= 0.7f;
            Quaternion rot;
            if (wasFlat)
                rot = Quaternion.FromToRotation(avgN, Vector3.forward);
            else
                rot = Quaternion.FromToRotation(new Vector3(avgN.x, 0f, avgN.z).normalized, Vector3.forward);

            var normals = source.normals;
            bool hasNormals = normals.Length == points.Length;
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = rot * points[i];
                if (hasNormals) normals[i] = rot * normals[i];
            }

            var box = new Bounds(points[0], Vector3.zero);
            foreach (var p in points) box.Encapsulate(p);

            // If a flat-lying scan rotated upright ended up taller than wide, turn 90 deg so X is width.
            if (wasFlat && box.size.x < box.size.y * 0.75f)
            {
                var turn = Quaternion.Euler(0f, 0f, 90f);
                for (int i = 0; i < points.Length; i++)
                {
                    points[i] = turn * points[i];
                    if (hasNormals) normals[i] = turn * normals[i];
                }
                box = new Bounds(points[0], Vector3.zero);
                foreach (var p in points) box.Encapsulate(p);
            }

            float sx = box.size.x > 1e-3f ? 2f / box.size.x : 1f;
            float sy = box.size.y > 1e-3f ? 2f / box.size.y : 1f;
            float sz = box.size.z > 1e-3f ? 1f / box.size.z : 1f;
            for (int i = 0; i < points.Length; i++)
            {
                var p = points[i];
                points[i] = new Vector3((p.x - box.center.x) * sx,
                                        (p.y - box.center.y) * sy,
                                        (p.z - box.min.z) * sz - 0.55f);
                if (hasNormals)
                {
                    var n = normals[i];
                    normals[i] = new Vector3(n.x / sx, n.y / sy, n.z / sz).normalized;
                }
            }

            var mesh = new Mesh { name = "Rock " + name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.vertices = points;
            mesh.triangles = tris;
            if (hasNormals) mesh.normals = normals;
            else mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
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
