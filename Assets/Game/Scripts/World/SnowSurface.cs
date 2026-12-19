using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Questions about the snow itself. The mountain is many separate chunks on their own
    /// layer, so rays are cast against the layer and never against a single chunk.
    /// </summary>
    public static class SnowSurface
    {
        public const string LayerName = "Terrain";

        /// <summary>A point this far above the formula snow stands on a deck, floor or platform, not on snow.</summary>
        public const float DeckWindow = 1.2f;
        /// <summary>How far above / below the formula height the real collider is looked for, m.</summary>
        public const float ReachAbove = 12f, ReachBelow = 48f;

        static int mask;
        public static int Mask => mask != 0 ? mask : mask = LayerMask.GetMask(LayerName);

        public static bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hit, float distance) =>
            Physics.Raycast(origin, direction, out hit, distance, Mask, QueryTriggerInteraction.Ignore);

        /// <summary>
        /// The height of the snow that is really there (the collider), or the mountain's formula
        /// height where no collider is built. The two differ by a little on a rebuilt map and by
        /// metres on a stale scene, so anything put ON the snow at run time should ask this and
        /// not MountainShape.Height.
        /// </summary>
        public static float HeightAt(float x, float z)
        {
            float formula = MountainShape.Height(x, z);
            return Raycast(new Vector3(x, formula + ReachAbove, z), Vector3.down, out var hit, ReachAbove + ReachBelow)
                ? hit.point.y : formula;
        }

        /// <summary>A world point on the real snow at a flat map position (collider, else formula). Same as <c>MountainShape.OnSnow</c> but honest on a rebuilt or stale map.</summary>
        public static Vector3 OnSnow(Vector2 at) => new Vector3(at.x, HeightAt(at.x, at.y), at.y);

        /// <summary>The same point with its height put on the real snow.</summary>
        public static Vector3 Ground(Vector3 p) { p.y = HeightAt(p.x, p.z); return p; }

        /// <summary>
        /// Sets a point that was worked out on the formula snow (a station, a lift exit, a drop
        /// zone, the spawn) onto the real collider, <paramref name="lift"/> above it. A point well
        /// above the snow (a deck, a floor, a helipad) is left as it is.
        /// </summary>
        public static Vector3 Settle(Vector3 p, float lift = 0.1f)
        {
            float formula = MountainShape.Height(p.x, p.z);
            if (p.y > formula + DeckWindow) return p;
            bool hit = Raycast(new Vector3(p.x, Mathf.Max(p.y, formula) + ReachAbove, p.z), Vector3.down, out var h, ReachAbove + ReachBelow + Mathf.Max(0f, p.y - formula));
            p.y = SettledHeight(p.y, formula, hit, hit ? h.point.y : 0f, lift);
            return p;
        }

        /// <summary>The rule behind <see cref="Settle"/>, without the ray: the height a point ends up at.</summary>
        public static float SettledHeight(float y, float formula, bool hasCollider, float colliderY, float lift = 0.1f)
        {
            if (y > formula + DeckWindow) return y;
            return (hasCollider ? colliderY : formula) + lift;
        }
    }
}
