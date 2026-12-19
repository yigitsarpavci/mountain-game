using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// A sculpted snow groove left by one ski or board: a crisp trench with raised edges when
    /// carving, a wider feathered trough when skidding, and in deep powder a real 3D trench:
    /// flat floor, steep crumbly walls and thrown-up berms (bigger on the outside of turns).
    /// Old pieces are reused once full (bounded ring buffer, no per-frame allocation).
    /// </summary>
    public class SkiTrack
    {
        const int Segments = 1200;
        const int RowVerts = TrackGeometry.TrenchCols;     // 12: outer edge, berm, crest, lip, wall, floor | mirrored
        const int VertsPerSeg = RowVerts * 2;
        const int QuadsAcross = RowVerts - 1;
        const int IndicesPerSeg = QuadsAcross * 6;
        const float Spacing = 0.18f, Lift = 0.011f;
        const int TaperPieces = 5;          // a line swells to its width over about a metre

        // Cross-section positions shared with SnowTrack.shader's trench profile.
        static readonly float[] CrossU = TrackGeometry.TrenchU;
        static readonly float[] CrossH = TrackGeometry.TrenchH;

        readonly Mesh mesh;
        readonly GameObject owner;
        readonly Vector3[] vertices = new Vector3[Segments * VertsPerSeg];
        readonly Vector3[] normals = new Vector3[Segments * VertsPerSeg];
        readonly Vector4[] tangents = new Vector4[Segments * VertsPerSeg];
        readonly Vector3[] lastRow = new Vector3[RowVerts];
        readonly Vector3[] currentRow = new Vector3[RowVerts];
        int next;
        bool drawing, hasPrevAxis;
        Vector3 lastPoint, lastAxis;
        float width, wall;
        bool lastTrench;
        int pieces;
        Vector4 lastTangent;

        /// <summary>
        /// In deep powder the line is pressed into the shared <see cref="SnowDeformation"/> field instead of
        /// drawn as a ribbon (used by remote riders). The local rider stamps the field itself and turns this off.
        /// </summary>
        public bool FeedsField = true;
        /// <summary>Sink depth (m) the remote rider reported; negative = unknown (then it is estimated from the pack depth).</summary>
        public float KnownSink = -1f;
        Vector3 fieldLast;
        bool fieldOn;

        public SkiTrack(string name, Material material)
        {
            owner = new GameObject(name);
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            var uvs = new Vector2[Segments * VertsPerSeg];
            var triangles = new int[Segments * IndicesPerSeg];
            for (int i = 0; i < Segments; i++)
            {
                int v = i * VertsPerSeg, t = i * IndicesPerSeg;
                for (int c = 0; c < RowVerts; c++)
                {
                    uvs[v + c] = new Vector2(CrossU[c], 0f);
                    uvs[v + RowVerts + c] = new Vector2(CrossU[c], 0f);
                }
                for (int q = 0; q < QuadsAcross; q++)
                {
                    int bl = v + q, br = bl + 1, fl = bl + RowVerts, fr = fl + 1;
                    int ti = t + q * 6;
                    triangles[ti] = bl; triangles[ti + 1] = fl; triangles[ti + 2] = br;
                    triangles[ti + 3] = br; triangles[ti + 4] = fl; triangles[ti + 5] = fr;
                }
            }
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.tangents = tangents;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 5000f);
            owner.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = owner.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>
        /// How far an edge strays from its width: a carved line is clean, a skidded smear
        /// ragged, and each side its own way.
        /// </summary>
        public static float Ragged(Vector3 at, float halfWidth, float side) =>
            1f + (Mathf.PerlinNoise(at.x * 1.1f + side, at.z * 1.1f) - 0.5f) * 0.36f * Mathf.InverseLerp(0.05f, 0.2f, halfWidth);

        /// <summary>Ends the current line, e.g. when the ski leaves the snow.</summary>
        public void Break()
        {
            fieldOn = false;
            drawing = false;
            hasPrevAxis = false;
            wall = 0f;
        }

        public void Add(Vector3 point, Vector3 normal, float halfWidth) => Add(point, normal, halfWidth, 0f, 0f, 0f);

        public void Add(Vector3 point, Vector3 normal, float halfWidth, float softSnow) => Add(point, normal, halfWidth, softSnow, 0f, 0f);

        public void Add(Vector3 point, Vector3 normal, float halfWidth, float softSnow, float sinkDepth, float wallHeight)
            => Add(point, normal, halfWidth, softSnow, sinkDepth, wallHeight, 0f);

        /// <param name="wallHeight">Berm crest height above the snow (m); above ~0.012 the line is a 3D trench.</param>
        /// <param name="bermBias">-1..1; positive piles more snow on the right berm (outside of a left turn).</param>
        public void Add(Vector3 point, Vector3 normal, float halfWidth, float softSnow, float sinkDepth, float wallHeight, float bermBias)
        {
            // A trench never blends into a plain groove: the two are separate lines.
            bool trench = wallHeight > 0.012f && sinkDepth > 0.03f;
            if (drawing && trench != lastTrench) Break();

            if (FeedsField && FeedField(point, halfWidth))
            {
                drawing = false;
                hasPrevAxis = false;
                wall = 0f;
                return;
            }
            fieldOn = false;

            var step = point - lastPoint;
            float length = step.magnitude;
            if (drawing && length < Spacing) return;

            var raised = point + normal * Lift;
            Vector4 tangent = lastTangent;

            if (drawing && length < 3.5f && length > 1e-4f)
            {
                var rightAxis = Vector3.Cross(normal, step / length);
                float axisLen = rightAxis.magnitude;
                rightAxis = axisLen > 1e-4f ? rightAxis / axisLen : hasPrevAxis ? lastAxis : Vector3.right;
                if (hasPrevAxis) rightAxis = TrackGeometry.SteadyAxis(lastAxis, rightAxis);
                lastAxis = rightAxis;

                // Width and trench walls ease from piece to piece, swelling smoothly from a new start.
                width = hasPrevAxis ? Mathf.Lerp(width, halfWidth, 0.3f) : halfWidth;
                wall = hasPrevAxis ? Mathf.Lerp(wall, Mathf.Max(0f, wallHeight), 0.3f) : Mathf.Max(0f, wallHeight);
                pieces = hasPrevAxis ? pieces + 1 : 1;
                float taper = Mathf.SmoothStep(0.35f, 1f, pieces / (float)TaperPieces);
                float visualHalf = TrackGeometry.TrackVisualHalfWidth(width) * taper;
                var sideL = rightAxis * (visualHalf * Ragged(point, halfWidth, 0f));
                var sideR = rightAxis * (visualHalf * Ragged(point, halfWidth, 17f));

                float rimL = 0f, rimR = 0f;
                if (trench)
                {
                    float rim = wall * taper;
                    rimL = rim * TrackGeometry.BermScale(bermBias, -1f) * Crumble(point, 4.3f);
                    rimR = rim * TrackGeometry.BermScale(bermBias, 1f) * Crumble(point, 29.1f);
                }
                FillRow(currentRow, raised, sideL, sideR, normal, rimL, rimR, point);

                float depth = TrackGeometry.GrooveDepth(halfWidth, softSnow, sinkDepth);
                float tag = trench ? TrackGeometry.PackTrench(Mathf.Max(rimL, rimR)) : depth;
                tangent = new Vector4(rightAxis.x, rightAxis.y, rightAxis.z, tag);
                var prevTangent = hasPrevAxis ? lastTangent : tangent;

                // A line's first piece starts flat and narrow rather than as a degenerate point.
                if (!hasPrevAxis) FillRow(lastRow, lastPoint + normal * Lift, sideL, sideR, normal, 0f, 0f, lastPoint);
                int v = next * VertsPerSeg;
                for (int c = 0; c < RowVerts; c++)
                {
                    vertices[v + c] = lastRow[c];
                    vertices[v + RowVerts + c] = currentRow[c];
                    normals[v + c] = normal;
                    normals[v + RowVerts + c] = normal;
                    tangents[v + c] = prevTangent;
                    tangents[v + RowVerts + c] = tangent;
                }

                next = (next + 1) % Segments;
                dirty = true;           // sent to the mesh once a frame, in Flush
                hasPrevAxis = true;
            }
            else
            {
                for (int c = 0; c < RowVerts; c++) currentRow[c] = raised;
                hasPrevAxis = false;
                wall = 0f;
            }

            drawing = true;
            lastTrench = trench;
            lastPoint = point;
            for (int c = 0; c < RowVerts; c++) lastRow[c] = currentRow[c];
            lastTangent = tangent;
        }

        /// <summary>
        /// Presses this piece of line into the deformation field when the snow here is deep powder
        /// (a remote rider sends KnownSink; without it: about knee deep, less in shallow snow).
        /// </summary>
        bool FeedField(Vector3 point, float halfWidth)
        {
            var field = SnowDeformation.Field;
            if (field == null || !field.Contains(point.x, point.z)) return false;
            float pack = field.PackAt(point.x, point.z);
            if (pack < 0.05f) return false;
            if (fieldOn && (point - fieldLast).sqrMagnitude < Spacing * Spacing) return true;
            // Reported sink under 1.5 cm is no trench: leave it to the flat groove, as the local rider does.
            if (KnownSink >= 0f && KnownSink < 0.015f) return false;
            float depth = KnownSink >= 0f ? Mathf.Min(KnownSink, pack) : Mathf.Min(0.32f, pack * 0.45f);
            var from = fieldOn && (point - fieldLast).sqrMagnitude < 9f ? fieldLast : point;
            field.Stamp(from, point, Mathf.Max(halfWidth, 0.06f) + depth * 0.2f, depth);
            fieldLast = point;
            fieldOn = true;
            return true;
        }

        /// <summary>Clumpy, uneven berm height multiplier (about 0.45..1.5): big lumps now and then, never a smooth wall.</summary>
        static float Crumble(Vector3 at, float seed)
        {
            float broad = Mathf.PerlinNoise(at.x * 0.55f + seed, at.z * 0.55f);
            float fine = Mathf.PerlinNoise(at.x * 2.6f + seed * 1.7f, at.z * 2.6f);
            return (0.62f + 0.55f * broad) * (0.82f + 0.36f * fine);
        }

        static void FillRow(Vector3[] row, Vector3 centre, Vector3 sideL, Vector3 sideR, Vector3 normal,
                            float rimL, float rimR, Vector3 at)
        {
            for (int c = 0; c < RowVerts; c++)
            {
                float u = CrossU[c];
                bool left = u < 0f;
                float rim = left ? rimL : rimR;
                float h = CrossH[c] * rim;
                if (h > 1e-4f)
                {
                    // Wall and lip columns wobble sideways so the edge looks broken, not machined.
                    float a = Mathf.Abs(u);
                    if (a > 0.45f && a < 0.6f)
                        u *= 1f + 0.16f * (Mathf.PerlinNoise(at.x * 3.1f + c * 7.3f, at.z * 3.1f) - 0.5f);
                    h *= 0.85f + 0.3f * Mathf.PerlinNoise(at.x * 4.4f + c * 3.7f, at.z * 4.4f + 9f);
                }
                row[c] = centre + (left ? sideL : sideR) * u + normal * h;
            }
        }

        bool dirty;

        /// <summary>Hands the frame's new pieces to the mesh in one go.</summary>
        public void Flush()
        {
            if (!dirty) return;
            dirty = false;
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.tangents = tangents;
        }

        public void Clear()
        {
            fieldOn = false;
            dirty = false;
            System.Array.Clear(vertices, 0, vertices.Length);
            mesh.vertices = vertices;
            drawing = false;
            hasPrevAxis = false;
            wall = 0f;
        }

        public void Destroy()
        {
            Object.Destroy(mesh);
            Object.Destroy(owner);
        }
    }
}
