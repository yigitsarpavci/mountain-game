using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// One ski as a mesh rebuilt every frame: wider at the ends (sidecut), turned up at the
    /// tip, tipped onto its edge, bent into an arc, and laid along the snow point by point
    /// so it cannot sink into bumps. Its top sheet is printed from a texture, and a ski carries
    /// its binding.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class SkiShape : MonoBehaviour
    {
        const int Rows = 15, VertsPerRow = 8, BoxVertices = 24;
        const float Thickness = 0.03f, Clearance = 0.012f;

        // Defaults describe one ski; the snowboard uses the same shape with other sizes.
        public float halfLength = 0.9f, waistHalfWidth = 0.048f, endHalfWidth = 0.082f;
        public float mountOffset = 0.1f, tipRise = 0.13f, tailRise = 0f;
        /// <summary>A ski binding (plate, toe piece and heel piece) on top, under the boot.</summary>
        public bool bindings = true;

        // The binding's blocks: where each is centred along the ski from the ankle (m), and its half size.
        static readonly (float along, Vector3 half)[] Binding =
        {
            (0.05f, new Vector3(0.032f, 0.006f, 0.22f)),
            (0.265f, new Vector3(0.036f, 0.022f, 0.042f)),
            (-0.145f, new Vector3(0.039f, 0.027f, 0.05f))
        };

        // Where each part of the mesh reads its colour from the top-sheet texture (u across it):
        // black base, grey edges and bindings, and the printed top from 0.2 on.
        const float BaseU = 0.05f, EdgeU = 0.15f, TopFrom = 0.23f, TopTo = 0.97f;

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
            var triangles = new int[(Rows - 1) * 4 * 6 + boxes * 36];
            int t = 0;
            for (int r = 0; r < Rows - 1; r++)
            for (int face = 0; face < 4; face++)
            {
                int a = r * VertsPerRow + face * 2, b = a + 1, c = a + VertsPerRow, d = b + VertsPerRow;
                triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
            }
            for (int r = 0; r < Rows; r++)
            {
                // The texture runs from tail (v = 0) to tip (v = 1).
                float v = r / (Rows - 1f);
                int at = r * VertsPerRow;
                uv[at] = new Vector2(TopFrom, v); uv[at + 1] = new Vector2(TopTo, v);
                uv[at + 2] = new Vector2(BaseU - 0.03f, v); uv[at + 3] = new Vector2(BaseU + 0.03f, v);
                for (int k = 4; k < 8; k++) uv[at + k] = new Vector2(EdgeU, v);
            }
            for (int box = 0; box < boxes; box++)
            {
                int at = first + box * BoxVertices;
                for (int k = 0; k < BoxVertices; k++) uv[at + k] = new Vector2(EdgeU, 0.5f);
                for (int face = 0; face < 6; face++)
                {
                    int f = at + face * 4;
                    triangles[t++] = f; triangles[t++] = f + 1; triangles[t++] = f + 2;
                    triangles[t++] = f; triangles[t++] = f + 2; triangles[t++] = f + 3;
                }
            }
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        bool isFlat;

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
                float roundOff = tailRise > 0f ? Mathf.Abs(u) : u;     // a board is rounded at both ends
                if (roundOff > 0.9f) halfWidth *= Mathf.Lerp(1f, 0.45f, (roundOff - 0.9f) / 0.1f);
                float tip = Mathf.Pow(Mathf.InverseLerp(0.68f, 1f, u), 2f) * tipRise
                            + Mathf.Pow(Mathf.InverseLerp(0.68f, 1f, -u), 2f) * tailRise;

                var flat = new Vector3(ankle.x, 0f, ankle.z)
                           + turn * new Vector3(bend * (u * u - 0.33f), 0f, u * halfLength + mountOffset);
                // Tipped on edge, the ski pivots on its low edge, so its centre rises.
                float height = GroundHeight(body, flat, snow) + lift + tip
                               + halfWidth * sine + Thickness * 0.5f + Clearance;
                var centre = new Vector3(flat.x, height, flat.z);

                var side = right * halfWidth;
                var half = up * (Thickness * 0.5f);
                Vector3 topLeft = centre - side + half, topRight = centre + side + half;
                Vector3 bottomLeft = centre - side - half, bottomRight = centre + side - half;

                int v = r * VertsPerRow;                        // separate corners per face
                vertices[v] = topLeft; vertices[v + 1] = topRight;
                vertices[v + 2] = bottomRight; vertices[v + 3] = bottomLeft;
                vertices[v + 4] = topRight; vertices[v + 5] = bottomRight;
                vertices[v + 6] = bottomLeft; vertices[v + 7] = topLeft;
                tops[r] = centre + half;

                if (r == 1) Tail = body.TransformPoint(flat + Vector3.up * (height - Thickness));
                if (r == Rows / 2 - 1)
                {
                    result.y = height + RiderPoser.AnkleHeight - Thickness * 0.5f - Clearance - halfWidth * sine;
                    var onSnow = new Vector3(flat.x, height - lift - halfWidth * sine - Thickness * 0.5f - Clearance, flat.z);
                    Contact = body.TransformPoint(onSnow);
                }
            }

            if (bindings) PlaceBinding(up);

            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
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
                var (along, half) = Binding[box];
                float f = Mathf.Clamp(((along - mountOffset) / halfLength + 1f) * 0.5f * (Rows - 1), 0f, Rows - 1.001f);
                int i = (int)f;
                var top = Vector3.Lerp(tops[i], tops[i + 1], f - i);
                var forward = Vector3.ProjectOnPlane(tops[i + 1] - tops[i], up).normalized;
                var right = Vector3.Cross(up, forward);
                Box(Rows * VertsPerRow + box * BoxVertices, top + up * (half.y - 0.002f), right * half.x, up * half.y, forward * half.z);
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
                var low = transform.TransformPoint(vertices[v + 3]);
                var high = transform.TransformPoint(vertices[v + 2]);
                for (int k = 0; k <= 4; k++)
                {
                    var point = Vector3.Lerp(low, high, k / 4f);
                    RailLayout.Nearest(rail, point, out float sideways, out float above);
                    if (sideways <= railHalfWidth + 0.02f) needed = Mathf.Max(needed, 0.008f - above);
                }
            }
            if (needed == float.MinValue) return 0f;        // not over the rail at all

            float lift = Mathf.Clamp(needed, -0.25f, 0.4f);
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
