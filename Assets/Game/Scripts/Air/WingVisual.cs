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
        const int Cells = 18;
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

        const float Thick = 0.36f, Billow = 0.075f;
        const int Across = 4, Along = 9;        // pieces across each cell and from nose to tail

        /// <summary>
        /// A point on the skin of the filled wing: u across the span (-1..1), v from nose (0)
        /// to tail (1), inCell the place between two ribs (0..1). The wing is a closed aerofoil:
        /// round and open at the nose, closing to nothing at the tail, with each cell ballooned
        /// between its ribs.
        /// </summary>
        public static Vector3 SkinPoint(float u, float v, float inCell, bool top)
        {
            float slim = 1f - 0.6f * u * u;                  // thinner toward the tips
            float puff = Mathf.Sin(Mathf.Clamp01(inCell) * Mathf.PI) * Mathf.Sin(Mathf.Pow(Mathf.Clamp01(v), 0.7f) * Mathf.PI);
            float rise = top
                ? Thick * (v < 0.28f ? Mathf.Lerp(0.55f, 1f, Mathf.Sin(v / 0.28f * Mathf.PI * 0.5f))
                                     : Mathf.Cos((v - 0.28f) / 0.72f * Mathf.PI * 0.5f)) + Billow * puff
                : -0.05f * Mathf.Sin(v * Mathf.PI) - Billow * 0.35f * puff;
            var on = ClothPoint(u, v, 0f);
            on.y += rise * slim;
            return on;
        }

        static Mesh BuildCanopy()
        {
            var vertices = new System.Collections.Generic.List<Vector3>();
            var parts = new[] { new System.Collections.Generic.List<int>(), new System.Collections.Generic.List<int>(), new System.Collections.Generic.List<int>() };

            // A sheet of skin, each triangle turned so that it faces the way given.
            void Sheet(int part, int wide, int long_, System.Func<float, float, Vector3> at, System.Func<Vector3, Vector3> outward)
            {
                int start = vertices.Count;
                for (int j = 0; j <= long_; j++)
                for (int i = 0; i <= wide; i++)
                    vertices.Add(at(i / (float)wide, j / (float)long_));
                for (int j = 0; j < long_; j++)
                for (int i = 0; i < wide; i++)
                {
                    int q = start + j * (wide + 1) + i;
                    foreach (var tri in new[] { new[] { q, q + 1, q + wide + 2 }, new[] { q, q + wide + 2, q + wide + 1 } })
                    {
                        Vector3 x = vertices[tri[0]], y = vertices[tri[1]], z = vertices[tri[2]];
                        bool flip = Vector3.Dot(Vector3.Cross(y - x, z - x), outward((x + y + z) / 3f)) < 0f;
                        parts[part].Add(tri[0]);
                        parts[part].Add(flip ? tri[2] : tri[1]);
                        parts[part].Add(flip ? tri[1] : tri[2]);
                    }
                }
            }
            // Straight up off the arch of the wing at a place across it.
            Vector3 Up(Vector3 at) => new Vector3(2f * Arc * (at.x / (Span * 0.5f)) / (Span * 0.5f), 1f, 0f).normalized;

            for (int c = 0; c < Cells; c++)
            {
                float u0 = c / (float)Cells * 2f - 1f, u1 = (c + 1) / (float)Cells * 2f - 1f;
                int colour = (c / 2) % 2;
                // Nose to tail the pieces crowd toward the nose, where the curve is tightest.
                float Chordwise(float t) => Mathf.Pow(t, 1.35f);
                Sheet(colour, Across, Along, (i, t) => SkinPoint(Mathf.Lerp(u0, u1, i), Chordwise(t), i, true), m => Up(m));
                Sheet(colour, Across, Along, (i, t) => SkinPoint(Mathf.Lerp(u0, u1, i), Chordwise(t), i, false), m => -Up(m));
                // The mouth that air fills the cell through, a little way back between the ribs.
                Sheet(2, Across, 1, (i, t) => Vector3.Lerp(SkinPoint(Mathf.Lerp(u0, u1, 0.08f + 0.84f * i), 0.012f, 0.08f + 0.84f * i, true),
                                                          SkinPoint(Mathf.Lerp(u0, u1, 0.08f + 0.84f * i), 0.012f, 0.08f + 0.84f * i, false), 0.1f + 0.8f * t),
                      m => Vector3.forward);
                // The rib's front edge on either side of the mouth.
                foreach (var (from, to) in new[] { (0f, 0.08f), (0.92f, 1f) })
                    Sheet(colour, 1, 1, (i, t) => Vector3.Lerp(SkinPoint(Mathf.Lerp(u0, u1, Mathf.Lerp(from, to, i)), 0f, Mathf.Lerp(from, to, i), true),
                                                              SkinPoint(Mathf.Lerp(u0, u1, Mathf.Lerp(from, to, i)), 0f, Mathf.Lerp(from, to, i), false), t),
                          m => Vector3.forward);
            }
            // Both tips are closed.
            foreach (float tip in new[] { -1f, 1f })
                Sheet(tip < 0f ? 0 : ((Cells - 1) / 2) % 2, Along, 1,
                      (i, t) => SkinPoint(tip, Mathf.Pow(i, 1.35f), tip < 0f ? 0f : 1f, t > 0.5f), m => new Vector3(tip, 0f, 0f));

            var mesh = new Mesh { name = "Wing" };
            mesh.SetVertices(vertices);
            mesh.subMeshCount = parts.Length;
            for (int i = 0; i < parts.Length; i++) mesh.SetTriangles(parts[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // ----- the cloth when it is not flying -----
        const int Wide = 13, Long = 5;                  // points across the span and from nose to tail
        readonly Vector3[] cloth = new Vector3[Wide * Long], clothWas = new Vector3[Wide * Long], clothOut = new Vector3[Wide * Long];
        Vector3[] skin;                                 // each corner of the canopy as (across, along, height above the cloth)
        Vector3[] soft;
        Mesh limp;                                      // this wing's own copy, bent to the cloth
        MeshFilter drawnCanopy;
        bool loose;

        static float U(int i) => i / (Wide - 1f) * 2f - 1f;

        /// <summary>The point of the wing at (u, v), as it is drawn now, in the world.</summary>
        Vector3 OnCanopy(float u, float v) => loose ? Sample(cloth, u, v) : canopy.TransformPoint(ClothPoint(u, v, 0f));

        static Vector3 Sample(Vector3[] grid, float u, float v)
        {
            float x = Mathf.Clamp01(u * 0.5f + 0.5f) * (Wide - 1), y = Mathf.Clamp01(v) * (Long - 1);
            int i = Mathf.Min((int)x, Wide - 2), j = Mathf.Min((int)y, Long - 2);
            x -= i; y -= j;
            int at = j * Wide + i;
            return Vector3.Lerp(Vector3.Lerp(grid[at], grid[at + 1], x), Vector3.Lerp(grid[at + Wide], grid[at + Wide + 1], x), y);
        }

        /// <summary>
        /// Empty, the wing is a heap of cloth on a string: it is hauled along by its lines, folds where they
        /// do not pull, drags on the snow, and lifts and flaps at the front as the air gets under it.
        /// </summary>
        void Haul(Vector3 harness, float speed, float dt)
        {
            bool fresh = !loose;
            loose = true;
            if (fresh)
                for (int j = 0; j < Long; j++)
                    for (int i = 0; i < Wide; i++)
                        cloth[j * Wide + i] = clothWas[j * Wide + i] = canopy.TransformPoint(ClothPoint(U(i), j / (Long - 1f), 0f));
            dt = Mathf.Min(dt, 0.04f);
            if (dt <= 0f) return;
            // The snow as one sloping plane under the middle of it, with its own small unevenness.
            var mid = cloth[(Long / 2) * Wide + Wide / 2];
            var ground = new Vector3(mid.x, GroundBelow(mid), mid.z);
            var up = MountainShape.Normal(mid.x, mid.z);
            float pull = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.95f, filled)), gust = Mathf.Clamp01(speed / 7f);
            float span = Span / (Wide - 1), chord = Depth / (Long - 1), time = Time.time;
            for (int n = 0; n < cloth.Length; n++)
            {
                int i = n % Wide, j = n / Wide;
                var p = cloth[n];
                var v = (p - clothWas[n]) * 0.985f;
                float above = Vector3.Dot(p - ground, up);
                if (above < 0.1f) v -= Vector3.ProjectOnPlane(v, up) * Mathf.Min(1f, 5f * dt);      // dragging on the snow
                clothWas[n] = p;
                float flap = Mathf.PerlinNoise(i * 0.55f + time * 2.6f, j * 0.8f + time * 1.7f) - 0.42f;
                float front = 1f - j / (Long - 1f);
                var push = Vector3.down * 9.81f + up * (gust * (10f + 26f * front) * flap + gust * 5f * front);
                p += v + push * (dt * dt);
                // As it fills it is drawn into the shape it flies in.
                if (pull > 0f) p = Vector3.Lerp(p, canopy.TransformPoint(ClothPoint(U(i), j / (Long - 1f), 0f)), 1f - Mathf.Exp(-(3f + 30f * pull) * pull * dt));
                cloth[n] = p;
            }
            for (int pass = 0; pass < 4; pass++)
            {
                for (int n = 0; n < cloth.Length; n++)
                {
                    int i = n % Wide, j = n / Wide;
                    if (i + 1 < Wide) Tie(n, n + 1, span);
                    if (j + 1 < Long) Tie(n, n + Wide, chord);
                    if (i + 1 < Wide && j + 1 < Long) Tie(n, n + Wide + 1, Mathf.Sqrt(span * span + chord * chord));
                }
                // The lines: they only pull, and only when they are taut.
                for (int i = 0; i < Wide; i += 2)
                {
                    float reach = LineLength + 0.5f + Mathf.Abs(U(i)) * 0.7f;
                    for (int j = 0; j < 2; j++)
                    {
                        var out_ = cloth[j * Wide + i] - harness;
                        float far = out_.magnitude, most = reach + j * chord;
                        if (far > most) cloth[j * Wide + i] = harness + out_ * (most / far);
                    }
                }
                for (int n = 0; n < cloth.Length; n++)
                {
                    float ridge = 0.05f + 0.1f * Mathf.PerlinNoise((n % Wide) * 0.9f, (n / Wide) * 1.3f);      // crumpled, not ironed flat
                    float under = ridge - Vector3.Dot(cloth[n] - ground, up);
                    if (under > 0f) cloth[n] += up * under;
                }
            }
        }

        /// <summary>Cloth does not stretch, but it gathers: shorter than its length it only resists folding right up.</summary>
        void Tie(int a, int b, float length)
        {
            var along = cloth[b] - cloth[a];
            float now = along.magnitude;
            if (now < 1e-4f) return;
            float wanted = Mathf.Clamp(now, length * 0.55f, length);
            if (wanted == now) return;
            var move = along * ((now - wanted) / now * 0.5f);
            cloth[a] += move;
            cloth[b] -= move;
        }

        /// <summary>Bends the canopy over the cloth points.</summary>
        void Drape()
        {
            if (!limp)
            {
                limp = Instantiate(sharedCanopy);
                limp.name = "Limp Wing";
                limp.MarkDynamic();
                soft = sharedCanopy.vertices;
                skin = new Vector3[soft.Length];
                for (int i = 0; i < soft.Length; i++)
                {
                    float u = Mathf.Clamp(soft[i].x / (Span * 0.5f), -1f, 1f);
                    skin[i] = new Vector3(u, Mathf.Clamp01(0.45f - soft[i].z / (Depth * (1f - 0.35f * u * u))), soft[i].y + Arc * u * u);
                }
            }
            for (int j = 0; j < Long; j++)
                for (int i = 0; i < Wide; i++)
                {
                    int n = j * Wide + i;
                    var across = cloth[j * Wide + Mathf.Min(Wide - 1, i + 1)] - cloth[j * Wide + Mathf.Max(0, i - 1)];
                    var back = cloth[Mathf.Min(Long - 1, j + 1) * Wide + i] - cloth[Mathf.Max(0, j - 1) * Wide + i];
                    var normal = Vector3.Cross(back, across);
                    clothOut[n] = normal.sqrMagnitude > 1e-6f ? normal.normalized : Vector3.up;
                }
            // Kept round its own middle, so the vertices stay small numbers wherever on the mountain it is.
            var middle = cloth[(Long / 2) * Wide + Wide / 2];
            canopy.SetPositionAndRotation(middle, Quaternion.identity);
            canopy.localScale = Vector3.one;
            float plump = Mathf.Lerp(0.16f, 1f, filled);
            for (int i = 0; i < skin.Length; i++)
                soft[i] = Sample(cloth, skin[i].x, skin[i].y) + Sample(clothOut, skin[i].x, skin[i].y) * (skin[i].z * plump) - middle;
            limp.SetVertices(soft);
            limp.RecalculateNormals();
            limp.RecalculateBounds();
            if (drawnCanopy.sharedMesh != limp) drawnCanopy.sharedMesh = limp;
        }

        void OnDestroy() { if (limp) Destroy(limp); }

        static Mesh sharedCanopy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => sharedCanopy = null;

        void Start()
        {
            animator = GetComponent<RiderAnimator>();
            canopy = new GameObject("Canopy").transform;
            canopy.SetParent(transform, false);
            if (!sharedCanopy) sharedCanopy = BuildCanopy();
            drawnCanopy = canopy.gameObject.AddComponent<MeshFilter>();
            drawnCanopy.sharedMesh = sharedCanopy;
            canopy.gameObject.AddComponent<MeshRenderer>().sharedMaterials = new[] { first, second, line };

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
            if (cord.TryGetComponent<Collider>(out var col)) { col.enabled = false; Destroy(col); }
            cord.transform.SetParent(transform, false);
            cord.transform.localScale = new Vector3(thickness, thickness, 1f);
            cord.GetComponent<Renderer>().sharedMaterial = line;
            return cord.transform;
        }

        static readonly RaycastHit[] hits = new RaycastHit[8];

        /// <summary>The height of the snow, floor or deck under a point (not the rider or the wing).</summary>
        float GroundBelow(Vector3 at)
        {
            float best = SnowSurface.HeightAt(at.x, at.z);
            int n = Physics.RaycastNonAlloc(at + Vector3.up * 4f, Vector3.down, hits, 12f, ~0, QueryTriggerInteraction.Ignore);
            float top = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                if (motor && hits[i].collider.attachedRigidbody == motor.Body) continue;
                if (hits[i].point.y > top) top = hits[i].point.y;
            }
            return n > 0 && top > float.NegativeInfinity ? top : best;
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

        /// <summary>Used when there is no motor: another player's wing.</summary>
        [System.NonSerialized] public RideFeed feed;

        void LateUpdate()
        {
            if (motor)
                feed = new RideFeed
                {
                    Position = motor.transform.position, Velocity = motor.Body.linearVelocity, Grounded = motor.Grounded,
                    WingOpen = motor.WingOpen, YawRate = motor.YawRate, Heading = motor.Heading,
                    FlightBank = motor.FlightBank, FlightPitch = motor.FlightPitch,
                    Wind = motor.Wind.magnitude, WindVector = motor.Wind
                };
            open = Mathf.MoveTowards(open, feed.WingOpen ? 1f : 0f, Time.deltaTime * 2.2f);
            Show(open > 0.02f);
            if (open <= 0.02f) { filled = 0f; loose = false; return; }

            var air = feed.Velocity - feed.WindVector;
            float speed = new Vector2(air.x, air.z).magnitude;
            float wanted = feed.Grounded ? Mathf.InverseLerp(LiftsOffFrom, OverheadAt, speed) : 1f;
            // It takes a moment to fill, and sags more slowly than it rises.
            filled = Mathf.MoveTowards(filled, wanted, Time.deltaTime * (wanted > filled ? 1.1f : 0.8f));
            // Flying, the wing banks as the flight does; on the ground it only leans a little into a turn.
            float wantedBank = feed.Grounded ? -feed.YawRate * 0.35f : -feed.FlightBank;
            bank = Mathf.Lerp(bank, wantedBank, 1f - Mathf.Exp(-6f * Time.deltaTime));

            var turn = Quaternion.Euler(0f, feed.Heading, 0f);
            var feet = feed.Position;
            var harness = feet + turn * new Vector3(0f, 1.2f, -0.05f);

            // The lines swing from lying out behind (along the snow) round to straight overhead.
            float angle = Mathf.Lerp(88f, feed.Grounded ? 12f : 2f, Mathf.SmoothStep(0f, 1f, filled));
            // Overhead it never sits still: rough air rocks it and lets it surge and drop back.
            float rough = filled * (0.5f + Mathf.Min(feed.Wind, 15f) * 0.12f + speed * 0.03f);
            float rock = (Mathf.PerlinNoise(Time.time * 0.9f, 1.4f) - 0.5f) * 7f * rough;
            float surge = (Mathf.PerlinNoise(4.8f, Time.time * 0.7f) - 0.5f) * 6f * rough;
            // A speeding wing leads, a slowing one drops back over the pilot: the other end of the swing.
            float lead = feed.Grounded ? 0f : -feed.FlightPitch * 0.6f;
            var reach = turn * Quaternion.Euler(-angle + surge + lead, 0f, bank * filled + rock) * Vector3.up;
            var centre = harness + reach * (LineLength + 0.35f * (1f - filled));
            // Deflated it lies on whatever is under it, not out level with the harness.
            float flatOnSnow = GroundBelow(centre) + 0.12f;
            centre.y = Mathf.Lerp(flatOnSnow, Mathf.Max(centre.y, flatOnSnow), Mathf.SmoothStep(0f, 1f, filled));
            // Lying down the cloth is flat on the snow; flying it faces the way of travel.
            var flying = turn * Quaternion.Euler(-4f + surge * 0.6f, 0f, bank + rock * 1.3f);
            var snowUp = MountainShape.Normal(centre.x, centre.z);
            var flatForward = Vector3.ProjectOnPlane(turn * Vector3.forward, snowUp);
            if (flatForward.sqrMagnitude < 1e-6f) flatForward = turn * Vector3.forward;
            var lying = Quaternion.LookRotation(flatForward, snowUp) * Quaternion.Euler(8f, 0f, 0f);
            var rotation = Quaternion.Slerp(lying, flying, filled);
            // A ripple while filling.
            float flutter = (1f - Mathf.Abs(filled * 2f - 1f)) * Mathf.Sin(Time.time * 17f) * 3f;
            // Now and then the cloth shivers.
            flutter += (Mathf.PerlinNoise(Time.time * 11f, 7.2f) - 0.5f) * 9f * Mathf.Max(0f, Mathf.PerlinNoise(Time.time * 0.6f, 3.9f) - 0.5f) * rough;
            canopy.SetPositionAndRotation(centre, rotation * Quaternion.Euler(flutter, 0f, 0f));
            canopy.localScale = new Vector3(open, Mathf.Lerp(0.12f, 1f, filled) * open, open);
            if (feed.Grounded && filled < 0.97f && open > 0.98f)
            {
                Haul(harness, speed, Time.deltaTime);
                Drape();
            }
            else if (loose)
            {
                loose = false;
                drawnCanopy.sharedMesh = sharedCanopy;
            }

            for (int s = 0; s < 2; s++)
            {
                var joint = animator ? (s == 0 ? animator.ShoulderPointL : animator.ShoulderPointR)
                            : feet + turn * new Vector3(s == 0 ? -0.24f : 0.24f, 1.35f, 0f);
                shoulders[s] = joint;
                var glove = animator ? (s == 0 ? animator.gloveL : animator.gloveR) : null;
                hands[s] = glove ? glove.position : joint;
            }
            // The load-bearing risers leave the shoulders; the fine lines fan out from their tops.
            for (int s = 0; s < 2; s++)
            {
                tops[s] = Vector3.Lerp(shoulders[s], OnCanopy(s == 0 ? -0.4f : 0.4f, 0.4f), 0.2f);
                Stretch(risers[s], shoulders[s], tops[s]);
            }
            int index = 0;
            for (int row = 0; row < BackAt.Length; row++)
                foreach (float u in AcrossAt)
                {
                    int s = u < 0f ? 0 : 1;
                    var from = row == BackAt.Length - 1 ? hands[s] : tops[s];       // the steering (brake) lines run to the hands
                    Stretch(cords[index++], from, OnCanopy(u, BackAt[row]));
                }
        }
    }
}
