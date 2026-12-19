using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// A limb or torso as one continuous skin: a tube through three joints whose middle one
    /// is rounded off, so elbows, knees and the waist bend smoothly with no seams or beads.
    /// Its thickness follows a profile, which gives muscles, cuffs and a jacket hem. Strips of
    /// cloth (bands) can be laid over it: hems, stripes, zips and pockets that bend with it.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class BodyTube : MonoBehaviour
    {
        // The first column is repeated at the end, so a texture can wrap all the way round.
        int Columns => sides + 1;
        const float Tuck = -0.004f;        // how far the edge of a strip of cloth tucks under the skin

        /// <summary>
        /// A strip of cloth over the skin, drawn by its own renderer so it can have its own
        /// colour. Several strips can share one renderer.
        /// </summary>
        [System.Serializable]
        public class Band
        {
            public MeshFilter filter;
            /// <summary>Where it runs along the tube, 0 at the first joint and 1 at the last.</summary>
            public float from, to = 1f;
            /// <summary>
            /// Degrees round the tube. 0 is the "side" direction given to Shape, 90 the depth side:
            /// the front of a torso, the back of a limb that hangs down.
            /// </summary>
            public float arcFrom, arcTo = 360f;
            /// <summary>Height off the skin (m), and extra height in its middle for a padded pocket.</summary>
            public float lift = 0.003f, swell;
        }

        /// <summary>Half width and half depth (m) at evenly spaced places from the first joint to the last.</summary>
        public Vector2[] profile;
        /// <summary>Optional multiplier applied to the cross-section profile (width, depth) for fit/build.</summary>
        public Vector2 profileScale = Vector2.one;
        /// <summary>How finely the skin is divided, round and along. Other people's figures use fewer.</summary>
        [Range(4, 24)] public int sides = 16;
        [Range(4, 30)] public int rings = 19;
        /// <summary>How much of each bone the bend is rounded over: small for a joint that hinges, larger for a soft waist.</summary>
        [Range(0.05f, 0.4f)] public float softness = 0.32f;
        /// <summary>1 for a round cross-section; more for a squarer one, like a jacket over the shoulders.</summary>
        [Range(1f, 2f)] public float squareness = 1f;
        public Band[] bands;

        Mesh mesh;
        Vector3[] vertices;
        readonly List<Vector3> normals = new();
        Vector3[] centres, acrosses, depths;

        // One mesh for each renderer the bands use, holding all of its strips.
        class Overlay
        {
            public Mesh mesh;
            public Vector3[] vertices;
            public int[] bands, starts;
        }
        Overlay[] overlays;

        static bool Closed(Band b) => b.arcTo - b.arcFrom >= 359.9f;
        int BandRows(Band b) => Mathf.Max(2, Mathf.CeilToInt((b.to - b.from) * (rings - 1)) + 1) + 2;
        int BandColumns(Band b) => Closed(b) ? Columns
            : Mathf.Max(2, Mathf.CeilToInt((b.arcTo - b.arcFrom) / 360f * sides * 1.5f) + 1) + 2;

        void EnsureMesh()
        {
            if (mesh) return;
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            centres = new Vector3[rings];
            acrosses = new Vector3[rings];
            depths = new Vector3[rings];
            vertices = new Vector3[rings * Columns + 2];
            var uv = new Vector2[vertices.Length];
            for (int r = 0; r < rings; r++)
            for (int s = 0; s < Columns; s++)
                uv[r * Columns + s] = new Vector2(s / (float)sides, r / (rings - 1f));
            uv[rings * Columns] = new Vector2(0.5f, 0f);
            uv[rings * Columns + 1] = new Vector2(0.5f, 1f);
            var triangles = new int[(rings - 1) * sides * 6 + sides * 6];
            int t = 0;
            for (int r = 0; r < rings - 1; r++)
            for (int s = 0; s < sides; s++)
            {
                int a = r * Columns + s, b = a + 1;
                triangles[t++] = a; triangles[t++] = a + Columns; triangles[t++] = b;
                triangles[t++] = b; triangles[t++] = a + Columns; triangles[t++] = b + Columns;
            }
            int first = rings * Columns, last = first + 1, top = (rings - 1) * Columns;
            for (int s = 0; s < sides; s++)
            {
                triangles[t++] = first; triangles[t++] = s; triangles[t++] = s + 1;
                triangles[t++] = last; triangles[t++] = top + s + 1; triangles[t++] = top + s;
            }
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            GetComponent<MeshFilter>().sharedMesh = mesh;
            BuildOverlays();
        }

        void BuildOverlays()
        {
            if (bands == null || bands.Length == 0) return;
            var filters = new List<MeshFilter>();
            foreach (var band in bands)
                if (band.filter && !filters.Contains(band.filter)) filters.Add(band.filter);
            overlays = new Overlay[filters.Count];
            for (int f = 0; f < filters.Count; f++)
            {
                var mine = new List<int>();
                for (int i = 0; i < bands.Length; i++)
                    if (bands[i].filter == filters[f]) mine.Add(i);
                var o = new Overlay { bands = mine.ToArray(), starts = new int[mine.Count] };
                int count = 0, indices = 0;
                for (int k = 0; k < mine.Count; k++)
                {
                    var b = bands[mine[k]];
                    o.starts[k] = count;
                    count += BandRows(b) * BandColumns(b);
                    indices += (BandRows(b) - 1) * (BandColumns(b) - 1) * 6;
                }
                o.vertices = new Vector3[count];
                var uv = new Vector2[count];
                var triangles = new int[indices];
                int t = 0;
                for (int k = 0; k < mine.Count; k++)
                {
                    var b = bands[mine[k]];
                    int rows = BandRows(b), columns = BandColumns(b), start = o.starts[k];
                    for (int i = 0; i < rows; i++)
                    for (int j = 0; j < columns; j++)
                        uv[start + i * columns + j] = new Vector2(j / (columns - 1f),
                            Mathf.Lerp(b.from, b.to, Mathf.Clamp01((i - 1f) / (rows - 3f))));
                    for (int i = 0; i < rows - 1; i++)
                    for (int j = 0; j < columns - 1; j++)
                    {
                        int a = start + i * columns + j, c = a + 1;
                        triangles[t++] = a; triangles[t++] = a + columns; triangles[t++] = c;
                        triangles[t++] = c; triangles[t++] = a + columns; triangles[t++] = c + columns;
                    }
                }
                o.mesh = new Mesh { name = $"{name} {filters[f].name}" };
                o.mesh.MarkDynamic();
                o.mesh.vertices = o.vertices;
                o.mesh.uv = uv;
                o.mesh.triangles = triangles;
                filters[f].sharedMesh = o.mesh;
                overlays[f] = o;
            }
        }

        void OnDestroy()
        {
            if (!Application.isPlaying) return;
            if (mesh) Destroy(mesh);
            if (overlays != null)
                foreach (var o in overlays) if (o.mesh) Destroy(o.mesh);
        }

        Vector2 Thickness(float t)
        {
            float f = Mathf.Clamp01(t) * (profile.Length - 1);
            int i = Mathf.Min((int)f, profile.Length - 2);
            return Vector2.Scale(Vector2.Lerp(profile[i], profile[i + 1], f - i), profileScale);
        }

        /// <summary>A point on the outline of a cross-section, and which way its surface faces.</summary>
        Vector2 Section(float angle, Vector2 size, out Vector2 normal)
        {
            float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
            if (squareness <= 1.001f)
            {
                normal = new Vector2(c * size.y, s * size.x);
                return new Vector2(c * size.x, s * size.y);
            }
            // A rounded square (superellipse): flatter sides, fuller corners.
            float e = 1f / squareness;
            float ac = Mathf.Abs(c), as_ = Mathf.Abs(s);
            normal = new Vector2(Mathf.Sign(c) * Mathf.Pow(ac, 2f - e) * size.y, Mathf.Sign(s) * Mathf.Pow(as_, 2f - e) * size.x);
            return new Vector2(Mathf.Sign(c) * Mathf.Pow(ac, e) * size.x, Mathf.Sign(s) * Mathf.Pow(as_, e) * size.y);
        }

        /// <summary>A point lift metres off the skin, at t along the tube and angle (radians) round it.</summary>
        Vector3 Surface(float t, float angle, float lift)
        {
            float f = Mathf.Clamp01(t) * (rings - 1);
            int i = Mathf.Min((int)f, rings - 2);
            float k = f - i;
            var centre = Vector3.Lerp(centres[i], centres[i + 1], k);
            var across = Vector3.Lerp(acrosses[i], acrosses[i + 1], k);
            var depth = Vector3.Lerp(depths[i], depths[i + 1], k);
            var at = Section(angle, Thickness(t), out var n);
            return centre + across * at.x + depth * at.y + (across * n.x + depth * n.y).normalized * lift;
        }

        const float Epsilon = 1e-6f;
        /// <summary>Beyond this many metres from the camera a tube is remade only every FarEvery frames.</summary>
        public const float FarBeyond = 60f;
        public const int FarEvery = 3;
        static Camera viewCam;
        int phaseSeed = -1;     // spreads far tubes over frames

        /// <summary>Whether this frame is one to skip for a tube this far away (each tube skips different frames).</summary>
        public static bool SkipFrame(float sqrDistance, int frame, int salt) =>
            sqrDistance > FarBeyond * FarBeyond && (frame + salt) % FarEvery != 0;

        bool TooFarToBother()
        {
            if (phaseSeed < 0) phaseSeed = (int)((uint)GetHashCode() & 0xff);
            if (!viewCam) viewCam = Camera.main;
            if (!viewCam) return false;
            return SkipFrame((transform.position - viewCam.transform.position).sqrMagnitude, Time.frameCount, phaseSeed);
        }

        Vector3[] tubeNormals;
        Vector3 lastA, lastB, lastC, lastSide, lastSideEnd;
        Vector2[] lastProfile;
        Vector2 lastProfileScale;
        bool hasLast;

        /// <summary>Re-shapes the tube from joint a, round joint b, to joint c (in the parent's space).</summary>
        /// <param name="side">Which way is "across" the body part, so that its width stays the right way round.</param>
        public void Shape(Vector3 a, Vector3 b, Vector3 c, Vector3 side) => Shape(a, b, c, side, side);

        /// <summary>
        /// As above, but the cross-section turns from sideStart at the bottom to sideEnd at the
        /// top: a jacket whose chest is turned but whose hem stays square on the hips.
        /// </summary>
        public void Shape(Vector3 a, Vector3 b, Vector3 c, Vector3 side, Vector3 sideEnd)
        {
            if (profile == null || profile.Length < 2) return;
            EnsureMesh();
            // Changing clothes changes the profile, so the skin must be made again even if still.
            // Poses within a millimetre (or a hair of turn) of the last one are the same pose.
            if (hasLast && profile == lastProfile && (profileScale - lastProfileScale).sqrMagnitude < 1e-7f
                && (a - lastA).sqrMagnitude < Epsilon && (b - lastB).sqrMagnitude < Epsilon
                && (c - lastC).sqrMagnitude < Epsilon && (side - lastSide).sqrMagnitude < Epsilon && (sideEnd - lastSideEnd).sqrMagnitude < Epsilon)
                return;
            // Far from the camera a limb is a few pixels: remake it only every few frames.
            if (hasLast && TooFarToBother()) return;
            lastA = a; lastB = b; lastC = c; lastSide = side; lastSideEnd = sideEnd; lastProfile = profile; lastProfileScale = profileScale; hasLast = true;
            if (tubeNormals == null || tubeNormals.Length != vertices.Length)
                tubeNormals = new Vector3[vertices.Length];
            // Straight along each bone, with a curve cutting the corner at the middle joint.
            var before = Vector3.Lerp(b, a, softness);
            var after = Vector3.Lerp(b, c, softness);
            float first = Vector3.Distance(a, before), corner = (Vector3.Distance(before, b) + Vector3.Distance(b, after)) * 0.92f,
                  second = Vector3.Distance(after, c), total = Mathf.Max(1e-4f, first + corner + second);
            for (int r = 0; r < rings; r++)
            {
                float d = r / (rings - 1f) * total;
                if (d <= first) centres[r] = Vector3.Lerp(a, before, first > 0f ? d / first : 0f);
                else if (d <= first + corner)
                {
                    float u = (d - first) / corner;
                    centres[r] = Vector3.Lerp(Vector3.Lerp(before, b, u), Vector3.Lerp(b, after, u), u);
                }
                else centres[r] = Vector3.Lerp(after, c, second > 0f ? (d - first - corner) / second : 1f);
            }

            var across = side;
            for (int r = 0; r < rings; r++)
            {
                var along = (centres[Mathf.Min(r + 1, rings - 1)] - centres[Mathf.Max(r - 1, 0)]).normalized;
                // Carry the previous ring's direction on, so the skin never twists more than asked.
                float k = r / (rings - 1f);
                var wanted = Vector3.Slerp(side, sideEnd, k * k * (3f - 2f * k));
                across = Vector3.ProjectOnPlane(r == 0 || sideEnd == side ? across : wanted, along).normalized;
                if (across.sqrMagnitude < 0.5f) across = Vector3.ProjectOnPlane(Vector3.forward, along).normalized;
                var depth = Vector3.Cross(across, along);
                acrosses[r] = across;
                depths[r] = depth;
                var size = Thickness(r / (rings - 1f));
                for (int s = 0; s < Columns; s++)
                {
                    var at = Section(s * Mathf.PI * 2f / sides, size, out var n);
                    int idx = r * Columns + s;
                    vertices[idx] = centres[r] + across * at.x + depth * at.y;
                    tubeNormals[idx] = (across * n.x + depth * n.y).normalized;
                }
            }
            var startAlong = (centres[1] - centres[0]).normalized;
            var endAlong = (centres[rings - 1] - centres[rings - 2]).normalized;
            vertices[rings * Columns] = a - startAlong * Mathf.Min(Thickness(0f).x, Thickness(0f).y) * 0.5f;
            vertices[rings * Columns + 1] = c + endAlong * Mathf.Min(Thickness(1f).x, Thickness(1f).y) * 0.5f;
            tubeNormals[rings * Columns] = -startAlong;
            tubeNormals[rings * Columns + 1] = endAlong;

            mesh.vertices = vertices;
            mesh.normals = tubeNormals;
            mesh.RecalculateBounds();

            if (overlays != null) ShapeBands();
        }

        void ShapeBands()
        {
            foreach (var o in overlays)
            {
                for (int k = 0; k < o.bands.Length; k++)
                {
                    var b = bands[o.bands[k]];
                    bool closed = Closed(b);
                    int rows = BandRows(b), columns = BandColumns(b), v = o.starts[k];
                    int inner = closed ? columns : columns - 2;
                    for (int i = 0; i < rows; i++)
                    {
                        // The first and last rows (and columns, for a strip that does not go all the
                        // way round) tuck under the skin, so the cloth has a visible edge.
                        float along = Mathf.Clamp01((i - 1f) / (rows - 3f));
                        float t = Mathf.Lerp(b.from, b.to, along);
                        bool edgeRow = i == 0 || i == rows - 1;
                        for (int j = 0; j < columns; j++)
                        {
                            float round = closed ? j / (columns - 1f) : Mathf.Clamp01((j - 1f) / (inner - 1f));
                            bool edge = edgeRow || (!closed && (j == 0 || j == columns - 1));
                            float lift = edge ? Tuck
                                : b.lift + b.swell * Mathf.Sin(along * Mathf.PI) * (closed ? 1f : Mathf.Sin(round * Mathf.PI));
                            o.vertices[v++] = Surface(t, Mathf.Lerp(b.arcFrom, b.arcTo, round) * Mathf.Deg2Rad, lift);
                        }
                    }
                }
                o.mesh.vertices = o.vertices;
                o.mesh.RecalculateNormals();
                for (int k = 0; k < o.bands.Length; k++)
                {
                    var b = bands[o.bands[k]];
                    if (Closed(b)) JoinSeam(o.mesh, o.starts[k], BandRows(b), BandColumns(b));
                }
                o.mesh.RecalculateBounds();
            }
        }

        /// <summary>The repeated first column gets the same normals as the first, so no crease shows down the back.</summary>
        void JoinSeam(Mesh target, int start, int rows, int columns)
        {
            target.GetNormals(normals);
            for (int r = 0; r < rows; r++)
            {
                int a = start + r * columns, b = a + columns - 1;
                var n = (normals[a] + normals[b]).normalized;
                normals[a] = normals[b] = n;
            }
            target.SetNormals(normals);
        }
    }
}
