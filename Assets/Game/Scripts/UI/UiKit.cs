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
        public static readonly Color Card = new(0.055f, 0.085f, 0.13f, 0.76f);
        public static readonly Color Soft = new(0.76f, 0.83f, 0.93f, 1f);
        public static readonly Color Accent = new(1f, 0.66f, 0.24f, 1f);
        static readonly Color Ink = new(0.07f, 0.1f, 0.16f, 1f);

        const int Corner = 16, SmallCorner = 7;

        // Shared: every window draws with the same two patches, and they outlive a change of map.
        static Texture2D rounded, tight;
        GUIStyle box, smallBox, text;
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

        public void Begin(float minWidth = 0f)
        {
            if (!rounded || !tight || box == null || box.normal.background != rounded) Build();
            Alpha = 1f;
            float scale = Scale(Screen.width, Screen.height, minWidth);
            Width = Screen.width / scale;
            Height = Screen.height / scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        }

        static Texture2D Rounded(int radius)
        {
            int size = radius * 2 + 12;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0f, Mathf.Max(radius - x - 0.5f, x + 0.5f - (size - radius)));
                float dy = Mathf.Max(0f, Mathf.Max(radius - y - 0.5f, y + 0.5f - (size - radius)));
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy))));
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
            text = new GUIStyle { richText = false, clipping = TextClipping.Overflow };
        }

        void Fill(Rect rect, Color colour, GUIStyle style)
        {
            var previous = GUI.color;
            colour.a *= Alpha;
            GUI.color = colour;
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
            GUI.color = colour;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        /// <summary>A panel that stands off the snow: a soft shadow under it.</summary>
        public void Sheet(Rect rect, Color colour)
        {
            Panel(new Rect(rect.x - 2f, rect.y + 1f, rect.width + 4f, rect.height + 5f), new Color(0f, 0.02f, 0.06f, 0.12f * colour.a));
            Panel(new Rect(rect.x, rect.y + 2f, rect.width, rect.height + 1f), new Color(0f, 0.02f, 0.06f, 0.18f * colour.a));
            Panel(rect, colour);
        }

        GUIStyle Style(int size, Color colour, TextAnchor anchor, bool bold)
        {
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
            float cap = CapWidth(key);
            Fill(new Rect(x, y + 2f, cap, 34f), new Color(0.45f, 0.52f, 0.64f, 1f), smallBox);
            Fill(new Rect(x, y, cap, 32f), new Color(0.95f, 0.97f, 1f, 1f), smallBox);
            Label(new Rect(x, y, cap, 32f), key, 19, Ink, TextAnchor.MiddleCenter, true);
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
