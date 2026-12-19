using System.Collections.Generic;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>Builds what the park's rails look like. The sliding itself comes from RailLayout.</summary>
    static class ParkBuilder
    {
        public static void Build(Material steel, Material paint, Material boxTop, Material leg, Material timber)
        {
            var parent = new GameObject("Park Rails").transform;
            for (int i = 0; i < RailLayout.Count; i++)
            {
                var kind = RailLayout.Kind(i);
                var path = RailLayout.Path(i);
                var root = new GameObject(RailLayout.Name(kind)).transform;
                root.SetParent(parent);
                bool wide = kind is RailKind.Box or RailKind.Table, round = kind is not (RailKind.Box or RailKind.Table);
                float half = RailLayout.HalfWidth(kind), depth = round ? half * 2f : kind == RailKind.Table ? 0.06f : 0.14f;
                var top = kind is RailKind.Log or RailKind.Table ? timber : wide ? boxTop : kind == RailKind.Tube ? paint : (i % 3) switch { 0 => steel, 1 => paint, _ => boxTop };      // seen from far off against the snow
                Sweep(root, top, path, half, depth, round, 0f);
                if (kind == RailKind.Box) Sweep(root, paint, path, half + 0.035f, 0.07f, false, depth);
                if (kind == RailKind.Table)
                {
                    foreach (float side in new[] { -0.72f, 0.72f }) Sweep(root, timber, path, 0.14f, 0.05f, false, 0.3f, side);
                    for (int p = 1; p < path.Points.Count; p += 3) Trestle(root, timber, path, p);
                    continue;
                }
                // The ends have painted legs of their own: two in one place would flicker.
                for (int p = 4; p < path.Points.Count - 1; p += 4) Leg(root, kind == RailKind.Log ? timber : leg, path.Points[p], depth);
                Leg(root, kind == RailKind.Log ? timber : paint, path.Points[path.Points.Count - 1], depth);
                Leg(root, kind == RailKind.Log ? timber : paint, path.Points[0], depth);
            }
            foreach (var (at, forward, size) in MountainShape.Map.Jumps) LipLine(parent, boxTop, at, forward, size);
            foreach (var piece in MountainShape.Map.Snow)
            {
                if (piece.Lip > 0f) { Dyed(parent, boxTop, piece, piece.Lip - 0.12f / piece.Length, 0.15f); Dyed(parent, boxTop, piece, piece.Lip - 1.1f / piece.Length, 0.07f); }
                if (piece.Knuckle > 0f) Dyed(parent, paint, piece, piece.Knuckle, 0.12f);
            }
            foreach (var (piste, distance) in MountainShape.Kickers) LipLine(parent, boxTop, MountainShape.Pistes[piste].PointAt(distance), MountainShape.Pistes[piste].DirectionAt(distance), 1f);
        }

        /// <summary>One smooth bar along the path: round, or flat with eased edges. drop: how far its top lies under the path.</summary>
        static void Sweep(Transform parent, Material material, LiftPath path, float half, float depth, bool round, float drop, float aside = 0f)
        {
            var outline = new List<Vector2>();
            if (round) for (int i = 0; i < 12; i++) { float a = i * Mathf.PI / 6f; outline.Add(new Vector2(Mathf.Sin(a) * half, Mathf.Cos(a) * half - half)); }
            else
            {
                float e = Mathf.Min(0.02f, depth * 0.3f);
                outline.AddRange(new[] { new Vector2(-half + e, 0f), new Vector2(half - e, 0f), new Vector2(half, -e), new Vector2(half, -depth + e), new Vector2(half - e, -depth), new Vector2(-half + e, -depth), new Vector2(-half, -depth + e), new Vector2(-half, -e) });
            }
            int sides = outline.Count, n = path.Points.Count;
            var v = new List<Vector3>(); var t = new List<int>();
            Vector3 Place(int p, Vector2 o)
            {
                var along = (path.Points[Mathf.Min(p + 1, n - 1)] - path.Points[Mathf.Max(p - 1, 0)]).normalized;
                var across = Vector3.Cross(Vector3.up, along).normalized;
                return path.Points[p] + across * (o.x + aside) + Vector3.Cross(along, across) * (o.y - drop);
            }
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { int at = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d); t.AddRange(new[] { at, at + 1, at + 2, at, at + 2, at + 3 }); }
            if (round)
            {
                for (int p = 0; p < n; p++) foreach (var o in outline) v.Add(Place(p, o));
                for (int p = 0; p + 1 < n; p++)
                for (int s = 0; s < sides; s++)
                {
                    int a = p * sides + s, b = p * sides + (s + 1) % sides;
                    t.AddRange(new[] { a, a + sides, b, b, a + sides, b + sides });
                }
            }
            else
                for (int p = 0; p + 1 < n; p++)
                for (int s = 0; s < sides; s++) Quad(Place(p, outline[s]), Place(p + 1, outline[s]), Place(p + 1, outline[(s + 1) % sides]), Place(p, outline[(s + 1) % sides]));
            foreach (int p in new[] { 0, n - 1 })
                for (int s = 1; s + 1 < sides; s++)
                {
                    Vector3 a = Place(p, outline[0]), b = Place(p, outline[s]), c = Place(p, outline[s + 1]);
                    if (p == 0) Quad(a, b, c, c); else Quad(a, c, b, b);
                }
            var mesh = new Mesh { name = "Park Bar" };
            mesh.SetVertices(v); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            var go = new GameObject("Bar");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        static void Trestle(Transform parent, Material material, LiftPath path, int p)
        {
            var at = path.Points[p];
            var along = path.DirectionAt(0f);
            var across = Vector3.Cross(Vector3.up, along).normalized;
            foreach (float side in new[] { -1f, 1f }) Bar(parent, material, at + across * (side * 0.22f) + Vector3.down * 0.05f, Foot(at + across * (side * 0.6f)), 0.09f, 0.05f, 0f);
            Bar(parent, material, at - across * 0.72f + Vector3.down * 0.4f, at + across * 0.72f + Vector3.down * 0.4f, 0.05f, 0.09f, 0f);
        }

        static Vector3 Foot(Vector3 at) => new(at.x, MountainShape.Height(at.x, at.z) - 0.1f, at.z);

        /// <summary>A dyed line across a shaped feature, t of the way down it.</summary>
        static void Dyed(Transform parent, Material material, SnowFeature piece, float t, float width)
        {
            var run = MountainShape.Pistes[piece.Piste];
            float half = Mathf.Max(1.2f, piece.HalfWidth - Mathf.Max(1.2f, piece.Rise * 0.95f) * 1.05f);
            int parts = Mathf.CeilToInt(half * 1.5f);
            Vector3 On(float u) { var p = ParkPlan.On(run, piece.Start + t * piece.Length, piece.Side + u); return new Vector3(p.x, MountainShape.Height(p.x, p.y) + 0.012f, p.y); }
            for (int i = 0; i < parts; i++) Bar(parent, material, On(Mathf.Lerp(-half, half, i / (float)parts)), On(Mathf.Lerp(-half, half, (i + 1f) / parts)), width, 0.02f, 0f);
        }

        /// <summary>The dyed line shapers spray along a lip, so it is seen against white.</summary>
        static void LipLine(Transform parent, Material material, Vector2 at, Vector2 forward, float size)
        {
            float half = Mathf.Lerp(3f, 6f, size) * 0.72f;
            var across = new Vector2(forward.y, -forward.x);
            Vector3 On(float u) { var p = at + across * u - forward * 0.12f; return new Vector3(p.x, MountainShape.Height(p.x, p.y) + 0.012f, p.y); }
            for (int i = 0; i < 8; i++) Bar(parent, material, On(Mathf.Lerp(-half, half, i / 8f)), On(Mathf.Lerp(-half, half, (i + 1) / 8f)), 0.14f, 0.02f, 0f);
        }

        static void Bar(Transform parent, Material material, Vector3 from, Vector3 to, float width, float depth, float drop)
        {
            var bar = PrototypeSceneBuilder.Part(PrimitiveType.Cube, parent, material, Vector3.zero, Vector3.one);
            bar.SetPositionAndRotation((from + to) * 0.5f + Vector3.up * drop, Quaternion.LookRotation(to - from));
            bar.localScale = new Vector3(width, depth, Vector3.Distance(from, to) + 0.02f);
        }

        static void Leg(Transform parent, Material material, Vector3 top, float depth)
        {
            float ground = MountainShape.Height(top.x, top.z) - 0.15f;
            float height = top.y - depth - ground;
            var leg = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, parent, material, Vector3.zero, Vector3.one);
            leg.position = new Vector3(top.x, ground + height * 0.5f, top.z);
            leg.localScale = new Vector3(0.08f, height * 0.5f, 0.08f);
        }
    }
}
