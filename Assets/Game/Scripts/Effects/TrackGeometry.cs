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
