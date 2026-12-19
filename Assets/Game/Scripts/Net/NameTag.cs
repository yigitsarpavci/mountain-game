using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The card over another player's head: their number in their own colour, their name and,
    /// once they are some way off, how far. It stays one readable size, shrinks and thins with
    /// distance, and keeps out of the way of menus and the map.
    /// </summary>
    public class NameTag : MonoBehaviour
    {
        static readonly Color[] Colours =
        {
            new(1f, 0.66f, 0.24f), new(0.33f, 0.78f, 1f), new(0.45f, 0.9f, 0.55f), new(1f, 0.45f, 0.55f),
            new(0.75f, 0.58f, 1f), new(1f, 0.87f, 0.3f), new(0.3f, 0.9f, 0.85f), new(1f, 0.55f, 0.32f)
        };
        static readonly UiKit ui = new();

        /// <summary>Where in the world the card points.</summary>
        public Vector3 At { get; set; }
        public ulong Player { get; set; }
        /// <summary>When set, the card follows this figure live, up by Raise, at the moment it is drawn.</summary>
        public Transform Follow { get; set; }
        public float Raise { get; set; }

        CachedText<int> far;
        string number, title, shownCustom;
        GameSettings.Language titleIn;
        Camera cachedCam;

        public static Color ColourOf(ulong player) => Colours[(int)(player % (ulong)Colours.Length)];

        void Awake() => useGUILayout = false;

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || GameMenu.IsOpen || MapView.IsOpen || InteractionSystem.MenuOpen || PrototypeHud.HelpOpen) return;
            if (!cachedCam) cachedCam = Camera.main;
            var eye = cachedCam;
            if (!eye) return;
            if (Follow) At = Follow.position + Vector3.up * Raise;
            var screen = eye.WorldToScreenPoint(At);
            if (screen.z <= 0.3f) return;

            GUI.depth = 1;              // under the game's own cards
            ui.Begin();
            float pixels = Screen.height / ui.Height;
            float x = screen.x / pixels, y = (Screen.height - screen.y) / pixels;
            float distance = Vector3.Distance(eye.transform.position, At);
            float size = Mathf.Lerp(1f, 0.72f, Mathf.InverseLerp(10f, 120f, distance));
            ui.Alpha = Mathf.Lerp(1f, 0.75f, Mathf.InverseLerp(60f, 400f, distance));
            var scaled = GUI.matrix;
            GUIUtility.ScaleAroundPivot(new Vector2(size, size), new Vector2(x, y) * pixels);

            number ??= (Player + 1).ToString();
            // Put together once (and again only if the language or player's name changes), not on every repaint.
            var language = GameSettings.Lang;
            string custom = NetSession.CustomNameOf(Player);
            if (title == null || language != titleIn || custom != shownCustom)
            {
                titleIn = language;
                shownCustom = custom;
                title = !string.IsNullOrEmpty(custom) ? custom : GameSettings.T("Oyuncu " + number, "Player " + number);
            }
            bool away = distance > 12f;
            if (away)
            {
                int metres = distance < 100f ? Mathf.RoundToInt(distance) : Mathf.RoundToInt(distance / 10f) * 10;
                if (far.Stale(metres)) far.Text = metres + " m";
            }
            var colour = ColourOf(Player);
            float name = ui.Measure(title, 21, true);
            float range = away ? ui.Measure(far.Text, 17) + 22f : 0f;
            float width = 6f + 30f + 10f + name + range + 14f;
            var card = new Rect(x - width * 0.5f, y - 54f, width, 42f);

            ui.Sheet(card, UiKit.Card);
            var badge = new Rect(card.x + 6f, card.y + 6f, 30f, 30f);
            ui.Panel(badge, colour);
            ui.Label(badge, number, 18, new Color(0.04f, 0.06f, 0.1f), TextAnchor.MiddleCenter, true);
            ui.Label(new Rect(badge.xMax + 10f, card.y, name + 4f, card.height), title, 21, Color.white, TextAnchor.MiddleLeft, true);
            if (away)
            {
                float rule = badge.xMax + 10f + name + 10f;
                ui.Flat(new Rect(rule, card.y + 12f, 1.5f, 18f), new Color(1f, 1f, 1f, 0.25f));
                ui.Label(new Rect(rule + 10f, card.y, range, card.height), far.Text, 17, UiKit.Soft);
            }
            // A short stem and a point in their colour, down to where they are.
            ui.Flat(new Rect(x - 1f, card.yMax + 1f, 2f, 6f), new Color(colour.r, colour.g, colour.b, 0.9f));
            ui.Dot(new Rect(x - 4f, card.yMax + 6f, 8f, 8f), colour);
            GUI.matrix = scaled;
            ui.Alpha = 1f;
        }
    }
}
