using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// One ski as a mesh rebuilt every frame: wider at the ends (sidecut), a rounded shovel
    /// turned up at the tip and a small kick at the tail, thick underfoot and thin at the ends,
    /// tipped onto its edge, bent into an arc, and laid along the snow point by point so it
    /// cannot sink into bumps. Three surfaces, each its own material: the lacquered top sheet
    /// with bevelled top edges, the base with steel edges and sidewalls, and the binding
    /// (plate, toe piece, heel piece with its lever and brake arms).
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class SkiShape : MonoBehaviour
    {
        // 29 sections so the shovel curves smoothly; 12 corners a section (top, two bevels,
        // two sidewalls, base), each face with its own corners for crisp edges.
        const int Rows = 29, VertsPerRow = 12, BoxVertices = 24;
        // Sections whose place along the ski the rest of the game relies on: the tail spray
        // point (u = -0.857) and the boot's contact (u = -0.143), as with the old 15 sections.
        const int TailRow = 2, ContactRow = 12;
        const float Thickness = 0.03f, Clearance = 0.012f;

        // Defaults describe one ski; the snowboard uses the same shape with other sizes.
        public float halfLength = 0.9f, waistHalfWidth = 0.048f, endHalfWidth = 0.082f;
        public float mountOffset = 0.1f, tipRise = 0.13f, tailRise = 0f;
        /// <summary>A ski binding (plate, toe piece and heel piece) on top, under the boot.</summary>
        public bool bindings = true;

        // The binding's blocks: where each is centred along the ski from the ankle (m), and its half size.
        // Offsets: across (x) from the middle, and a lift (y) above the deck. Last value: steel (1) or plastic (2) material.
        static readonly (float along, Vector3 half, float across, float raise, int part)[] Binding =
        {
            (0.05f, new Vector3(0.03f, 0.005f, 0.24f), 0f, 0f, 1),          // mounting plate
            (0.255f, new Vector3(0.034f, 0.014f, 0.05f), 0f, 0.008f, 2),     // toe piece body
            (0.29f, new Vector3(0.04f, 0.009f, 0.018f), 0f, 0.026f, 2),      // toe wings that hold the boot
            (-0.15f, new Vector3(0.037f, 0.022f, 0.055f), 0f, 0.008f, 2),    // heel housing
            (-0.19f, new Vector3(0.024f, 0.007f, 0.05f), 0f, 0.046f, 2),     // heel lever, reaching back
            (-0.13f, new Vector3(0.004f, 0.004f, 0.06f), 0.05f, 0.01f, 1),   // brake arm, right
            (-0.13f, new Vector3(0.004f, 0.004f, 0.06f), -0.05f, 0.01f, 1)   // brake arm, left
        };

        // Top sheet (material 0): the print runs across u from TopFrom to TopTo, tail to tip along v.
        const float TopFrom = 0.23f, TopTo = 0.97f;
        // Underside (material 1): base from BaseFrom to BaseTo, then the sidewall from its steel
        // edge (SideLow) up to the top (SideHigh); the texture and its metal map carry the look.
        const float BaseFrom = 0.03f, BaseTo = 0.25f, SideLow = 0.3f, SideHigh = 0.96f;
        // Thin at tip and tail, full thickness under the boot.
        static float ThicknessAt(float u) => Thickness * (1f - 0.62f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 1f, Mathf.Abs(u))));

        Mesh mesh;
        Vector3[] vertices;
        readonly Vector3[] tops = new Vector3[Rows];
        // How the deck was last laid: where along it a point falls, and which way its top faces.
        Vector3 laidAt, laidForward = Vector3.forward, laidUp = Vector3.up;

        /// <summary>How far an ankle sits above the top of the deck it is strapped to.</summary>
        public const float StandHeight = RiderPoser.AnkleHeight - Thickness - Clearance;

        /// <summary>World position under the boot, where the track is drawn.</summary>
        public Vector3 Contact { get; private set; }
        /// <summary>World position of the back end, where snow sprays from.</summary>
        public Vector3 Tail { get; private set; }
        /// <summary>World forward direction of this ski or board (including plough, hockey, skate and herringbone yaw).</summary>
        public Vector3 WorldForward { get; private set; } = Vector3.forward;
        /// <summary>How high the boot/ski is lifted above the snow surface, m (0 when planted).</summary>
        public float Lift { get; private set; }

        void EnsureMesh()
        {
            if (mesh) return;
            mesh = new Mesh { name = "Ski" };
            mesh.MarkDynamic();
            int boxes = bindings ? Binding.Length : 0, first = Rows * VertsPerRow;
            vertices = new Vector3[first + boxes * BoxVertices];
            var uv = new Vector2[vertices.Length];
            var top = new int[(Rows - 1) * 3 * 6];
            var under = new int[(Rows - 1) * 3 * 6];
            var steel = new System.Collections.Generic.List<int>();
            var plastic = new System.Collections.Generic.List<int>();
            int t0 = 0, t1 = 0;
            for (int r = 0; r < Rows - 1; r++)
            for (int face = 0; face < 6; face++)
            {
                int a = r * VertsPerRow + face * 2, b = a + 1, c = a + VertsPerRow, d = b + VertsPerRow;
                // Faces 0, 1 and 5 are the top and its bevels; 2, 3 and 4 the sidewall, base and sidewall.
                if (face == 0 || face == 1 || face == 5)
                {
                    top[t0++] = a; top[t0++] = c; top[t0++] = b;
                    top[t0++] = b; top[t0++] = c; top[t0++] = d;
                }
                else
                {
                    under[t1++] = a; under[t1++] = c; under[t1++] = b;
                    under[t1++] = b; under[t1++] = c; under[t1++] = d;
                }
            }
            for (int r = 0; r < Rows; r++)
            {
                // The texture runs from tail (v = 0) to tip (v = 1).
                float v = r / (Rows - 1f);
                int at = r * VertsPerRow;
                const float rim = 0.02f;
                uv[at] = new Vector2(TopFrom + rim, v); uv[at + 1] = new Vector2(TopTo - rim, v);          // top
                uv[at + 2] = new Vector2(TopTo - rim, v); uv[at + 3] = new Vector2(TopTo, v);              // bevel, right
                uv[at + 4] = new Vector2(SideHigh, v); uv[at + 5] = new Vector2(SideLow, v);              // sidewall, right
                uv[at + 6] = new Vector2(BaseTo, v); uv[at + 7] = new Vector2(BaseFrom, v);               // base
                uv[at + 8] = new Vector2(SideLow, v); uv[at + 9] = new Vector2(SideHigh, v);              // sidewall, left
                uv[at + 10] = new Vector2(TopFrom, v); uv[at + 11] = new Vector2(TopFrom + rim, v);       // bevel, left
            }
            for (int box = 0; box < boxes; box++)
            {
                int at = first + box * BoxVertices;
                var list = Binding[box].part == 1 ? steel : plastic;
                for (int k = 0; k < BoxVertices; k++) uv[at + k] = new Vector2(0.36f, 0.5f);
                for (int face = 0; face < 6; face++)
                {
                    int f = at + face * 4;
                    list.Add(f); list.Add(f + 1); list.Add(f + 2);
                    list.Add(f); list.Add(f + 2); list.Add(f + 3);
                }
            }
            mesh.vertices = vertices;
            mesh.uv = uv;
            // Steel binding parts share the underside material (they sample its steel band).
            var underAll = new int[under.Length + steel.Count];
            under.CopyTo(underAll, 0);
            steel.CopyTo(underAll, under.Length);
            // Three surfaces when the renderer has their three materials; an older scene with one
            // material gets everything in one piece, so the ski never disappears.
            var renderer = GetComponent<MeshRenderer>();
            if (renderer && renderer.sharedMaterials.Length >= 3)
            {
                mesh.subMeshCount = 3;
                mesh.SetTriangles(top, 0);
                mesh.SetTriangles(underAll, 1);
                mesh.SetTriangles(plastic.ToArray(), 2);
            }
            else
            {
                var all = new int[top.Length + underAll.Length + plastic.Count];
                top.CopyTo(all, 0);
                underAll.CopyTo(all, top.Length);
                plastic.CopyTo(all, top.Length + underAll.Length);
                mesh.triangles = all;
            }
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        bool isFlat, hasCache;
        Vector3 lastAnkle, lastBodyPos, lastResult;
        Quaternion lastBodyRot;
        float lastYaw, lastRoll, lastBend;
        Collider lastSnow;

        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
        }

        /// <summary>
        /// Rebuilds the ski under an ankle (in the body's space) and returns where the ankle
        /// really ends up. Pass no snow collider while airborne.
        /// </summary>
        public Vector3 Shape(Transform body, Vector3 ankle, float yaw, float roll, float bend, Collider snow)
        {
            EnsureMesh();
            bool flatRequest = snow == null && yaw == 0f && roll == 0f && bend == 0f
                               && Mathf.Abs(ankle.x) < 1e-4f && Mathf.Abs(ankle.z) < 1e-4f
                               && Mathf.Abs(ankle.y - RiderPoser.AnkleHeight) < 1e-4f;
            if (flatRequest && isFlat) return ankle;
            var bodyPos = body.position;
            var bodyRot = body.rotation;
            if (hasCache && snow == lastSnow
                && (ankle - lastAnkle).sqrMagnitude < 1e-8f
                && Mathf.Abs(yaw - lastYaw) < 1e-4f
                && Mathf.Abs(roll - lastRoll) < 1e-4f
                && Mathf.Abs(bend - lastBend) < 1e-4f
                && (bodyPos - lastBodyPos).sqrMagnitude < 1e-8f
                && Mathf.Abs(Quaternion.Dot(bodyRot, lastBodyRot)) > 0.999999f)
            {
                return lastResult;
            }
            isFlat = flatRequest;
            var turn = Quaternion.Euler(0f, yaw, 0f);
            var edge = turn * Quaternion.Euler(0f, 0f, -roll);
            var right = edge * Vector3.right;
            var up = edge * Vector3.up;
            laidAt = new Vector3(ankle.x, 0f, ankle.z);
            laidForward = turn * Vector3.forward;
            laidUp = up;
            WorldForward = body.TransformDirection(laidForward);
            float sine = Mathf.Abs(Mathf.Sin(roll * Mathf.Deg2Rad));
            float lift = ankle.y - RiderPoser.AnkleHeight;      // above zero when the foot is raised
            Lift = Mathf.Max(0f, lift);
            var result = ankle;

            for (int r = 0; r < Rows; r++)
            {
                float u = r / (Rows - 1f) * 2f - 1f;            // -1 tail .. +1 tip
                float halfWidth = Mathf.Lerp(waistHalfWidth, endHalfWidth, u * u);
                float tip;
                float thick = ThicknessAt(u);
                if (tailRise > 0f)
                {
                    // A board is rounded at both ends.
                    float roundOff = Mathf.Abs(u);
                    if (roundOff > 0.9f) halfWidth *= Mathf.Lerp(1f, 0.45f, (roundOff - 0.9f) / 0.1f);
                    tip = Mathf.Pow(Mathf.InverseLerp(0.68f, 1f, u), 2f) * tipRise
                          + Mathf.Pow(Mathf.InverseLerp(0.68f, 1f, -u), 2f) * tailRise;
                }
                else
                {
                    // A ski: the shovel closes in a round nose, the tail is squared off with soft corners
                    // and kicks up a touch.
                    if (u > 0.84f) halfWidth *= Mathf.Max(0.18f, Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((u - 0.84f) / 0.16f, 2f))));   // clamped: at the very tip rounding can dip below 0 and give NaN
                    if (u < -0.95f) halfWidth *= Mathf.Lerp(0.82f, 1f, (u + 1f) / 0.05f);
                    tip = Mathf.Pow(Mathf.InverseLerp(0.64f, 1f, u), 2f) * tipRise
                          + Mathf.Pow(Mathf.InverseLerp(0.86f, 1f, -u), 2f) * 0.018f;
                }

                var flat = new Vector3(ankle.x, 0f, ankle.z)
                           + turn * new Vector3(bend * (u * u - 0.33f), 0f, u * halfLength + mountOffset);
                // Tipped on edge, the ski pivots on its low edge, so its centre rises.
                float height = GroundHeight(body, flat, snow) + lift + tip
                               + halfWidth * sine + thick * 0.5f + Clearance;
                var centre = new Vector3(flat.x, height, flat.z);

                var side = right * halfWidth;
                var half = up * (thick * 0.5f);
                // The top is narrower than the base: a bevel runs from the top's edge down to the
                // shoulder of the sidewall, as on a cap or semi-cap ski.
                float bevel = Mathf.Min(thick * 0.4f, 0.008f), inset = Mathf.Min(halfWidth * 0.22f, 0.007f);
                var inSide = right * (halfWidth - inset);
                Vector3 topLeft = centre - inSide + half, topRight = centre + inSide + half;
                Vector3 shoulderLeft = centre - side + half - up * bevel, shoulderRight = centre + side + half - up * bevel;
                Vector3 bottomLeft = centre - side - half, bottomRight = centre + side - half;

                int v = r * VertsPerRow;                        // separate corners per face
                vertices[v] = topLeft; vertices[v + 1] = topRight;
                vertices[v + 2] = topRight; vertices[v + 3] = shoulderRight;
                vertices[v + 4] = shoulderRight; vertices[v + 5] = bottomRight;
                vertices[v + 6] = bottomRight; vertices[v + 7] = bottomLeft;
                vertices[v + 8] = bottomLeft; vertices[v + 9] = shoulderLeft;
                vertices[v + 10] = shoulderLeft; vertices[v + 11] = topLeft;
                tops[r] = centre + half;

                if (r == TailRow) Tail = body.TransformPoint(flat + Vector3.up * (height - thick));
                if (r == ContactRow)
                {
                    result.y = height + RiderPoser.AnkleHeight - thick * 0.5f - Clearance - halfWidth * sine;
                    var onSnow = new Vector3(flat.x, height - lift - halfWidth * sine - thick * 0.5f - Clearance, flat.z);
                    Contact = body.TransformPoint(onSnow);
                }
            }

            if (bindings) PlaceBinding(up);

            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            hasCache = true;
            lastAnkle = ankle;
            lastYaw = yaw;
            lastRoll = roll;
            lastBend = bend;
            lastSnow = snow;
            lastBodyPos = bodyPos;
            lastBodyRot = bodyRot;
            lastResult = result;
            return result;
        }

        /// <summary>
        /// Where an ankle belongs when its boot stands on the deck as it was last laid, at
        /// the place along it that is level with <paramref name="ankle"/>. The deck follows
        /// the snow, bends and tips onto its edge, so each boot needs its own spot and tilt:
        /// moving the boots by the deck's middle alone puts them inside it. Gives the
        /// direction the top faces there as well.
        /// </summary>
        public Vector3 Stand(Vector3 ankle, out Vector3 deckUp)
        {
            deckUp = laidUp;
            if (!mesh) return ankle;
            float along = Vector3.Dot(new Vector3(ankle.x, 0f, ankle.z) - laidAt, laidForward);
            float f = Mathf.Clamp(((along - mountOffset) / halfLength + 1f) * 0.5f * (Rows - 1), 0f, Rows - 1.001f);
            int i = (int)f;
            var top = Vector3.Lerp(tops[i], tops[i + 1], f - i);
            var run = (tops[i + 1] - tops[i]).normalized;
            deckUp = Vector3.ProjectOnPlane(laidUp, run).normalized;
            return top + deckUp * StandHeight;
        }

        /// <summary>The way the top faced when laid, before the deck's own rise and fall.</summary>
        public Vector3 LaidUp => laidUp;

        /// <summary>Sets the binding's blocks on the top of the ski, square to it, under the boot.</summary>
        void PlaceBinding(Vector3 up)
        {
            for (int box = 0; box < Binding.Length; box++)
            {
                var (along, half, across, raise, _) = Binding[box];
                float f = Mathf.Clamp(((along - mountOffset) / halfLength + 1f) * 0.5f * (Rows - 1), 0f, Rows - 1.001f);
                int i = (int)f;
                var top = Vector3.Lerp(tops[i], tops[i + 1], f - i);
                var forward = Vector3.ProjectOnPlane(tops[i + 1] - tops[i], up).normalized;
                var right = Vector3.Cross(up, forward);
                // The heel lever tilts up toward the back, as it does when the binding is closed.
                var lean = box == 4 ? Quaternion.AngleAxis(-14f, right) : Quaternion.identity;
                Box(Rows * VertsPerRow + box * BoxVertices, top + right * across + up * (half.y - 0.002f + raise),
                    right * half.x, lean * up * half.y, lean * forward * half.z);
            }
        }

        /// <summary>A block from its centre and three half-axes (x, y, z as right, up, forward), four corners a face.</summary>
        void Box(int at, Vector3 c, Vector3 x, Vector3 y, Vector3 z)
        {
            // Each face is given its outward half-axis, its "up" and its "right" (seen from
            // outside), so the corners run clockwise and the face shows from outside.
            Face(at, c + y, z, x);
            Face(at + 4, c - y, z, -x);
            Face(at + 8, c + x, y, z);
            Face(at + 12, c - x, y, -z);
            Face(at + 16, c + z, y, -x);
            Face(at + 20, c - z, y, x);
        }

        void Face(int at, Vector3 middle, Vector3 up, Vector3 right)
        {
            vertices[at] = middle - right - up;
            vertices[at + 1] = middle - right + up;
            vertices[at + 2] = middle + right + up;
            vertices[at + 3] = middle + right - up;
        }

        /// <summary>
        /// Lifts the whole ski just enough that no part of its base is inside the rail. A
        /// ski is stiff: over a hump or a kink it rests on the high spot. Returns the lift.
        /// </summary>
        public float RestOnRail(LiftPath rail, float railHalfWidth)
        {
            if (!mesh) return 0f;
            var up = transform.parent.up;
            float needed = float.MinValue;
            for (int r = 0; r < Rows; r++)
            {
                int v = r * VertsPerRow;
                // Points along the base, from one edge of the ski to the other.
                var low = transform.TransformPoint(vertices[v + 7]);
                var high = transform.TransformPoint(vertices[v + 6]);
                for (int k = 0; k <= 4; k++)
                {
                    var point = Vector3.Lerp(low, high, k / 4f);
                    RailLayout.Nearest(rail, point, out float sideways, out float above);
                    if (sideways <= railHalfWidth + 0.02f) needed = Mathf.Max(needed, 0.008f - above);
                }
            }
            if (needed == float.MinValue) return 0f;        // not over the rail at all

            float lift = Mathf.Clamp(needed, -0.25f, 0.4f);
            hasCache = false;
            isFlat = false;
            var local = transform.InverseTransformVector(up * lift);
            for (int i = 0; i < vertices.Length; i++) vertices[i] += local;
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
            return lift;
        }

        /// <summary>Height of the snow under a point, measured along the body's up axis.</summary>
        public static float GroundHeight(Transform body, Vector3 local, Collider snow)
        {
            if (!snow) return 0f;
            var origin = body.TransformPoint(new Vector3(local.x, 0f, local.z)) + body.up;
            if (!SnowSurface.Raycast(origin, -body.up, out var hit, 2f)) return 0f;
            return Mathf.Clamp(body.InverseTransformPoint(hit.point).y, -0.4f, 0.4f);
        }
    }
}
