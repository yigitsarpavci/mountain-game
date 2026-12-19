using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Stops drawing things too far off to be made out, and swaps far woods for plainer
    /// ones, all from one place. Only the pictures are switched: colliders and scripts
    /// carry on as before. The zones are worked out when the scene is built.
    /// In play the switch is not a jump: over half a second the one picture dissolves into
    /// the other through a fine screen-door pattern (see Shaders/DistanceFade.hlsl).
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

        /// <summary>How long one picture takes to dissolve into the other, s.</summary>
        public const float FadeSeconds = 0.5f;

        /// <summary>Global shader keyword that compiles the dissolve in (Surface, LampGlow); on only while one runs.</summary>
        public const string FadeKeyword = "_MOUNTAIN_DISTANCE_FADE";

        public Zone[] zones;

        /// <summary>A wide piece of scenery whose many far pictures give way to one, seen from really far off.</summary>
        [System.Serializable]
        public struct Stretch
        {
            public Bounds bounds;
            public float distance;
            public Renderer[] distant, covers;
        }

        public Stretch[] stretches;
        byte[] stretched;       // 0 not yet looked at, 1 near, 2 far off

        static readonly System.Collections.Generic.List<Zone> late = new();

        /// <summary>For things made while running: drawn only from within this distance of the box round them.</summary>
        public static void AddLate(Transform thing, float distance)
        {
            var drawn = new System.Collections.Generic.List<Renderer>();
            var bounds = default(Bounds);
            foreach (var renderer in thing.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!renderer.enabled) continue;
                if (drawn.Count == 0) bounds = renderer.bounds; else bounds.Encapsulate(renderer.bounds);
                drawn.Add(renderer);
            }
            if (drawn.Count > 0) late.Add(new Zone { bounds = bounds, distance = distance, near = drawn.ToArray(), far = System.Array.Empty<Renderer>() });
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => late.Clear();

        /// <summary>Takes in what was made since the last look, keeping how far every dissolve has got.</summary>
        void TakeLate()
        {
            if (late.Count == 0) return;
            int had = zones?.Length ?? 0;
            System.Array.Resize(ref zones, had + late.Count);
            late.CopyTo(zones, had);
            late.Clear();
            if (state == null || state.Length != had) return;
            System.Array.Resize(ref state, zones.Length);
            System.Array.Resize(ref blend, zones.Length);
        }

        void ApplyStretches(Vector3 eye)
        {
            if (stretches == null) return;
            if (stretched == null || stretched.Length != stretches.Length) stretched = new byte[stretches.Length];
            for (int i = 0; i < stretches.Length; i++)
            {
                bool near = IsNear(stretches[i].bounds.SqrDistance(eye), stretches[i].distance, stretched[i] == 1);
                byte now = near ? (byte)1 : (byte)2;
                if (now == stretched[i]) continue;
                stretched[i] = now;
                foreach (var one in stretches[i].distant) if (one) one.enabled = !near;
                // Not through enabled, which belongs to each cell's own near and far pictures.
                foreach (var one in stretches[i].covers) if (one) one.forceRenderingOff = !near;
            }
        }

        byte[] state;       // 0 not yet looked at, 1 near, 2 far
        float[] blend;      // share of the near picture drawn, 0..1
        int fading;         // zones part way through a dissolve
        bool keywordOn;
        Camera cachedCam;

        /// <summary>
        /// How much further than built the full detail reaches, set from the graphics setting:
        /// on High the plain far trees and merged far scenery take over well out of the way.
        /// </summary>
        public static float DetailScale = 1f;

        public static bool IsNear(float sqrDistance, float distance, bool wasNear)
        {
            distance *= DetailScale;
            float limit = wasNear ? distance * (1f + Slack) : distance;
            return sqrDistance <= limit * limit;
        }

        /// <summary>
        /// The shader user value for a picture drawing this share of its pixels; 0 (not
        /// fading) when whole. The picture coming from the other side is marked, so the two
        /// take complementary pixels and none is drawn twice or left empty.
        /// </summary>
        public static uint FadeCode(float share, bool otherSide) =>
            Code(Mathf.Clamp(Mathf.RoundToInt(share * 255f), 0, 255), otherSide);

        // 0 draws whole; a share of nothing must still hide, so it takes the marked form (256),
        // which keeps no pixel.
        static uint Code(int amount, bool otherSide) =>
            amount >= 255 ? 0u : amount <= 0 ? 256u : (uint)amount | (otherSide ? 256u : 0u);

        /// <summary>
        /// Both codes of a dissolve from one rounding, so the near picture's pixels and the far
        /// one's add up to the whole screen exactly.
        /// </summary>
        public static void FadeCodes(float nearShare, out uint near, out uint far)
        {
            int amount = Mathf.Clamp(Mathf.RoundToInt(nearShare * 255f), 0, 255);
            near = Code(amount, false);
            far = Code(255 - amount, true);
        }

        /// <summary>Whether a zone's near picture is drawn now, whole or dissolving (TreeInstancer).</summary>
        public bool ShowsNear(int zone) =>
            state != null && zone >= 0 && zone < state.Length && (state[zone] == 1 || blend[zone] > 0f);

        /// <summary>Switches every zone to suit an eye at this place, at once.</summary>
        public void Apply(Vector3 eye) => Apply(eye, 1f);

        /// <summary>
        /// Moves every zone toward what suits an eye at this place.
        /// </summary>
        /// <param name="step">How far a dissolve goes this call, 0..1; 1 or more switches at once.</param>
        public void Apply(Vector3 eye, float step)
        {
            if (zones == null) return;
            if (state == null || state.Length != zones.Length)
            {
                state = new byte[zones.Length];
                blend = new float[zones.Length];
            }
            fading = 0;
            for (int i = 0; i < zones.Length; i++)
            {
                bool near = IsNear(zones[i].bounds.SqrDistance(eye), zones[i].distance, state[i] == 1);
                byte now = near ? (byte)1 : (byte)2;
                float target = near ? 1f : 0f;
                if (state[i] == 0 || step >= 1f)
                {
                    // First look (or asked to snap): no dissolve.
                    bool changed = state[i] != now || blend[i] != target;
                    state[i] = now;
                    blend[i] = target;
                    if (changed || step >= 1f) Settle(zones[i], near);
                    continue;
                }
                state[i] = now;
                if (blend[i] == target) continue;
                blend[i] = Mathf.MoveTowards(blend[i], target, step);
                if (blend[i] == target) Settle(zones[i], near);
                else
                {
                    Dissolve(zones[i], blend[i]);
                    fading++;
                }
            }
            SetKeyword(fading > 0);
        }

        /// <summary>One picture whole, the other hidden, no dissolve left on either.</summary>
        static void Settle(in Zone zone, bool near)
        {
            Show(zone.near, near, 0u);
            Show(zone.far, !near, 0u);
        }

        /// <summary>Both drawn, sharing the pixels: the near picture takes this share of them.</summary>
        static void Dissolve(in Zone zone, float nearShare)
        {
            FadeCodes(nearShare, out uint nearCode, out uint farCode);
            Show(zone.near, true, nearCode);
            if (zone.far != null && zone.far.Length > 0) Show(zone.far, true, farCode);
        }

        static void Show(Renderer[] renderers, bool shown, uint code)
        {
            if (renderers == null) return;
            foreach (var renderer in renderers)
            {
                if (!renderer) continue;
                if (renderer.enabled != shown) renderer.enabled = shown;
                // Kept per draw, so unlike a property block it does not split SRP Batcher batches.
                if (renderer is MeshRenderer mesh && mesh.GetShaderUserValue() != code) mesh.SetShaderUserValue(code);
            }
        }

        void SetKeyword(bool on)
        {
            if (on == keywordOn) return;
            keywordOn = on;
            if (on) Shader.EnableKeyword(FadeKeyword);
            else Shader.DisableKeyword(FadeKeyword);
        }

        void LateUpdate()
        {
            if (!cachedCam) cachedCam = Camera.main;
            if (!cachedCam) return;
            // A cut (respawn, teleport) has nothing to dissolve from: switch at once.
            var eye = cachedCam.transform.position;
            bool cut = haveEye && (eye - lastEye).sqrMagnitude > 60f * 60f;
            lastEye = eye;
            haveEye = true;
            TakeLate();
            Apply(eye, cut ? 1f : Time.deltaTime / FadeSeconds);
            ApplyStretches(eye);
        }

        Vector3 lastEye;
        bool haveEye;

        void OnDisable()
        {
            // Finish any dissolve where it was heading, or both pictures would stay drawn whole.
            if (zones != null && state != null && blend != null && state.Length == zones.Length)
                for (int i = 0; i < zones.Length; i++)
                    if (state[i] != 0 && blend[i] > 0f && blend[i] < 1f)
                    {
                        blend[i] = state[i] == 1 ? 1f : 0f;
                        Settle(zones[i], state[i] == 1);
                    }
            SetKeyword(false);
        }
    }
}
