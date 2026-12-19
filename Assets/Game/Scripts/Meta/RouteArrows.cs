using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain
{
    /// <summary>
    /// Arrow heads lying on the snow along the way to the next gates: evenly spaced, gliding slowly towards the
    /// gate, fading in front of the skis and far ahead. One mesh, one draw.
    /// </summary>
    public sealed class RouteArrows
    {
        public const float Spacing = 3.6f;          // m from one arrow to the next
        public const float Flow = 2.2f;             // m/s they glide along
        public const float Reach = 85f;             // m ahead of the rider the last one is seen
        const float Near = 3.5f, Lift = 0.07f;
        const int StepsPerLeg = 18, MaxArrows = 26, VertsEach = 12;

        readonly GameObject holder;
        readonly Mesh mesh;
        readonly Material material;
        readonly List<Vector3> path = new();
        readonly List<float> along = new();
        readonly List<int> leg = new();             // which gate each stretch of the path leads to
        readonly Vector3[] verts = new Vector3[MaxArrows * VertsEach];
        readonly Color[] colours = new Color[MaxArrows * VertsEach];
        float glide;
        int towards = -1;
        float nextLeg;

        public bool Shown => holder && holder.activeSelf;

        public RouteArrows(Transform parent)
        {
            holder = new GameObject("Gate Arrows");
            holder.transform.SetParent(parent, false);
            mesh = new Mesh { name = "Gate Arrows" };
            mesh.MarkDynamic();
            mesh.vertices = verts;
            var tris = new int[MaxArrows * 24];
            for (int a = 0, t = 0; a < MaxArrows; a++)
                for (int layer = 0; layer < 2; layer++)         // the dark edge first, the colour on top of it
                {
                    int v = a * VertsEach + layer * 6;          // 0 tip, 1 inner tip, 2 left, 3 left tail, 4 right, 5 right tail
                    foreach (int i in new[] { 0, 1, 3, 0, 3, 2, 0, 4, 5, 0, 5, 1 }) tris[t++] = v + i;
                }
            mesh.triangles = tris;
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            var drawn = holder.AddComponent<MeshRenderer>();
            material = new Material(Shader.Find("Mountain/GroundArrow") ?? Shader.Find("Sprites/Default")) { name = "Gate Arrows" };
            drawn.sharedMaterial = material;
            drawn.shadowCastingMode = ShadowCastingMode.Off;
            drawn.receiveShadows = false;
            holder.SetActive(false);
        }

        public void Hide() { if (holder && holder.activeSelf) holder.SetActive(false); towards = -1; }

        public void Destroy()
        {
            if (mesh) Object.Destroy(mesh);
            if (material) Object.Destroy(material);
            if (holder) Object.Destroy(holder);
        }

        /// <summary>A point on the curve that leaves a along its tangent and reaches b along its own.</summary>
        public static Vector2 Curve(Vector2 a, Vector2 leave, Vector2 b, Vector2 arrive, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return (2f * t3 - 3f * t2 + 1f) * a + (t3 - 2f * t2 + t) * leave + (3f * t2 - 2f * t3) * b + (t3 - t2) * arrive;
        }

        /// <summary>How plainly an arrow shows at a distance ahead of the rider, 0..1.</summary>
        public static float Seen(float ahead) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Near, Near + 4f, ahead)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Reach, Reach * 0.6f, ahead));

        /// <summary>Lays the arrows from the rider through gate number next and the two after it.</summary>
        public void Show(Vector3 rider, IReadOnlyList<Gate> gates, int next, float dt, GameSettings.ColorBlindMode colours)
        {
            if (gates == null || next < 0 || next >= gates.Count) { Hide(); return; }
            path.Clear(); along.Clear(); leg.Clear();
            var from = new Vector2(rider.x, rider.z);
            var first = gates[next];
            var leave = first.Centre - from;
            float total = 0f, toGate = 0f, second = 0f;
            for (int g = next; g < gates.Count && g < next + 3 && total < Reach; g++)
            {
                var gate = gates[g];
                float far = Vector2.Distance(from, gate.Centre);
                var arrive = gate.Forward.normalized * far;
                if (Vector2.Dot(arrive, gate.Centre - from) < 0f) arrive = (gate.Centre - from) * 0.5f;     // already past it: no loops
                float before = total;
                for (int i = path.Count == 0 ? 0 : 1; i <= StepsPerLeg; i++)
                {
                    var at = Curve(from, leave, gate.Centre, arrive, i / (float)StepsPerLeg);
                    var point = new Vector3(at.x, 0f, at.y);
                    if (path.Count > 0) total += Vector3.Distance(path[^1], point);
                    path.Add(point); along.Add(total); leg.Add(g);
                }
                if (g == next) toGate = total;
                else if (g == next + 1) second = total - before;
                from = gate.Centre;
                leave = g + 1 < gates.Count ? arrive.normalized * Vector2.Distance(from, gates[g + 1].Centre) : arrive;
            }
            // Counted back from the gate, so they lie still on the snow while the rider comes towards them;
            // when a gate is passed they are counted from the one after it without a jump.
            if (towards >= 0 && next == towards + 1) glide -= nextLeg;
            else if (next != towards) glide = 0f;
            towards = next;
            nextLeg = second;
            glide = Mathf.Repeat(glide + dt * Flow, Spacing);

            float start = Mathf.Repeat(toGate + glide, Spacing);
            int walk = 0;
            for (int a = 0; a < MaxArrows; a++)
            {
                float s = start + a * Spacing;
                bool on = s <= total - 0.6f && s >= 0.6f;
                float seen = on ? Seen(s) : 0f;
                int v = a * VertsEach;
                if (seen <= 0.002f)
                {
                    for (int i = 0; i < VertsEach; i++) { verts[v + i] = rider; this.colours[v + i] = Color.clear; }
                    continue;
                }
                while (walk < along.Count - 2 && along[walk + 1] < s) walk++;
                var here = Vector3.Lerp(path[walk], path[walk + 1], Mathf.InverseLerp(along[walk], along[walk + 1], s));
                var way = (path[walk + 1] - path[walk]).normalized;
                var side = new Vector3(way.z, 0f, -way.x);
                // It lies as the snow under it does: tip and both tails each on the surface.
                const float Wide = 0.78f, Long = 1.05f;
                var tip = Down(here + way * (Long * 0.5f));
                var left = Down(here - way * (Long * 0.5f) - side * Wide);
                var right = Down(here - way * (Long * 0.5f) + side * Wide);
                var colour = RouteMarkerSystem.HighContrastGateColor(gates[leg[walk + 1]].Red, colours);
                Head(v, tip, left, right, way, 0.075f, 0f, new Color(0.03f, 0.05f, 0.09f, 0.55f * seen));
                Head(v + 6, tip, left, right, way, 0f, 0.012f, new Color(colour.r, colour.g, colour.b, 0.92f * seen));
            }
            mesh.vertices = verts;
            mesh.colors = this.colours;
            mesh.bounds = new Bounds(rider, Vector3.one * (Reach * 3f));
            if (!holder.activeSelf) holder.SetActive(true);
            holder.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        }

        static Vector3 Down(Vector3 at) { at.y = SnowSurface.HeightAt(at.x, at.z) + Lift; return at; }

        /// <summary>One arrow head, grown by an edge all round.</summary>
        void Head(int v, Vector3 tip, Vector3 left, Vector3 right, Vector3 way, float edge, float up, Color colour)
        {
            const float Thick = 0.46f;
            var rise = Vector3.up * up;
            var out1 = (left - right).normalized * edge;
            var back = -(tip - (left + right) * 0.5f).normalized;
            verts[v] = tip - back * edge * 1.5f + rise;
            verts[v + 1] = tip + back * (Thick + edge) + rise;
            verts[v + 2] = left + out1 - back * edge * 0.4f + rise;
            verts[v + 3] = left + out1 + back * (Thick + edge) + rise;
            verts[v + 4] = right - out1 - back * edge * 0.4f + rise;
            verts[v + 5] = right - out1 + back * (Thick + edge) + rise;
            for (int i = 0; i < 6; i++) colours[v + i] = colour;
        }
    }
}
