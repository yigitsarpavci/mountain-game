using UnityEngine;
using UnityEngine.UI;

namespace Mountain
{
    /// <summary>
    /// Pure state machine for deep-powder face-shot camera whiteout bursts and clearing lens
    /// moisture droplets. Enforces brief 0.35-0.65 s clearing windows and anti-spam cooldowns
    /// so deep turns feel thrilling without permanently blinding the player. Zero allocations.
    /// </summary>
    public struct PowderWhiteoutState
    {
        public const float MaxAlphaFpv = 0.40f;
        public const float MaxAlphaChase = 0.20f;
        public const float AttackRate = 3.2f;
        public const float ClearRate = 0.45f;
        public const float DropletDecay = 0.30f;
        public const float CooldownSeconds = 1.20f;

        public float VeilOpacity;       // 0..MaxAlpha current volumetric whiteout screen opacity
        public float DropletOpacity;    // 0..1 brief translucent snow-melt droplets after clearing
        public float TargetVeil;        // transient peak target while HoldTimer > 0
        public float HoldTimer;         // short peak hold (0.10..0.22 s) before crisp clearing
        public float Cooldown;          // anti-spam interval between continuous face-shot surges
        public float ScrollU;           // animated texture scroll for rushing snow veil
        public float ScrollV;
        public float Mist;              // 0..1 smoothed spray in the face while riding

        public void Reset()
        {
            VeilOpacity = 0f;
            Mist = 0f;
            DropletOpacity = 0f;
            TargetVeil = 0f;
            HoldTimer = 0f;
            Cooldown = 0f;
        }

        /// <summary>
        /// Immediate face-shot whiteout burst on landing into deep powder.
        /// </summary>
        public void TriggerLanding(float impact, float deepPowder, float sinkDepth, bool firstPerson)
        {
            if (deepPowder < 0.24f || impact < 2.6f) return;
            float p = Mathf.InverseLerp(0.24f, 0.78f, Mathf.Clamp01(deepPowder));
            float hit = Mathf.InverseLerp(2.6f, 10.5f, impact);
            float sinkBoost = Mathf.InverseLerp(0.06f, 0.34f, sinkDepth);
            float strength = Mathf.Clamp01(p * (0.45f + 0.55f * hit) * (0.68f + 0.32f * sinkBoost));
            if (strength < 0.14f) return;

            float cap = firstPerson ? MaxAlphaFpv : MaxAlphaChase;
            float peak = Mathf.Lerp(0.32f, 1f, strength) * cap;
            if (peak > TargetVeil) TargetVeil = peak;
            HoldTimer = Mathf.Max(HoldTimer, Mathf.Lerp(0.12f, 0.22f, strength));
            DropletOpacity = Mathf.Max(DropletOpacity, Mathf.Lerp(0.35f, 0.90f, strength) * (firstPerson ? 1f : 0.65f));
            Cooldown = Mathf.Max(Cooldown, 0.85f);
        }

        /// <summary>
        /// Triggered on a hard deep-powder turn slash or hockey-stop face-shot burst.
        /// </summary>
        public void TriggerBurst(float intensity, bool firstPerson)
        {
            if (intensity < 0.25f || Cooldown > 0f) return;
            float s = Mathf.Clamp01(intensity);
            float cap = firstPerson ? MaxAlphaFpv : MaxAlphaChase;
            float peak = Mathf.Lerp(0.28f, 0.92f, s) * cap;
            if (peak > TargetVeil) TargetVeil = peak;
            HoldTimer = Mathf.Max(HoldTimer, Mathf.Lerp(0.08f, 0.16f, s));
            DropletOpacity = Mathf.Max(DropletOpacity, Mathf.Lerp(0.28f, 0.78f, s) * (firstPerson ? 1f : 0.55f));
            Cooldown = CooldownSeconds;
        }

