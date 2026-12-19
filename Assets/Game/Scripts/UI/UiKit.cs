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
        GameSettings.Language language;   // a new language makes every cached text stale
        public string Text;

        public bool Stale(T now)
        {
            var lang = GameSettings.Lang;
            if (Text != null && language == lang && key.Equals(now)) return false;
            key = now;
            language = lang;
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
        static readonly System.Globalization.CultureInfo TurkishCulture = new("tr-TR");
        /// <summary>The culture for capitals: Turkish dotted/dotless I only while the game is in Turkish (English "sunrise" must not become "SUNRİSE").</summary>
        public static System.Globalization.CultureInfo Turkish =>
            GameSettings.Lang == GameSettings.Language.Turkish ? TurkishCulture : System.Globalization.CultureInfo.InvariantCulture;
        public static readonly Color Card = new(0.055f, 0.090f, 0.149f, 0.86f);
        public static readonly Color Edge = new(0.957f, 0.969f, 0.980f, 0.15f);
        public static readonly Color Danger = new(0.898f, 0.220f, 0.231f, 1f);
        static readonly Color Ink = new(0.012f, 0.006f, 0f, 1f);
        public static readonly Color Soft = new(0.663f, 0.788f, 0.910f, 1f);
        public static readonly Color Accent = new(1.000f, 0.416f, 0.102f, 1f);

        const int Corner = 16, SmallCorner = 7, UiPillCorner = 10;

        // Shared: every window draws with the same patches, and they outlive a change of map.
        static Texture2D rounded, tight, ring, tightRing;
        static Font typeface;
        static Sprite roundedSprite, ringSprite, smallRoundedSprite, smallRingSprite, pillSprite;
        static Sprite leftGradSprite, rightGradSprite, bottomGradSprite, topGradSprite;
        GUIStyle box, smallBox, edgeBox, smallEdgeBox, text;

        // The first of these the machine has.
        static readonly string[] Faces = { "Avenir Next", "Segoe UI", "Helvetica Neue", "Roboto", "Noto Sans" };

        /// <summary>The lettering of the whole interface.</summary>
        public static Font Typeface
        {
            get
            {
                if (typeface) return typeface;
                typeface = Resources.Load<Font>("Fonts/Barlow-SemiBold") ?? Resources.Load<Font>("Fonts/Barlow-Regular");
                if (typeface) return typeface;
                var installed = new System.Collections.Generic.HashSet<string>(Font.GetOSInstalledFontNames());
                foreach (var face in Faces)
                {
                    if (!installed.Contains(face)) continue;
                    typeface = Font.CreateDynamicFontFromOSFont(face, 24);
                    if (typeface) break;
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

        /// <summary>Tighter rounded patch for modern UI buttons, tabs, rows and compact cards.</summary>
        public static Sprite SmallPatchSprite(bool rim)
        {
            ref var sprite = ref rim ? ref smallRingSprite : ref smallRoundedSprite;
            if (sprite) return sprite;
            var texture = Rounded(UiPillCorner, rim ? 1.5f : 0f);
            sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f),
                                   100f, 0, SpriteMeshType.FullRect, new Vector4(UiPillCorner, UiPillCorner, UiPillCorner, UiPillCorner));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        /// <summary>Fully rounded capsule patch for slider tracks, fills and compact pills.</summary>
        public static Sprite PillSprite()
        {
            if (pillSprite) return pillSprite;
            const int r = 14;
            var texture = Rounded(r, 0f);
            pillSprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f),
                                       100f, 0, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
            pillSprite.hideFlags = HideFlags.HideAndDontSave;
            return pillSprite;
        }

        /// <summary>Horizontal smooth gradient sprite (opaque on one side, fading smoothly to clear).</summary>
        public static Sprite HorizontalGradientSprite(bool leftToRight)
        {
            ref var sprite = ref leftToRight ? ref leftGradSprite : ref rightGradSprite;
            if (sprite) return sprite;
            const int w = 128, h = 4;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
                { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int x = 0; x < w; x++)
            {
                float u = (leftToRight ? x : w - 1 - x) / (w - 1f);
                // Smooth editorial falloff: stays rich behind the menu column, dissolves cleanly over the mountain.
                float a = 1f - u * u * (3f - 2f * u);
                a *= a * 0.45f + 0.55f;
                var c = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                for (int y = 0; y < h; y++) texture.SetPixel(x, y, c);
            }
            texture.Apply();
            sprite = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        /// <summary>Vertical smooth gradient sprite (opaque at bottom or top, fading cleanly to clear).</summary>
        public static Sprite VerticalGradientSprite(bool bottomToTop)
        {
            ref var sprite = ref bottomToTop ? ref bottomGradSprite : ref topGradSprite;
            if (sprite) return sprite;
            const int w = 4, h = 64;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
                { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < h; y++)
            {
                // Texture rows run bottom (0) to top (h - 1).
                float v = (bottomToTop ? y : h - 1 - y) / (h - 1f);
                float a = 1f - v * v * (3f - 2f * v);
                var c = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                for (int x = 0; x < w; x++) texture.SetPixel(x, y, c);
            }
            texture.Apply();
            sprite = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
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

        /// <summary>A panel that stands off the snow: a soft shadow under it and a crisp top glass sheen.</summary>
        public void Sheet(Rect rect, Color colour)
        {
            Panel(new Rect(rect.x - 2f, rect.y + 2f, rect.width + 4f, rect.height + 6f), new Color(0f, 0.015f, 0.045f, 0.16f * colour.a));
            Panel(new Rect(rect.x, rect.y + 2f, rect.width, rect.height + 2f), new Color(0f, 0.015f, 0.045f, 0.22f * colour.a));
            Panel(rect, colour);
            Rim(rect, new Color(Edge.r, Edge.g, Edge.b, Edge.a * colour.a));
            float inset = Mathf.Min(rect.width, rect.height) < Corner * 2 ? SmallCorner : Corner;
            if (rect.width > inset * 2f + 12f)
                Flat(new Rect(rect.x + inset, rect.y + 1f, rect.width - inset * 2f, 1f), new Color(1f, 1f, 1f, 0.14f * colour.a));
        }

        /// <summary>A sleek rounded bar for speed, progress or fuel readouts.</summary>
        public void Bar(Rect rect, float fill, Color track, Color value)
        {
            Panel(rect, track);
            float t = Mathf.Clamp01(fill);
            if (t <= 0.001f) return;
            float w = Mathf.Max(rect.height, rect.width * t);
            Panel(new Rect(rect.x, rect.y, Mathf.Min(rect.width, w), rect.height), value);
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

        public float CapWidth(string key) => Mathf.Max(34f, Measure(key, 17, true) + 20f);

        /// <summary>A modern tactile key cap with subtle bevel and bottom depth lip. Returns its width.</summary>
        public float Cap(float x, float y, string key)
        {
            float cap = CapWidth(key);
            // Subtle bottom keycap lip for physical depth.
            Fill(new Rect(x, y + 2.5f, cap, 30f), new Color(0.01f, 0.02f, 0.04f, 0.65f), smallBox);
            // Outer rim.
            Fill(new Rect(x, y, cap, 30f), new Color(1f, 1f, 1f, 0.28f), smallBox);
            // Inner dark glass face.
            Fill(new Rect(x + 1.2f, y + 1.2f, cap - 2.4f, 27.6f), new Color(0.08f, 0.11f, 0.17f, 0.94f), smallBox);
            // Top edge catchlight.
            if (cap > 16f) Flat(new Rect(x + 6f, y + 1.2f, cap - 12f, 1f), new Color(1f, 1f, 1f, 0.22f));
            Label(new Rect(x, y - 0.5f, cap, 30f), key, 17, Color.white, TextAnchor.MiddleCenter, true);
            return cap;
        }

        public float SmallCapWidth(string key) => Mathf.Max(26f, Measure(key, 13, true) + 14f);

        /// <summary>A compact modern key cap for subtle HUD corner hints. Returns its width.</summary>
        public float SmallCap(float x, float y, string key)
        {
            float cap = SmallCapWidth(key);
            Fill(new Rect(x, y + 2f, cap, 23f), new Color(0.01f, 0.02f, 0.04f, 0.55f), smallBox);
            Fill(new Rect(x, y, cap, 23f), new Color(1f, 1f, 1f, 0.24f), smallBox);
            Fill(new Rect(x + 1f, y + 1f, cap - 2f, 21f), new Color(0.075f, 0.105f, 0.16f, 0.92f), smallBox);
            Label(new Rect(x, y - 0.5f, cap, 23f), key, 13, Color.white, TextAnchor.MiddleCenter, true);
            return cap;
        }

        /// <summary>
        /// A key cap followed by what it does. Returns the width used. With a column width
        /// given, the words of a list of keys all start in line.
        /// </summary>
        public float Key(float x, float y, string key, string action, float column = 0f)
        {
            float cap = Mathf.Max(column, Cap(x, y, key));
            float width = Measure(action, 19);
            Label(new Rect(x + cap + 12f, y - 2f, width + 4f, 34f), action, 19, Color.white);
            return cap + 12f + width;
        }

        public float KeyWidth(string key, string action) => CapWidth(key) + 12f + Measure(action, 19);
    }
}
