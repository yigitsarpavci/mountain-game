using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Mountain
{
    /// <summary>
    /// The start menu and the pause menu, with the settings page they share. Built from code
    /// with Unity UI (not IMGUI), one instance for the whole game. Esc pauses when no other
    /// window is open; time stops and the keys and mouse belong to the menu.
    /// </summary>
    [DefaultExecutionOrder(-50)]     // sees Esc before the map or a village window closes on it
    public partial class GameMenu : MonoBehaviour
    {
        public enum Page { Closed, Start, Pause, Settings, Stats, Online, Wardrobe }

        /// <summary>Set by tests and tools: never show the start menu.</summary>
        public static bool SkipStartMenu;

        public static bool IsOpen => instance && instance.page != Page.Closed;
        /// <summary>Frame in which the menu closed, so the key that closed it does nothing else.</summary>
        public static int ClosedFrame { get; private set; } = -1;

        public static Page Current => instance ? instance.page : Page.Closed;

        static GameMenu instance;
        static bool startShown;

        static readonly Color Card = new(0.045f, 0.062f, 0.095f, 0.96f);
        static readonly Color Chosen = new(0.78f, 0.45f, 0.1f, 1f);
        static readonly Color Button = new(0.13f, 0.18f, 0.26f, 1f);
        static readonly Color ButtonHover = new(0.2f, 0.27f, 0.38f, 1f);
        static readonly Color Accent = new(1f, 0.66f, 0.24f, 1f);
        static readonly Color Soft = new(0.76f, 0.83f, 0.93f, 1f);
        static readonly Color Shade = new(0.02f, 0.03f, 0.05f, 0.55f);

        Page page = Page.Closed, back = Page.Pause;
        bool otherWindowOpen;           // at the end of the last frame
        bool overlayPaused;             // the world is held still under the map or the list of controls
        bool helpFromPause;             // the list of controls was opened from the pause menu: back there after
        bool startFromPause;            // the title page was opened from the pause menu: Esc goes back
        float timeScaleBefore = 1f;
        Font font;
        RectTransform panel;
        VerticalLayoutGroup column;     // the panel's rows
        Transform edge;
        Image backdrop;
        GameObject root;
        readonly List<Action> refreshers = new();
        NetSession.Phase shownPhase;
        InputField nameField;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (instance) return;
            var go = new GameObject("Game Menu");
            DontDestroyOnLoad(go);
            go.AddComponent<GameMenu>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
            startShown = false;
            SkipStartMenu = false;
            ClosedFrame = -1;
        }

        void Awake()
        {
            instance = this;
            font = UiKit.Typeface;
            BuildCanvas();
            // The editor starts straight in the game, so the automated play tests are not stopped by a menu.
            if (!Application.isEditor && !SkipStartMenu && !startShown) Open(Page.Start);
            else Show(Page.Closed);
            startShown = true;
        }

        void OnDestroy()
        {
            if (instance != this) return;
            WardrobeStage.Close();
            if (page != Page.Closed) Resume();
            instance = null;
        }

        static bool OtherWindowOpen() => MapView.IsOpen || InteractionSystem.MenuOpen || PrototypeHud.HelpOpen;

        void Update()
        {
            if (page == Page.Online && instance == this)
            {
                // The invite code and status arrive a moment later: keep the page live, and
                // redraw its buttons when hosting or joining has finished.
                var phase = NetSession.Instance.State;
                if (phase != shownPhase)
                {
                    if (nameField) NetSession.OwnName = nameField.text;
                    shownPhase = phase;
                    BuildPage();
                }
                foreach (var refresh in refreshers) refresh();
            }
            GameSettings.FollowScreen();
            var keys = Keyboard.current;
            var pad = Gamepad.current;
            bool esc = keys != null && keys.escapeKey.wasPressedThisFrame;
            bool padBack = pad != null && pad.buttonEast.wasPressedThisFrame;
            bool padStart = pad != null && pad.startButton.wasPressedThisFrame;
            if (page == Page.Closed)
            {
                if (helpFromPause && !PrototypeHud.HelpOpen)
                {
                    helpFromPause = false;
                    if (!MapView.IsOpen) { Open(Page.Pause); return; }
                }
                // Esc or Start that closes the map or help this frame must not also pause.
                if ((esc || padStart) && !otherWindowOpen && !OtherWindowOpen()) Open(Page.Pause);
            }
            else if (esc || padBack || (padStart && page == Page.Pause))
            {
                if (page == Page.Settings || page == Page.Stats || page == Page.Online) Show(back);
                else if (page == Page.Wardrobe) LeaveWardrobe();
                else if (page == Page.Pause) Close();
                else if (page == Page.Start && startFromPause) Show(Page.Pause);
            }
            HoldForOverlay();
        }

        /// <summary>
        /// The map and the list of controls cover the screen and take the keys, so the world waits
        /// under them rather than letting the rider run on into a tree unsteered.
        /// </summary>
        void HoldForOverlay()
        {
            bool want = page == Page.Closed && (MapView.IsOpen || PrototypeHud.HelpOpen);
            if (want == overlayPaused) return;
            overlayPaused = want;
            if (want)
            {
                timeScaleBefore = Time.timeScale > 0f ? Time.timeScale : 1f;
                Time.timeScale = 0f;
                AudioListener.pause = true;
            }
            else if (page == Page.Closed) Resume();
        }

        void OnApplicationPause(bool paused) { if (paused) GameSettings.SaveNow(); }
        void OnApplicationQuit() => GameSettings.SaveNow();

        void LateUpdate()
        {
            otherWindowOpen = OtherWindowOpen();
            // A page never scrolls: a long one is drawn smaller until it fits the screen (the
            // canvas is always 1080 units tall, see BuildCanvas).
            if (page != Page.Closed && panel)
            {
                // Height always 1080 units; width follows the window's shape, so a narrow one squeezes too.
                float wide = ((RectTransform)root.transform).rect.width;
                float fit = Mathf.Min(1f, Mathf.Min(1040f / Mathf.Max(1f, panel.rect.height),
                                                    (wide - 40f) / Mathf.Max(1f, panel.rect.width)));
                if (!Mathf.Approximately(panel.localScale.x, fit)) panel.localScale = new Vector3(fit, fit, 1f);
            }
        }

        public static void OpenPause()
        {
            if (instance && instance.page == Page.Closed) instance.Open(Page.Pause);
        }

        /// <summary>Closes whatever page is open and lets the world run (tools and checks).</summary>
        public static void CloseIfOpen()
        {
            if (instance && instance.page != Page.Closed) instance.Close();
        }

        /// <summary>Straight to the settings page (tools and checks).</summary>
        public static void OpenSettings()
        {
            if (!instance) return;
            instance.Open(Page.Pause);
            instance.Show(Page.Settings);
        }

        void Open(Page target)
        {
            if (page == Page.Closed)
            {
                if (!overlayPaused) timeScaleBefore = Time.timeScale > 0f ? Time.timeScale : 1f;
                overlayPaused = false;
                Time.timeScale = 0f;
                AudioListener.pause = true;
                PrototypeHud.CloseHelp();
                if (MapView.IsOpen) MapView.CloseIfOpen();
                InteractionSystem.CloseMenus();
            }
            Show(target);
        }

        void Close()
        {
            ClosedFrame = Time.frameCount;
            Show(Page.Closed);
            Resume();
        }

        void Resume()
        {
            Time.timeScale = timeScaleBefore;
            AudioListener.pause = false;
        }

        void Show(Page target)
        {
            if (page == Page.Settings && target != Page.Settings) GameSettings.SaveNow();
            if (page == Page.Online && target != Page.Online && nameField) NetSession.OwnName = nameField.text;
            if ((target == Page.Settings || target == Page.Stats || target == Page.Online) && page != Page.Settings && page != Page.Stats && page != Page.Online) back = page;
            if (target == Page.Start) startFromPause = page == Page.Pause;
            page = target;
            root.SetActive(target != Page.Closed);
            if (target != Page.Wardrobe) WardrobeStage.Close();
            // The wardrobe stands to the left and leaves the rider in plain view; other pages sit in the middle.
            bool aside = target == Page.Wardrobe;
            GameSettings.MenuLite(target != Page.Closed && !aside && target != Page.Settings);
            if (panel)
            {
                panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(aside ? 0f : 0.5f, 0.5f);
                panel.anchoredPosition = new Vector2(aside ? 48f : 0f, 0f);
            }
            if (backdrop) backdrop.enabled = !aside;
            if (target == Page.Closed) return;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            BuildPage();
        }

        // ---------- pages ----------

        void BuildPage()
        {
            // Detach and hide immediately so old and new rows do not coexist for one layout frame.
            for (int i = panel.childCount - 1; i >= 0; i--)
            {
                var c = panel.GetChild(i);
                if (c == edge) continue;
                c.gameObject.SetActive(false);
                c.SetParent(null, false);
                Destroy(c.gameObject);
            }
            refreshers.Clear();
            nameField = null;
            // The settings are the longest page: tighter rows keep its lettering large enough to read.
            column.spacing = page == Page.Settings ? 8f : 16f;
            Selectable first = null;
            switch (page)
            {
                case Page.Start:
                    Title("Mountain", 64);
                    Note(GameSettings.T("Açık dağ: kayak, snowboard, lift, köy", "An open mountain: skis, board, lifts, village"));
                    string here = SceneManager.GetActiveScene().name;
                    bool been = GameSave.Load(here, out _);
                    first = MenuButton(been ? GameSettings.T("Kaldığınız yerden devam", "Carry on where you were")
                                            : GameSettings.T($"{here}'{Locative(here)} başla", $"Start at {here}"), Close);
                    if (been) MenuButton(GameSettings.T("Zirveden yeniden başla", "Start over at the top"), () => { Close(); SaveKeeper.StartAfresh(); });
                    string other = here == "Zirve" ? "Bansko" : "Zirve";
                    if (Application.CanStreamedLevelBeLoaded(other))
                        MenuButton(GameSettings.T($"{other} haritası", $"{other} map"), () => { Close(); SceneManager.LoadScene(other); });
                    MenuButton(GameSettings.T("Ayarlar", "Settings"), () => Show(Page.Settings));
                    MenuButton(GameSettings.T("Arkadaşlarla oyna", "Play with friends"), () => Show(Page.Online));
                    MenuButton(GameSettings.T("İstatistikler", "Statistics"), () => Show(Page.Stats));
                    if (CanQuit) MenuButton(GameSettings.T("Çıkış", "Quit"), Quit);
                    break;
                case Page.Pause:
                    Title(GameSettings.T("Duraklatıldı", "Paused"), 52);
                    first = MenuButton(GameSettings.T("Devam et", "Resume"), Close);
                    MenuButton(GameSettings.T("Ayarlar", "Settings"), () => Show(Page.Settings));
                    MenuButton(GameSettings.T("Arkadaşlarla oyna", "Play with friends"), () => Show(Page.Online));
                    MenuButton(GameSettings.T("İstatistikler", "Statistics"), () => Show(Page.Stats));
                    MenuButton(GameSettings.T("Gardırop", "Wardrobe"), () => { wardrobeFromShop = false; wardrobeSays = ""; Show(Page.Wardrobe); });
                    MenuButton(GameSettings.T("Harita", "Map"), () => { Close(); MapView.OpenIfClosed(); });
                    MenuButton(GameSettings.T("Kontroller", "Controls"), () => { Close(); helpFromPause = true; PrototypeHud.OpenHelp(); });
                    MenuButton(GameSettings.T("Başlangıca dön", "Respawn"), () => { Close(); FindAnyObjectByType<RiderMotor>()?.Respawn(); });
                    MenuButton(GameSettings.T("Ana menü", "Main menu"), () => Show(Page.Start));
                    if (CanQuit) MenuButton(GameSettings.T("Oyundan çık", "Quit game"), Quit);
                    Note(GameSettings.T("Esc: devam", "Esc: resume"));
                    break;
                case Page.Settings:
                    Title(GameSettings.T("Ayarlar", "Settings"), 52);
                    first = SliderRow(GameSettings.T("Ses", "Volume"), 0f, 1f, () => GameSettings.Volume,
                        v => GameSettings.Volume = v, v => Mathf.RoundToInt(v * 100f) + "%");
                    SliderRow(GameSettings.T("Efektler", "Effects"), 0f, 1f, () => GameSettings.Effects,
                        v => GameSettings.Effects = v, v => Mathf.RoundToInt(v * 100f) + "%");
                    SliderRow(GameSettings.T("Rüzgâr ve ortam", "Wind and ambience"), 0f, 1f, () => GameSettings.Ambience,
                        v => GameSettings.Ambience = v, v => Mathf.RoundToInt(v * 100f) + "%");
                    SliderRow(GameSettings.T("Kamera hassasiyeti", "Camera sensitivity"), GameSettings.MinSensitivity,
                        GameSettings.MaxSensitivity, () => GameSettings.Sensitivity, v => GameSettings.Sensitivity = v,
                        v => v.ToString("0.00") + "×");
                    ChoiceRow(GameSettings.T("Kamera (F5)", "Camera (F5)"),
                        new[] { GameSettings.T("Arkadan", "Behind"), GameSettings.T("Birinci şahıs", "First person") },
                        () => FollowCamera.ShowsFirstPerson ? 1 : 0, i => FollowCamera.SetFirstPerson(i == 1));
                    ChoiceRow(GameSettings.T("Dikey bakış", "Look up/down"),
                        new[] { GameSettings.T("Normal", "Normal"), GameSettings.T("Ters", "Inverted") },
                        () => GameSettings.InvertY ? 1 : 0, i => GameSettings.InvertY = i == 1);
                    SliderRow(GameSettings.T("Görüş açısı", "Field of view"), GameSettings.MinFov, GameSettings.MaxFov,
                        () => GameSettings.FieldOfView, v => GameSettings.FieldOfView = v, v => Mathf.RoundToInt(v) + "°");
                    ChoiceRow(GameSettings.T("Grafik", "Graphics"),
                        new[] { GameSettings.T("Düşük", "Low"), GameSettings.T("Orta", "Medium"), GameSettings.T("Yüksek", "High") },
                        () => (int)GameSettings.Quality, i => GameSettings.Quality = (GameSettings.Graphics)i);
                    ChoiceRow(GameSettings.T("Gözlük camı", "Goggle lens"),
                        new[] { GameSettings.T("Şeffaf", "Clear"), GameSettings.T("Turuncu", "Amber"), GameSettings.T("Pembe", "Rose") },
                        () => (int)GameSettings.Lens, i => GameSettings.Lens = (GameSettings.GoggleLens)i);
                    ChoiceRow(GameSettings.T("Kare hızı", "Frame rate"),
                        new[] { "VSync", "30", "60", GameSettings.T("Sınırsız", "Unlimited") },
                        () => (int)GameSettings.Frames, i => GameSettings.Frames = (GameSettings.FrameLimit)i);
                    if (GameSettings.CanChooseWindow)
                        ChoiceRow(GameSettings.T("Pencere", "Window"),
                            new[] { GameSettings.T("Pencerede", "Windowed"), GameSettings.T("Tam ekran", "Fullscreen") },
                            () => GameSettings.Fullscreen ? 1 : 0, i => GameSettings.Fullscreen = i == 1);
                    ChoiceRow(GameSettings.T("Oyun kolu titreşimi", "Gamepad rumble"),
                        new[] { GameSettings.T("Kapalı", "Off"), GameSettings.T("Açık", "On") },
                        () => GameSettings.Rumble ? 1 : 0, i => GameSettings.Rumble = i == 1);
                    ChoiceRow(GameSettings.T("Kamera sarsıntısı", "Camera shake"),
                        new[] { GameSettings.T("Kapalı", "Off"), GameSettings.T("Açık", "On") },
                        () => GameSettings.CameraShake ? 1 : 0, i => GameSettings.CameraShake = i == 1);
                    ChoiceRow(GameSettings.T("Ekran göstergeleri", "On-screen display"),
                        new[] { GameSettings.T("Tam", "Full"), GameSettings.T("Sade", "Minimal"), GameSettings.T("Kapalı", "Off") },
                        () => (int)GameSettings.Hud, i => GameSettings.Hud = (GameSettings.HudMode)i);
                    ChoiceRow(GameSettings.T("Hız birimi", "Speed unit"), new[] { "km/sa", "mph" },
                        () => GameSettings.Mph ? 1 : 0, i => GameSettings.Mph = i == 1);
                    ChoiceRow(GameSettings.T("Dil (menüler)", "Language (menus)"), new[] { "Türkçe", "English" },
                        () => (int)GameSettings.Lang, i => { GameSettings.Lang = (GameSettings.Language)i; BuildPage(); });
                    MenuButton(GameSettings.T("Varsayılana dön", "Reset to defaults"), () => { GameSettings.ResetAll(); FollowCamera.Fpv = false; BuildPage(); });
                    MenuButton(GameSettings.T("Geri", "Back"), () => Show(back));
                    break;
                case Page.Online:
                    first = BuildOnline();
                    break;
                case Page.Wardrobe:
                    first = BuildWardrobe();
                    break;
                case Page.Stats:
                    BuildStats();
                    first = MenuButton(GameSettings.T("Geri", "Back"), () => Show(back));
                    break;
            }
            if (first) EventSystem.current?.SetSelectedGameObject(first.gameObject);
        }

        /// <summary>
        /// Play with friends: host (get an invite code to share) or type a friend's code to join.
        /// The status line and code update by themselves while the page is open.
        /// </summary>
        Selectable BuildOnline()
        {
            Title(GameSettings.T("Arkadaşlarla oyna", "Play with friends"), 52);
            var net = NetSession.Instance;
            shownPhase = net.State;
            nameField = NameRow();
            var status = Label(panel, "", 24, Soft);
            Size(status.gameObject, 620f, 36f);
            bool hasCode = NetSession.Online || net.State == NetSession.Phase.Hosting;
            Text code = null;
            if (hasCode)
            {
                code = Label(panel, "", 60, Accent);
                Size(code.gameObject, 620f, 78f);
            }
            var players = Fit(Label(panel, "", 22, Soft));
            Size(players.gameObject, 620f, 34f);
            int shownPlayers = -1, shownNames = -1;
            refreshers.Add(() =>
            {
                status.text = net.Status;
                if (code) code.text = NetSession.Online || net.State == NetSession.Phase.Hosting ? net.Code : "";
                // Put into words only when the count or names change, not every frame.
                int count = NetSession.Online ? net.Players : 0;
                int ver = NetSession.NamesVersion;
                if (count == shownPlayers && ver == shownNames) return;
                shownPlayers = count;
                shownNames = ver;
                if (count <= 0) { players.text = ""; return; }
                var list = new List<string>(count) { NetSession.NameOf(NetSession.LocalId) };
                foreach (var id in net.Others.Keys) list.Add(NetSession.NameOf(id));
                players.text = GameSettings.T($"{count} oyuncu", $"{count} players") + "  ·  " + string.Join(", ", list);
            });

            if (NetSession.Online)
            {
                var copy = MenuButton(GameSettings.T("Kodu kopyala", "Copy code"), () => GUIUtility.systemCopyBuffer = net.Code);
                MenuButton(GameSettings.T("Oyundan ayrıl", "Leave the game"), () => { NetSession.OwnName = nameField.text; net.Leave(); BuildPage(); });
                MenuButton(GameSettings.T("Geri", "Back"), () => Show(back));
                return copy;
            }

            bool starting = net.State == NetSession.Phase.Starting;
            var host = MenuButton(GameSettings.T("Oyun kur, davet kodu al", "Host: get an invite code"), () => { NetSession.OwnName = nameField.text; net.Host(); BuildPage(); });
            host.interactable = !starting;
            Note(GameSettings.T("veya arkadaşınızın davet kodunu girin:", "or type a friend's code:"));
            var field = CodeField();
            var join = MenuButton(GameSettings.T("Katıl", "Join"), () => { NetSession.OwnName = nameField.text; net.Join(field.text); BuildPage(); });
            join.interactable = !starting;
            MenuButton(GameSettings.T("Geri", "Back"), () => Show(back));
            return host;
        }

        /// <summary>A row for the player's short display name (up to 12 characters, saved in PlayerPrefs).</summary>
        InputField NameRow()
        {
            var row = new GameObject("Name Row", typeof(RectTransform));
            row.transform.SetParent(panel, false);
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 14f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            Size(row, 620f, 58f);
            Size(Fit(Label(row.transform, GameSettings.T("Görünen adınız", "Your name"), 24, Soft, TextAnchor.MiddleLeft)).gameObject, 220f, 58f);

            var image = Box("Name", row.transform, new Color(0.03f, 0.05f, 0.08f, 1f));
            Size(image.gameObject, 386f, 58f);
            var field = image.gameObject.AddComponent<InputField>();
            var text = Label(image.transform, "", 28, Color.white);
            text.supportRichText = false;
            Stretch(text.rectTransform);
            string fallback = GameSettings.T($"Oyuncu {NetSession.LocalId + 1}", $"Player {NetSession.LocalId + 1}");
            var hint = Label(image.transform, fallback, 26, new Color(1f, 1f, 1f, 0.25f));
            Stretch(hint.rectTransform);
            field.textComponent = text;
            field.placeholder = hint;
            field.characterLimit = NetSession.MaxNameLength;
            field.contentType = InputField.ContentType.Standard;
            field.onValidateInput += (_, _, c) => char.IsControl(c) ? '\0' : c;
            field.SetTextWithoutNotify(NetSession.OwnName);
            field.onEndEdit.AddListener(v =>
            {
                NetSession.OwnName = v;
                field.SetTextWithoutNotify(NetSession.OwnName);
            });
            field.colors = Colors(Button, ButtonHover);
            return field;
        }

        /// <summary>A text box for the invite code: capitals only, at most 12 characters.</summary>
        InputField CodeField()
        {
            var image = Box("Code", panel, new Color(0.03f, 0.05f, 0.08f, 1f));
            Size(image.gameObject, 620f, 76f);
            var field = image.gameObject.AddComponent<InputField>();
            var text = Label(image.transform, "", 40, Color.white);
            text.supportRichText = false;
            Stretch(text.rectTransform);
            var hint = Label(image.transform, GameSettings.T("KOD", "CODE"), 36, new Color(1f, 1f, 1f, 0.25f));
            Stretch(hint.rectTransform);
            field.textComponent = text;
            field.placeholder = hint;
            field.characterLimit = 12;
            field.characterValidation = InputField.CharacterValidation.Alphanumeric;
            field.onValidateInput += (_, _, c) => char.ToUpperInvariant(c);
            field.colors = Colors(Button, ButtonHover);
            return field;
        }

        /// <summary>The lifetime statistics: two columns of name and value, then time and distance per sport.</summary>
        void BuildStats()
        {
            Title(GameSettings.T("İstatistikler", "Statistics"), 52);
            string unit = GameSettings.Mph ? "mph" : GameSettings.T("km/sa", "km/h");
            float speed = PlayerStats.TopSpeedKmh * (GameSettings.Mph ? 0.6214f : 1f);
            var culture = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
            string N(float v) => v.ToString("N0", culture);
            string Km(float metres) => metres >= 1000f ? (metres / 1000f).ToString("0.0", culture) + " km" : N(metres) + " m";
            string Time(float seconds)
            {
                int m = Mathf.FloorToInt(seconds / 60f), h = m / 60;
                return h > 0 ? GameSettings.T($"{h} sa {m % 60} dk", $"{h} h {m % 60} min") : GameSettings.T($"{m} dk", $"{m} min");
            }

            StatPair(GameSettings.T("Oyun süresi", "Time played"), Time(PlayerStats.PlayTime),
                     GameSettings.T("En yüksek hız", "Top speed"), $"{N(speed)} {unit}");
            StatPair(GameSettings.T("En uzun atlayış", "Longest jump"), PlayerStats.LongestJump.ToString("0.0", culture) + " m",
                     GameSettings.T("En uzun havada", "Longest airtime"), PlayerStats.LongestAir.ToString("0.0", culture) + " s");
            StatPair(GameSettings.T("Atlayış", "Jumps"), N(PlayerStats.Jumps),
                     GameSettings.T("Düşme", "Falls"), N(PlayerStats.Falls));
            StatPair(GameSettings.T("Lift binişi", "Lift rides"), N(PlayerStats.LiftRides),
                     GameSettings.T("İnilen yükseklik", "Vertical skied"), Km(PlayerStats.Descent));
            StatPair(GameSettings.T("Toplam puan", "Total points"), N(PlayerStats.PointsTotal),
                     GameSettings.T("En iyi tur puanı", "Best session points"), N(PlayerStats.BestRunPoints));
            StatPair(GameSettings.T("Kazanılan para", "Coins earned"), N(PlayerStats.Earned),
                     GameSettings.T("Harcanan para", "Coins spent"), N(PlayerStats.SpentCoins));

            Note(GameSettings.T("Spor başına süre ve yol", "Time and distance per sport"));
            var sports = new (MoveKind kind, string tr, string en)[]
            {
                (MoveKind.Ski, "Kayak", "Ski"), (MoveKind.Snowboard, "Snowboard", "Snowboard"), (MoveKind.Walk, "Yürüyüş", "Walking"),
                (MoveKind.Sled, "Kızak", "Sled"), (MoveKind.Horse, "At", "Horse"), (MoveKind.Snowmobile, "Kar motoru", "Snowmobile"),
                (MoveKind.Atv, "ATV", "ATV"), (MoveKind.Car, "Araba", "Car")
            };
            for (int i = 0; i < sports.Length; i += 2)
            {
                var a = sports[i];
                var b = sports[i + 1];
                StatPair(GameSettings.T(a.tr, a.en), $"{Time(PlayerStats.TimeIn(a.kind))} · {Km(PlayerStats.DistanceIn(a.kind))}",
                         GameSettings.T(b.tr, b.en), $"{Time(PlayerStats.TimeIn(b.kind))} · {Km(PlayerStats.DistanceIn(b.kind))}");
            }
        }

        /// <summary>One row of two statistics side by side: soft name on the left, bright value on the right.</summary>
        void StatPair(string nameA, string valueA, string nameB, string valueB)
        {
            var row = new GameObject("Stat Row", typeof(RectTransform));
            row.transform.SetParent(panel, false);
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 18f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            Size(row, 980f, 36f);
            // A long value ("12 sa 5 dk · 140,2 km") or name is drawn smaller rather than cut off.
            Size(Fit(Label(row.transform, nameA, 24, Soft, TextAnchor.MiddleLeft)).gameObject, 190f, 36f);
            Size(Fit(Label(row.transform, valueA, 26, Color.white, TextAnchor.MiddleRight)).gameObject, 250f, 36f);
            Size(Label(row.transform, "", 24, Soft).gameObject, 20f, 36f);
            Size(Fit(Label(row.transform, nameB, 24, Soft, TextAnchor.MiddleLeft)).gameObject, 190f, 36f);
            Size(Fit(Label(row.transform, valueB, 26, Color.white, TextAnchor.MiddleRight)).gameObject, 250f, 36f);
        }

        /// <summary>Turkish "-da/-de" by the word's last vowel: Bansko'da, Zirve'de.</summary>
        public static string Locative(string word)
        {
            for (int i = word.Length - 1; i >= 0; i--)
            {
                char c = char.ToLowerInvariant(word[i]);
                if ("aıou".IndexOf(c) >= 0) return "da";
                if ("eiöü".IndexOf(c) >= 0) return "de";
            }
            return "de";
        }

        static bool CanQuit => Application.platform != RuntimePlatform.WebGLPlayer;

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---------- building blocks ----------

        void BuildCanvas()
        {
            root = new GameObject("Canvas", typeof(RectTransform));
            root.transform.SetParent(transform, false);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            root.AddComponent<GraphicRaycaster>();

            var shade = Box("Shade", root.transform, Shade);
            backdrop = shade;
            shade.sprite = null;            // the backdrop reaches into the corners
            Stretch(shade.rectTransform);

            var card = Box("Card", root.transform, Card);
            panel = card.rectTransform;
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
            var layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
            column = layout;
            layout.padding = new RectOffset(56, 56, 44, 44);
            layout.spacing = 16f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fit = card.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var rim = Box("Edge", card.transform, UiKit.Edge);
            rim.sprite = UiKit.PatchSprite(true);
            rim.raycastTarget = false;
            Stretch(rim.rectTransform);
            rim.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            edge = rim.transform;

            if (!FindAnyObjectByType<EventSystem>())
            {
                var events = new GameObject("Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(transform, false);
            }
        }

        Image Box(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color;
            image.sprite = UiKit.PatchSprite(false);
            image.type = Image.Type.Sliced;
            return image;
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        Text Label(Transform parent, string text, int size, Color color, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var label = go.GetComponent<Text>();
            label.font = font;
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.alignment = anchor;
            label.raycastTarget = false;
            return label;
        }

        /// <summary>Lets a label shrink (down to a readable size) to stay on one line in its box.</summary>
        static Text Fit(Text label)
        {
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 14;
            label.resizeTextMaxSize = label.fontSize;
            return label;
        }

        static void Size(GameObject go, float width, float height)
        {
            var element = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            if (width > 0f) element.preferredWidth = width;
            if (height > 0f) element.preferredHeight = height;
        }

        void Title(string text, int size)
        {
            var label = Label(panel, text, size - 6, Color.white);
            label.fontStyle = FontStyle.Bold;
            Size(label.gameObject, 620f, size * 1.4f);
            var mark = Box("Mark", label.transform, Accent);
            mark.raycastTarget = false;
            var line = mark.rectTransform;
            line.anchorMin = line.anchorMax = new Vector2(0.5f, 0f);
            line.sizeDelta = new Vector2(64f, 4f);
            line.anchoredPosition = new Vector2(0f, -4f);
        }

        void Note(string text) => Size(Label(panel, text, 24, Soft).gameObject, 620f, 40f);

        Button MenuButton(string text, Action onClick) => MakeButton(panel, text, onClick, 620f, 66f, 28);

        Button MakeButton(Transform parent, string text, Action onClick, float width, float height, int fontSize)
        {
            var image = Box("Button", parent, Color.white);
            var button = image.gameObject.AddComponent<Button>();
            button.colors = Colors(Button, ButtonHover);
            button.onClick.AddListener(() => onClick());
            Stretch(Fit(Label(image.transform, text, fontSize, Color.white)).rectTransform);
            Size(image.gameObject, width, height);
            return button;
        }

        static ColorBlock Colors(Color normal, Color hover)
        {
            var colors = ColorBlock.defaultColorBlock;
            colors.normalColor = normal;
            colors.highlightedColor = hover;
            colors.selectedColor = hover;
            colors.pressedColor = Color.Lerp(hover, Accent, 0.5f);
            colors.fadeDuration = 0.06f;
            return colors;
        }

        // One setting a row: low enough that the whole page fits without being shrunk much.
        const float RowHeight = 52f;

        RectTransform Row(string label)
        {
            var row = new GameObject("Row", typeof(RectTransform));
            row.transform.SetParent(panel, false);
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 16f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            Size(row, 900f, RowHeight);
            Size(Fit(Label(row.transform, label, 28, Soft, TextAnchor.MiddleLeft)).gameObject, 340f, RowHeight);
            return (RectTransform)row.transform;
        }

        Selectable SliderRow(string label, float min, float max, Func<float> get, Action<float> set, Func<float, string> format)
        {
            var row = Row(label);
            var track = Box("Slider", row, new Color(0.13f, 0.18f, 0.26f, 1f));
            Size(track.gameObject, 400f, 20f);
            var fillArea = new GameObject("Fill Area", typeof(RectTransform));
            fillArea.transform.SetParent(track.transform, false);
            Stretch((RectTransform)fillArea.transform);
            var fill = Box("Fill", fillArea.transform, Accent);
            Stretch(fill.rectTransform);
            var handleArea = new GameObject("Handle Area", typeof(RectTransform));
            handleArea.transform.SetParent(track.transform, false);
            Stretch((RectTransform)handleArea.transform);
            var handle = Box("Handle", handleArea.transform, Color.white);
            handle.rectTransform.sizeDelta = new Vector2(24f, 36f);

            var slider = track.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.colors = Colors(Color.white, Accent);
            slider.minValue = min;
            slider.maxValue = max;
            slider.SetValueWithoutNotify(get());

            var value = Label(row, format(get()), 28, Color.white, TextAnchor.MiddleRight);
            Size(value.gameObject, 110f, RowHeight);
            slider.onValueChanged.AddListener(v => { set(v); value.text = format(get()); });
            return slider;
        }

        void ChoiceRow(string label, string[] options, Func<int> get, Action<int> set)
        {
            var row = Row(label);
            var buttons = new Image[options.Length];
            float width = (400f + 110f + 16f - 12f * (options.Length - 1)) / options.Length;
            for (int i = 0; i < options.Length; i++)
            {
                int index = i;
                var button = MakeButton(row, options[i], () => { set(index); Refresh(); }, width, RowHeight - 6f, 23);
                buttons[i] = button.GetComponent<Image>();
            }
            void Refresh()
            {
                int chosen = get();
                for (int i = 0; i < buttons.Length; i++)
                {
                    if (!buttons[i]) continue;
                    var button = buttons[i].GetComponent<Button>();
                    button.colors = i == chosen ? Colors(Chosen, Accent) : Colors(Button, ButtonHover);
                }
            }
            Refresh();
            refreshers.Add(Refresh);
        }
    }
}
