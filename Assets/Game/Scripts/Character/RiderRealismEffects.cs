using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Mountain
{
    /// <summary>
    /// Runtime visual and audio realism helpers owned by the local player's RiderAnimator:
    /// - Mouth-anchored cold-air breath vapour puffs synced with the breathing phase and fatigue
    /// - Goggle snow/fog screen overlay with real-time left-to-right hand-wipe clearing
    /// - Snow sticking to jacket, pants, gloves, and backpack via MaterialPropertyBlock (_SnowStuck)
    /// - Procedural ski-binding click-in and gear-pickup audio cues (dopplerLevel = 0)
    /// Zero per-frame heap allocations.
    /// </summary>
    public class RiderRealismEffects : MonoBehaviour
    {
        static AudioClip bindingClickClip, gearPickupClip;
        static readonly int SnowStuckId = Shader.PropertyToID("_SnowStuck");
        static readonly int SnowColorId = Shader.PropertyToID("_SnowColor");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly Color BrightSnowColor = new(0.92f, 0.95f, 0.99f, 1f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            bindingClickClip = null;
            gearPickupClip = null;
        }

        // Breath vapour particles
        ParticleSystem breathPs;
        Material puffMat;
        float breathPending;

        // Goggle snow splatter overlay
        Canvas goggleCanvas;
        RawImage goggleImage;
        Texture2D goggleTexture;
        RectTransform goggleRect;

        // Snow coat material property block (reused, zero alloc)
        MaterialPropertyBlock snowBlock;
        readonly List<Renderer> gloveRenderers = new(4);
        readonly List<Renderer> packRenderers = new(4);
        bool renderersCached;

        // Mechanical audio source (binding step-in & gear fetch)
        AudioSource fxSource;

        public void Initialize(RiderAnimator animator)
        {
            snowBlock ??= new MaterialPropertyBlock();
            EnsureAudio();
            EnsureGoggleOverlay();
            EnsureBreathParticles();
            CacheAuxRenderers(animator);
        }

        void EnsureAudio()
        {
            if (fxSource) return;
            fxSource = gameObject.AddComponent<AudioSource>();
            fxSource.playOnAwake = false;
            fxSource.spatialBlend = 0f;
            fxSource.dopplerLevel = 0f;
            fxSource.priority = 96;
        }

        void EnsureBreathParticles()
        {
            if (breathPs) return;
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            if (!shader) return;
            puffMat = new Material(shader) { name = "RiderBreathPuffMat" };
            puffMat.SetTexture("_BaseMap", SnowSpriteTexture.Puff);
            puffMat.SetColor("_BaseColor", Color.white);
            if (puffMat.HasProperty("_Surface")) puffMat.SetFloat("_Surface", 1f);
            if (puffMat.HasProperty("_Blend")) puffMat.SetFloat("_Blend", 0f);
            puffMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            puffMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            puffMat.SetInt("_ZWrite", 0);
            puffMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");     // without it the shader draws every puff as a solid white square
            puffMat.renderQueue = 3000;

            breathPs = ParticleFactory.CreateSnow(
                "Rider Mouth Breath Vapour", transform, puffMat, 120,
                gravity: -0.055f, velocityLimit: 1.5f, dragDampen: 0.16f,
                startScale: 0.22f, midScale: 0.85f, endScale: 1.65f,
                turbulence: 0.14f, spinSpeed: 0.55f);
        }

        void EnsureGoggleOverlay()
        {
            if (goggleCanvas) return;
            var go = new GameObject("Goggle Snow Buildup Overlay");
            go.transform.SetParent(transform, false);
            goggleCanvas = go.AddComponent<Canvas>();
            goggleCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            goggleCanvas.sortingOrder = -4; // just above GoggleFrostEffect (-5), strictly under HUD/menus

            var imgGo = new GameObject("Snow Splatter");
            imgGo.transform.SetParent(go.transform, false);
            goggleRect = imgGo.AddComponent<RectTransform>();
            goggleRect.anchorMin = Vector2.zero;
            goggleRect.anchorMax = Vector2.one;
            goggleRect.offsetMin = Vector2.zero;
            goggleRect.offsetMax = Vector2.zero;

            goggleTexture = CreateGoggleSnowTexture(256);
            goggleImage = imgGo.AddComponent<RawImage>();
            goggleImage.texture = goggleTexture;
            goggleImage.raycastTarget = false;
            goggleImage.color = new Color(0.95f, 0.97f, 1f, 0f);
            goggleCanvas.enabled = false;
        }

        void CacheAuxRenderers(RiderAnimator animator)
        {
            if (renderersCached || !animator) return;
            gloveRenderers.Clear();
            packRenderers.Clear();
            if (animator.gloveL) animator.gloveL.GetComponentsInChildren(true, gloveRenderers);
            if (animator.gloveR)
            {
                var right = animator.gloveR.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < right.Length; i++) gloveRenderers.Add(right[i]);
            }
            if (animator.backpack) animator.backpack.GetComponentsInChildren(true, packRenderers);
            renderersCached = true;
        }

        /// <summary>Updates mouth-anchored cold-air breath vapour puffs synced with the rider's breath phase.</summary>
        public void StepBreath(Transform head, Vector3 riderVel, Vector3 wind, float breathRadians,
                               float airTempC, float hours, float night, float fatigue, bool indoors, float dt)
        {
            if (!breathPs || !head || dt <= 0f) return;
            float strength = RiderBreathModel.VapourStrength(airTempC, hours, night, riderVel.magnitude, fatigue, indoors);
            if (strength <= 0.04f) return;

            // Exhale happens during the falling half of sin(breath): roughly phase in [PI, 2*PI].
            float phase = Mathf.Repeat(breathRadians, Mathf.PI * 2f);
            if (phase < Mathf.PI) return;
            float exhaleU = (phase - Mathf.PI) / Mathf.PI;
            float env = Mathf.Sin(exhaleU * Mathf.PI);
            if (env <= 0.05f) return;

            float rate = Mathf.Lerp(4f, 12f, strength) * env;
            int count = SnowSprayPhysics.ConsumePending(ref breathPending, rate, dt, 5);
            if (count <= 0) return;

            // Mouth lies ~5.5 cm below and ~11.5 cm ahead of the head origin (scale 1 = metres).
            var mouth = head.TransformPoint(new Vector3(0f, -0.055f, 0.115f));
            var outDir = (head.forward + Vector3.down * 0.08f).normalized;
            var baseCol = Color.Lerp(new Color(0.94f, 0.97f, 1f, 1f), new Color(0.76f, 0.84f, 0.96f, 1f), night * 0.55f);
            baseCol.a = Mathf.Lerp(0.04f, 0.13f, strength) * env;

            for (int i = 0; i < count; i++)
            {
                breathPs.Emit(new ParticleSystem.EmitParams
                {
                    position = mouth + Random.insideUnitSphere * 0.012f,
                    velocity = riderVel * 0.55f + outDir * Random.Range(0.24f, 0.55f)
                               + Vector3.up * Random.Range(0.12f, 0.28f) + wind * 0.06f
                               + Random.insideUnitSphere * 0.04f,
                    startSize = Random.Range(0.03f, 0.065f) * (1f + 0.2f * fatigue),
                    rotation = Random.Range(0f, 360f),
                    startLifetime = Random.Range(0.45f, 0.9f),
                    startColor = baseCol
                }, 1);
            }
        }

        public const float OverlayFadeRate = 3f;
        float overlayShown = 1f;

        /// <summary>How opaque the goggle splatter is drawn: full snow through your own eyes, a hint from outside, nothing while hidden.</summary>
        public static float GoggleOverlayAlpha(float buildup, bool firstPerson, float shown) =>
            Mathf.Clamp01(buildup) * (firstPerson ? 0.5f : 0.22f) * Mathf.Clamp01(shown);

        /// <summary>Updates the goggle snow-splatter overlay, wiping horizontally as the hand sweeps across.</summary>
        public void StepGoggleOverlay(in GoggleSnowState state, bool firstPerson, bool menuOpen, float night)
        {
            if (!goggleCanvas || !goggleImage || !goggleRect) return;
            // Full snow splatter in first person; subtle peripheral feedback in third person so players notice it.
            // "menuOpen" is any reason to hide it (a menu, a fall); it eases away and back rather than cutting.
            overlayShown = Mathf.MoveTowards(overlayShown, menuOpen ? 0f : 1f, Time.unscaledDeltaTime * OverlayFadeRate);
            float alpha = GoggleOverlayAlpha(state.Buildup, firstPerson, overlayShown);
            bool show = alpha > 0.005f;
            if (goggleCanvas.enabled != show) goggleCanvas.enabled = show;
            if (!show) return;

            // During the hand wipe, shift the left anchor across the screen so snow physically clears behind the glove.
            float sweep = state.WipeSweep;
            goggleRect.anchorMin = new Vector2(sweep, 0f);
            goggleRect.anchorMax = Vector2.one;
            goggleRect.offsetMin = Vector2.zero;
            goggleRect.offsetMax = Vector2.zero;
            goggleImage.uvRect = new Rect(sweep, 0f, Mathf.Max(0.001f, 1f - sweep), 1f);

            var tint = Color.Lerp(new Color(0.95f, 0.97f, 1f, alpha),
                                  new Color(0.60f, 0.70f, 0.86f, alpha), night * 0.65f);
            goggleImage.color = tint;
        }

        /// <summary>Applies fading snow patches onto jacket, pants, gloves, and backpack after falls/powder.</summary>
        public void ApplySnowCoat(RiderAnimator animator, in SnowCoatState coat)
        {
            if (!animator) return;
            float maxCoat = coat.MaxAmount;
            CacheAuxRenderers(animator);

            // LooseCloth shells (active skinned outfit).
            if (animator.skins != null)
            {
                for (int i = 0; i < animator.skins.Length; i++)
                {
                    var skin = animator.skins[i];
                    if (!skin) continue;        // an outfit that is not worn now too, or it would come back still white
                    var cloth = skin.GetComponent<LooseCloth>();
                    if (!cloth) continue;
                    SetRendererSnow(cloth.TopRenderer, coat.Jacket);
                    SetRendererSnow(cloth.PantsRenderer, coat.Pants);
                }
            }

            // Legacy/fallback tube renderers if present.
            if (animator.torso && animator.torso.TryGetComponent(out Renderer tr)) SetRendererSnow(tr, coat.Jacket);
            if (animator.legL && animator.legL.TryGetComponent(out Renderer lr)) SetRendererSnow(lr, coat.Pants);
            if (animator.legR && animator.legR.TryGetComponent(out Renderer rr)) SetRendererSnow(rr, coat.Pants);

            for (int i = 0; i < gloveRenderers.Count; i++) SetRendererSnow(gloveRenderers[i], coat.Gloves);
            for (int i = 0; i < packRenderers.Count; i++) SetRendererSnow(packRenderers[i], coat.Jacket * 0.2f);     // it lies flat in a tuck: more than a dusting turned it white there
        }

        static Shader surfaceShader;
        static bool surfaceLooked;
        static readonly Dictionary<Material, Material> snowCapable = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSnowCapable()
        {
            snowCapable.Clear();
            surfaceShader = null;
            surfaceLooked = false;
        }

        /// <summary>How much of the shader's snow cover a coat amount asks for: subtle, easing in, never a full white suit.</summary>
        public static float CoverFor(float amount)
        {
            float a = Mathf.Clamp01(amount);
            return Mathf.Clamp01(a * Mathf.Lerp(0.55f, 0.88f, a));
        }

        /// <summary>How far the plain colour is pulled to snow white when a material has no snow shader.</summary>
        public static float TintFor(float amount) => Mathf.Clamp01(amount) * 0.42f;

        /// <summary>
        /// A rider material that can carry snow: the Mountain/Surface shader has _SnowStuck, a plain
        /// URP Lit one does not. Such a material is swapped, once, for a copy on the Surface shader
        /// (it reads the same colour and gloss settings), so the coat can lie in patches.
        /// </summary>
        static Material WithSnowShader(Material m)
        {
            if (!m || m.HasProperty(SnowStuckId)) return m;
            if (snowCapable.TryGetValue(m, out var done)) return done;
            Material result = m;
            if (!surfaceLooked) { surfaceShader = Shader.Find("Mountain/Surface"); surfaceLooked = true; }
            if (surfaceShader && m.shader && m.shader.name == "Universal Render Pipeline/Lit" && m.renderQueue < 2450
                && !(m.HasProperty("_Surface") && m.GetFloat("_Surface") > 0.5f))
            {
                result = new Material(m) { name = m.name + " (snow)", shader = surfaceShader };
                result.SetFloat("_SnowCover", 0f);
                result.SetFloat(SnowStuckId, 0f);
                result.SetColor(SnowColorId, BrightSnowColor);
            }
            snowCapable[m] = result;
            return result;
        }

        void SetRendererSnow(Renderer r, float amount)
        {
            if (!r) return;
            var mats = r.sharedMaterials;
            bool swapped = false;
            for (int i = 0; i < mats.Length; i++)
            {
                var upgraded = WithSnowShader(mats[i]);
                if (upgraded != mats[i]) { mats[i] = upgraded; swapped = true; }
            }
            if (swapped) r.sharedMaterials = mats;

            if (amount <= 0.004f)
            {
                r.SetPropertyBlock(null);
                return;
            }
            snowBlock.Clear();
            bool shaderSnow = false;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] && mats[i].HasProperty(SnowStuckId)) { shaderSnow = true; break; }
            if (shaderSnow)
            {
                snowBlock.SetFloat(SnowStuckId, CoverFor(amount));
                snowBlock.SetColor(SnowColorId, BrightSnowColor);
                r.SetPropertyBlock(snowBlock);
            }
            else if (mats.Length == 1 && mats[0] && mats[0].HasProperty(BaseColorId))
            {
                // One plain material: a white tint is all there is. (Several would all take the first one's colour.)
                snowBlock.SetColor(BaseColorId, Color.Lerp(mats[0].GetColor(BaseColorId), BrightSnowColor, TintFor(amount)));
                r.SetPropertyBlock(snowBlock);
            }
        }

        /// <summary>Plays a crisp mechanical twin-clack ski binding click-in sound.</summary>
        public void PlayBindingClick()
        {
            EnsureAudio();
            if (!fxSource) return;
            bindingClickClip ??= BuildBindingClickClip();
            fxSource.pitch = Random.Range(0.95f, 1.05f);
            fxSource.PlayOneShot(bindingClickClip, 0.58f * GameSettings.Effects);
        }

        /// <summary>Plays a short ski/pole pickup clack when walking up to fetch yard-sale gear.</summary>
        public void PlayGearPickup()
        {
            EnsureAudio();
            if (!fxSource) return;
            gearPickupClip ??= SoundKit.SkiClack("GearPickupClack", 419);
            fxSource.pitch = Random.Range(0.96f, 1.06f);
            fxSource.PlayOneShot(gearPickupClip, 0.48f * GameSettings.Effects);
        }

        /// <summary>Procedural snow-splatter + foggy-lens texture for goggle snow buildup.</summary>
        public static Texture2D CreateGoggleSnowTexture(int size = 256)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "GoggleSnowSplatter",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color32[size * size];
            float inv = 2f / size;
            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) * inv - 1f;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) * inv - 1f;
                    float a = GoggleSnowAlpha(nx, ny);
                    float grain = 0.88f + 0.12f * Mathf.PerlinNoise(nx * 24f + 5.1f, ny * 24f + 11.7f);
                    byte rgb = (byte)(grain * 255f + 0.5f);
                    byte ab = (byte)(Mathf.Clamp01(a) * 255f + 0.5f);
                    px[row + x] = new Color32(rgb, rgb, 255, ab);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>Pure procedural alpha for goggle snow splatters and mist at normalised coords [-1, 1].</summary>
        public static float GoggleSnowAlpha(float nx, float ny)
        {
            float r = Mathf.Sqrt(nx * nx * 0.85f + ny * ny * 1.05f);
            // Soft condensation mist over the outer lens + scattered powdery clumps across the mid-field.
            float rimFog = Mathf.SmoothStep(0.32f, 1.08f, r) * 0.58f;
            float n1 = Mathf.PerlinNoise(nx * 4.2f + 19.3f, ny * 4.2f + 3.7f);
            float n2 = Mathf.PerlinNoise(nx * 11.5f + 7.4f, ny * 11.5f + 27.1f);
            float n3 = Mathf.PerlinNoise(nx * 23.0f + 41.2f, ny * 23.0f + 13.8f);
            float clump = Mathf.SmoothStep(0.56f, 0.78f, n1 * 0.55f + n2 * 0.35f + n3 * 0.10f);
            // Keep a modest visual window right at dead centre while still clearly showing splatter clumps.
            float centerRelief = Mathf.Lerp(0.45f, 1f, Mathf.SmoothStep(0.05f, 0.48f, r));
            return Mathf.Clamp01((rimFog + clump * 0.72f) * centerRelief);
        }

        /// <summary>Synthesizes a crisp double-click alpine ski binding heel-piece snap.</summary>
        public static AudioClip BuildBindingClickClip()
        {
            const int rate = SoundKit.Rate;
            const float seconds = 0.42f;
            int n = Mathf.CeilToInt(rate * seconds);
            var data = new float[n];
            var rng = new System.Random(733);

            void StampClick(int offset, float gain, float pitch)
            {
                int len = Mathf.Min(n - offset, (int)(rate * 0.085f));
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)rate;
                    // Plastic boot sole thump + metallic heel-spring snap.
                    float thump = Mathf.Sin(t * Mathf.PI * 2f * 165f * pitch) * Mathf.Exp(-t * 48f) * 0.55f;
                    float clack = Mathf.Sin(t * Mathf.PI * 2f * 1420f * pitch) * Mathf.Exp(-t * 115f) * 0.50f;
                    float ring = Mathf.Sin(t * Mathf.PI * 2f * 2850f * pitch) * Mathf.Exp(-t * 160f) * 0.32f;
                    float noise = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 180f) * 0.40f;
                    data[offset + i] += (thump + clack + ring + noise) * gain;
                }
            }

            // Left boot step-in, then right boot step-in 210 ms later.
            StampClick((int)(rate * 0.015f), 0.72f, 1.0f);
            StampClick((int)(rate * 0.225f), 0.80f, 1.06f);

            var clip = AudioClip.Create("SkiBindingClick", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        void OnDestroy()
        {
            if (puffMat) Destroy(puffMat);
            if (goggleTexture) Destroy(goggleTexture);
        }
    }
}
