using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Stops drawing things too far off to be made out, and swaps far woods for plainer
    /// ones, all from one place. Only the pictures are switched: colliders and scripts
    /// carry on as before. The zones are worked out when the scene is built.
    /// </summary>
    [DefaultExecutionOrder(1000)]       // after the camera has moved
    public class DistanceCuller : MonoBehaviour
    {
        /// <summary>
        /// Near pictures are drawn while the eye is within the distance of the box; the far
        /// ones (if any) take their place beyond it.
        /// </summary>
        [System.Serializable]
        public struct Zone
        {
            public Bounds bounds;
            public float distance;          // m, from the nearest side of the box
            public Renderer[] near, far;
        }

        /// <summary>A zone has to be left by this much more before it switches back, so it can't flicker.</summary>
        public const float Slack = 0.05f;

        public Zone[] zones;

        byte[] state;       // 0 not yet looked at, 1 near, 2 far
        Camera cachedCam;

        public static bool IsNear(float sqrDistance, float distance, bool wasNear)
        {
            float limit = wasNear ? distance * (1f + Slack) : distance;
            return sqrDistance <= limit * limit;
        }

        /// <summary>Switches every zone to suit an eye at this place.</summary>
        public void Apply(Vector3 eye)
        {
            if (zones == null) return;
            if (state == null || state.Length != zones.Length) state = new byte[zones.Length];
            for (int i = 0; i < zones.Length; i++)
            {
                bool near = IsNear(zones[i].bounds.SqrDistance(eye), zones[i].distance, state[i] == 1);
                byte now = near ? (byte)1 : (byte)2;
                if (state[i] == now) continue;
                state[i] = now;
                Show(zones[i].near, near);
                Show(zones[i].far, !near);
            }
        }

        static void Show(Renderer[] renderers, bool shown)
        {
            if (renderers == null) return;
            foreach (var renderer in renderers)
                if (renderer) renderer.enabled = shown;
        }

        void LateUpdate()
        {
            if (!cachedCam) cachedCam = Camera.main;
            if (cachedCam) Apply(cachedCam.transform.position);
        }
    }
}
