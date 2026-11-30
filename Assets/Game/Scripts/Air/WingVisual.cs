using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The wing and its lines. Standing still, the cloth lies on the snow behind the skier;
    /// with speed it fills and swings up overhead. The lines are redrawn every frame from
    /// the rider's shoulders and hands to the cloth, so it is always attached.
    /// </summary>
    [DefaultExecutionOrder(40)]         // after the rider has been posed
    public class WingVisual : MonoBehaviour
    {
        const int Cells = 18, Chord = 4;
        const float Span = 5.6f, Depth = 1.7f, Arc = 1.35f, LineLength = 2.75f;
        const float LiftsOffFrom = 2.5f, OverheadAt = 8.5f;     // m/s

        public RiderMotor motor;
        public Material first, second, line;

        static readonly float[] AcrossAt = { -0.86f, -0.52f, -0.18f, 0.18f, 0.52f, 0.86f };
        static readonly float[] BackAt = { 0.12f, 0.55f, 0.97f };       // the last row are the brake lines

        Transform canopy;
        Transform[] cords;
        Transform[] risers;
        RiderAnimator animator;
        float open, filled, bank;
        readonly Vector3[] shoulders = new Vector3[2], hands = new Vector3[2], tops = new Vector3[2];

        /// <summary>How far the wing has risen: 0 lying on the snow, 1 flying overhead.</summary>
        public float Filled => filled;

        /// <summary>A point of the cloth in its own space; u across the span (-1..1), v front (0) to back (1).</summary>
        public static Vector3 ClothPoint(float u, float v, float thickness)
        {
            float y = -Arc * u * u + thickness * Mathf.Sin((1f - v) * Mathf.PI * 0.8f) * (1f - u * u * 0.6f);
            return new Vector3(u * Span * 0.5f, y, (0.45f - v) * Depth * (1f - 0.35f * u * u));
        }

        void Start()
        {
            animator = GetComponent<RiderAnimator>();
            canopy = new GameObject("Canopy").transform;
            canopy.SetParent(transform, false);
            var mesh = new Mesh { name = "Wing" };
            var vertices = new System.Collections.Generic.List<Vector3>();
            var parts = new[] { new System.Collections.Generic.List<int>(), new System.Collections.Generic.List<int>() };
            for (int c = 0; c < Cells; c++)
            for (int k = 0; k < Chord; k++)
            foreach (float thickness in new[] { 0.24f, 0f })
            {
                float u0 = c / (float)Cells * 2f - 1f, u1 = (c + 1) / (float)Cells * 2f - 1f;
                float v0 = k / (float)Chord, v1 = (k + 1) / (float)Chord;
                var list = parts[(c / 2) % 2];
                var corners = new[] { ClothPoint(u0, v0, thickness), ClothPoint(u1, v0, thickness), ClothPoint(u1, v1, thickness), ClothPoint(u0, v1, thickness) };
                // Each face gets its own corners, front and back, so both sides light properly.
                foreach (bool back in new[] { false, true })
                {
                    int i = vertices.Count;
                    vertices.AddRange(corners);
                    list.AddRange(back ? new[] { i, i + 2, i + 1, i, i + 3, i + 2 } : new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                }
            }
            mesh.SetVertices(vertices);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(parts[0], 0);
            mesh.SetTriangles(parts[1], 1);
            mesh.RecalculateNormals();
            canopy.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            canopy.gameObject.AddComponent<MeshRenderer>().sharedMaterials = new[] { first, second };

            cords = new Transform[AcrossAt.Length * BackAt.Length];
            for (int i = 0; i < cords.Length; i++) cords[i] = Cord("Line", 0.014f);
            risers = new Transform[2];
            for (int i = 0; i < 2; i++) risers[i] = Cord("Riser", 0.04f);
            Show(false);
        }

        Transform Cord(string name, float thickness)
        {
            var cord = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cord.name = name;
            Destroy(cord.GetComponent<Collider>());
            cord.transform.SetParent(transform, false);
            cord.transform.localScale = new Vector3(thickness, thickness, 1f);
            cord.GetComponent<Renderer>().sharedMaterial = line;
            return cord.transform;
        }

        static void Stretch(Transform cord, Vector3 from, Vector3 to)
        {
            var along = to - from;
            float length = along.magnitude;
            cord.position = (from + to) * 0.5f;
            if (length > 1e-4f) cord.rotation = Quaternion.LookRotation(along);
            cord.localScale = new Vector3(cord.localScale.x, cord.localScale.y, length);
        }

        void Show(bool visible)
        {
            if (canopy.gameObject.activeSelf == visible) return;
            canopy.gameObject.SetActive(visible);
            foreach (var cord in cords) cord.gameObject.SetActive(visible);
            foreach (var riser in risers) riser.gameObject.SetActive(visible);
        }

        void LateUpdate()
        {
            open = Mathf.MoveTowards(open, motor.WingOpen ? 1f : 0f, Time.deltaTime * 2.2f);
            Show(open > 0.02f);
            if (open <= 0.02f) { filled = 0f; return; }

            var velocity = motor.Body.linearVelocity;
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            float wanted = motor.Grounded ? Mathf.InverseLerp(LiftsOffFrom, OverheadAt, speed) : 1f;
            // It takes a moment to fill, and sags more slowly than it rises.
            filled = Mathf.MoveTowards(filled, wanted, Time.deltaTime * (wanted > filled ? 1.1f : 0.8f));
            bank = Mathf.Lerp(bank, -motor.YawRate * 0.35f, 1f - Mathf.Exp(-3f * Time.deltaTime));

            var turn = Quaternion.Euler(0f, motor.Heading, 0f);
            var feet = motor.transform.position;
            var harness = feet + turn * new Vector3(0f, 1.2f, -0.05f);

            // The lines swing from lying out behind (along the snow) round to straight overhead.
            float angle = Mathf.Lerp(88f, motor.Grounded ? 12f : 2f, Mathf.SmoothStep(0f, 1f, filled));
            // Overhead it never sits still: rough air rocks it and lets it surge and drop back.
            float rough = filled * (0.5f + Mathf.Min(motor.Wind.magnitude, 15f) * 0.12f + speed * 0.03f);
            float rock = (Mathf.PerlinNoise(Time.time * 0.9f, 1.4f) - 0.5f) * 7f * rough;
            float surge = (Mathf.PerlinNoise(4.8f, Time.time * 0.7f) - 0.5f) * 6f * rough;
            var reach = turn * Quaternion.Euler(-angle + surge, 0f, bank * filled + rock) * Vector3.up;
            var centre = harness + reach * (LineLength + 0.35f * (1f - filled));
            float ground = MountainShape.Height(centre.x, centre.z);
            centre.y = Mathf.Max(centre.y, ground + 0.12f);
            // Lying down the cloth is flat on the snow; flying it faces the way of travel.
            var flying = turn * Quaternion.Euler(-4f + surge * 0.6f, 0f, bank + rock * 1.3f);
            var snowUp = MountainShape.Normal(centre.x, centre.z);
            var lying = Quaternion.LookRotation(Vector3.ProjectOnPlane(turn * Vector3.forward, snowUp), snowUp) * Quaternion.Euler(8f, 0f, 0f);
            var rotation = Quaternion.Slerp(lying, flying, filled);
            // A ripple while filling.
            float flutter = (1f - Mathf.Abs(filled * 2f - 1f)) * Mathf.Sin(Time.time * 17f) * 3f;
            // Now and then the cloth shivers.
            flutter += (Mathf.PerlinNoise(Time.time * 11f, 7.2f) - 0.5f) * 9f * Mathf.Max(0f, Mathf.PerlinNoise(Time.time * 0.6f, 3.9f) - 0.5f) * rough;
            canopy.SetPositionAndRotation(centre, rotation * Quaternion.Euler(flutter, 0f, 0f));
            canopy.localScale = new Vector3(open, Mathf.Lerp(0.12f, 1f, filled) * open, open);

            for (int s = 0; s < 2; s++)
            {
                var joint = animator && animator.joints != null && animator.joints.Length > s ? animator.joints[s].position
                            : feet + turn * new Vector3(s == 0 ? -0.24f : 0.24f, 1.35f, 0f);
                shoulders[s] = joint;
                var glove = animator ? (s == 0 ? animator.gloveL : animator.gloveR) : null;
                hands[s] = glove ? glove.position : joint;
            }
            // Two thick risers leave the shoulders; the fine lines fan out from their tops.
            for (int s = 0; s < 2; s++)
            {
                tops[s] = Vector3.Lerp(shoulders[s], canopy.TransformPoint(ClothPoint(s == 0 ? -0.4f : 0.4f, 0.4f, 0f)), 0.2f);
                Stretch(risers[s], shoulders[s], tops[s]);
            }
            int index = 0;
            for (int row = 0; row < BackAt.Length; row++)
                foreach (float u in AcrossAt)
                {
                    int s = u < 0f ? 0 : 1;
                    var from = row == BackAt.Length - 1 ? hands[s] : tops[s];       // brakes run to the hands
                    Stretch(cords[index++], from, canopy.TransformPoint(ClothPoint(u, BackAt[row], 0f)));
                }
        }
    }
}
