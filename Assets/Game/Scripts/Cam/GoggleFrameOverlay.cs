using UnityEngine;
using UnityEngine.UI;

namespace Mountain
{
    /// <summary>
    /// Pure fixed-capacity droplet simulation for the first-person ski goggle lens.
    /// Zero per-frame heap allocations; spawns droplets in snowfall, powder/slush spray and
    /// landings, slides heavy droplets downward with gravity and camera bank, and dries indoors.
    /// </summary>
    public sealed class GoggleDropletPool
    {
        public const int Capacity = 24;

        public struct Droplet
        {
            public bool Active;
            public float X;             // normalised viewport [0..1]
            public float Y;             // normalised viewport [0..1] (0 = bottom, 1 = top)
            public float Radius;        // normalised height fraction (0.014..0.032)
            public float Age;
            public float MaxLife;
            public float SlideSpeed;    // downward viewport units / s
            public float Streak;        // vertical elongation ratio (0..1.4)
            public float Alpha;         // current opacity 0..1
        }

        readonly Droplet[] items = new Droplet[Capacity];
        uint rngState = 0x51A7BEEFu;
        float spawnAccum;

        public int ActiveCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Capacity; i++)
                    if (items[i].Active) n++;
                return n;
            }
        }

        public Droplet Get(int index) => items[index];

        public void Clear()
        {
            for (int i = 0; i < Capacity; i++) items[i].Active = false;
            spawnAccum = 0f;
        }

        float Next01()
        {
            uint x = rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            rngState = x == 0u ? 0x9E3779B9u : x;
            return (rngState & 0x00FFFFFFu) / (float)0x01000000u;
        }

        float NextRange(float a, float b) => a + (b - a) * Next01();

        /// <summary>Spawns a burst of snow/water droplets on landings or powder face shots.</summary>
        public void AddBurst(float strength)
        {
            int count = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(strength) * 7f), 1, 8);
            for (int i = 0; i < count; i++) SpawnOne(0.75f + 0.25f * strength);
        }

        /// <summary>Steps droplet spawning, gravity sliding, bank drift and evaporation.</summary>
        public void Step(float dt, float snowRate, float spray, float slush, float airTempC, float speed, float bankDeg, bool indoors)
        {
            dt = Mathf.Max(0f, dt);
            if (dt <= 0f) return;

            // Warm/wet conditions melt snowflakes into heavier beads; cold dry air produces fewer fine droplets.
            float wetness = Mathf.Clamp01(Mathf.InverseLerp(-12f, 2f, airTempC) * 0.65f + Mathf.Clamp01(slush) * 0.55f + 0.22f);
            float snowDrive = Mathf.Clamp01(snowRate / 900f) * (0.45f + 0.55f * wetness);
            float sprayDrive = Mathf.Clamp01(spray) * (0.55f + 0.45f * wetness);

            if (!indoors)
            {
                float rate = snowDrive * 3.8f + sprayDrive * 5.2f;
                if (rate > 0.01f)
                {
                    spawnAccum += rate * dt;
                    int toSpawn = Mathf.Min(4, (int)spawnAccum);
                    spawnAccum -= toSpawn;
                    for (int i = 0; i < toSpawn; i++)
                        SpawnOne(Mathf.Clamp01(0.45f + 0.55f * Mathf.Max(snowDrive, sprayDrive)));
                }
            }
            else
            {
                spawnAccum = 0f;
            }

            // High airflow across the lens + warm indoor air accelerate drying.
            float dryRate = indoors ? 2.8f : (1f + Mathf.InverseLerp(12f, 30f, speed) * 0.65f);
            float bankSlip = Mathf.Sin(Mathf.Clamp(bankDeg, -45f, 45f) * Mathf.Deg2Rad) * 0.032f;

            for (int i = 0; i < Capacity; i++)
            {
                if (!items[i].Active) continue;
                ref var d = ref items[i];
                d.Age += dt * dryRate;
                if (d.Age >= d.MaxLife || d.Y < 0.03f)
                {
                    d.Active = false;
                    continue;
                }

                // Heavier droplets begin sliding after clinging briefly to the lens.
                float slideStart = d.MaxLife * 0.18f;
                if (d.Age > slideStart && d.SlideSpeed > 0f)
                {
                    float slide = d.SlideSpeed * (1f + Mathf.InverseLerp(8f, 24f, speed) * 0.4f);
                    d.Y -= slide * dt;
                    d.X = Mathf.Clamp(d.X + bankSlip * dt, 0.04f, 0.96f);
                    d.Streak = Mathf.Min(1.25f, d.Streak + slide * 5.5f * dt);
                }

                float fadeIn = Mathf.Clamp01(d.Age / 0.14f);
                float fadeOut = Mathf.Clamp01((d.MaxLife - d.Age) / Mathf.Max(0.45f, d.MaxLife * 0.35f));
                d.Alpha = fadeIn * fadeOut * Mathf.Lerp(0.42f, 0.82f, Mathf.InverseLerp(0.013f, 0.030f, d.Radius));
            }
        }

        void SpawnOne(float weight)
        {
            int slot = -1;
            float oldest = -1f;
            for (int i = 0; i < Capacity; i++)
            {
                if (!items[i].Active) { slot = i; break; }
                float normAge = items[i].Age / Mathf.Max(0.1f, items[i].MaxLife);
                if (normAge > oldest) { oldest = normAge; slot = i; }
            }

            // Keep the dead-center sightline clear by picking a point inside the goggle lens ring.
            float x = 0.2f, y = 0.7f;
            for (int tries = 0; tries < 6; tries++)
            {
                x = NextRange(0.09f, 0.91f);
                y = NextRange(0.16f, 0.88f);
                float dx = x - 0.5f;
                float dy = y - 0.5f;
                bool inCenter = Mathf.Abs(dx) < 0.15f && Mathf.Abs(dy) < 0.14f;
                // Avoid sitting behind the solid outer goggle frame.
                float nx = x * 2f - 1f;
                float ny = y * 2f - 1f;
                bool insideLens = GoggleFrameOverlay.FrameAlphaAt(nx, ny) < 0.15f;
                if (!inCenter && insideLens) break;
            }

            float radius = NextRange(0.013f, 0.029f) * Mathf.Lerp(0.85f, 1.15f, weight);
            float heavy = Mathf.InverseLerp(0.017f, 0.030f, radius);
            items[slot] = new Droplet
            {
                Active = true,
                X = x,
                Y = y,
                Radius = radius,
                Age = 0f,
                MaxLife = NextRange(2.8f, 6.2f),
                SlideSpeed = heavy > 0.15f ? NextRange(0.014f, 0.048f) * heavy : 0f,
                Streak = 0f,
                Alpha = 0f
            };
        }
    }

    /// <summary>
    /// Optional first-person ski goggle frame overlay with curved optical lens tint
    /// (following GameSettings.Lens) and dynamic meltwater/spray droplets.
    /// Attached to FollowCamera; zero per-frame allocations and zero GPU cost when hidden.
    /// </summary>
    public class GoggleFrameOverlay : MonoBehaviour
    {
        public const int FrameSortingOrder = -3;    // above GoggleFrostEffect (-5) and snow splatter (-4), strictly below HUD/menus

        Canvas canvas;
        RectTransform rootRect;
        RawImage tintImage, frameImage;
        Texture2D frameTex, tintTex, dropletTex;
        RawImage[] dropletImages;
        RectTransform[] dropletRects;

        readonly GoggleDropletPool droplets = new();
        float overlayAlpha;
        bool built;

        /// <summary>Current blended visibility of the goggle overlay (0..1).</summary>
        public float Visibility => overlayAlpha;

        /// <summary>Active droplet count currently visible on the lens.</summary>
        public int ActiveDropletCount => droplets.ActiveCount;

        public static GoggleFrameOverlay Create(Transform parent)
        {
            var go = new GameObject("Goggle Frame Overlay");
            go.transform.SetParent(parent, false);
            return go.AddComponent<GoggleFrameOverlay>();
        }

        public void EnsureBuilt()
        {
            if (built) return;
            built = true;

            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = FrameSortingOrder;

            // Oversized root so subtle head-motion parallax never exposes a gap at screen edges.
            var rootGo = new GameObject("Goggle Root");
            rootGo.transform.SetParent(transform, false);
            rootRect = rootGo.AddComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = new Vector2(-18f, -18f);
            rootRect.offsetMax = new Vector2(18f, 18f);

            // 1. Curved peripheral optical lens tint layer.
            var tintGo = new GameObject("Lens Tint");
            tintGo.transform.SetParent(rootGo.transform, false);
            var tintRect = tintGo.AddComponent<RectTransform>();
            StretchFull(tintRect);
            tintTex = CreateLensTintTexture(128);
            tintImage = tintGo.AddComponent<RawImage>();
            tintImage.texture = tintTex;
            tintImage.raycastTarget = false;
            tintImage.color = Color.clear;

            // 2. Reusable pool of refracted meltwater/spray droplets.
            var dropParent = new GameObject("Lens Droplets");
            dropParent.transform.SetParent(rootGo.transform, false);
            var dropParentRect = dropParent.AddComponent<RectTransform>();
            StretchFull(dropParentRect);

            dropletTex = CreateDropletTexture(64);
            dropletImages = new RawImage[GoggleDropletPool.Capacity];
            dropletRects = new RectTransform[GoggleDropletPool.Capacity];
            for (int i = 0; i < GoggleDropletPool.Capacity; i++)
            {
                var dGo = new GameObject("Droplet");
                dGo.transform.SetParent(dropParent.transform, false);
                var r = dGo.AddComponent<RectTransform>();
                r.anchorMin = new Vector2(0.5f, 0.5f);
                r.anchorMax = new Vector2(0.5f, 0.5f);
                r.pivot = new Vector2(0.5f, 0.5f);
                var img = dGo.AddComponent<RawImage>();
                img.texture = dropletTex;
                img.raycastTarget = false;
                img.enabled = false;
                dropletImages[i] = img;
                dropletRects[i] = r;
            }

            // 3. Sculpted dark matte ski-goggle frame + nose bridge cutout.
            var frameGo = new GameObject("Goggle Frame");
            frameGo.transform.SetParent(rootGo.transform, false);
            var frameRect = frameGo.AddComponent<RectTransform>();
            StretchFull(frameRect);
            frameTex = CreateFrameTexture(512, 288);
            frameImage = frameGo.AddComponent<RawImage>();
            frameImage.texture = frameTex;
            frameImage.raycastTarget = false;
            frameImage.color = Color.clear;

            canvas.enabled = false;
        }

        static void StretchFull(RectTransform r)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = Vector2.zero;
            r.offsetMax = Vector2.zero;
        }

        /// <summary>Spawns a burst of lens droplets on snow landings or heavy spray.</summary>
        public void AddSprayBurst(float strength) => droplets.AddBurst(strength);

        public void ClearDroplets() => droplets.Clear();

        /// <summary>
        /// Steps visibility fade, lens tint, droplet motion and subtle head-parallax shift.
        /// Zero heap allocations.
        /// </summary>
        public void Apply(
            bool showFrame, GameSettings.GoggleLens lens, float night,
            float snowRate, float spray, float slush, float airTempC, float speed, float bankDeg,
            Vector2 parallaxPx, bool indoors, bool menuOpen, float dt)
        {
            float targetAlpha = showFrame && !indoors && !menuOpen ? 1f : 0f;
            float fadeRate = targetAlpha > overlayAlpha ? 8f : 10f;
            float stepDt = Mathf.Max(0f, dt);
            overlayAlpha = stepDt > 0f
                ? Mathf.MoveTowards(overlayAlpha, targetAlpha, fadeRate * stepDt)
                : targetAlpha;

            if (overlayAlpha <= 0.002f)
            {
                if (built && canvas && canvas.enabled) canvas.enabled = false;
                if (indoors || !showFrame) droplets.Clear();
                return;
            }

            EnsureBuilt();
            if (!canvas.enabled) canvas.enabled = true;

            droplets.Step(stepDt, snowRate, spray, slush, airTempC, speed, bankDeg, indoors);

            // Subtle goggle inertia shift clamped strictly inside the 18px overscan margin.
            float px = Mathf.Clamp(parallaxPx.x, -12f, 12f);
            float py = Mathf.Clamp(parallaxPx.y, -12f, 12f);
            rootRect.offsetMin = new Vector2(-18f + px, -18f + py);
            rootRect.offsetMax = new Vector2(18f + px, 18f + py);

            tintImage.color = LensTintColor(lens, night, overlayAlpha);
            frameImage.color = new Color(1f, 1f, 1f, overlayAlpha);

            float screenH = Mathf.Max(360f, Screen.height);
            var dropTint = DropletTintColor(lens, night);
            for (int i = 0; i < GoggleDropletPool.Capacity; i++)
            {
                var d = droplets.Get(i);
                var img = dropletImages[i];
                bool vis = d.Active && d.Alpha * overlayAlpha > 0.01f;
                if (img.enabled != vis) img.enabled = vis;
                if (!vis) continue;

                var r = dropletRects[i];
                var anchor = new Vector2(d.X, d.Y);
                r.anchorMin = anchor;
                r.anchorMax = anchor;
                r.anchoredPosition = Vector2.zero;
                float sizePx = d.Radius * screenH;
                r.sizeDelta = new Vector2(sizePx, sizePx * (1f + d.Streak));

                var c = dropTint;
                c.a = d.Alpha * overlayAlpha;
                img.color = c;
            }
        }

        /// <summary>
        /// Pure procedural ski-goggle frame opacity at normalised viewport coords nx, ny in [-1, 1].
        /// Strictly 0 across the wide central sightline, with a curved superellipse rim and a
        /// soft anatomical nose-bridge cutout at the bottom centre.
        /// </summary>
        public static float FrameAlphaAt(float nx, float ny)
        {
            // Nose-bridge cutout rising gently from the bottom centre.
            float noseLift = 0.21f * Mathf.Exp(-(nx * nx) / (0.20f * 0.20f));
            float bottomShift = ny < 0f ? noseLift : 0f;
            // Mathf.SmoothStep interpolates (it is not a step): the weight must run 0..1 as ny goes 0 -> -0.55.
            float ay = ny - bottomShift * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, -0.55f, ny));

            // Wide ski-goggle superellipse opening (keeps >82% of the screen completely clear).
            float rx = Mathf.Abs(nx) / 0.945f;
            float ry = Mathf.Abs(ay) / 0.885f;
            float d = Mathf.Pow(Mathf.Pow(rx, 3.2f) + Mathf.Pow(ry, 3.2f), 1f / 3.2f);

            // Soft inner foam shadow feathering smoothly into opaque matte goggle housing.
            float innerShadow = SmoothStep(0.86f, 0.965f, d) * 0.32f;
            float solidRim = SmoothStep(0.955f, 1.015f, d);
            return Mathf.Clamp01(Mathf.Max(innerShadow, solidRim));
        }

        /// <summary>Pure procedural lens tint color matching GameSettings.Lens and ambient night level.</summary>
        public static Color LensTintColor(GameSettings.GoggleLens lens, float night, float visibility)
        {
            float n = Mathf.Clamp01(night);
            float v = Mathf.Clamp01(visibility);
            float dayDim = Mathf.Lerp(1f, 0.42f, n);
            return lens switch
            {
                GameSettings.GoggleLens.Amber => new Color(1.00f, 0.72f, 0.26f, 0.24f * dayDim * v),
                GameSettings.GoggleLens.Rose  => new Color(1.00f, 0.56f, 0.70f, 0.22f * dayDim * v),
                _                             => new Color(0.84f, 0.93f, 1.00f, 0.08f * dayDim * v)
            };
        }

        static Color DropletTintColor(GameSettings.GoggleLens lens, float night)
        {
            var baseCol = lens switch
            {
                GameSettings.GoggleLens.Amber => new Color(1.00f, 0.93f, 0.80f, 1f),
                GameSettings.GoggleLens.Rose  => new Color(1.00f, 0.88f, 0.92f, 1f),
                _                             => new Color(0.92f, 0.97f, 1.00f, 1f)
            };
            return Color.Lerp(baseCol, new Color(0.58f, 0.68f, 0.84f, 1f), Mathf.Clamp01(night) * 0.65f);
        }

        /// <summary>Procedural opacity for a single curved refracted droplet bead at local dx, dy in [-1, 1].</summary>
        public static float DropletAlphaAt(float dx, float dy)
        {
            // Slight teardrop taper toward top (+dy).
            float taper = 1f - Mathf.Clamp01(dy) * 0.18f;
            float r = Mathf.Sqrt((dx / taper) * (dx / taper) + dy * dy);
            if (r >= 1f) return 0f;

            float edge = SmoothStep(1f, 0.76f, r);
            float rimRing = SmoothStep(0.45f, 0.86f, r) * 0.55f;
            float body = 0.26f;

            // Crisp upper-left specular glint + softer lower-right internal caustic.
            float glintD = Mathf.Sqrt((dx + 0.30f) * (dx + 0.30f) + (dy - 0.32f) * (dy - 0.32f));
            float glint = SmoothStep(0.32f, 0.05f, glintD) * 0.75f;

            return Mathf.Clamp01((body + rimRing + glint) * edge);
        }

        public static Texture2D CreateFrameTexture(int width = 512, int height = 288)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "SkiGoggleFrame",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color32[width * height];
            float invX = 2f / width;
            float invY = 2f / height;
            for (int y = 0; y < height; y++)
            {
                float ny = (y + 0.5f) * invY - 1f;
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    float nx = (x + 0.5f) * invX - 1f;
                    float a = FrameAlphaAt(nx, ny);
                    // Subtle matte charcoal TPU + inner bevel highlight along the inner edge of the frame.
                    float bevel = a > 0.32f && a < 0.96f ? 0.09f : 0f;
                    float microTex = (Mathf.PerlinNoise(nx * 24f + 5f, ny * 18f + 9f) - 0.5f) * 0.03f;
                    float shade = Mathf.Clamp01(0.055f + bevel + microTex + (ny > 0f ? 0.015f : 0f));
                    byte c = (byte)(shade * 255f + 0.5f);
                    byte ab = (byte)(a * 255f + 0.5f);
                    px[row + x] = new Color32(c, (byte)Mathf.Min(255, c + 2), (byte)Mathf.Min(255, c + 5), ab);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        public static Texture2D CreateLensTintTexture(int size = 128)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "SkiGoggleLensTint",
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
                    float r = Mathf.Sqrt(nx * nx * 0.85f + ny * ny * 1.05f);
                    // Gentle center tint (0.28) rising toward curved peripheral rim (1.0) + faint top glare band.
                    float curved = Mathf.Lerp(0.28f, 1.0f, SmoothStep(0.20f, 1.05f, r));
                    float topSheen = SmoothStep(0.55f, 0.98f, ny) * 0.25f;
                    byte ab = (byte)(Mathf.Clamp01(curved + topSheen) * 255f + 0.5f);
                    px[row + x] = new Color32(255, 255, 255, ab);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        public static Texture2D CreateDropletTexture(int size = 64)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "SkiGoggleDroplet",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color32[size * size];
            float inv = 2f / size;
            for (int y = 0; y < size; y++)
            {
                float dy = (y + 0.5f) * inv - 1f;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) * inv - 1f;
                    float a = DropletAlphaAt(dx, dy);
                    // Upper-left specular highlight bright, lower-right meniscus slightly shaded for 3D depth.
                    float glintD = Mathf.Sqrt((dx + 0.30f) * (dx + 0.30f) + (dy - 0.32f) * (dy - 0.32f));
                    float glint = SmoothStep(0.30f, 0.04f, glintD);
                    float lowerShade = SmoothStep(0.15f, -0.85f, dy) * 0.32f;
                    float lum = Mathf.Clamp01(0.78f - lowerShade + glint * 0.45f);
                    byte rgb = (byte)(lum * 255f + 0.5f);
                    byte ab = (byte)(a * 255f + 0.5f);
                    px[row + x] = new Color32(rgb, (byte)Mathf.Min(255, rgb + 6), 255, ab);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        void OnDestroy()
        {
            if (frameTex) Destroy(frameTex);
            if (tintTex) Destroy(tintTex);
            if (dropletTex) Destroy(dropletTex);
        }
    }
}
