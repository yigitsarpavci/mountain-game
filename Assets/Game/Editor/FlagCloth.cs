using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>Cloth for flags and pennants: finely divided sheets that the flag shader can ripple.</summary>
    public static class FlagCloth
    {
        const string Folder = "Assets/Game/Generated/Flags";
        static readonly Dictionary<Material, Material> materials = new();

        static string Ready()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Game/Generated")) AssetDatabase.CreateFolder("Assets/Game", "Generated");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Game/Generated", "Flags");
            return Folder;
        }

        /// <summary>The flag shader in the colour of another material.</summary>
        public static Material Of(Material colour)
        {
            if (materials.TryGetValue(colour, out var made) && made) return made;
            string path = $"{Ready()}/{colour.name} Cloth.mat";
            made = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!made)
            {
                made = new Material(Shader.Find("Mountain/Flag"));
                AssetDatabase.CreateAsset(made, path);
            }
            made.shader = Shader.Find("Mountain/Flag");
            made.SetColor("_BaseColor", colour.GetColor("_BaseColor"));
            made.enableInstancing = true;
            EditorUtility.SetDirty(made);
            return materials[colour] = made;
        }

        /// <summary>
        /// A flat sheet in the xy plane, sewn along its left edge at x = 0 of a flag that is
        /// "length" long: how free a point is goes with how far out it is.
        /// </summary>
        public static Mesh Sheet(string name, float x0, float x1, float y0, float y1, float length, float lift = 0f)
        {
            int across = Mathf.Max(3, Mathf.CeilToInt((x1 - x0) / length * 16f));
            return Save(name, across, 5, (u, v) => new Vector3(Mathf.Lerp(x0, x1, u), Mathf.Lerp(y0, y1, v), lift),
                        (p, v) => new Vector2(Mathf.Clamp01(p.x / length), v));
        }

        /// <summary>A sheet filling a unit box from -0.5 to 0.5, sewn along its left edge.</summary>
        public static Mesh Unit() => Save("Cloth Unit", 12, 5, (u, v) => new Vector3(u - 0.5f, v - 0.5f, 0f), (p, v) => new Vector2(p.x + 0.5f, v));

        /// <summary>A triangle hanging point down from a cord along its top edge.</summary>
        public static Mesh Pennant() => Save("Cloth Pennant", 4, 5,
            (u, v) => new Vector3(Mathf.Lerp(-0.17f, 0.17f, u) * (1f - v), -0.34f * v, 0f), (p, v) => new Vector2(v * 0.8f, p.x));

        static Mesh Save(string name, int across, int up, System.Func<float, float, Vector3> at, System.Func<Vector3, float, Vector2> uv)
        {
            var points = new List<Vector3>();
            var uvs = new List<Vector2>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            for (int y = 0; y <= up; y++)
                for (int x = 0; x <= across; x++)
                {
                    float v = y / (float)up;
                    var p = at(x / (float)across, v);
                    points.Add(p);
                    uvs.Add(uv(p, v));
                    normals.Add(Vector3.forward);
                }
            for (int y = 0; y < up; y++)
                for (int x = 0; x < across; x++)
                {
                    int a = y * (across + 1) + x, b = a + across + 1;
                    triangles.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
            string path = $"{Ready()}/{name}.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool fresh = !mesh;
            if (fresh) mesh = new Mesh();
            mesh.Clear();
            mesh.name = name;
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            var bounds = mesh.bounds;
            bounds.Expand(0.6f);            // it moves in the wind
            mesh.bounds = bounds;
            if (fresh) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            return mesh;
        }
    }
}
