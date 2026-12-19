using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The headlamp on its elastic strap. The strap is pulled round whatever is worn (helmet, beanie or the bare head): the
    /// taut line round its outline, so it neither floats nor sinks in. Lamp and battery box come from rider_headlamp.py.
    /// </summary>
    static class HeadStrap
    {
        const int Ways = 72;
        const float HalfTall = 0.0125f, Thick = 0.0016f, FrontY = 0.078f, BackY = 0.058f;

        public static void Put(Transform root, Transform headwear, Vector3 headCentre, bool female, Material dark, Material trim, Material lens)
        {
            var low = Taut(Outline(root, headwear, headCentre, female, -HalfTall));
            var high = Taut(Outline(root, headwear, headCentre, female, HalfTall));
            var strap = Strap(low, high);
            Add(root, "Strap", strap, Vector3.zero, Quaternion.identity, dark);
            Seat(root, "Headlamp", low, high, Ways / 4, dark, trim, lens);
            Seat(root, "HeadlampBattery", low, high, Ways * 3 / 4, dark, trim, lens);
        }

        static void Seat(Transform root, string model, Vector3[] low, Vector3[] high, int way, Material dark, Material trim, Material lens)
        {
            var pattern = ClothesPattern.Load(model);
            if (pattern == null) return;
            var at = (low[way] + high[way]) * 0.5f;
            var up = (high[way] - low[way]).normalized;
            var face = Vector3.Cross(low[way + 2] - low[way - 2], up).normalized;
            if (Vector3.Dot(face, new Vector3(at.x, 0f, at.z)) < 0f) face = -face;
            var mesh = pattern.Make(model, 3, p => (int)p, Matrix4x4.identity, new int[SkinBody.Names.Length], new[] { Matrix4x4.identity }, skin: true);
            mesh.boneWeights = null;
            mesh.bindposes = null;
            Add(root, model, mesh, at + face * Thick, Quaternion.LookRotation(face, up), dark, trim, lens);
        }

        static void Add(Transform root, string name, Mesh mesh, Vector3 at, Quaternion turn, params Material[] materials)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.SetLocalPositionAndRotation(at, turn);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = materials;
        }

        static float LineY(float z) => Mathf.Lerp(BackY, FrontY, Mathf.InverseLerp(-0.1f, 0.1f, z));

        /// <summary>How far out the head and what it wears reach in every direction, where the strap's plane cuts them.</summary>
        static float[] Outline(Transform root, Transform headwear, Vector3 headCentre, bool female, float off)
        {
            var reach = new float[Ways];
            for (int i = 0; i < Ways; i++) reach[i] = 0.085f;
            void Cut(Vector3 a, Vector3 b, Vector3 c)
            {
                float da = a.y - LineY(a.z) - off, db = b.y - LineY(b.z) - off, dc = c.y - LineY(c.z) - off;
                if (da > 0f == db > 0f && db > 0f == dc > 0f) return;
                Vector3 p = default, q = default;
                int n = 0;
                void Edge(Vector3 u, Vector3 v, float du, float dv)
                {
                    if (du > 0f == dv > 0f) return;
                    var x = Vector3.Lerp(u, v, du / (du - dv));
                    if (n++ == 0) p = x; else q = x;
                }
                Edge(a, b, da, db); Edge(b, c, db, dc); Edge(c, a, dc, da);
                for (int k = 0; k <= 6; k++)
                {
                    var x = Vector3.Lerp(p, q, k / 6f);
                    float r = new Vector2(x.x, x.z).magnitude;
                    if (r > 0.17f) continue;        // a ponytail, the cord of a pom
                    int way = Mathf.RoundToInt(Mathf.Atan2(x.z, x.x) / (Mathf.PI * 2f) * Ways + Ways) % Ways;
                    reach[way] = Mathf.Max(reach[way], r);
                }
            }
            var head = ClothesPattern.Load(female ? "Female-skin-lo" : "Male-skin-lo");
            if (head != null)
                for (int t = 0; t < head.Triangles.Length; t += 3)
                    Cut(head.Vertices[head.Triangles[t]] - headCentre, head.Vertices[head.Triangles[t + 1]] - headCentre, head.Vertices[head.Triangles[t + 2]] - headCentre);
            if (headwear)
                foreach (var f in headwear.GetComponentsInChildren<MeshFilter>())
                {
                    if (!f.sharedMesh || !f.sharedMesh.isReadable || f.name.Contains("Hair") || !f.TryGetComponent(out Renderer r) || !r.enabled) continue;
                    var to = root.worldToLocalMatrix * f.transform.localToWorldMatrix;
                    var v = f.sharedMesh.vertices;
                    for (int i = 0; i < v.Length; i++) v[i] = to.MultiplyPoint3x4(v[i]);
                    var t = f.sharedMesh.triangles;
                    for (int i = 0; i < t.Length; i += 3) Cut(v[t[i]], v[t[i + 1]], v[t[i + 2]]);
                }
            for (int i = 0; i < Ways; i++) reach[i] += 0.0008f;
            return reach;
        }

        /// <summary>The shortest closed line round the outline: straight over hollows, as elastic under tension runs.</summary>
        static Vector3[] Taut(float[] reach)
        {
            var points = new Vector3[Ways];
            for (int i = 0; i < Ways; i++)
            {
                float a = i * Mathf.PI * 2f / Ways, best = reach[i];
                var way = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                for (int l = 1; l < Ways / 3; l++)
                for (int r = 1; r < Ways / 3 && l + r < Ways / 2; r++)
                {
                    int u = (i - l + Ways) % Ways, w = (i + r) % Ways;
                    float au = u * Mathf.PI * 2f / Ways, aw = w * Mathf.PI * 2f / Ways;
                    var p = new Vector2(Mathf.Cos(au), Mathf.Sin(au)) * reach[u];
                    var d = new Vector2(Mathf.Cos(aw), Mathf.Sin(aw)) * reach[w] - p;
                    float cross = way.x * d.y - way.y * d.x;
                    if (Mathf.Abs(cross) > 1e-6f) best = Mathf.Max(best, (p.x * d.y - p.y * d.x) / cross);
                }
                points[i] = new Vector3(way.x * best, 0f, way.y * best);
            }
            return points;
        }

        static Mesh Strap(Vector3[] low, Vector3[] high)
        {
            for (int i = 0; i < Ways; i++)
            {
                low[i].y = LineY(low[i].z) - HalfTall;
                high[i].y = LineY(high[i].z) + HalfTall;
            }
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            for (int i = 0; i <= Ways; i++)
            {
                Vector3 l = low[i % Ways], h = high[i % Ways];
                var ol = new Vector3(l.x, 0f, l.z).normalized * Thick;
                var oh = new Vector3(h.x, 0f, h.z).normalized * Thick;
                float u = i / (float)Ways * 8f;
                foreach (var (p, at) in new[] { (l, 0f), (l + ol, 0.06f), (h + oh, 0.94f), (h, 1f) }) { v.Add(p); uv.Add(new Vector2(u, at)); }
                if (i == Ways) break;
                for (int k = 0; k < 3; k++)
                {
                    int a = i * 4 + k;
                    t.AddRange(new[] { a, a + 1, a + 4, a + 1, a + 5, a + 4 });
                }
            }
            var mesh = new Mesh { name = "Headlamp Strap" };
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            if (Vector3.Dot(mesh.normals[Ways + 1], new Vector3(v[Ways + 1].x, 0f, v[Ways + 1].z)) < 0f)
            {
                for (int i = 0; i < t.Count; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
                mesh.SetTriangles(t, 0);
                mesh.RecalculateNormals();
            }
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
