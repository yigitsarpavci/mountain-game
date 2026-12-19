using UnityEngine;
using UnityEngine.VFX;

namespace Mountain
{
    /// <summary>
    /// Fine ice crystals thrown off the skis in deep powder: up to about 700 a second, simulated on the GPU by a
    /// VFX Graph. They only show in daylight, when the sun catches them, and not on the web, which has no compute shaders.
    /// </summary>
    public sealed class PowderCrystals
    {
        public const float StartRate = 4f, StopRate = 2f;   // cold-smoke puffs per second (PowderCloudPhysics.WakeRate)
        const float IdleAfter = 2.5f;

        readonly VisualEffect effect;
        bool playing;
        int drivenAt = -1;
        float idle;

        public PowderCrystals(Transform parent)
        {
            if (!Application.isPlaying || !SystemInfo.supportsComputeShaders) return;
            var asset = Resources.Load<VisualEffectAsset>("VFX/PowderCrystals");
            if (!asset) return;
            var go = new GameObject("Powder Crystals");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            effect = go.AddComponent<VisualEffect>();
            effect.initialEventName = "";
            effect.visualEffectAsset = asset;
        }

        /// <summary>Whether the crystals should fly, with a gap between starting and stopping so they do not flicker.</summary>
        public static bool Wanted(bool now, float wakeRate, float sunLit, float night) =>
            sunLit > 0.2f && night < 0.4f && wakeRate > (now ? StopRate : StartRate);

        public void Drive(Vector3 point, Vector3 up, float wakeRate, float sunLit, float night, float dt)
        {
            if (!effect) return;
            drivenAt = Time.frameCount;
            bool want = Wanted(playing, wakeRate, sunLit, night);
            if (want)
            {
                if (!effect.gameObject.activeSelf) effect.gameObject.SetActive(true);
                effect.transform.SetPositionAndRotation(point + up * 0.15f, Quaternion.FromToRotation(Vector3.up, up));
                idle = 0f;
                if (!playing) effect.Play();
            }
            else if (playing) effect.Stop();
            else if (effect.gameObject.activeSelf && (idle += dt) > IdleAfter) effect.gameObject.SetActive(false);   // costs nothing on the piste
            playing = want;
        }

        /// <summary>Call every frame: stops the crystals once the rider has left the powder and nothing drives them.</summary>
        public void Tick(float dt)
        {
            if (effect && effect.gameObject.activeSelf && Time.frameCount - drivenAt > 2)
            {
                int last = drivenAt;
                Drive(effect.transform.position, Vector3.up, 0f, 0f, 0f, dt);
                drivenAt = last;
            }
        }

        public void Clear()
        {
            playing = false;
            if (effect) effect.gameObject.SetActive(false);
        }

        public void Destroy() { if (effect) Object.Destroy(effect.gameObject); }
    }
}
