using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mountain
{
    /// <summary>
    /// The in-game display: where you are, speed, the few keys that matter right now, and a
    /// short list of controls on H. Will become a touch interface for the phone.
    /// What is shown when is decided in <see cref="ControlHints"/>.
    /// </summary>
    public class PrototypeHud : MonoBehaviour
    {
        const float MessageSeconds = 3.5f, ControlsHeight = 700f;
        const float NarrowestWidth = 1280f;      // the corner cards still fit side by side
        const float AirDelay = 0.3f;             // a bump on the piste is not yet a jump
        static readonly System.Globalization.CultureInfo Turkish = new("tr-TR");
        static readonly Color Dark = new(0.1f, 0.05f, 0f);

        public RiderMotor rider;
        public EnvironmentController environment;
        public LiftSystem lifts;

        public InteractionSystem village;

        public static bool HelpOpen { get; private set; }
        /// <summary>Frame in which Gamepad Start closed the help card, so Start does not also open the map.</summary>
        public static int ClosedByStartFrame { get; private set; } = -1;

        static PrototypeHud active;

        readonly UiKit ui = new();
        bool help;
        float speedShown;
        CachedText<(int altitude, string map, string mode)> detailText;
        CachedText<string> placeName;
        CachedText<int> sky, score, coins, speed, trickPoints, rocket;
        string shownPrompt;
        List<Choice> choices;
        readonly List<string> shownWords = new();
        readonly List<int> rows = new();
        readonly List<float> widths = new();
        readonly float[] below = new float[4];
        static (int column, string title, (string, string)[] keys)[] helpWithPad;
        readonly float[] capsOf = new float[4], widthOf = new float[4];
        float airFor;
        bool inVillage;

        void SetHelp(bool open)
        {
            help = open;
            HelpOpen = open;
        }

        /// <summary>Opens the list of controls (from the pause menu).</summary>
        public static void OpenHelp()
        {
            if (active) active.SetHelp(true);
        }

        /// <summary>Closes the help overlay if it is open, so another full-screen view (e.g. map) does not leave it behind.</summary>
        public static void CloseHelp()
        {
            if (active) active.SetHelp(false);
            else HelpOpen = false;
        }

        /// <summary>Help closes automatically if the map or a village menu opens over it.</summary>
        public static bool ShouldCloseHelp(bool helpOpen, bool mapOpen, bool menuOpen) =>
            helpOpen && (mapOpen || menuOpen);

        // Nothing here uses automatic layout, which would cost an extra pass and garbage every frame.
        void Awake() => useGUILayout = false;

        void OnEnable() => active = this;

        void OnDisable()
        {
            if (active == this) active = null;
            SetHelp(false);
            ClosedByStartFrame = -1;
        }

        void Update()
        {
            if (rider && rider.Body)
            {
                speedShown = Mathf.Lerp(speedShown, rider.SpeedKmh, 1f - Mathf.Exp(-12f * Time.deltaTime));
            }
            if (GameMenu.IsOpen) return;
            if (ShouldCloseHelp(help, MapView.IsOpen, InteractionSystem.MenuOpen))
            {
                SetHelp(false);
                return;
            }
            var pad = Gamepad.current;
            if (help && pad != null && (pad.startButton.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame))
            {
                ClosedByStartFrame = Time.frameCount;
                SetHelp(false);
                return;
            }
            var keys = Keyboard.current;
            if (keys == null) return;
            if (help)
            {
                if (keys.hKey.wasPressedThisFrame || keys.escapeKey.wasPressedThisFrame) SetHelp(false);
            }
            else if (!MapView.IsOpen && !InteractionSystem.MenuOpen && keys.hKey.wasPressedThisFrame)
            {
                SetHelp(true);
            }
        }

        void OnGUI()
        {
            if (GameMenu.IsOpen) return;
            if (!rider || !rider.Body || MapView.IsOpen) return;
            // Only the list of controls has a button; everything else is only ever drawn.
            var type = Event.current.type;
            if (help ? !UiKit.Wanted(type) : type != EventType.Repaint) return;
            ui.Begin(NarrowestWidth);
            bool menu = village && village.Open != InteractionSystem.Screen_.None;
            var mode = GameSettings.Hud;
            if (mode == GameSettings.HudMode.Full || menu || help)
            {
                Place();
                Conditions();
            }
            Message();
            if (menu) return;       // the menus have the bottom of the screen to themselves
            if (help)
            {
                Controls();
                return;
            }
            if (mode != GameSettings.HudMode.Off) Speed();
            Banners();
            // Only what can be done right here; the keys themselves are in the list of controls.
            if (lifts && lifts.Prompt.Length > 0) PromptCard(lifts.Prompt, lifts.Riding ? lifts.Progress : -1f);
            else if (village && village.Prompt.Length > 0) PromptCard(village.Prompt, -1f);
        }

        /// <summary>How solid something shown for a while should be: it slips in and fades out.</summary>
        static float Fade(float age, float life) => Mathf.Clamp01(Mathf.Min(age / 0.15f, (life - age) / 0.4f));

        void Message()
        {
            if (!village) return;
            float age = Time.time - village.MessageAt;
            if (age >= MessageSeconds) return;
            float width = ui.Measure(village.Message, 21) + 80f;
            var card = new Rect(ui.Width * 0.5f - width * 0.5f, 140f, width, 52f);
            ui.Alpha = Fade(age, MessageSeconds);
            ui.Sheet(card, UiKit.Card);
            ui.Dot(new Rect(card.x + 22f, card.center.y - 5f, 10f, 10f), UiKit.Accent);
            ui.Label(new Rect(card.x + 22f, card.y, width - 22f, card.height), village.Message, 21, Color.white, TextAnchor.MiddleCenter);
            ui.Alpha = 1f;
        }

        void Place()
        {
            var position = rider.transform.position;
            int piste = MountainShape.PisteAt(position.x, position.z, out float onPiste);
            var map = MountainShape.Map;
            bool village = (new Vector2(position.x, position.z) - map.Village).magnitude < map.VillageRadius + 10f;
            inVillage = village;
            bool start = map.Id == MapId.Zirve && new Vector2(position.x, position.z).magnitude < 40f;
            string summit = null;
            foreach (var other in map.Summits)
                if ((new Vector2(position.x, position.z) - other.at).magnitude < 40f) summit = other.name;
            bool onRun = !village && !start && summit == null && piste >= 0 && onPiste > 0.5f;
            string place;
            if (village) place = "Çarşı";
            else if (start) place = "Zirve";
            else if (summit != null) place = summit;
            else if (onRun)
            {
                string raw = MountainShape.Pistes[piste].Name;
                if (placeName.Stale(raw)) placeName.Text = raw.Replace('–', '-');
                place = placeName.Text;
            }
            else place = "Pist dışı";
            var shown = (Mathf.RoundToInt(map.Altitude(position.y)), map.Name, rider.ModeName);
            if (detailText.Stale(shown)) detailText.Text = $"{shown.Item1} m  |  {shown.Item2}  |  {shown.Item3}";
            string detail = detailText.Text;

            // No box: a shade from the screen's edge, a slim bar in the run's own colour,
            // the place in large letters and the details small under it.
            float width = Mathf.Max(ui.Measure(place, 34, true), ui.Measure(detail, 18)) + 70f;
            ui.Shade(new Rect(0, 0, width + 300f, 170f), new Color(0.02f, 0.03f, 0.06f, 0.6f), true);
            ui.Panel(new Rect(30, 34, 6, 62), onRun ? Lighter(MapData.RunColour(MountainShape.Pistes[piste].Grade)) : UiKit.Accent);
            ui.Label(new Rect(50, 26, width, 46), place, 34, Color.white, TextAnchor.MiddleLeft, true);
            ui.Label(new Rect(51, 70, width, 28), detail, 18, UiKit.Soft);
        }

        static Color Lighter(Color c) => c.grayscale < 0.15f ? new Color(0.02f, 0.02f, 0.03f) : c;

        void Conditions()
        {
            // Right-aligned against the edge: the sky small and plain, the score large.
            float right = ui.Width - 30f;
            ui.Shade(new Rect(ui.Width - 520f, 0, 520f, 190f), new Color(0.02f, 0.03f, 0.06f, 0.6f), false);
            if (environment)
            {
                if (sky.Stale((int)environment.time * 100 + (int)environment.weather))
                    sky.Text = $"{SkyState.Name(environment.time)}  ·  {SkyState.Name(environment.weather)}".ToUpper(Turkish);
                ui.Label(new Rect(right - 400, 22, 400, 28), sky.Text, 16, UiKit.Soft, TextAnchor.MiddleRight, true);
            }
            if (score.Stale(rider.Score)) score.Text = rider.Score.ToString("N0", Turkish);
            ui.Label(new Rect(right - 400, 46, 400, 52), score.Text, 44, UiKit.Accent, TextAnchor.MiddleRight, true);
            ui.Label(new Rect(right - 400, 92, 400, 22), "PUAN", 14, UiKit.Soft, TextAnchor.MiddleRight, true);
            int money = Wallet.Coins;
            if (coins.Stale(money)) coins.Text = money.ToString("N0", Turkish) + "  kar parası";
            ui.Label(new Rect(right - 400, 114, 400, 26), coins.Text, 18, Color.white, TextAnchor.MiddleRight);
        }

        string Action()
        {
            if (rider.Kind == MoveKind.Horse)
                return HorseMotion.GaitAt(rider.Body.linearVelocity.magnitude) switch
                {
                    Gait.Walk => "ADETA", Gait.Trot => "TIRIS", Gait.Canter => "EŞKİN", Gait.Gallop => "DÖRTNAL", _ => ""
                };
            if (rider.Grinding) return "RAY";
            if (rider.Wingsuit && !rider.Grounded)
            {
                if (!rider.Rocketing) return "WINGSUIT";
                // The fuel changes every frame, the shown percentage only now and then.
                int fuel = Mathf.RoundToInt(rider.RocketFuel / WingsuitPhysics.RocketSeconds * 100f);
                if (rocket.Stale(fuel)) rocket.Text = $"ROKET %{fuel}";
                return rocket.Text;
            }
            if (rider.WingOpen && !rider.Grounded) return "SÜZÜLÜŞ";
            if (!rider.IsSliding || !rider.Grounded) return rider.Climbing ? "TIRMANIŞ" : "";
            if (rider.Herringbone) return "TIRMANIŞ";
            if (rider.Braking) return "FREN";
            if (rider.Pushing) return "İTİŞ";
            if (rider.SlipSpeed > rider.ActiveSettings.carveSlip * 1.5f) return "SAVRULMA";
            if (rider.Tuck > 0.7f) return "AERODİNAMİK";
            return Mathf.Abs(rider.YawRate) > 20f ? "KESKİN DÖNÜŞ" : "";
        }

        void Speed()
        {
            // A dial: dots round three quarters of a circle light up toward 120 km/h, the
            // number large in its middle.
            float cx = ui.Width - 130f, cy = ui.Height - 128f, radius = 92f;
            ui.Shade(new Rect(ui.Width - 440f, ui.Height - 300f, 440f, 300f), new Color(0.02f, 0.03f, 0.06f, 0.5f), false, false);
            const int dots = 33;
            float full = Mathf.Clamp01(speedShown / 120f);      // the dial is in km/h either way
            for (int i = 0; i < dots; i++)
            {
                float t = i / (dots - 1f);
                float angle = Mathf.Lerp(225f, -45f, t) * Mathf.Deg2Rad;
                float size = i % 4 == 0 ? 9f : 6f;
                var at = new Vector2(cx + Mathf.Cos(angle) * radius, cy - Mathf.Sin(angle) * radius);
                bool lit = full >= t - 1e-3f && speedShown > 0.5f;
                var colour = lit ? Color.Lerp(Color.white, UiKit.Accent, Mathf.InverseLerp(0.35f, 0.9f, t)) : new Color(1f, 1f, 1f, 0.2f);
                ui.Dot(new Rect(at.x - size * 0.5f, at.y - size * 0.5f, size, size), colour);
            }
            int kmh = Mathf.RoundToInt(GameSettings.ShownSpeed(speedShown));
            if (speed.Stale(kmh)) speed.Text = kmh.ToString();
            ui.Label(new Rect(cx - 100, cy - 52, 200, 80), speed.Text, 68, Color.white, TextAnchor.MiddleCenter, true);
            ui.Label(new Rect(cx - 100, cy + 22, 200, 24), GameSettings.SpeedUnit, 15, UiKit.Soft, TextAnchor.MiddleCenter, true);

            string action = Action();
            if (action.Length == 0) return;
            // What the rider is doing: a slim outlined tag above the dial.
            float width = ui.Measure(action, 16, true) + 30f;
            var chip = new Rect(cx - width * 0.5f, cy - radius - 58f, width, 30);
            ui.Panel(chip, new Color(UiKit.Accent.r, UiKit.Accent.g, UiKit.Accent.b, 0.95f));
            ui.Panel(new Rect(chip.x + 1.5f, chip.y + 1.5f, chip.width - 3f, chip.height - 3f), new Color(0.05f, 0.06f, 0.09f, 0.85f));
            ui.Label(chip, action, 16, UiKit.Accent, TextAnchor.MiddleCenter, true);
        }

        /// <summary>A card with a row of keys in it, whose keycaps start at the given height.</summary>
        static readonly HashSet<string> KeyNames = new()
        {
            "F", "Z", "P", "E", "B", "H", "M", "R", "V", "X", "Y", "L", "O", "N", "J", "U", "Shift", "Boşluk", "Esc", "Fare", "fare"
        };

        /// <summary>One line of a prompt: the keys to press (or none) and what they do.</summary>
        public readonly struct Choice
        {
            public readonly string[] Keys;      // null for a plain sentence
            public readonly string Action;
            public Choice(string[] keys, string action) { Keys = keys; Action = action; }
        }

        static readonly string[] BetweenChoices = { "  •  " }, BetweenKeys = { " veya " };

        /// <summary>
        /// Splits a choice such as "F veya Boşluk: kalk" into its keys and what they do.
        /// A plain sentence, such as a lift's waiting time, has no keys.
        /// </summary>
        static Choice ParseChoice(string choice)
        {
            int colon = choice.IndexOf(": ", System.StringComparison.Ordinal);
            if (colon <= 0) return new Choice(null, choice);
            var found = choice.Substring(0, colon).Split(BetweenKeys, System.StringSplitOptions.None);
            foreach (var key in found)
                if (!KeyNames.Contains(key)) return new Choice(null, choice);
            return new Choice(found, choice.Substring(colon + 2));
        }

        /// <summary>The lines of a prompt.</summary>
        public static List<Choice> Parse(string prompt)
        {
            var lines = new List<Choice>();
            foreach (var choice in prompt.Split(BetweenChoices, System.StringSplitOptions.RemoveEmptyEntries))
                lines.Add(ParseChoice(choice));
            return lines;
        }

        static string KeyLabel(string key) => key == "fare" ? "Fare" : key;

        const float ChoiceGap = 36f, ChoiceRowHeight = 44f;

        static string Sentence(string words) =>
            string.IsNullOrEmpty(words) ? words : char.ToUpper(words[0], Turkish) + words.Substring(1);

        float ChoiceWidth(Choice choice, string words)
        {
            float width = ui.Measure(words, 21);
            if (choice.Keys == null) return width;
            for (int i = 0; i < choice.Keys.Length; i++)
                width += ui.CapWidth(KeyLabel(choice.Keys[i])) + (i > 0 ? ui.Measure("veya", 17) + 14f : 0f);
            return width + 10f;
        }

        /// <summary>
        /// What can be done here: a bar low in the middle of the screen, the choices side by side,
        /// onto a further row when they do not fit; a progress line on top while riding a lift.
        /// </summary>
        void PromptCard(string prompt, float progress)
        {
            // Taken apart only when the words change (a lift may send a new copy of the same ones).
            if (prompt != shownPrompt)
            {
                shownPrompt = prompt;
                choices = Parse(prompt);
                shownWords.Clear();
                foreach (var choice in choices) shownWords.Add(Sentence(choice.Action));
            }
            float room = ui.Width - 580f;                // the dial keeps its corner
            rows.Clear();
            widths.Clear();
            float widest = progress >= 0f ? 440f : 0f;
            for (int i = 0; i < choices.Count; i++)
            {
                float own = ChoiceWidth(choices[i], shownWords[i]);
                int last = widths.Count - 1;
                if (last >= 0 && widths[last] + ChoiceGap + own <= room) widths[last] += ChoiceGap + own;
                else { widths.Add(own); last++; }
                rows.Add(last);
                widest = Mathf.Max(widest, widths[last]);
            }
            float width = widest + 56f;
            float height = 20f + widths.Count * ChoiceRowHeight + (progress >= 0f ? 16f : 0f);
            var card = new Rect(ui.Width * 0.5f - width * 0.5f, ui.Height - height - 28f, width, height);
            ui.Sheet(card, UiKit.Card);
            float top = card.y + 10f;
            if (progress >= 0f)
            {
                ui.Panel(new Rect(card.x + 28, top + 2, width - 56, 6), new Color(1f, 1f, 1f, 0.16f));
                ui.Panel(new Rect(card.x + 28, top + 2, Mathf.Max(10f, (width - 56) * progress), 6), UiKit.Accent);
                top += 16f;
            }
            float x = 0f;
            for (int i = 0; i < choices.Count; i++)
            {
                var choice = choices[i];
                int row = rows[i];
                float y = top + row * ChoiceRowHeight;
                if (i == 0 || rows[i - 1] != row) x = card.center.x - widths[row] * 0.5f;
                else
                {
                    ui.Flat(new Rect(x + ChoiceGap * 0.5f, y + 11f, 1.5f, 22f), new Color(1f, 1f, 1f, 0.2f));
                    x += ChoiceGap;
                }
                float end = x + ChoiceWidth(choice, shownWords[i]);
                if (choice.Keys != null)
                {
                    for (int k = 0; k < choice.Keys.Length; k++)
                    {
                        if (k > 0)
                        {
                            float word = ui.Measure("veya", 17);
                            ui.Label(new Rect(x + 7, y + 4, word + 4, 36), "veya", 17, UiKit.Soft);
                            x += word + 14f;
                        }
                        x += ui.Cap(x, y + 6, KeyLabel(choice.Keys[k]));
                    }
                    x += 10f;
                }
                ui.Label(new Rect(x, y + 4, end - x + 4f, 36), shownWords[i], 21, Color.white);
                x = end;
            }
        }

        void Controls()
        {
            // The view behind is dimmed so that the list reads easily.
            ui.Flat(new Rect(0f, 0f, ui.Width, ui.Height), new Color(0.01f, 0.02f, 0.05f, 0.55f));
            // The pad's column only shows while a pad is plugged in.
            bool pad = UnityEngine.InputSystem.Gamepad.current != null;
            var groups = pad ? (helpWithPad ??= System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Concat(ControlHints.Help, ControlHints.PadHelp))) : ControlHints.Help;

            // Each column as wide as its widest line, so no line runs into the next column.
            System.Array.Clear(capsOf, 0, capsOf.Length);
            System.Array.Clear(widthOf, 0, widthOf.Length);
            foreach (var group in groups)
                foreach (var (key, _) in group.keys) capsOf[group.column] = Mathf.Max(capsOf[group.column], ui.CapWidth(key));
            foreach (var group in groups)
            {
                widthOf[group.column] = Mathf.Max(widthOf[group.column], ui.Measure(group.title, 20, true));
                foreach (var (_, action) in group.keys)
                    widthOf[group.column] = Mathf.Max(widthOf[group.column], capsOf[group.column] + 10f + ui.Measure(action, 21) + 4f);
            }
            float columnsWide = 0f;
            int used = 0;
            for (int c = 0; c < widthOf.Length; c++) if (widthOf[c] > 0f) { columnsWide += widthOf[c]; used++; }
            float gap = 36f;
            float cardWide = Mathf.Max(1000f, columnsWide + gap * Mathf.Max(0, used - 1) + 96f);

            // On a narrow screen the whole window is drawn smaller, and a long list too.
            float fit = Mathf.Min(1f, Mathf.Min(ui.Width / (cardWide + 40f), ui.Height / (ControlsHeight + 40f)));
            var previous = GUI.matrix;
            GUI.matrix *= Matrix4x4.Scale(new Vector3(fit, fit, 1f));

            var card = new Rect(ui.Width / fit * 0.5f - cardWide * 0.5f, ui.Height / fit * 0.5f - ControlsHeight * 0.5f, cardWide, ControlsHeight);
            ui.Sheet(card, new Color(0.035f, 0.06f, 0.1f, 0.95f));
            ui.Label(new Rect(card.x, card.y + 22, card.width, 48), "KONTROLLER", 34, Color.white, TextAnchor.MiddleCenter, true);
            ui.Label(new Rect(card.x, card.y + 66, card.width, 28), ControlHints.HelpNote, 19, UiKit.Soft, TextAnchor.MiddleCenter);
            ui.Flat(new Rect(card.x + 40, card.y + 102, card.width - 80, 1.5f), new Color(1f, 1f, 1f, 0.16f));

            System.Array.Clear(below, 0, below.Length);
            float left = card.x + (cardWide - (columnsWide + gap * Mathf.Max(0, used - 1))) * 0.5f;
            foreach (var (column, title, keys) in groups)
            {
                float x = left;
                for (int c = 0; c < column; c++) if (widthOf[c] > 0f) x += widthOf[c] + gap;
                float y = card.y + 120f + below[column];
                ui.Label(new Rect(x, y, widthOf[column], 32), title, 20, UiKit.Accent, TextAnchor.MiddleLeft, true);
                y += 40f;
                foreach (var (key, action) in keys)
                {
                    ui.Key(x, y, key, action, capsOf[column]);
                    y += 38f;
                }
                below[column] = y + 18f - card.y - 120f;
            }
            var closeRect = new Rect(card.center.x - 150f, card.yMax - 60f, 300f, 44f);
            ui.ButtonFace(closeRect, "Kapat  (H / Esc)", 20, true, closeRect.Contains(Event.current.mousePosition));
            if (GUI.Button(closeRect, GUIContent.none, GUIStyle.none)) SetHelp(false);
            GUI.matrix = previous;
        }

        void Banners()
        {
            float edge = Time.time - rider.BoundaryHitAt, trick = Time.time - rider.LastTrickAt;
            if (edge < 1.6f) Banner("Kayak alanının sınırı", "Bu noktadan öteye geçiş yok", UiKit.Accent, Fade(edge + 0.15f, 1.75f));
            else if (rider.Crashed) Banner("Düştünüz", "Ayağa kalkılıyor", UiKit.Danger, 1f);
            else if (trick < 2.5f)
            {
                if (trickPoints.Stale(rider.LastTrick.Points)) trickPoints.Text = $"+{rider.LastTrick.Points} puan";
                Banner(rider.LastTrick.Name, trickPoints.Text, UiKit.Accent, Fade(trick, 2.5f));
            }
            RaceCard();
        }

        static readonly Color GoldRank = new(1f, 0.82f, 0.28f), SilverRank = new(0.84f, 0.89f, 0.96f),
            BronzeRank = new(0.86f, 0.56f, 0.34f);

        /// <summary>The race clock, below the announcements so a trick or a fall never hides it.</summary>
        void RaceCard()
        {
            float left = RaceCourses.ShownUntil - Time.time;
            if (RaceCourses.Title == null || left <= 0f) return;
            string top = RaceCourses.Title, bottom = RaceCourses.Line ?? "";
            int rowsCount = RaceCourses.StandingCount;
            float width = Mathf.Max(rowsCount > 0 ? 400f : 360f, Mathf.Max(ui.Measure(top, 24, true), ui.Measure(bottom, 22)) + 80f);
            for (int i = 0; i < rowsCount; i++)
            {
                var row = RaceCourses.StandingAt(i);
                float rowW = 72f + ui.Measure(row.NameText, 19, row.IsLocal) + 28f + ui.Measure(row.TimeText, 19, row.Status == RacerStatus.Finished) + 28f;
                if (rowW > width) width = rowW;
            }
            float height = rowsCount > 0 ? 92f + rowsCount * 28f : 78f;
            var card = new Rect(ui.Width * 0.5f - width * 0.5f, 324f, width, height);
            ui.Alpha = RaceCourses.Live || rowsCount > 0 && left > 0.6f ? 1f : Mathf.Clamp01(left / 0.6f);
            ui.Sheet(card, UiKit.Card);
            ui.Panel(new Rect(card.center.x - 28f, card.y - 2f, 56f, 5f), new Color(0.86f, 0.22f, 0.2f));
            ui.Label(new Rect(card.x, card.y + 8, width, 32), top, 24, Color.white, TextAnchor.MiddleCenter, true);
            ui.Label(new Rect(card.x, card.y + 40, width, 30), bottom, 22, Color.white, TextAnchor.MiddleCenter);

            if (rowsCount > 0)
            {
                ui.Flat(new Rect(card.x + 22f, card.y + 76f, width - 44f, 1f), new Color(1f, 1f, 1f, 0.16f));
                float y = card.y + 84f;
                for (int i = 0; i < rowsCount; i++)
                {
                    var row = RaceCourses.StandingAt(i);
                    var colour = NameTag.ColourOf(row.Id);
                    if (row.IsLocal)
                        ui.Panel(new Rect(card.x + 14f, y, width - 28f, 26f), new Color(1f, 1f, 1f, 0.08f));
                    if (row.Status == RacerStatus.Finished)
                    {
                        var rankCol = row.Rank == 1 ? GoldRank : row.Rank == 2 ? SilverRank : row.Rank == 3 ? BronzeRank : Color.white;
                        ui.Label(new Rect(card.x + 22f, y, 34f, 26f), row.RankText, 19, rankCol, TextAnchor.MiddleLeft, true);
                    }
                    else if (row.Status == RacerStatus.Racing)
                    {
                        ui.Dot(new Rect(card.x + 28f, y + 8f, 10f, 10f), colour);
                    }
                    else
                    {
                        ui.Label(new Rect(card.x + 22f, y, 34f, 26f), "-", 19, UiKit.Soft, TextAnchor.MiddleLeft);
                    }

                    var nameCol = row.IsLocal ? UiKit.Accent : row.Status == RacerStatus.Abandoned ? UiKit.Soft : Color.white;
                    ui.Label(new Rect(card.x + 56f, y, width - 178f, 26f), row.NameText, 19, nameCol, TextAnchor.MiddleLeft, row.IsLocal);
                    var timeCol = row.Status == RacerStatus.Finished ? Color.white : UiKit.Soft;
                    ui.Label(new Rect(card.xMax - 134f, y, 112f, 26f), row.TimeText, 19, timeCol, TextAnchor.MiddleRight, row.Status == RacerStatus.Finished);
                    y += 28f;
                }
            }
            ui.Alpha = 1f;
        }

        /// <summary>A short announcement: a card as wide as its longer line, marked in its colour.</summary>
        void Banner(string top, string bottom, Color mark, float alpha)
        {
            float width = Mathf.Max(360f, Mathf.Max(ui.Measure(top, 32, true), ui.Measure(bottom, 19)) + 96f);
            var card = new Rect(ui.Width * 0.5f - width * 0.5f, 214f, width, 98f);
            ui.Alpha = alpha;
            ui.Sheet(card, UiKit.Card);
            ui.Panel(new Rect(card.center.x - 28f, card.y - 2f, 56f, 5f), mark);
            ui.Label(new Rect(card.x, card.y + 12, width, 44), top, 32, Color.white, TextAnchor.MiddleCenter, true);
            ui.Label(new Rect(card.x, card.y + 56, width, 28), bottom, 19, Color.Lerp(mark, Color.white, 0.45f), TextAnchor.MiddleCenter);
            ui.Alpha = 1f;
        }
    }
}
