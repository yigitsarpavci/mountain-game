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
                        (p, u, v) => new Vector2(Mathf.Clamp01(p.x / length), v), p => new Vector3(p.x, 0f, 0f), 0, length);
        }

        /// <summary>A sheet filling a unit box from -0.5 to 0.5, sewn along its left edge.</summary>
        public static Mesh Unit() => Save("Cloth Unit", 14, 6, (u, v) => new Vector3(u - 0.5f, v - 0.5f, 0f),
            (p, u, v) => new Vector2(u, v), p => new Vector3(p.x + 0.5f, 0f, 0f), 0, 1f);

        /// <summary>A sheet filling a unit box, laced to something at every edge: a banner between two posts.</summary>
        public static Mesh Banner() => Save("Cloth Banner", 36, 6, (u, v) => new Vector3(u - 0.5f, v - 0.5f, 0f),
            (p, u, v) => new Vector2(u, v), p => Vector3.zero, 2, 0f);

        /// <summary>A triangle hanging point down from a cord along its top edge.</summary>
        public static Mesh Pennant() => Save("Cloth Pennant", 4, 5,
            (u, v) => new Vector3(Mathf.Lerp(-0.17f, 0.17f, u) * (1f - v), -0.34f * v, 0f), (p, u, v) => new Vector2(v, u),
            p => new Vector3(0f, p.y, 0f), 1, 0.34f);

        static Mesh Save(string name, int across, int up, System.Func<float, float, Vector3> at, System.Func<Vector3, float, float, Vector2> uv,
                         System.Func<Vector3, Vector3> arm, int kind, float reach)
        {
            var points = new List<Vector3>();
            var uvs = new List<Vector2>();
            var normals = new List<Vector3>();
            var tangents = new List<Vector4>();     // from the sewn edge to the point; how far is in the second uv
            var sewn = new List<Vector2>();
            var triangles = new List<int>();
            // Two layers a few millimetres apart, closed round the edge and fuller at the hem. How far a point stands off the middle
            // is added to the kind in the second uv: the shader puts it there once the cloth has taken its shape in the wind.
            float body = kind == 2 ? 0.007f : kind == 1 ? 0.0025f : 0.003f;
            for (int layer = 0; layer < 2; layer++)
            for (int y = 0; y <= up; y++)
                for (int x = 0; x <= across; x++)
                {
                    bool hem = y == 0 || y == up || x == 0 || x == across;
                    float v = y / (float)up;
                    var p = at(x / (float)across, v);
                    points.Add(p);
                    uvs.Add(uv(p, x / (float)across, v));
                    var from = arm(p);
                    var way = from.sqrMagnitude > 1e-10f ? from.normalized : kind == 1 ? Vector3.down : Vector3.right;
                    tangents.Add(new Vector4(way.x, way.y, way.z, 1f));
                    sewn.Add(new Vector2(from.magnitude, kind + (layer == 0 ? body : -body) * (hem ? 1.7f : 1f)));
                    normals.Add(Vector3.forward);
                }
            int back = (across + 1) * (up + 1);
            for (int y = 0; y < up; y++)
                for (int x = 0; x < across; x++)
                {
                    int a = y * (across + 1) + x, b = a + across + 1;
                    triangles.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                    int c = a + back, d = b + back;
                    triangles.AddRange(new[] { c, c + 1, d, c + 1, d + 1, d });
                }
            void Edge(int a, int b) => triangles.AddRange(new[] { a, b, a + back, b, b + back, a + back });
            for (int x = 0; x < across; x++) { Edge(x, x + 1); Edge(up * (across + 1) + x + 1, up * (across + 1) + x); }
            for (int y = 0; y < up; y++) { Edge((y + 1) * (across + 1), y * (across + 1)); Edge(y * (across + 1) + across, (y + 1) * (across + 1) + across); }
            string path = $"{Ready()}/{name}.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool fresh = !mesh;
            if (fresh) mesh = new Mesh();
            mesh.Clear();
            mesh.name = name;
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTangents(tangents);
            mesh.SetUVs(1, sewn);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            var bounds = mesh.bounds;
            bounds.Expand(0.3f);            // it moves in the wind
            if (kind == 0)
            {
                // It may stream off to any side of its pole.
                float pole = points[0].x - arm(points[0]).x;
                bounds.Encapsulate(new Bounds(new Vector3(pole, bounds.center.y - reach * 0.35f, 0f), new Vector3(reach * 2.2f, bounds.size.y + reach * 0.7f, reach * 2.2f)));
            }
            mesh.bounds = bounds;
            if (fresh) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            return mesh;
        }
    }
}
