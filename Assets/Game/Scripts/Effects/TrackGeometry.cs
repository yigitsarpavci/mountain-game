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
    }
}
