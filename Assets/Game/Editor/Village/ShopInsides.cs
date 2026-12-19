using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// What is behind the windows of the village: every house has real furnished rooms that suit its name, one a storey, seen
    /// through all the windows of that storey alike (ShopPortal and ShopRoom). Houses are noted as they are built and the
    /// rooms made at the end, when there are people to put in them.
    /// </summary>
    public static partial class ShopInsides
    {
        class Storey { public Matrix4x4 toWorld; public string shop; public bool ground; public int floor, number; public float w, d, h; public List<(Vector3 at, Vector3 way, Vector2 size)> panes = new(); }

        const float Seen = 62f;
        static readonly List<Storey> storeys = new();
        static RoomMesh m;
        static float W, D, H;       // the room: x -W/2..W/2, z -D/2 (back) .. D/2 (the street), y 0..H
        static System.Random dice;
        static readonly List<(Vector3 at, float yaw, int look, int pose)> people = new();

        public static void Begin() { storeys.Clear(); casino = null; }
        static Storey casino;       // its windows only: the room behind them is the real one

        /// <summary>Notes a finished house: its windows, and the storeys they light. floors: foot and head of each storey.</summary>
        public static void House(Transform house, string key, Material window, float width, float depth, float midZ, params (float low, float high)[] floors)
        {
            var mine = new List<Storey>();
            for (int i = 0; i < floors.Length; i++)
                mine.Add(new Storey
                {
                    toWorld = house.localToWorldMatrix * Matrix4x4.Translate(new Vector3(0f, floors[i].low, midZ)), shop = floors[i].low > 4f && floors[i].high - floors[i].low < 2.45f ? key + "~" : key, ground = i == 0, floor = i,
                    number = storeys.Count + i, w = width, d = depth, h = floors[i].high - floors[i].low
                });
            foreach (var pane in house.GetComponentsInChildren<MeshRenderer>())
            {
                if (pane.sharedMaterial != window) continue;
                var box = pane.transform;
                var at = house.InverseTransformPoint(box.position + box.forward * (box.lossyScale.z * 0.5f + 0.006f));
                foreach (var storey in mine)
                {
                    float low = floors[storey.floor].low, high = floors[storey.floor].high, half = box.lossyScale.y * 0.5f;
                    if (at.y - half < low - 0.12f || at.y + half > high + 0.2f) continue;
                    storey.panes.Add((at - new Vector3(0f, low, midZ), house.InverseTransformDirection(box.forward), new Vector2(box.lossyScale.x, box.lossyScale.y)));
                    break;
                }
            }
            foreach (var storey in mine) if (storey.panes.Count > 0) storeys.Add(storey);
        }

        public static int Build(string folder, NpcCrowd crowd)
        {
            var root = new GameObject("Shop Insides").transform;
            string path = $"{folder}/ShopInsides.asset";
            AssetDatabase.DeleteAsset(path);
            var inside = Keep(folder, "ShopRoom", "Mountain/ShopRoom");
            var portal = Keep(folder, "ShopPortal", "Mountain/ShopPortal");
            var clear = Keep(folder, "ShopClear", "Mountain/ShopClear");
            var glass = Keep(folder, "ShopGlass", "Mountain/ShopGlass");
            bool first = true;
            int corners = 0;
            foreach (var s in storeys)
            {
                m = new RoomMesh(); W = s.w; D = s.d; H = s.h;
                dice = new System.Random(s.number * 37 + 11);
                people.Clear();
                if (s.ground) Furnish(s.shop); else Upstairs(s.shop, s.floor);
                m.Home();
                foreach (var (at, yaw, look, pose) in people) Person(crowd, at, yaw, look, pose);
                var light = new List<(Vector3, Vector3, float)>();
                foreach (var (at, way, size) in s.panes)
                {
                    int parts = Mathf.Max(1, Mathf.RoundToInt(size.x / 1.4f));
                    var across = Vector3.Cross(Vector3.up, way);
                    for (int i = 0; i < parts; i++) light.Add((at + across * (size.x * ((i + 0.5f) / parts - 0.5f)), way, size.x * size.y / parts));
                }
                var mesh = m.Finish($"Room {s.shop} {s.floor}", s.toWorld, light, 0.2f, new Vector3(W, H, D));
                corners += mesh.vertexCount;
                var panes = Panes(s, 0f);
                var sheet = Panes(s, 0.004f);
                panes.name = "Pane"; sheet.name = "Glass";
                var shown = new List<Renderer>();
                foreach (var (one, material) in new[] { (mesh, inside), (panes, portal), (sheet, glass) })
                {
                    if (first) { AssetDatabase.CreateAsset(one, path); first = false; } else AssetDatabase.AddObjectToAsset(one, path);
                    var go = new GameObject(one.name) { isStatic = true };
                    go.transform.SetParent(root, false);
                    go.AddComponent<MeshFilter>().sharedMesh = one;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterials = material == portal ? new[] { portal, clear } : new[] { material };
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    shown.Add(r);
                }
                StaticMerger.Cull(panes.bounds, shown, Seen);
            }
            Debug.Log($"Shop insides: {storeys.Count} rooms, {corners} corners");
            return storeys.Count;
        }

        /// <summary>Draws one room on its own, seen through glass as wide as its wall: a quick look while furnishing.</summary>
        public static int Preview(string shop, float w, float d, float h, int floor, NpcCrowd crowd, string png, float night)
        {
            m = new RoomMesh(); W = w; D = d; H = h; dice = new System.Random(11); people.Clear();
            if (floor == 0) Furnish(shop); else Upstairs(shop, floor);
            m.Home();
            int own = m.Vertices;
            foreach (var (at, yaw, look, pose) in people) Person(crowd, at, yaw, look, pose);
            var place = new Vector3(0f, -2500f, 0f);
            var light = new List<(Vector3, Vector3, float)>();
            for (int i = 0; i < 5; i++) light.Add((new Vector3((i - 2) * w * 0.2f, h * 0.5f, d * 0.5f), Vector3.forward, w * 0.2f * h * 0.8f));
            var mesh = m.Finish(shop, Matrix4x4.Translate(place), light, 0.2f, new Vector3(w, h, d));
            var go = new GameObject("Preview");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var material = new Material(Shader.Find("Mountain/ShopRoom"));
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            var storey = new Storey { toWorld = Matrix4x4.Translate(place) };
            storey.panes.Add((new Vector3(0f, h * 0.5f, d * 0.5f), Vector3.forward, new Vector2(w, h)));
            var pane = new GameObject("Pane"); pane.AddComponent<MeshFilter>().sharedMesh = Panes(storey, 0f);
            pane.AddComponent<MeshRenderer>().sharedMaterials = new[] { new Material(Shader.Find("Mountain/ShopPortal")), new Material(Shader.Find("Mountain/ShopClear")) };
            var eye = new GameObject("Eye").AddComponent<Camera>();
            float back = Mathf.Max(h * 0.5f / Mathf.Tan(21f * Mathf.Deg2Rad), w * 0.5f / Mathf.Tan(21f * Mathf.Deg2Rad) / 1.9f) * 0.96f;
            eye.transform.SetPositionAndRotation(place + new Vector3(0f, h * 0.55f, d * 0.5f + back), Quaternion.Euler(2f, 180f, 0f));
            eye.fieldOfView = 42f; eye.farClipPlane = 60f; eye.clearFlags = CameraClearFlags.SolidColor; eye.backgroundColor = Color.gray;
            float before = Shader.GetGlobalFloat("_MountainNight");
            Shader.SetGlobalFloat("_MountainNight", night);
            var target = new RenderTexture(1140, 600, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            eye.targetTexture = target; eye.Render();
            RenderTexture.active = target;
            var picture = new Texture2D(1140, 600, TextureFormat.RGB24, false); picture.ReadPixels(new Rect(0, 0, 1140, 600), 0, 0); picture.Apply();
            RenderTexture.active = null;
            System.IO.File.WriteAllBytes(png, picture.EncodeToJPG(88));
            Shader.SetGlobalFloat("_MountainNight", before);
            eye.targetTexture = null;
            foreach (var o in new Object[] { eye.gameObject, pane, go, material, target, picture }) Object.DestroyImmediate(o);
            return own * 1000 + (mesh.vertexCount - own) / 1000;
        }

        /// <summary>Cuts real openings where the casino's windows are, through everything named Cut, so one looks into the room itself.</summary>
        public static void OpenCasino(Transform hall, Material window, float halfWidth, float halfDepth, float ceiling)
        {
            casino = new Storey { toWorld = hall.localToWorldMatrix };
            var holes = new List<Bounds>(); var sides = new List<bool>();
            foreach (var pane in hall.GetComponentsInChildren<MeshRenderer>())
            {
                if (pane.sharedMaterial != window) continue;
                var box = pane.transform;
                var at = hall.InverseTransformPoint(box.position);
                var way = hall.InverseTransformDirection(box.forward);
                float low = at.y - box.lossyScale.y * 0.5f, high = at.y + box.lossyScale.y * 0.5f;
                bool side = Mathf.Abs(way.x) > 0.5f;
                float across = box.lossyScale.x;
                if (low > ceiling - 0.5f || high < 0.2f || (side ? Mathf.Abs(at.x) < halfWidth - 0.3f : Mathf.Abs(at.z) < halfDepth - 0.3f)) continue;
                if (high > ceiling)
                {
                    // Over the ceiling the pane is dark.
                    box.position += Vector3.up * ((ceiling + high) * 0.5f - at.y);
                    box.localScale = new Vector3(box.localScale.x, high - ceiling, box.localScale.z);
                    pane.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GetAssetPath(window).Replace("WindowGlow", "Dark")) ?? window;
                    high = ceiling;
                }
                else Object.DestroyImmediate(box.gameObject);
                at.y = (low + high) * 0.5f;
                var size = new Vector2(across, high - low);
                casino.panes.Add((at + way * 0.03f, way, size));
                holes.Add(new Bounds(at, side ? new Vector3(1.4f, size.y, size.x) : new Vector3(size.x, size.y, 1.4f)));
                sides.Add(side);
            }
            foreach (var part in hall.GetComponentsInChildren<MeshRenderer>())
            {
                if (part.name != "Cut") continue;
                var mesh = part.GetComponent<MeshFilter>().sharedMesh.bounds;
                var by = hall.worldToLocalMatrix * part.transform.localToWorldMatrix;
                var pieces = new List<Bounds> { new(by.MultiplyPoint3x4(mesh.center), Vector3.Scale(mesh.size, by.lossyScale)) };
                bool cut = false;
                for (int h = 0; h < holes.Count; h++)
                {
                    var hole = holes[h];
                    var next = new List<Bounds>();
                    foreach (var piece in pieces)
                    {
                        if (!piece.Intersects(hole)) { next.Add(piece); continue; }
                        cut = true;
                        int along = sides[h] ? 2 : 0;
                        Vector3 lo = piece.min, hi = piece.max;
                        void Keep(float a0, float a1, float y0, float y1)
                        {
                            if (a1 - a0 < 0.004f || y1 - y0 < 0.004f) return;
                            Vector3 a = lo, b = hi; a[along] = a0; b[along] = a1; a.y = y0; b.y = y1;
                            var part_ = new Bounds(); part_.SetMinMax(a, b); next.Add(part_);
                        }
                        float l = Mathf.Max(lo[along], hole.min[along]), r = Mathf.Min(hi[along], hole.max[along]);
                        Keep(lo[along], l, lo.y, hi.y); Keep(r, hi[along], lo.y, hi.y);
                        Keep(l, r, lo.y, hole.min.y); Keep(l, r, hole.max.y, hi.y);
                    }
                    pieces = next;
                }
                if (!cut) continue;
                foreach (var piece in pieces) VillageBuilder.Piece(part.transform.parent, part.sharedMaterial, part.transform.parent.InverseTransformPoint(hall.TransformPoint(piece.center)), piece.size);
                Object.DestroyImmediate(part.gameObject);
            }
        }

        /// <summary>The casino's glass: clear near by, the painted rooms of the other windows from farther off. Before WindowRooms.</summary>
        public static void GlazeCasino(string folder, Bounds room, float seen)
        {
            if (casino == null || casino.panes.Count == 0) return;
            Renderer Sheet(string name, Material material)
            {
                var go = new GameObject(name) { isStatic = true };
                go.AddComponent<MeshFilter>().sharedMesh = Panes(casino, 0f);
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = material; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                return r;
            }
            StaticMerger.Cull(room, new[] { Sheet("Casino Glass", Keep(folder, "ShopGlass", "Mountain/ShopGlass")) }, seen,
                              new[] { Sheet("Casino Far Windows", AssetDatabase.LoadAssetAtPath<Material>($"{folder}/WindowGlow.mat")) });
        }

        static Material Keep(string folder, string name, string shader)
        {
            string path = $"{folder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material) AssetDatabase.CreateAsset(material = new Material(Shader.Find(shader)), path);
            material.shader = Shader.Find(shader);
            material.renderQueue = -1;
            return material;
        }

        static Mesh Panes(Storey s, float proud)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            foreach (var (at, way, size) in s.panes)
            {
                var across = Vector3.Cross(Vector3.up, way) * (size.x * 0.5f);
                var up = Vector3.up * (size.y * 0.5f);
                int from = v.Count;
                foreach (var corner in new[] { -across - up, across - up, -across + up, across + up })
                {
                    v.Add(s.toWorld.MultiplyPoint3x4(at + corner + way * proud));
                    n.Add(s.toWorld.MultiplyVector(way).normalized);
                }
                // Facing out, whichever way round the corners ran.
                bool right = Vector3.Dot(Vector3.Cross(v[from + 2] - v[from], v[from + 1] - v[from]), n[from]) > 0f;
                t.AddRange(right ? new[] { from, from + 2, from + 1, from + 1, from + 2, from + 3 } : new[] { from, from + 1, from + 2, from + 1, from + 3, from + 2 });
            }
            var mesh = new Mesh();
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Someone in the room: one of the crowd's own figures, posed once and kept still.</summary>
        static void Person(NpcCrowd crowd, Vector3 at, float yaw, int look, int pose)
        {
            if (!crowd || !crowd.template) return;
            var stand = new GameObject("Posing").transform;
            stand.position = new Vector3(0f, -3000f, 0f);
            try
            {
                var puppet = crowd.MakePuppet(stand, look);
                puppet.Pose(pose == 1 ? new PoseInput { Sit = 1f } : default, MoveKind.Walk, 0f);
                var by = Matrix4x4.TRS(at, Quaternion.Euler(0f, yaw, 0f), Vector3.one) * stand.worldToLocalMatrix;
                foreach (var r in stand.GetComponentsInChildren<Renderer>(false))
                {
                    if (!r.enabled || r.sharedMaterials.Length == 0 || r is ParticleSystemRenderer) continue;
                    if (r.name.Contains("brows") || r.name.Contains("lashes")) continue;
                    // Indoors the pack, the goggles and the helmet are off; a knitted hat stays on.
                    string worn = r.transform.parent.name;
                    if (worn is "Backpack" or "GearGoggles") continue;
                    if (worn == "GearHelmet")
                    {
                        if (!r.name.StartsWith("Helmet")) continue;
                        var head = r.bounds;
                        var crown = by.MultiplyPoint3x4(new Vector3(head.center.x, head.max.y - 0.165f, head.center.z));
                        var wool = bright[look % bright.Length];
                        m.At(crown, Quaternion.Euler(-9f, yaw, 0f), new Vector3(0.94f, 1f, 1.12f));
                        m.Lathe(Vector3.zero, 16, wool, RoomMesh.Look.Stripes, 0.094f, -0.012f, 0.107f, 0f, 0.107f, 0.04f, 0.099f, 0.044f, 0.094f, 0.085f, 0.07f, 0.13f, 0.034f, 0.155f, 0f, 0.162f);
                        m.Home();
                        continue;
                    }
                    Mesh mesh; bool own = false; Matrix4x4 local = r.transform.localToWorldMatrix;
                    if (r is SkinnedMeshRenderer skin) { mesh = new Mesh(); skin.BakeMesh(mesh, true); own = true; }
                    else if (r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh) mesh = f.sharedMesh;
                    else continue;
                    if (!own && mesh.vertexCount > 300 && RockModels.Reduced(mesh, 0.16f) is Mesh plain && plain) mesh = plain;
                    var mv = mesh.vertices; var mn = mesh.normals;
                    for (int sub = 0; sub < mesh.subMeshCount && sub < r.sharedMaterials.Length; sub++)
                    {
                        var material = r.sharedMaterials[sub];
                        if (!material) continue;
                        // Only the corners this part uses.
                        var used = new Dictionary<int, int>(); var pv = new List<Vector3>(); var pn = new List<Vector3>(); var tri = mesh.GetTriangles(sub);
                        for (int i = 0; i < tri.Length; i++)
                        {
                            if (!used.TryGetValue(tri[i], out int to)) { used[tri[i]] = to = pv.Count; pv.Add(mv[tri[i]]); pn.Add(mn[tri[i]]); }
                            tri[i] = to;
                        }
                        var c = material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : Color.gray;
                        if (material.name.Contains("Skin")) c = new Color(0.78f, 0.56f, 0.44f);
                        c.a = 0f;
                        m.Raw(pv.ToArray(), pn.ToArray(), tri, by * local, c);
                    }
                    if (own) Object.DestroyImmediate(mesh);
                }
            }
            finally { Object.DestroyImmediate(stand.gameObject); }
        }
    }
}
