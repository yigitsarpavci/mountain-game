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
        const float WelcomeSeconds = 12f, MessageSeconds = 3.5f, ControlsWidth = 1380f, ControlsHeight = 700f;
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
        CachedText<int> sky, score, coins, speed, trickPoints;
        string shownPrompt;
        List<Choice> choices;
        readonly float[] below = new float[4];
        HintState hint;
        float airFor;
        bool inVillage;

        void SetHelp(bool open)
        {
            help = open;
            HelpOpen = open;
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
                ReadHintState();
            }
            if (ShouldCloseHelp(help, MapView.IsOpen, InteractionSystem.MenuOpen))
            {
                SetHelp(false);
                return;
            }
            var pad = Gamepad.current;
            if (help && pad != null && pad.startButton.wasPressedThisFrame)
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

        /// <summary>What the key hints depend on, once a frame.</summary>
        void ReadHintState()
        {
            airFor = rider.Grounded ? 0f : airFor + Time.deltaTime;
            hint = new HintState
            {
                Kind = rider.Kind,
                StoredGear = rider.StoredGear,
                Grounded = airFor < AirDelay,
                Grinding = rider.Grinding,
                WingOpen = rider.WingOpen,
                Crashed = rider.Crashed,
                Carried = rider.Carried,
                Sitting = rider.Sitting,
                Indoors = IndoorArea.At(rider.Body.position) != null,
                InVillage = inVillage,
                CanChangeRide = rider.CanChangeRide(),
                Speed = rider.Body.linearVelocity.magnitude
            };
        }

        void OnGUI()
        {
            if (!rider || !rider.Body || MapView.IsOpen) return;
            // Only the list of controls has a button; everything else is only ever drawn.
            var type = Event.current.type;
            if (help ? !UiKit.Wanted(type) : type != EventType.Repaint) return;
            ui.Begin(NarrowestWidth);
            bool menu = village && village.Open != InteractionSystem.Screen_.None;
            Place();
            Conditions();
            Message();
            if (menu) return;       // the menus have the bottom of the screen to themselves
            if (help)
            {
                Controls();
                return;
            }
            Speed();
            Banners();
            if (lifts && lifts.Prompt.Length > 0) PromptCard(lifts.Prompt, lifts.Riding ? lifts.Progress : -1f);
            else if (village && village.Prompt.Length > 0) PromptCard(village.Prompt, -1f);
            else Hints();
        }

        /// <summary>How solid something shown for a while should be: it slips in and fades out.</summary>
        static float Fade(float age, float life) => Mathf.Clamp01(Mathf.Min(age / 0.15f, (life - age) / 0.4f));

        void Message()
        {
            if (!village) return;
            float age = Time.time - village.MessageAt;
            if (age >= MessageSeconds) return;
            float width = ui.Measure(village.Message, 24) + 60f;
            var card = new Rect(ui.Width * 0.5f - width * 0.5f, 140f, width, 54f);
            ui.Alpha = Fade(age, MessageSeconds);
            ui.Sheet(card, UiKit.Card);
            ui.Label(card, village.Message, 24, Color.white, TextAnchor.MiddleCenter);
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
            bool onRun = !village && !start && piste >= 0 && onPiste > 0.5f;
            string place;
            if (village) place = "Çarşı";
            else if (start) place = "Zirve";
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

            float width = Mathf.Max(360f, Mathf.Max(ui.Measure(place, 30, true), ui.Measure(detail, 20)) + 72f);
            ui.Sheet(new Rect(24, 22, width, 92), UiKit.Card);
            // A stripe in the run's own colour, edged so that a black run still shows.
            ui.Panel(new Rect(40, 38, 10, 60), new Color(1f, 1f, 1f, 0.55f));
            ui.Panel(new Rect(42, 40, 6, 56), onRun ? Lighter(MapData.RunColour(MountainShape.Pistes[piste].Grade)) : UiKit.Soft);
            ui.Label(new Rect(66, 31, width, 42), place, 30, Color.white, TextAnchor.MiddleLeft, true);
            ui.Label(new Rect(66, 72, width, 30), detail, 20, UiKit.Soft);
        }

        static Color Lighter(Color c) => c.grayscale < 0.15f ? new Color(0.02f, 0.02f, 0.03f) : c;

        void Conditions()
        {
            float x = ui.Width - 344f;
            ui.Sheet(new Rect(x, 22, 320, 140), UiKit.Card);
            if (environment)
            {
                if (sky.Stale((int)environment.time * 100 + (int)environment.weather))
                    sky.Text = $"{SkyState.Name(environment.time)}  |  {SkyState.Name(environment.weather)}";
                ui.Label(new Rect(x + 20, 30, 280, 36), sky.Text, 22, Color.white);
            }
            ui.Flat(new Rect(x + 20, 72, 280, 1.5f), new Color(1f, 1f, 1f, 0.16f));
            ui.Label(new Rect(x + 20, 80, 150, 36), "Puan", 20, UiKit.Soft);
            if (score.Stale(rider.Score)) score.Text = rider.Score.ToString("N0", Turkish);
            ui.Label(new Rect(x + 96, 80, 204, 36), score.Text, 27, UiKit.Accent, TextAnchor.MiddleRight, true);
            ui.Label(new Rect(x + 20, 118, 150, 32), "Kar parası", 20, UiKit.Soft);
            int money = Wallet.Coins;
            if (coins.Stale(money)) coins.Text = money.ToString("N0", Turkish);
            ui.Label(new Rect(x + 96, 118, 204, 32), coins.Text, 22, Color.white, TextAnchor.MiddleRight, true);
        }

        string Action()
        {
            if (rider.Kind == MoveKind.Horse)
                return HorseMotion.GaitAt(rider.Body.linearVelocity.magnitude) switch
                {
                    Gait.Walk => "ADETA", Gait.Trot => "TIRIS", Gait.Canter => "EŞKİN", Gait.Gallop => "DÖRTNAL", _ => ""
                };
            if (rider.Grinding) return "RAY";
            if (rider.WingOpen && !rider.Grounded) return "SÜZÜLÜŞ";
            if (!rider.IsSliding || !rider.Grounded) return rider.Climbing ? "TIRMANIŞ" : "";
            if (rider.Herringbone) return "TIRMANIŞ";
            if (rider.Braking) return "FREN";
            if (rider.Pushing) return "İTİŞ";
            if (rider.SlipSpeed > rider.ActiveSettings.carveSlip * 1.5f) return "SAVRULMA";
            if (rider.Tuck > 0.7f) return "AERODİNAMİK";
            return Mathf.Abs(rider.YawRate) > 20f ? "CARVING" : "";
        }

        void Speed()
        {
            float x = ui.Width - 244f, y = ui.Height - 170f;
            ui.Sheet(new Rect(x, y, 220, 146), UiKit.Card);
            int kmh = Mathf.RoundToInt(speedShown);
            if (speed.Stale(kmh)) speed.Text = kmh.ToString();
            ui.Label(new Rect(x, y + 6, 220, 84), speed.Text, 74, Color.white, TextAnchor.MiddleCenter, true);
            ui.Label(new Rect(x, y + 86, 220, 24), "km/sa", 18, UiKit.Soft, TextAnchor.MiddleCenter);
            // A row of notches that light up toward a hundred.
            const int notches = 20;
            float full = Mathf.Clamp01(speedShown / 100f);
            for (int i = 0; i < notches; i++)
            {
                bool lit = full * notches > i + 0.5f;
                ui.Flat(new Rect(x + 21 + i * 9f, y + 118, 7, 10),
                        lit ? Color.Lerp(UiKit.Soft, UiKit.Accent, i / (notches * 0.7f)) : new Color(1f, 1f, 1f, 0.14f));
            }

            string action = Action();
            if (action.Length == 0) return;
            float width = ui.Measure(action, 20, true) + 34f;
            var chip = new Rect(x + 220 - width, y - 48, width, 38);
            ui.Sheet(chip, UiKit.Accent);
            ui.Label(chip, action, 20, Dark, TextAnchor.MiddleCenter, true);
        }

        /// <summary>A card with a row of keys in it, whose keycaps start at the given height.</summary>
        void KeyRow(float y, (string, string)[] keys, Color colour)
        {
            float total = 20f;
            foreach (var (key, action) in keys) total += ui.KeyWidth(key, action) + 28f;
            ui.Sheet(new Rect(24, y - 11, total, 58), colour);
            float x = 42f;
            foreach (var (key, action) in keys) x += ui.Key(x, y, key, action) + 28f;
        }

        void Hints()
        {
            float y = ui.Height - 62f;
            // Only the keys that do something right now (see ControlHints).
            var keys = ControlHints.Current(hint);
            if (keys.Length > 0) KeyRow(y, keys, UiKit.Card);

            // The way to everything else; prominent at the start, quieter afterwards.
            bool welcome = Time.timeSinceLevelLoad < WelcomeSeconds;
            float width = ui.KeyWidth("H", "tüm kontroller") + ui.KeyWidth("M", "harita") + 64f;
            ui.Sheet(new Rect(24, y - 79, width, 56), welcome ? new Color(0.55f, 0.29f, 0.05f, 0.88f) : new Color(0.055f, 0.085f, 0.13f, 0.56f));
            float at = 42f + ui.Key(42f, y - 68, "H", "tüm kontroller") + 28f;
            ui.Key(at, y - 68, "M", "harita");

            // On foot in the village: what can be got on.
            var rides = ControlHints.Village(hint);
            if (rides.Length > 0) KeyRow(y - 141f, rides, new Color(0.055f, 0.085f, 0.13f, 0.6f));
        }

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

        float ChoiceWidth(Choice choice)
        {
            if (choice.Keys == null) return ui.Measure(choice.Action, 23);
            float width = ui.Measure(choice.Action, 23) + 12f;
            for (int i = 0; i < choice.Keys.Length; i++)
                width += ui.CapWidth(KeyLabel(choice.Keys[i])) + (i > 0 ? ui.Measure("veya", 19) + 16f : 0f);
            return width;
        }

        /// <summary>What can be done here, one choice per line; a bar on top while riding a lift.</summary>
        void PromptCard(string prompt, float progress)
        {
            // Taken apart only when the words change (a lift may send a new copy of the same ones).
            if (prompt != shownPrompt)
            {
                shownPrompt = prompt;
                choices = Parse(prompt);
            }
            float width = progress >= 0f ? 520f : 420f;
            foreach (var choice in choices) width = Mathf.Max(width, ChoiceWidth(choice) + 52f);
            float height = 28f + choices.Count * 44f + (progress >= 0f ? 28f : 0f);
            var card = new Rect(24, ui.Height - height - 24, width, height);
            ui.Sheet(card, UiKit.Card);
            float y = card.y + 14f;
            if (progress >= 0f)
            {
                ui.Panel(new Rect(card.x + 24, y + 6, width - 48, 10), new Color(1f, 1f, 1f, 0.18f));
                ui.Panel(new Rect(card.x + 24, y + 6, Mathf.Max(14f, (width - 48) * progress), 10), UiKit.Accent);
                y += 28f;
            }
            foreach (var choice in choices)
            {
                float x = card.x + 24f;
                if (choice.Keys != null)
                {
                    for (int i = 0; i < choice.Keys.Length; i++)
                    {
                        if (i > 0)
                        {
                            float word = ui.Measure("veya", 19);
                            ui.Label(new Rect(x + 8, y + 4, word + 4, 36), "veya", 19, UiKit.Soft);
                            x += word + 16f;
                        }
                        x += ui.Cap(x, y + 6, KeyLabel(choice.Keys[i]));
                    }
                    x += 12f;
                }
                ui.Label(new Rect(x, y + 4, width, 36), choice.Action, 23, Color.white);
                y += 44f;
            }
        }

        void Controls()
        {
            // The view behind is dimmed so that the list reads easily.
            ui.Flat(new Rect(0f, 0f, ui.Width, ui.Height), new Color(0.01f, 0.02f, 0.05f, 0.55f));
            // On a narrow screen the whole window is drawn smaller.
            float fit = Mathf.Min(1f, ui.Width / (ControlsWidth + 40f));
            var previous = GUI.matrix;
            GUI.matrix *= Matrix4x4.Scale(new Vector3(fit, fit, 1f));

            var card = new Rect(ui.Width / fit * 0.5f - ControlsWidth * 0.5f, ui.Height / fit * 0.5f - ControlsHeight * 0.5f, ControlsWidth, ControlsHeight);
            ui.Sheet(card, new Color(0.035f, 0.06f, 0.1f, 0.95f));
            ui.Label(new Rect(card.x, card.y + 22, card.width, 48), "KONTROLLER", 34, Color.white, TextAnchor.MiddleCenter, true);
            ui.Label(new Rect(card.x, card.y + 66, card.width, 28), ControlHints.HelpNote, 19, UiKit.Soft, TextAnchor.MiddleCenter);
            ui.Flat(new Rect(card.x + 40, card.y + 102, card.width - 80, 1.5f), new Color(1f, 1f, 1f, 0.16f));

            float columnWidth = (ControlsWidth - 80f) / ControlHints.Columns;
            System.Array.Clear(below, 0, below.Length);
            foreach (var (column, title, keys) in ControlHints.Help)
            {
                // Within a column the words line up after the widest key.
                float caps = 0f;
                foreach (var group in ControlHints.Help)
                    if (group.column == column)
                        foreach (var (key, _) in group.keys) caps = Mathf.Max(caps, ui.CapWidth(key));
                float x = card.x + 48f + column * columnWidth;
                float y = card.y + 120f + below[column];
                ui.Label(new Rect(x, y, columnWidth, 32), title, 20, UiKit.Accent, TextAnchor.MiddleLeft, true);
                y += 40f;
                foreach (var (key, action) in keys)
                {
                    ui.Key(x, y, key, action, caps);
                    y += 38f;
                }
                below[column] = y + 18f - card.y - 120f;
            }
            var closeRect = new Rect(card.center.x - 150f, card.yMax - 60f, 300f, 44f);
            ui.Panel(closeRect, closeRect.Contains(Event.current.mousePosition) ? UiKit.Accent : UiKit.Card);
            ui.Label(closeRect, "Kapat  (H / Esc)", 21, Color.white, TextAnchor.MiddleCenter, true);
            if (GUI.Button(closeRect, GUIContent.none, GUIStyle.none)) SetHelp(false);
            GUI.matrix = previous;
        }

        void Banners()
        {
            float edge = Time.time - rider.BoundaryHitAt, trick = Time.time - rider.LastTrickAt;
            if (edge < 1.6f) Banner("Kayak alanının sınırı", "Buradan öteye geçilmez", UiKit.Card, Fade(edge + 0.15f, 1.75f));
            else if (rider.Crashed) Banner("Düştün!", "Birazdan kalkacaksın", new Color(0.5f, 0.07f, 0.06f, 0.82f), 1f);
            else if (trick < 2.5f)
            {
                if (trickPoints.Stale(rider.LastTrick.Points)) trickPoints.Text = $"+{rider.LastTrick.Points}";
                Banner(rider.LastTrick.Name, trickPoints.Text, UiKit.Card, Fade(trick, 2.5f));
            }
        }

        void Banner(string top, string bottom, Color colour, float alpha)
        {
            float width = Mathf.Max(420f, ui.Measure(top, 40, true) + 90f);
            var card = new Rect(ui.Width * 0.5f - width * 0.5f, 210f, width, 116f);
            ui.Alpha = alpha;
            ui.Sheet(card, colour);
            ui.Label(new Rect(card.x, card.y + 12, width, 52), top, 40, Color.white, TextAnchor.MiddleCenter, true);
            ui.Label(new Rect(card.x, card.y + 66, width, 36), bottom, 28, UiKit.Accent, TextAnchor.MiddleCenter, true);
            ui.Alpha = 1f;
        }
    }
}