        /// <summary>
        /// Steps veil surge, crisp 0.35-0.65 s clearing, and trailing lens moisture droplets.
        /// </summary>
        public void Step(float faceShotIntensity, float cloudDensityAtCam, bool firstPerson, bool suppressed, float dt)
        {
            if (dt <= 0f) return;
            if (suppressed)
            {
                Reset();
                return;
            }

            if (Cooldown > 0f) Cooldown = Mathf.Max(0f, Cooldown - dt);

            // Sustained strong face-shot turn triggers a crisp timed burst (gated by Cooldown).
            // Riding through deep snow is one steady light mist, following the spray slowly. (It used to flash white every 1.2 s.)
            Mist = Mathf.Lerp(Mist, Mathf.InverseLerp(0.25f, 1f, faceShotIntensity), 1f - Mathf.Exp(-dt / 1.6f));
            float cap = firstPerson ? MaxAlphaFpv : MaxAlphaChase;
            float cloudTarget = cloudDensityAtCam > 0.22f
                ? Mathf.InverseLerp(0.22f, 0.85f, cloudDensityAtCam) * cap * (firstPerson ? 0.82f : 0.62f)
                : 0f;
            cloudTarget = Mathf.Max(cloudTarget * 0.5f, Mist * cap * 0.35f);

            if (HoldTimer > 0f)
            {
                HoldTimer = Mathf.Max(0f, HoldTimer - dt);
                float goal = Mathf.Max(TargetVeil, cloudTarget);
                VeilOpacity = Mathf.MoveTowards(VeilOpacity, goal, AttackRate * dt);
                if (HoldTimer <= 0f) TargetVeil = 0f;
            }
            else if (cloudTarget > VeilOpacity)
            {
                VeilOpacity = Mathf.MoveTowards(VeilOpacity, cloudTarget, AttackRate * 0.55f * dt);
                DropletOpacity = Mathf.Max(DropletOpacity, cloudTarget * 0.55f);
            }
            else
            {
                VeilOpacity = Mathf.MoveTowards(VeilOpacity, cloudTarget, ClearRate * dt);
            }

            // Droplets linger briefly after the whiteout clears, then evaporate cleanly.
            if (VeilOpacity > 0.20f)
                DropletOpacity = Mathf.Max(DropletOpacity, Mathf.Clamp01(VeilOpacity * 0.85f));
            else
                DropletOpacity = Mathf.MoveTowards(DropletOpacity, 0f, DropletDecay * dt);

            if (VeilOpacity > 0.004f)
            {
                ScrollU = Mathf.Repeat(ScrollU + dt * 0.42f, 1f);
                ScrollV = Mathf.Repeat(ScrollV - dt * 0.68f, 1f);
            }
        }

        /// <summary>
        /// Scene-lit whiteout veil colour: bright crisp white in sunlight, cool slate-blue
        /// in mountain shadow/flat-light, peach-tinted at sunset, dim slate at night.
        /// </summary>
        public static Color WhiteoutTint(float sunLit, float night, float duskMix, float alpha)
        {
            var bright = new Color(0.93f, 0.955f, 0.985f, 1f);
            var shaded = new Color(0.42f, 0.49f, 0.59f, 1f);
            var day = Color.Lerp(shaded, bright, Mathf.Clamp01(sunLit));
            var dusk = Color.Lerp(day, new Color(day.r * 1.04f, day.g * 0.86f, day.b * 0.78f, 1f), Mathf.Clamp01(duskMix));
            var final = Color.Lerp(dusk, new Color(0.24f, 0.30f, 0.41f, 1f), Mathf.Clamp01(night));
            final.a = Mathf.Clamp01(alpha);
            return final;
        }
    }

    /// <summary>
    /// Lightweight full-screen volumetric face-shot whiteout + clearing lens moisture droplets.
    /// Uses a single ScreenSpaceOverlay Canvas beneath HUD (sortingOrder -4) that disables itself
    /// completely when inactive (0.00 ms GPU cost outside deep-powder face shots). Zero per-frame allocs.
    /// </summary>
    public class PowderWhiteoutEffect : MonoBehaviour
    {
        Canvas overlayCanvas;
        RawImage veilImage;
        RawImage dropletImage;
        Texture2D veilTexture;
        Texture2D dropletTexture;

        public PowderWhiteoutState State;

        public static PowderWhiteoutEffect Create(Transform parent)
        {
            var go = new GameObject("Powder Whiteout Overlay");
            go.transform.SetParent(parent, false);
            var effect = go.AddComponent<PowderWhiteoutEffect>();
            effect.Build();
            return effect;
        }

        void Build()
        {
            overlayCanvas = gameObject.AddComponent<Canvas>();
            overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            overlayCanvas.sortingOrder = -4; // just above GoggleFrostEffect (-5), strictly beneath HUD/menus

            veilTexture = CreateVeilTexture(256);
            veilImage = MakeLayer("FaceShot Veil", veilTexture);

            dropletTexture = CreateDropletTexture(256);
            dropletImage = MakeLayer("Lens Droplets", dropletTexture);

            overlayCanvas.enabled = false;
        }

