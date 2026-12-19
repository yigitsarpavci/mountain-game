using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Real wooden props: Poly Haven CC0 FBX models (see Models/Scanned/LICENSE.md) loaded with
    /// their import transforms baked, oriented and pivoted on their base so map builders can
    /// scale them by bounds and StaticMerger can fuse them cleanly.
    /// </summary>
    static class PropModels
    {
        const string Root = "Assets/Game/Models/Scanned";

        /// <summary>
        /// Scanned bench mesh: width along X, height along Y (base at 0), depth along Z,
        /// backrest on -Z so the seat faces +Z. Null if the FBX is missing.
        /// </summary>
        public static Mesh LoadBench()
        {
            var mesh = LoadBaked("painted_wooden_bench", singleChild: false);
            if (!mesh) return null;
            OrientBench(mesh);
            // This scan's tall end comes out in front: turn it about so the seat faces +Z.
            var turned = mesh.vertices;
            var normals = mesh.normals;
            for (int i = 0; i < turned.Length; i++) turned[i] = new Vector3(-turned[i].x, turned[i].y, -turned[i].z);
            for (int i = 0; i < normals.Length; i++) normals[i] = new Vector3(-normals[i].x, normals[i].y, -normals[i].z);
            mesh.vertices = turned;
            mesh.normals = normals;
            mesh.RecalculateBounds();
            CenterOnBase(mesh);
            return mesh;
        }

        /// <summary>
        /// One upright barrel mesh from wooden_barrels_01 (which may hold several barrels),
        /// centred on X/Z with its base at Y = 0. Null if the FBX is missing.
        /// </summary>
        public static Mesh LoadBarrel()
        {
            var mesh = LoadBaked("wooden_barrels_01", singleChild: true);
            if (!mesh) return null;
            CenterOnBase(mesh);
            return mesh;
        }

        /// <summary>Per-axis scale factor that fits <paramref name="mesh"/> bounds to <paramref name="target"/>.</summary>
        public static Vector3 ScaleTo(Mesh mesh, Vector3 target)
        {
            var size = mesh.bounds.size;
            return new Vector3(
                size.x > 1e-4f ? target.x / size.x : 1f,
                size.y > 1e-4f ? target.y / size.y : 1f,
                size.z > 1e-4f ? target.z / size.z : 1f);
        }

        static Mesh LoadBaked(string name, bool singleChild)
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

            var filters = model.GetComponentsInChildren<MeshFilter>();
            if (filters.Length == 0) return null;

            var combine = new List<CombineInstance>();
            if (singleChild)
            {
                var chosen = PickSingleUpright(filters);
                if (!chosen) return null;
                AppendSubMeshes(combine, chosen);
            }
            else
            {
                foreach (var filter in filters) AppendSubMeshes(combine, filter);
            }
            if (combine.Count == 0) return null;

            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(combine.ToArray(), true, true);
            mesh.RecalculateBounds();
            return mesh;
        }

        static void AppendSubMeshes(List<CombineInstance> combine, MeshFilter filter)
        {
            var source = filter.sharedMesh;
            if (!source) return;
            // localToWorldMatrix on the imported prefab asset bakes both the root FBX import
            // transform (e.g. Blender Z-up -> Unity Y-up rotation) and any child offset/scale.
            var matrix = filter.transform.localToWorldMatrix;
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                if (source.GetIndexCount(sub) == 0) continue;
                combine.Add(new CombineInstance { mesh = source, subMeshIndex = sub, transform = matrix });
            }
        }

        /// <summary>
        /// Picks one full upright child mesh (avoiding detached lids or lying-down duplicates),
        /// falling back to the largest child by baked bounding volume.
        /// </summary>
        static MeshFilter PickSingleUpright(MeshFilter[] filters)
        {
            MeshFilter best = null;
            bool bestUpright = false;
            float bestVolume = -1f;
            foreach (var filter in filters)
            {
                if (!filter.sharedMesh || filter.sharedMesh.vertexCount == 0) continue;
                var b = BakedBounds(filter);
                float volume = b.size.x * b.size.y * b.size.z;
                bool upright = b.size.y >= Mathf.Max(b.size.x, b.size.z) * 0.95f;
                if (best == null || (upright && !bestUpright) || (upright == bestUpright && volume > bestVolume))
                {
                    best = filter;
                    bestUpright = upright;
                    bestVolume = volume;
                }
            }
            return best;
        }

        static Bounds BakedBounds(MeshFilter filter)
        {
            var b = filter.sharedMesh.bounds;
            var m = filter.transform.localToWorldMatrix;
            var min = b.min;
            var max = b.max;
            var result = new Bounds(m.MultiplyPoint3x4(min), Vector3.zero);
            for (int i = 1; i < 8; i++)
            {
                var corner = new Vector3((i & 1) != 0 ? max.x : min.x,
                                         (i & 2) != 0 ? max.y : min.y,
                                         (i & 4) != 0 ? max.z : min.z);
                result.Encapsulate(m.MultiplyPoint3x4(corner));
            }
            return result;
        }

        /// <summary>Ensures the bench runs along X with its backrest on -Z so the seat faces +Z.</summary>
        static void OrientBench(Mesh mesh)
        {
            if (mesh.bounds.size.z > mesh.bounds.size.x)
                Rotate(mesh, Quaternion.Euler(0f, 90f, 0f));

            // Vertices in the upper backrest band sit on the back side of the bench.
            var b = mesh.bounds;
            float topY = b.min.y + b.size.y * 0.72f;
            float sumZ = 0f;
            int count = 0;
            foreach (var v in mesh.vertices)
            {
                if (v.y < topY) continue;
                sumZ += v.z - b.center.z;
                count++;
            }
            if (count > 0 && sumZ > 0f)
                Rotate(mesh, Quaternion.Euler(0f, 180f, 0f));
        }

        static void Rotate(Mesh mesh, Quaternion q)
        {
            var verts = mesh.vertices;
            for (int i = 0; i < verts.Length; i++) verts[i] = q * verts[i];
            mesh.vertices = verts;

            var norms = mesh.normals;
            if (norms != null && norms.Length == verts.Length)
            {
                for (int i = 0; i < norms.Length; i++) norms[i] = q * norms[i];
                mesh.normals = norms;
            }

            var tans = mesh.tangents;
            if (tans != null && tans.Length == verts.Length)
            {
                for (int i = 0; i < tans.Length; i++)
                {
                    var dir = q * new Vector3(tans[i].x, tans[i].y, tans[i].z);
                    tans[i] = new Vector4(dir.x, dir.y, dir.z, tans[i].w);
                }
                mesh.tangents = tans;
            }

            mesh.RecalculateBounds();
        }

        static void CenterOnBase(Mesh mesh)
        {
            var b = mesh.bounds;
            var shift = new Vector3(b.center.x, b.min.y, b.center.z);
            var verts = mesh.vertices;
            for (int i = 0; i < verts.Length; i++) verts[i] -= shift;
            mesh.vertices = verts;
            mesh.RecalculateBounds();
        }
    }
}
