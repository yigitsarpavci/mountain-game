using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Gathers everything in one room behind a window into a single mesh: colour and surface in the corners, and the light of
    /// its lamps and windows, shadows and all, worked out once here. Drawing it then costs next to nothing.
    /// </summary>
    class RoomMesh
    {
        public enum Look { Plain, Planks, Tiles, Stone, Cloth, Stripes, Print, Shiny, Check }

        readonly List<Vector3> v = new(), n = new();
        readonly List<Color> colour = new();
        readonly List<Vector4> surface = new();
        readonly List<int> t = new();
        readonly List<(Vector3 at, Color light)> lamps = new();
        Matrix4x4 place = Matrix4x4.identity;
        public int Vertices => v.Count;

        static readonly Dictionary<string, (Vector3[] v, Vector3[] n, int[] t)> models = new();

        public static Color C(float r, float g, float b) => new(r, g, b, 0f);
        public static Color Lit(float r, float g, float b, float power = 1f) => new(r, g, b, power);

        /// <summary>What follows is built in a space of its own, standing at a point of the room and turned.</summary>
        public RoomMesh At(float x, float y, float z, float yaw = 0f, float scale = 1f)
        {
            place = Matrix4x4.TRS(new Vector3(x, y, z), Quaternion.Euler(0f, yaw, 0f), Vector3.one * scale);
            return this;
        }

        public RoomMesh At(Vector3 at, Quaternion turn, Vector3 scale) { place = Matrix4x4.TRS(at, turn, scale); return this; }
        public RoomMesh Home() { place = Matrix4x4.identity; return this; }

        int Add(Vector3 p, Vector3 normal, Color c, Vector4 s)
        {
            v.Add(place.MultiplyPoint3x4(p));
            n.Add(place.MultiplyVector(normal).normalized);
            colour.Add(c);
            surface.Add(s);
            return v.Count - 1;
        }

        /// <summary>A flat piece from a corner along two edges, cut fine enough to hold a shadow.</summary>
        public void Sheet(Vector3 corner, Vector3 u, Vector3 w, Color c, Look look = Look.Plain, float grid = 0.45f, float seed = 0f)
        {
            float lu = u.magnitude, lw = w.magnitude;
            if (lu < 1e-4f || lw < 1e-4f) return;
            int nu = Mathf.Clamp(Mathf.CeilToInt(lu / grid), 1, 60), nw = Mathf.Clamp(Mathf.CeilToInt(lw / grid), 1, 60);
            var normal = Vector3.Cross(w, u).normalized;
            int from = v.Count;
            for (int j = 0; j <= nw; j++)
            for (int i = 0; i <= nu; i++)
                Add(corner + u * (i / (float)nu) + w * (j / (float)nw), normal, c, new Vector4(lu * i / nu, lw * j / nw, (float)look, seed));
            for (int j = 0; j < nw; j++)
            for (int i = 0; i < nu; i++)
            {
                int a = from + j * (nu + 1) + i, b = a + 1, d = a + nu + 1;
                t.Add(a); t.Add(d); t.Add(b); t.Add(b); t.Add(d); t.Add(d + 1);
            }
        }

        public void Box(Vector3 middle, Vector3 size, Color c, Look look = Look.Plain, float grid = 0.6f)
        {
            Vector3 h = size * 0.5f, x = Vector3.right * size.x, y = Vector3.up * size.y, z = Vector3.forward * size.z;
            float seed = Mathf.Repeat(middle.x * 3.7f + middle.z * 5.3f + middle.y, 7f);
            Sheet(middle + new Vector3(h.x, -h.y, h.z), -x, y, c, look, grid, seed);      // toward the glass
            Sheet(middle + new Vector3(-h.x, -h.y, -h.z), x, y, c, look, grid, seed);
            Sheet(middle + new Vector3(-h.x, -h.y, h.z), -z, y, c, look, grid, seed);
            Sheet(middle + new Vector3(h.x, -h.y, -h.z), z, y, c, look, grid, seed);
            Sheet(middle + new Vector3(-h.x, h.y, -h.z), x, z, c, look, grid, seed);
            if (middle.y - h.y > 0.04f) Sheet(middle + new Vector3(h.x, -h.y, -h.z), -x, z, c, look, grid, seed);
        }

        public void Box(float x, float y, float z, float sx, float sy, float sz, Color c, Look look = Look.Plain) =>
            Box(new Vector3(x, y, z), new Vector3(sx, sy, sz), c, look);

        /// <summary>Turned on a lathe: pairs of radius and height, from the foot up.</summary>
        public void Lathe(Vector3 foot, int sides, Color c, Look look, params float[] rh)
        {
            int rings = rh.Length / 2;
            for (int k = 0; k + 1 < rings; k++)
            {
                float r0 = rh[k * 2], y0 = rh[k * 2 + 1], r1 = rh[k * 2 + 2], y1 = rh[k * 2 + 3];
                int from = v.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    var d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    var normal = (d * (y1 - y0) + Vector3.up * (r0 - r1)).normalized;
                    Add(foot + d * r0 + Vector3.up * y0, normal, c, new Vector4(a * Mathf.Max(r0, r1), y0, (float)look, 0f));
                    Add(foot + d * r1 + Vector3.up * y1, normal, c, new Vector4(a * Mathf.Max(r0, r1), y1, (float)look, 0f));
                }
                for (int i = 0; i < sides; i++)
                {
                    int a = from + i * 2;
                    t.Add(a); t.Add(a + 2); t.Add(a + 1); t.Add(a + 1); t.Add(a + 2); t.Add(a + 3);
                }
            }
        }

        public void Post(float x, float y, float z, float r, float h, Color c, Look look = Look.Plain, int sides = 10) =>
            Lathe(new Vector3(x, y, z), sides, c, look, r, 0f, r, h, 0f, h + 0.0005f);

        public void Ball(Vector3 at, float r, Color c, float tall = 1f, int sides = 10)
        {
            int rings = r < 0.07f ? 5 : 7;
            if (r < 0.07f) sides = Mathf.Min(sides, 7);
            var rh = new float[rings * 2];
            for (int i = 0; i < rings; i++) { float a = -Mathf.PI * 0.5f + i * Mathf.PI / (rings - 1); rh[i * 2] = Mathf.Cos(a) * r; rh[i * 2 + 1] = Mathf.Sin(a) * r * tall; }
            Lathe(at, sides, c, Look.Plain, rh);
        }

        /// <summary>A bar between two points.</summary>
        public void Bar(Vector3 a, Vector3 b, float thick, Color c, Look look = Look.Plain)
        {
            var keep = place;
            place = keep * Matrix4x4.TRS(a, Quaternion.FromToRotation(Vector3.up, b - a), Vector3.one);
            Lathe(Vector3.zero, 7, c, look, thick, 0f, thick, (b - a).magnitude);
            place = keep;
        }

        /// <summary>A flat shape cut from thick stuff, its outline given going round to the right as seen from the glass.</summary>
        public void Cut(Vector3 at, float thick, float plump, Color c, Look look, params float[] xy)
        {
            int k = xy.Length / 2;
            var middle = Vector2.zero;
            for (int i = 0; i < k; i++) middle += new Vector2(xy[i * 2], xy[i * 2 + 1]) / k;
            for (int i = 0; i < k; i++)
            {
                Vector2 a = new(xy[i * 2], xy[i * 2 + 1]), b = new(xy[(i + 1) % k * 2], xy[(i + 1) % k * 2 + 1]);
                foreach (float s in new[] { 1f, -1f })
                {
                    var na = (Vector3.forward * s + (Vector3)(a - middle).normalized * 0.6f).normalized;
                    var nb = (Vector3.forward * s + (Vector3)(b - middle).normalized * 0.6f).normalized;
                    int o = Add(at + (Vector3)middle + Vector3.forward * (s * (thick + plump)), Vector3.forward * s, c, new Vector4(middle.x, middle.y, (float)look, 0f));
                    int p = Add(at + (Vector3)a + Vector3.forward * (s * thick), na, c, new Vector4(a.x, a.y, (float)look, 0f));
                    int q = Add(at + (Vector3)b + Vector3.forward * (s * thick), nb, c, new Vector4(b.x, b.y, (float)look, 0f));
                    Face(o, p, q, Vector3.forward * s);
                }
                var side = (Vector3)(new Vector2((b - a).y, -(b - a).x)).normalized;
                if (Vector3.Dot(side, (a + b) * 0.5f - middle) < 0f) side = -side;
                int e = Add(at + (Vector3)a + Vector3.forward * thick, side, c, new Vector4(0f, 0f, (float)look, 0f)), f = Add(at + (Vector3)b + Vector3.forward * thick, side, c, new Vector4(0.1f, 0f, (float)look, 0f));
                int g = Add(at + (Vector3)a - Vector3.forward * thick, side, c, new Vector4(0f, 0.1f, (float)look, 0f)), h = Add(at + (Vector3)b - Vector3.forward * thick, side, c, new Vector4(0.1f, 0.1f, (float)look, 0f));
                Face(e, f, g, side); Face(f, h, g, side);
            }
        }

        void Face(int a, int b, int c, Vector3 toward)
        {
            var facing = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            t.Add(a);
            if (Vector3.Dot(facing, place.MultiplyVector(toward)) >= 0f) { t.Add(b); t.Add(c); } else { t.Add(c); t.Add(b); }
        }

        /// <summary>One of the game's own models, in a colour. False if there is none of that name.</summary>
        public bool Model(string name, Color c, Look look = Look.Plain) => Model(name, Vector3.zero, Quaternion.identity, 1f, c, look);

        public bool Model(string name, Vector3 at, Quaternion turn, float scale, Color c, Look look = Look.Plain)
        {
            if (!models.TryGetValue(name, out var m))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Game/Models/Blender/{name}.fbx");
                var filter = go ? go.GetComponentInChildren<MeshFilter>() : null;
                if (filter)
                {
                    var mesh = filter.sharedMesh;
                    var own = filter.transform.localToWorldMatrix;
                    var mv = mesh.vertices; var mn = mesh.normals;
                    for (int i = 0; i < mv.Length; i++) { mv[i] = own.MultiplyPoint3x4(mv[i]); mn[i] = own.MultiplyVector(mn[i]).normalized; }
                    m = (mv, mn, mesh.triangles);
                }
                models[name] = m;
            }
            if (m.v == null) return false;
            Raw(m.v, m.n, m.t, Matrix4x4.TRS(at, turn, Vector3.one * scale), c, look);
            return true;
        }

        public static Bounds SizeOf(string name)
        {
            new RoomMesh().Model(name, Color.white);
            var b = new Bounds();
            if (models[name].v == null) return b;
            b = new Bounds(models[name].v[0], Vector3.zero);
            foreach (var p in models[name].v) b.Encapsulate(p);
            return b;
        }

        public void Raw(Vector3[] mv, Vector3[] mn, int[] mt, Matrix4x4 by, Color c, Look look = Look.Plain)
        {
            int from = v.Count;
            for (int i = 0; i < mv.Length; i++)
                Add(by.MultiplyPoint3x4(mv[i]), by.MultiplyVector(mn[i]), c, new Vector4(mv[i].x + mv[i].z, mv[i].y, (float)look, 0f));
            foreach (int i in mt) t.Add(from + i);
        }

        public void Lamp(float x, float y, float z, Color light) => lamps.Add((place.MultiplyPoint3x4(new Vector3(x, y, z)), light));

        /// <summary>Works out the light and makes the mesh, set where the room stands. panes: middle, outward way and size of each window, in the room's space.</summary>
        public Mesh Finish(string name, Matrix4x4 toWorld, List<(Vector3 at, Vector3 way, float area)> panes, float fill, Vector3 room)
        {
            var solid = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            solid.SetVertices(v); solid.SetTriangles(t, 0);
            var go = new GameObject("Room Light") { hideFlags = HideFlags.HideAndDontSave };
            var far = new Vector3(0f, -4000f, 0f);
            go.transform.position = far;
            var stuff = go.AddComponent<MeshCollider>();
            stuff.sharedMesh = solid;
            Physics.SyncTransforms();
            bool Clear(Vector3 a, Vector3 b)
            {
                var d = b - a; float l = d.magnitude;
                return l < 0.05f || !stuff.Raycast(new Ray(a + far, d / l), out _, l - 0.04f);
            }
            var random = new System.Random(5);
            var dome = new Vector3[14];
            for (int i = 0; i < dome.Length; i++)
            {
                float u = (i + 0.5f) / dome.Length, a = i * 2.39996f, r = Mathf.Sqrt(u);
                dome[i] = new Vector3(r * Mathf.Cos(a), r * Mathf.Sin(a), Mathf.Sqrt(1f - u));
            }
            var light = new Vector4[v.Count];
            var mean = Color.black;
            foreach (var l in lamps) mean += l.light / Mathf.Max(lamps.Count, 1);
            for (int i = 0; i < v.Count; i++)
            {
                var normal = n[i];
                var p = v[i] + normal * 0.025f;
                if (colour[i].a > 0f) { light[i] = new Vector4(1f, 1f, 1f, 0f); continue; }
                // The room's own nearness: corners, undersides and the backs of shelves are darker.
                var turn = Quaternion.LookRotation(normal);
                int open = 0;
                foreach (var d in dome) if (!stuff.Raycast(new Ray(p + far, turn * d), out _, 1.1f)) open++;
                float sky = 0.18f + 0.82f * open / dome.Length;
                Vector3 sum = new Vector3(mean.r, mean.g, mean.b) * (fill * sky);
                foreach (var (at, l) in lamps)
                {
                    int seen = 0;
                    const int Tries = 4;
                    for (int k = 0; k < Tries; k++)
                        if (Clear(p, at + new Vector3((float)random.NextDouble() - 0.5f, 0f, (float)random.NextDouble() - 0.5f) * 0.3f)) seen++;
                    if (seen == 0) continue;
                    var to = at - p; float d2 = to.sqrMagnitude;
                    float s = Mathf.Max(0f, Vector3.Dot(normal, to.normalized)) / (0.5f + d2 * 0.75f) * seen / Tries;
                    sum += new Vector3(l.r, l.g, l.b) * (s * Mathf.Lerp(0.6f, 1f, sky));
                }
                float day = 0.05f * sky;
                foreach (var (at, way, area) in panes)
                {
                    var to = at - way * 0.12f - p; float d2 = to.sqrMagnitude;
                    float facing = Mathf.Max(0f, Vector3.Dot(normal, to.normalized)) * Mathf.Max(0f, Vector3.Dot(way, to.normalized));
                    if (facing <= 0f || !Clear(p, at - way * 0.12f)) continue;
                    day += area * facing / (Mathf.PI * (d2 + 0.6f));
                }
                light[i] = new Vector4(sum.x, sum.y, sum.z, Mathf.Min(day * Mathf.Lerp(0.5f, 1f, sky), 1.2f));
            }
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(solid);

            var mesh = new Mesh { name = name, indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            var world = new Vector3[v.Count]; var facingOut = new Vector3[v.Count]; var linear = new Color[v.Count];
            for (int i = 0; i < world.Length; i++)
            {
                world[i] = toWorld.MultiplyPoint3x4(v[i]);
                facingOut[i] = toWorld.MultiplyVector(n[i]).normalized;
                float power = colour[i].a;
                linear[i] = new Color(colour[i].r, colour[i].g, colour[i].b).linear;
                linear[i].a = power;
            }
            mesh.vertices = world; mesh.normals = facingOut; mesh.SetColors(linear);
            mesh.SetUVs(0, surface); mesh.SetUVs(1, light);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            MeshUtility.Optimize(mesh);
            return mesh;
        }
    }
}
