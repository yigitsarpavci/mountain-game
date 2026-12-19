using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Pure geometry and shading-profile maths shared by ski ribbons, boot/hoof prints and
    /// the Mountain/SnowTrack shader. Decoupled from meshes so EditMode tests can verify it.
    /// </summary>
    public static class TrackGeometry
    {
        /// <summary>Extra width multiplier around physical ski width for the raised snow berm and soft edge fade.</summary>
        public const float TrackVisualScale = 1.48f;

        /// <summary>Extra size multiplier around a boot/hoof sole for its pushed rim and soft edge fade.</summary>
        public const float PrintVisualScale = 1.34f;

        /// <summary>Visual half-width of a ski/board track mesh including its outer snow rim.</summary>
        public static float TrackVisualHalfWidth(float halfWidth) =>
            Mathf.Max(0.03f, halfWidth) * TrackVisualScale;

        /// <summary>The most a groove's cross direction may turn from one short piece to the next (degrees).</summary>
        public const float MaxAxisTurn = 14f;

        /// <summary>
        /// The cross direction of the next piece of a groove. Taken straight from the way the
        /// ski moved, it flips or swings right round when a ski pivots or slides sideways, and
        /// the ribbon opens into spikes. So it never changes hands, and it turns only a little
        /// from one piece to the next.
        /// </summary>
        public static Vector3 SteadyAxis(Vector3 previous, Vector3 wanted)
        {
            if (Vector3.Dot(previous, wanted) < 0f) wanted = -wanted;
            return Vector3.RotateTowards(previous.normalized, wanted.normalized, MaxAxisTurn * Mathf.Deg2Rad, 0f);
        }

        /// <summary>
        /// Groove depth factor (0.45..1.15) for a continuous ribbon: narrow carved edges cut
        /// deeper crisp trenches; wide skidded smears read shallower; soft off-piste snow sinks deeper.
        /// </summary>
        public static float GrooveDepth(float halfWidth, float softSnow = 0f)
        {
            float carve = 1f - Mathf.InverseLerp(0.055f, 0.24f, halfWidth);
            float baseDepth = Mathf.Lerp(0.62f, 0.96f, carve);
            return Mathf.Clamp(baseDepth + Mathf.Clamp01(softSnow) * 0.16f, 0.45f, 1.15f);
        }

        /// <summary>
        /// Groove depth factor accounting for physical sink depth in deep powder: a submerged
        /// trench stays deeply shadowed even when broad. Zero sink matches GrooveDepth(halfWidth, softSnow).
        /// </summary>
        public static float GrooveDepth(float halfWidth, float softSnow, float sinkDepth)
        {
            float baseDepth = GrooveDepth(halfWidth, softSnow);
            if (sinkDepth <= 0.005f) return baseDepth;
            float sinkNorm = Mathf.Clamp01(sinkDepth / 0.45f);
            return Mathf.Clamp(Mathf.Lerp(baseDepth, 1.15f, sinkNorm), 0.45f, 1.15f);
        }

        /// <summary>
        /// Half-width (m) of a track in deep powder: wider when sunk deep and moving slowly
        /// (legs and skis ploughing a broad trough), narrowing as the rider rises onto plane.
        /// Zero sink returns baseHalfWidth unchanged. Wide enough that both legs stand in the floor.
        /// </summary>
        public static float PowderTrenchHalfWidth(float baseHalfWidth, float sinkDepth, float speed, bool isBoard)
        {
            if (sinkDepth <= 0.005f) return baseHalfWidth;
            float sinkNorm = Mathf.Clamp01(sinkDepth / 0.55f);
            float slow = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, 18f, Mathf.Max(0f, speed)));
            float target = (isBoard ? 0.28f : 0.26f) + (isBoard ? 0.14f : 0.12f) * slow;
            return Mathf.Max(baseHalfWidth, Mathf.Lerp(baseHalfWidth, target, Mathf.Sqrt(sinkNorm)));
        }

        /// <summary>
        /// Height (m) of the thrown-up snow berm crest above the surface beside a deep powder
        /// trench (0 on groomed snow, up to 0.5 m). Higher when slow and sunk deep.
        /// </summary>
        public static float PowderWallHeight(float sinkDepth, float speed)
        {
            if (sinkDepth <= 0.01f) return 0f;
            float pace = Mathf.Lerp(1.12f, 0.72f, Mathf.InverseLerp(2f, 20f, Mathf.Max(0f, speed)));
            return Mathf.Clamp(sinkDepth * 0.62f * pace, 0f, MaxRim);
        }

        // ---- 3D trench cross-section shared by SkiTrack, PostholeTrail and SnowTrack.shader ----

        /// <summary>Tallest berm crest above the surrounding snow (m).</summary>
        public const float MaxRim = 0.5f;

        /// <summary>Columns of a trench row, left outer edge to right outer edge.</summary>
        public const int TrenchCols = 12;

        /// <summary>Cross-section positions (-1..1 of the visual half width). Floor |u| below 0.40, steep wall to 0.47, lip 0.56, crest 0.68.</summary>
        public static readonly float[] TrenchU =
            { -1f, -0.84f, -0.68f, -0.56f, -0.47f, -0.40f, 0.40f, 0.47f, 0.56f, 0.68f, 0.84f, 1f };

        /// <summary>Height of each column as a fraction of the berm crest height.</summary>
        public static readonly float[] TrenchH =
            { 0f, 0.5f, 1f, 0.85f, 0.42f, 0f, 0f, 0.42f, 0.85f, 1f, 0.5f, 0f };

        /// <summary>Half-width fraction of the flat trench floor.</summary>
        public const float TrenchFloorU = 0.40f;

        /// <summary>Surface height (m above the undisturbed snow) of a trench cross-section at u with crest height rim.</summary>
        public static float TrenchProfileHeight(float u, float rim)
        {
            float a = Mathf.Abs(u);
            if (a >= 1f || rim <= 0f) return 0f;
            int last = TrenchCols - 1;
            // The right half of the table (indices 6..11) is the profile for a = 0.40..1.
            if (a <= TrenchU[6]) return 0f;
            for (int i = 7; i <= last; i++)
            {
                if (a > TrenchU[i]) continue;
                float t = Mathf.InverseLerp(TrenchU[i - 1], TrenchU[i], a);
                return rim * Mathf.Lerp(TrenchH[i - 1], TrenchH[i], t);
            }
            return 0f;
        }

        /// <summary>Tangent.w tag for trench rows: 2 + rim/MaxRim (never below 2.04), so the shader can tell them from plain groove depth (<= 1.15).</summary>
        public static float PackTrench(float rim) => 2f + Mathf.Clamp(Mathf.Max(rim, 0.02f) / MaxRim, 0.04f, 1f);

        public static bool IsTrenchTag(float w) => w >= 1.6f;

        /// <summary>Crest height (m) back from a trench tag.</summary>
        public static float UnpackTrenchRim(float w) => Mathf.Clamp01(w - 2f) * MaxRim;

        /// <summary>
        /// Berm size multiplier for one side (side = -1 left, +1 right). bias > 0 piles snow up on the right
        /// (the outside of a left turn); the outside berm grows, the inside one shrinks.
        /// </summary>
        public static float BermScale(float bias, float side) =>
            Mathf.Clamp(1f + 0.8f * Mathf.Clamp(bias, -1f, 1f) * Mathf.Sign(side), 0.3f, 1.8f);

        /// <summary>Turn bias for BermScale from the yaw rate (deg/s, positive = turning right) and speed: the outside is left in a right turn.</summary>
        public static float TurnBermBias(float yawRate, float speed) =>
            -Mathf.Clamp(yawRate / 60f, -1f, 1f) * Mathf.InverseLerp(2f, 8f, Mathf.Max(0f, speed));

        /// <summary>Berm crest height (m) of a boot posthole: as deep as the sink allows, capped.</summary>
        public static float PostholeRim(float sinkDepth) =>
            sinkDepth <= 0.03f ? 0f : Mathf.Clamp(sinkDepth * 0.55f, 0.04f, 0.32f);

        /// <summary>Posthole half-width and half-length (m) of the visual outline (outer edge of the berm).</summary>
        public static float PostholeHalfWidth(float sinkDepth) => 0.20f + 0.14f * Mathf.Clamp01(sinkDepth / 0.5f);
        public static float PostholeHalfLength(float sinkDepth) => 0.34f + 0.20f * Mathf.Clamp01(sinkDepth / 0.5f);

        /// <summary>Radius (m) of the hole round the legs of a rider standing in deep snow.</summary>
        public static float StandHoleRadius(float sinkDepth) => 0.50f + 0.20f * Mathf.Clamp01(sinkDepth / 0.6f);

        /// <summary>How far (m) a vehicle sinks in off-piste powder (0 below powder 0.25); groomed snow gives 0.</summary>
        public static float RutSink(MoveKind kind, float powder)
        {
            float p = Mathf.InverseLerp(0.25f, 0.9f, Mathf.Clamp01(powder));
            if (p <= 0f) return 0f;
            float scale = kind switch
            {
                MoveKind.Car => 0.34f,
                MoveKind.Atv => 0.30f,
                MoveKind.Snowmobile => 0.15f,
                MoveKind.Sled => 0.12f,
                _ => 0f
            };
            return scale * p;
        }

        /// <summary>Wheel/runner half-width widened for the rut it cuts, so the tyre sits on the floor.</summary>
        public static float RutHalfWidth(float baseHalfWidth, float rutSink) =>
            baseHalfWidth * (1f + 0.7f * Mathf.Clamp01(rutSink / 0.3f));

        /// <summary>
        /// Depression depth factor for stamped marks: boots and hooves press steep cups;
        /// elongated ski/board stamps read as smooth trenches.
        /// </summary>
        public static float StampDepth(float width, float length, float softSnow = 0f)
        {
            float baseDepth = length < 2f ? 0.96f : 0.78f;
            if (width > 2.8f) baseDepth *= 0.85f;       // broad crash scrape is wide and rough
            return Mathf.Clamp(baseDepth + Mathf.Clamp01(softSnow) * 0.15f, 0.5f, 1.15f);
        }

        /// <summary>
        /// Maps a vertex on the boot-sole outline onto the unit circle (length = 1) in local
        /// footprint UV space so the track shader evaluates a uniform radial wall/rim profile.
        /// </summary>
        public static Vector2 SoleRimUv(Vector2 solePoint, float maxHalfWidth, float maxHalfLength)
        {
            var scaled = new Vector2(solePoint.x / Mathf.Max(1e-4f, maxHalfWidth),
                                     solePoint.y / Mathf.Max(1e-4f, maxHalfLength));
            return scaled.sqrMagnitude > 1e-6f ? scaled.normalized : Vector2.up;
        }

        /// <summary>
        /// Perturbed surface normal across a groove cross-section matching SnowTrack.shader:
        /// flat trough floor near r = 0, inward-tilted wall around r = 0.42, outward-tilted
        /// raised snow berm around r = 0.79, returning to groundNormal at the feathered edge.
        /// </summary>
        public static Vector3 GrooveWallNormal(Vector3 groundNormal, Vector3 outwardAxis, float normalizedRadius, float depth)
        {
            float r = Mathf.Clamp01(normalizedRadius);
            float wall = Mathf.Sin(Mathf.Clamp01((r - 0.14f) / 0.56f) * Mathf.PI);
            float lip = Mathf.Sin(Mathf.Clamp01((r - 0.64f) / 0.30f) * Mathf.PI);
            float tilt = (-wall * 0.92f + lip * 0.42f) * Mathf.Clamp(depth, 0f, 2f);
            return (groundNormal.normalized + outwardAxis.normalized * tilt).normalized;
        }

        /// <summary>
        /// Herringbone uphill ski stamp dimensions and forward shift along the ski (m).
        /// Short enough that left/right splayed marks stay on their own sides of the centre line
        /// and form a clean fishbone rather than an overlapping X lattice.
        /// </summary>
        public const float HerringboneWidth = 0.52f;
        public const float HerringboneLength = 2.15f;
        public const float HerringboneForwardOffset = 0.08f;

        /// <summary>Width multiplier for steered front vehicle wheel ruts relative to rear tyres.</summary>
        public const float FrontWheelWidthScale = 0.88f;

        /// <summary>Snowmobile wide centre belt and twin front ski groove half-widths (m).</summary>
        public const float SnowmobileBeltHalfWidth = 0.25f;
        public const float SnowmobileSkiHalfWidth = 0.075f;

        /// <summary>Sled braking heel trench half-width (m) and small round pole-tip punch scales.</summary>
        public const float SledHeelHalfWidth = 0.075f;
        public const float PoleMarkWidth = 0.55f;
        public const float PoleMarkLength = 0.30f;

        /// <summary>
        /// World-space centre for a herringbone ski stamp, shifted slightly along the ski
        /// projected onto the snow so the splayed mark stays on its own side of the centre line.
        /// </summary>
        public static Vector3 HerringboneStampPoint(Vector3 contact, Vector3 skiForward, Vector3 groundNormal)
        {
            var along = Vector3.ProjectOnPlane(skiForward, groundNormal);
            if (along.sqrMagnitude < 1e-6f) return contact;
            return contact + along.normalized * HerringboneForwardOffset;
        }

        /// <summary>
        /// Detects when an alternating herringbone ski step plants on the snow (-1 left, +1 right, 0 none).
        /// Matches RiderPoser: sin(2*pi*phase) > 0 lifts the left ski, &lt; 0 lifts the right ski.
        /// </summary>
        public static int HerringbonePlant(float prevPhase, float nextPhase, bool active)
        {
            if (!active) return 0;
            const float tau = Mathf.PI * 2f;
            float before = Mathf.Sin(prevPhase * tau);
            float after = Mathf.Sin(nextPhase * tau);
            if (before > 0f && after <= 0f) return -1;
            if (before < 0f && after >= 0f) return 1;
            return 0;
        }

        /// <summary>
        /// Detects when the snowboarder's unstrapped back boot touches down on the snow to kick.
        /// Matches RiderPoser.Boarding: sin(2*pi*phase) &gt; 0 is the planted kick phase.
        /// </summary>
        public static bool SnowboardPushPlant(float prevPhase, float nextPhase, bool active)
        {
            if (!active) return false;
            const float tau = Mathf.PI * 2f;
            return Mathf.Sin(prevPhase * tau) <= 0f && Mathf.Sin(nextPhase * tau) > 0f;
        }

        /// <summary>
        /// Step index and foot side (-1 left, +1 right) for a walk cycle in turns (0..1 = 2*pi rad).
        /// Left plants at 0.25 (cos crosses 0 going down), right plants at 0.75 (cos crosses 0 going up).
        /// </summary>
        public static int WalkStepIndex(float walkedCycles, out int footSide)
        {
            int index = Mathf.FloorToInt((walkedCycles + 0.25f) * 2f);
            footSide = (index & 1) != 0 ? -1 : 1;
            return index;
        }
    }
}
