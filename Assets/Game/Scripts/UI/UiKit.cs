using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// A piece of text that is only rebuilt when what it says changes: OnGUI runs several
    /// times a frame, and a new string each time is garbage to be collected.
    ///   if (cache.Stale(value)) cache.Text = $"...";
    /// </summary>
    public struct CachedText<T> where T : System.IEquatable<T>
    {
        T key;
        public string Text;

        public bool Stale(T now)
        {
            if (Text != null && key.Equals(now)) return false;
            key = now;
            return true;
        }
    }

    /// <summary>
    /// Drawing pieces for the interface: rounded cards, key caps and text. Everything is
    /// laid out on a 1080-high design and scaled to the screen; in a narrow window it is
    /// scaled by the width instead, so nothing is cut off.
    /// </summary>
    public class UiKit
    {
        public static readonly System.Globalization.CultureInfo Turkish = new("tr-TR");
        public static readonly Color Card = new(0.045f, 0.062f, 0.095f, 0.82f);
        public static readonly Color Edge = new(1f, 1f, 1f, 0.11f);
        public static readonly Color Danger = new(1f, 0.38f, 0.33f, 1f);
        static readonly Color Ink = new(0.012f, 0.006f, 0f, 1f);
        public static readonly Color Soft = new(0.76f, 0.83f, 0.93f, 1f);
        public static readonly Color Accent = new(1f, 0.66f, 0.24f, 1f);

        const int Corner = 16, SmallCorner = 7;

        // Shared: every window draws with the same two patches, and they outlive a change of map.
        static Texture2D rounded, tight, ring, tightRing;
        static Font typeface;
        static Sprite roundedSprite, ringSprite;
        GUIStyle box, smallBox, edgeBox, smallEdgeBox, text;

        // The first of these the machine has; the browser build keeps the engine's own letters.
        static readonly string[] Faces = { "Avenir Next", "Segoe UI", "Helvetica Neue", "Roboto", "Noto Sans" };

        /// <summary>The lettering of the whole interface.</summary>
        public static Font Typeface
        {
            get
            {
                if (typeface) return typeface;
                if (Application.platform != RuntimePlatform.WebGLPlayer)
                {
                    var installed = new System.Collections.Generic.HashSet<string>(Font.GetOSInstalledFontNames());
                    foreach (var face in Faces)
                    {
                        if (!installed.Contains(face)) continue;
                        typeface = Font.CreateDynamicFontFromOSFont(face, 24);
                        if (typeface) break;
                    }
                }
                if (!typeface) typeface = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return typeface;
            }
        }

        /// <summary>Rounded patches for the menus built with Unity UI: a filled one, or only its rim.</summary>
        public static Sprite PatchSprite(bool rim)
        {
            ref var sprite = ref rim ? ref ringSprite : ref roundedSprite;
            if (sprite) return sprite;
            var texture = Rounded(Corner, rim ? 1.5f : 0f);
            sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f),
                                   100f, 0, SpriteMeshType.FullRect, new Vector4(Corner, Corner, Corner, Corner));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
        readonly GUIContent measured = new();

        public const float DesignHeight = 1080f;
        public float Width { get; private set; }
        public float Height { get; private set; } = DesignHeight;
        /// <summary>How solid everything drawn next is: for things that fade in and out.</summary>
        public float Alpha { get; set; } = 1f;

        /// <summary>
        /// The events the interface needs: drawing, and the mouse (or a finger) for its
        /// buttons. Anything else can be skipped.
        /// </summary>
        public static bool Wanted(EventType type) =>
            type is EventType.Repaint or EventType.MouseDown or EventType.MouseUp or EventType.MouseDrag;

        /// <summary>Screen pixels per design unit, for a window that must show at least this width.</summary>
        public static float Scale(float screenWidth, float screenHeight, float minWidth) =>
            minWidth > 0f ? Mathf.Min(screenHeight / DesignHeight, screenWidth / minWidth) : screenHeight / DesignHeight;

        /// <summary>Formats an integer with Turkish grouping separators (e.g. 1.250).</summary>
        public static string FormatNumber(int value) => value.ToString("N0", Turkish);

        public void Begin(float minWidth = 0f)
        {
            if (!rounded || !tight || box == null || box.normal.background != rounded) Build();
            Alpha = 1f;
            float scale = Mathf.Max(0.01f, Scale(Screen.width, Screen.height, minWidth));
            GUI.skin.font = Typeface;      // styles without a face of their own follow the skin
            Width = Screen.width / scale;
            Height = Screen.height / scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        }

        static Texture2D Rounded(int radius, float rim = 0f)
        {
            int size = radius * 2 + 12;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0f, Mathf.Max(radius - x - 0.5f, x + 0.5f - (size - radius)));
                float dy = Mathf.Max(0f, Mathf.Max(radius - y - 0.5f, y + 0.5f - (size - radius)));
                float inside = radius - Mathf.Sqrt(dx * dx + dy * dy);
                if (dx <= 0f || dy <= 0f)       // along a straight side the distance is to that side
                    inside = Mathf.Min(inside, Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y)) + 0.5f);
                float alpha = Mathf.Clamp01(inside);
                if (rim > 0f) alpha *= Mathf.Clamp01(rim + 0.5f - inside);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
            texture.Apply();
            return texture;
        }

        void Build()
        {
            if (!rounded) rounded = Rounded(Corner);
            if (!tight) tight = Rounded(SmallCorner);
            box = new GUIStyle { border = new RectOffset(Corner, Corner, Corner, Corner) };
            box.normal.background = rounded;
            smallBox = new GUIStyle { border = new RectOffset(SmallCorner, SmallCorner, SmallCorner, SmallCorner) };
            smallBox.normal.background = tight;
            if (!ring) ring = Rounded(Corner, 1.5f);
            if (!tightRing) tightRing = Rounded(SmallCorner, 1.5f);
            edgeBox = new GUIStyle { border = new RectOffset(Corner, Corner, Corner, Corner) };
            edgeBox.normal.background = ring;
            smallEdgeBox = new GUIStyle { border = new RectOffset(SmallCorner, SmallCorner, SmallCorner, SmallCorner) };
            smallEdgeBox.normal.background = tightRing;
            text = new GUIStyle { richText = false, clipping = TextClipping.Overflow };
        }

        // The project renders in linear light, which lifts the colours of flat patches: without
        // this a near-black card comes out a pale grey-blue.
        static Color Patch(Color colour) =>
            QualitySettings.activeColorSpace == ColorSpace.Linear
                ? new Color(Mathf.GammaToLinearSpace(colour.r), Mathf.GammaToLinearSpace(colour.g), Mathf.GammaToLinearSpace(colour.b), colour.a)
                : colour;

        void Fill(Rect rect, Color colour, GUIStyle style)
        {
            var previous = GUI.color;
            colour.a *= Alpha;
            GUI.color = Patch(colour);
            GUI.Box(rect, GUIContent.none, style);
            GUI.color = previous;
        }

        /// <summary>A rounded patch of colour. Thin ones get tighter corners.</summary>
        public void Panel(Rect rect, Color colour) =>
            Fill(rect, colour, Mathf.Min(rect.width, rect.height) < Corner * 2 ? smallBox : box);

        /// <summary>A plain rectangle, for dimming the whole view and for fine rules.</summary>
        public void Flat(Rect rect, Color colour)
        {
            var previous = GUI.color;
            colour.a *= Alpha;
            GUI.color = Patch(colour);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        /// <summary>
        /// A shade that fades out sideways, from the edge of the screen inward: it keeps
        /// lettering readable over bright snow without boxing it in.
        /// </summary>
        public void Shade(Rect rect, Color colour, bool fromLeft, bool fromTop = true)
        {
            int corner = (fromLeft ? 0 : 1) + (fromTop ? 0 : 2);
            if (!shades[corner]) shades[corner] = CornerShade(fromLeft, fromTop);
            var previous = GUI.color;
            colour.a *= Alpha;
            GUI.color = Patch(colour);
            GUI.DrawTexture(rect, shades[corner], ScaleMode.StretchToFill, true);
            GUI.color = previous;
        }

        static readonly Texture2D[] shades = new Texture2D[4];

        /// <summary>Dark in one corner of the screen, fading smoothly to nothing across and down.</summary>
        static Texture2D CornerShade(bool fromLeft, bool fromTop)
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (fromLeft ? x : size - 1 - x) / (size - 1f);
                // Texture rows run bottom to top.
                float v = (fromTop ? size - 1 - y : y) / (size - 1f);
                float across = 1f - u * u * (3f - 2f * u);
                float down = 1f - Mathf.Pow(Mathf.Clamp01((v - 0.35f) / 0.65f), 1.5f);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, across * down));
            }
            texture.Apply();
            return texture;
        }

        /// <summary>A small round dot, for gauges.</summary>
        public void Dot(Rect rect, Color colour) => Fill(rect, colour, smallBox);

        /// <summary>A hairline round a patch.</summary>
        public void Rim(Rect rect, Color colour) =>
            Fill(rect, colour, Mathf.Min(rect.width, rect.height) < Corner * 2 ? smallEdgeBox : edgeBox);

        /// <summary>
        /// The face of a button in the windows drawn here: quiet glass, lit in the accent colour
        /// under the pointer or when chosen.
        /// </summary>
        public void ButtonFace(Rect rect, string words, int size, bool enabled, bool over, bool chosen = false)
        {
            bool lit = chosen || (enabled && over);
            Panel(rect, lit ? Accent : new Color(1f, 1f, 1f, enabled ? 0.09f : 0.04f));
            if (!lit) Rim(rect, new Color(1f, 1f, 1f, enabled ? 0.16f : 0.07f));
            var colour = lit ? Ink : new Color(1f, 1f, 1f, enabled ? 1f : 0.45f);
            Label(rect, words, size, colour, TextAnchor.MiddleCenter, true);
        }

        /// <summary>A panel that stands off the snow: a soft shadow under it.</summary>
        public void Sheet(Rect rect, Color colour)
        {
            Panel(new Rect(rect.x - 2f, rect.y + 1f, rect.width + 4f, rect.height + 5f), new Color(0f, 0.02f, 0.06f, 0.12f * colour.a));
            Panel(new Rect(rect.x, rect.y + 2f, rect.width, rect.height + 1f), new Color(0f, 0.02f, 0.06f, 0.18f * colour.a));
            Panel(rect, colour);
            Rim(rect, new Color(Edge.r, Edge.g, Edge.b, Edge.a * colour.a));
        }

        GUIStyle Style(int size, Color colour, TextAnchor anchor, bool bold)
        {
            text.font = Typeface;
            text.fontSize = size;
            text.alignment = anchor;
            text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            text.normal.textColor = colour;
            return text;
        }

        public void Label(Rect rect, string words, int size, Color colour,
                          TextAnchor anchor = TextAnchor.MiddleLeft, bool bold = false)
        {
            colour.a *= Alpha;
            // Light lettering gets a small shadow so it stays readable over bright snow.
            if (colour.grayscale > 0.45f)
            {
                var under = new Rect(rect.x + 1f, rect.y + 1.5f, rect.width, rect.height);
                GUI.Label(under, words, Style(size, new Color(0f, 0f, 0f, 0.5f * colour.a), anchor, bold));
            }
            GUI.Label(rect, words, Style(size, colour, anchor, bold));
        }

        public float Measure(string words, int size, bool bold = false)
        {
            measured.text = words;
            return Style(size, Color.white, TextAnchor.MiddleLeft, bold).CalcSize(measured).x;
        }

        public float CapWidth(string key) => Mathf.Max(36f, Measure(key, 19, true) + 20f);

        /// <summary>A key as it looks on a keyboard. Returns its width.</summary>
        public float Cap(float x, float y, string key)
        {
            // Glass keys: a thin light rim round a dark face, white lettering.
            float cap = CapWidth(key);
            Fill(new Rect(x, y, cap, 32f), new Color(1f, 1f, 1f, 0.42f), smallBox);
            Fill(new Rect(x + 1.5f, y + 1.5f, cap - 3f, 29f), new Color(0.06f, 0.08f, 0.12f, 0.88f), smallBox);
            Label(new Rect(x, y, cap, 32f), key, 18, Color.white, TextAnchor.MiddleCenter, true);
            return cap;
        }

        /// <summary>
        /// A key cap followed by what it does. Returns the width used. With a column width
        /// given, the words of a list of keys all start in line.
        /// </summary>
        public float Key(float x, float y, string key, string action, float column = 0f)
        {
            float cap = Mathf.Max(column, Cap(x, y, key));
            float width = Measure(action, 21);
            Label(new Rect(x + cap + 10f, y - 1f, width + 4f, 36f), action, 21, Color.white);
            return cap + 10f + width;
        }

        public float KeyWidth(string key, string action) => CapWidth(key) + 10f + Measure(action, 21);
    }
}
