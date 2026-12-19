using UnityEngine;
using UnityEngine.UI;

namespace Mountain
{
    /// <summary>
    /// Subtle procedural ice-crystal frost rime creeping in from the edges of the rider's
    /// goggles in freezing high-altitude air, cold night runs, and windy snowstorms.
    /// Melts away smoothly when warming up or stepping indoors. Zero per-frame allocations.
    /// </summary>
    public class GoggleFrostEffect : MonoBehaviour
    {
        RawImage frostImage;
        Texture2D frostTexture;
        Canvas frostCanvas;

        public float FrostAmount { get; private set; }

        public static GoggleFrostEffect Create(Transform parent)
        {
            var go = new GameObject("Goggle Frost Overlay");
            go.transform.SetParent(parent, false);
            var effect = go.AddComponent<GoggleFrostEffect>();
            effect.Build();
            return effect;
        }

        void Build()
        {
            frostCanvas = gameObject.AddComponent<Canvas>();
            frostCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            frostCanvas.sortingOrder = -5; // stays strictly beneath HUD and pause/map menus

            var imgGo = new GameObject("Frost Rim");
            imgGo.transform.SetParent(transform, false);
            var rect = imgGo.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            frostTexture = CreateFrostTexture(256);
            frostImage = imgGo.AddComponent<RawImage>();
            frostImage.texture = frostTexture;
            frostImage.raycastTarget = false;
            frostImage.color = new Color(0.86f, 0.93f, 1f, 0f);
            frostCanvas.enabled = false;
        }

        /// <summary>
        /// Steps frost buildup/thaw smoothly based on local air temperature, wind, snowfall,
        /// and whether the rider is indoors or in a menu.
        /// </summary>
        public void Apply(float airTempC, float windSpeed, float snowRate, float night, bool indoors, bool menuOpen, float dt)
        {
            float target = indoors || !GameSettings.ScreenSnow ? 0f : AlpineAtmosphere.GoggleFrostTarget(airTempC, windSpeed, snowRate);
            float rate = target > FrostAmount ? 0.03f : 0.08f; // slow both ways: a gust or a cold hollow must not make it pulse
            FrostAmount = Mathf.MoveTowards(FrostAmount, target, rate * Mathf.Max(dt, 0f));

            if (!GameSettings.ScreenSnow) FrostAmount = 0f;

            if (!frostCanvas || !frostImage) return;
            float visibleAlpha = menuOpen ? 0f : FrostAmount * 0.2f;
            bool show = visibleAlpha > 0.004f;
            if (frostCanvas.enabled != show) frostCanvas.enabled = show;
            if (!show) return;

            var tint = Color.Lerp(new Color(0.88f, 0.95f, 1f, visibleAlpha),
                                  new Color(0.55f, 0.68f, 0.88f, visibleAlpha), night * 0.65f);
            frostImage.color = tint;
        }

        /// <summary>
        /// Pure procedural frost-rime alpha at normalised viewport coordinates nx, ny in [-1, 1].
        /// Strictly zero across the central sightline so gameplay visibility is never obscured,
        /// with feathery crystalline dendrites along the corners and outer frame.
        /// </summary>
        public static float FrostAlpha(float nx, float ny)
        {
            // Elliptical goggle-frame distance (corners frost first, centre stays crystal clear).
            float ex = nx * 0.92f;
            float ey = ny * 1.08f;
            float r = Mathf.Sqrt(ex * ex + ey * ey);
            float edge = SmoothStep(0.64f, 1.18f, r);
            if (edge <= 0f) return 0f;

            // Layered crystalline rime noise along the rim.
            float ang = Mathf.Atan2(ny, nx);
            float crystalA = Mathf.PerlinNoise(nx * 6.5f + 13.2f, ny * 6.5f + 7.4f);
            float crystalB = Mathf.PerlinNoise(nx * 19.0f + 41.7f, ny * 19.0f + 29.1f);
            float feathery = 0.5f + 0.5f * Mathf.Sin(ang * 14f + crystalA * 5.2f) * 0.35f;
            float pattern = Mathf.Clamp01(crystalA * 0.55f + crystalB * 0.45f) * feathery;

            float mask = SmoothStep(0.18f, 0.85f, edge + (pattern - 0.38f) * 0.55f);
            return Mathf.Clamp01(mask * edge * (0.65f + 0.35f * crystalB));
        }

        public static Texture2D CreateFrostTexture(int size = 256)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "GoggleFrostRim",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[size * size];
            float invHalf = 2f / size;
            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) * invHalf - 1f;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) * invHalf - 1f;
                    float a = FrostAlpha(nx, ny);
                    float glint = Mathf.Clamp01(0.84f + 0.16f * Mathf.PerlinNoise(nx * 28f + 3f, ny * 28f + 9f));
                    byte rgb = (byte)(glint * 255f + 0.5f);
                    byte ab = (byte)(a * 255f + 0.5f);
                    pixels[row + x] = new Color32(rgb, rgb, 255, ab);
                }
            }
            tex.SetPixels32(pixels);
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
            if (frostTexture) Destroy(frostTexture);
        }
    }
}