        RawImage MakeLayer(string layerName, Texture2D tex)
        {
            var go = new GameObject(layerName);
            go.transform.SetParent(transform, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var img = go.AddComponent<RawImage>();
            img.texture = tex;
            img.raycastTarget = false;
            img.color = new Color(1f, 1f, 1f, 0f);
            return img;
        }

        public void TriggerLanding(float impact, float deepPowder, float sinkDepth, bool firstPerson) =>
            State.TriggerLanding(impact, deepPowder, sinkDepth, firstPerson);

        public void TriggerBurst(float intensity, bool firstPerson) =>
            State.TriggerBurst(intensity, firstPerson);

        public void Clear()
        {
            State.Reset();
            if (overlayCanvas) overlayCanvas.enabled = false;
        }

        /// <summary>
        /// Advances the whiteout state machine and updates the overlay layers (zero allocs).
        /// </summary>
        public void Apply(float faceShotIntensity, float cloudDensityAtCam, bool firstPerson,
                          float sunLit, float night, float duskMix, bool suppressed, float dt)
        {
            State.Step(faceShotIntensity, cloudDensityAtCam, firstPerson, suppressed || !GameSettings.ScreenSnow, dt);

            if (!overlayCanvas || !veilImage || !dropletImage) return;
            bool showVeil = State.VeilOpacity > 0.004f;
            bool showDrops = State.DropletOpacity > 0.004f;
            bool showAny = showVeil || showDrops;

            if (overlayCanvas.enabled != showAny) overlayCanvas.enabled = showAny;
            if (!showAny) return;

            if (veilImage.enabled != showVeil) veilImage.enabled = showVeil;
            if (showVeil)
            {
                veilImage.color = PowderWhiteoutState.WhiteoutTint(sunLit, night, duskMix, State.VeilOpacity);
                veilImage.uvRect = new Rect(State.ScrollU, State.ScrollV, 1f, 1f);
            }

            if (dropletImage.enabled != showDrops) dropletImage.enabled = showDrops;
            if (showDrops)
            {
                float dropAlpha = State.DropletOpacity * (firstPerson ? 0.34f : 0.22f);
                dropletImage.color = PowderWhiteoutState.WhiteoutTint(sunLit * 0.7f + 0.3f, night, duskMix, dropAlpha);
            }
        }

        /// <summary>
        /// Pure procedural tileable billowing cloud + crystal streak density in [0, 1] at
        /// normalised texture coordinates u, v in [0, 1].
        /// </summary>
        public static float VeilAlpha(float u, float v)
        {
            // Seamless periodic coordinates via sin/cos wrapping so UV scrolling has zero seam.
            float a = u * Mathf.PI * 2f;
            float b = v * Mathf.PI * 2f;
            float cx = Mathf.Cos(a), sx = Mathf.Sin(a);
            float cy = Mathf.Cos(b), sy = Mathf.Sin(b);

            float billowA = Mathf.PerlinNoise(cx * 1.4f + 5.1f, cy * 1.4f + 8.3f);
            float billowB = Mathf.PerlinNoise(sx * 2.6f + 17.4f, sy * 2.6f + 3.9f);
            float streak = Mathf.PerlinNoise(cx * 4.5f + sx * 1.5f + 29.2f, cy * 1.8f + sy * 5.2f + 11.7f);

            float cloud = billowA * 0.48f + billowB * 0.32f + streak * 0.20f;
            return Mathf.Clamp01(0.58f + cloud * 0.42f);
        }

        /// <summary>
        /// Pure procedural translucent lens snow-melt droplets &amp; flecks at normalised viewport
        /// coordinates nx, ny in [-1, 1]. Strictly zero in the central sightline.
        /// </summary>
        public static float DropletAlpha(float nx, float ny)
        {
            float r = Mathf.Sqrt(nx * nx * 0.88f + ny * ny * 1.08f);
            float ring = SmoothStep(0.42f, 0.92f, r);
            if (ring <= 0f) return 0f;

            // Cellular droplet beads using deterministic grid hashes.
            const float grid = 9.0f;
            float gx = (nx + 1f) * 0.5f * grid;
            float gy = (ny + 1f) * 0.5f * grid;
            int ix = Mathf.FloorToInt(gx);
            int iy = Mathf.FloorToInt(gy);

            float best = 0f;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int cx = ix + dx, cy = iy + dy;
                float h1 = Hash(cx, cy, 17);
                if (h1 < 0.42f) continue; // sparse droplets
                float px = cx + 0.2f + 0.6f * Hash(cx, cy, 31);
                float py = cy + 0.2f + 0.6f * Hash(cx, cy, 53);
                float rad = Mathf.Lerp(0.11f, 0.26f, Hash(cx, cy, 79));
                float d = Mathf.Sqrt((gx - px) * (gx - px) + (gy - py) * (gy - py));
                if (d < rad)
                {
                    // Soft translucent bead with brighter refractive rim.
                    float t = d / rad;
                    float bead = (1f - t * t) * (0.45f + 0.55f * SmoothStep(0.45f, 0.92f, t));
                    if (bead > best) best = bead;
                }
            }
            return Mathf.Clamp01(best * ring);
        }

        static float Hash(int x, int y, int salt)
        {
            int n = x * 374761393 + y * 668265263 + salt * 1442695041;
            n = (n ^ (n >> 13)) * 1274126177;
            n ^= n >> 16;
            return (n & 0x7fffffff) / (float)0x7fffffff;
        }

        static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        public static Texture2D CreateVeilTexture(int size = 256)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "PowderWhiteoutVeil",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color32[size * size];
            float inv = 1f / size;
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) * inv;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) * inv;
                    float a = VeilAlpha(u, v);
                    byte lum = (byte)(Mathf.Clamp01(0.88f + 0.12f * a) * 255f + 0.5f);
                    byte ab = (byte)(a * 255f + 0.5f);
                    px[row + x] = new Color32(lum, lum, 255, ab);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        public static Texture2D CreateDropletTexture(int size = 256)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "PowderLensDroplets",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color32[size * size];
            float invHalf = 2f / size;
            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) * invHalf - 1f;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) * invHalf - 1f;
                    float a = DropletAlpha(nx, ny);
                    byte ab = (byte)(a * 255f + 0.5f);
                    px[row + x] = new Color32(238, 245, 255, ab);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        void OnDestroy()
        {
            if (veilTexture) Destroy(veilTexture);
            if (dropletTexture) Destroy(dropletTexture);
        }
    }
}
