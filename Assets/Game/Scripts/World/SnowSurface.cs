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

        static int mask;
        public static int Mask => mask != 0 ? mask : mask = LayerMask.GetMask(LayerName);

        public static bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hit, float distance) =>
            Physics.Raycast(origin, direction, out hit, distance, Mask, QueryTriggerInteraction.Ignore);
    }
}
