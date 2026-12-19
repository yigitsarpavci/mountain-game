using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Mountain
{
    /// <summary>
    /// Modern alpine in-game HUD built on Unity 6 UI Toolkit (matching 06_oyun_hud.png):
    /// top-left score + combo + race card, then the news under it (tricks, warnings, messages),
    /// bottom-left altitude bar + snow/wind telemetry + device-aware key hints, bottom-right
    /// 270-degree vector speedometer + live air-trick badge, contextual interaction prompt,
    /// accessibility audio captions, and a crisp H Controls overlay. Zero per-frame allocations.
    /// </summary>
    public class PrototypeHud : MonoBehaviour
    {
        const float MessageSeconds = 3.5f;
        const float AirDelay = 0.3f;             // a bump on the piste is not yet a jump
        const float FadeSpeed = 12f;             // ~0.18 s smooth fade in/out
        const float IdleFadeDelay = 3.2f;        // seconds stationary before contextual auto-fade softens corners

        static System.Globalization.CultureInfo Turkish => UiKit.Turkish;
        static readonly Color SpeedHot = new(1f, 0.36f, 0.16f, 1f);
        static readonly Color GoldRank = new(1f, 0.82f, 0.28f), SilverRank = new(0.84f, 0.89f, 0.96f),
            BronzeRank = new(0.86f, 0.56f, 0.34f);

        public RiderMotor rider;
        public EnvironmentController environment;
        public LiftSystem lifts;
        public InteractionSystem village;

        public static bool HelpOpen { get; private set; }
        /// <summary>Frame in which Gamepad Start closed the help card, so Start does not also open the map.</summary>
        public static int ClosedByStartFrame { get; private set; } = -1;

        static PrototypeHud active;

        bool help;
        float speedShown;
        float hudFade, fullFade = 1f, speedFade = 1f, helpFade, promptFade, actionFade, crashFade, contextFade = 1f;
        float idleFor, airFor;
        float lastPromptProgress = -1f;
        float lastVillageMsgAt = -100f;
        string lastAction = "";
        bool lastPadHintsState;
        bool lastHelpPadState;
        int lastToastVersion = -1;
        GameSettings.Language lastLang;

        // Cached strings to guarantee zero per-frame garbage collection.
        CachedText<int> altitudeText, skyKey, scoreText, coinsText, speedText, peakSpeedText, trickPointsText, rocketText, windText, comboText;
        CachedText<(string place, Grade grade, bool onRun)> pistePillCache;
        CachedText<string> metaText;
        CachedText<(int spin, int flip, int grab)> airTrickText;
        CachedText<string> placeName, subtitleText;
        CachedText<int> altMaxText, altMinText;
        string speedUnitFrom, trickNameFrom, trickNameUpper;
        string shownPrompt;
        List<Choice> choices;

        // UI Toolkit elements.
        UIDocument doc;
        VisualElement root, hudLayer;
        // Top-left: score + combo + coins + race card.
        VisualElement scoreCard, comboBarFill, raceCard, raceRowsHost;
        VisualElement levelFill;
        Label levelLbl, scoreTitleLbl, scoreValLbl, comboMulLbl, coinsValLbl, raceTitleLbl, raceLineLbl;
        readonly List<(VisualElement row, Label rank, VisualElement dot, Label name, Label time)> raceRowPool = new();

        // Top-center: piste pill + trick/alert banner + toast stack.
        VisualElement leftColumn, newsFeed, pistePill, trickBanner, toastStack;
        PisteShapeElement pisteShape;
        Label pistePillLbl, bannerTitleLbl, bannerSubLbl, bannerPtsLbl;
        readonly List<(VisualElement pill, VisualElement dot, Label text)> toastPool = new();

        // Top-right: conditions & mode card.
        VisualElement condCard;
        Label condMetaLbl, condSkyLbl;
        VisualElement scoreRow, comboBarBg;
        readonly VisualElement[] scrims = new VisualElement[4];   // top left, top right, bottom left, bottom right
        static Texture2D scrimTexture;

        // Bottom-left: altitude card + quick hints.
        VisualElement altCard, quickHintsRow;
        AltitudeBarElement altBar;
        Label altTitleLbl, altValLbl, altMaxLbl, altMinLbl, windValLbl, weatherValLbl;

        // Bottom-right: speedometer card + live action/air chip.
        VisualElement speedWrap, speedCard, actionChip, actionStripe;
        SpeedArcElement speedArc;
        Label speedTitleLbl, speedPeakLbl, speedValLbl, speedUnitLbl, actionLbl;

        // Bottom-center: contextual prompt + accessibility audio subtitles.
        VisualElement promptCard, promptBarBg, promptBarFill, promptRowsHost;
        VisualElement subtitlePill;
        Label subtitleLbl;

        // H Controls overlay.
        VisualElement helpOverlay, helpCard, helpColumnsHost;

        void SetHelp(bool open)
        {
            if (help == open) return;
            help = open;
            HelpOpen = open;
            UiAudio.Play(open ? UiAudio.Cue.Click : UiAudio.Cue.Back);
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

        /// <summary>Contextual HUD dim factor when idle (pure helper for tests).</summary>
        public static float ContextualOpacity(bool autoFadeEnabled, float idleSeconds, bool activePromptOrEvent)
        {
            if (!autoFadeEnabled || activePromptOrEvent || idleSeconds < IdleFadeDelay) return 1f;
            float t = Mathf.Clamp01((idleSeconds - IdleFadeDelay) / 1.2f);
            return Mathf.Lerp(1f, 0.36f, t);
        }

        void Awake()
        {
            BuildUi();
            GameSettings.Changed += OnSettingsChanged;
        }

        void OnDestroy()
        {
            GameSettings.Changed -= OnSettingsChanged;
        }

        void OnSettingsChanged()
        {
            if (root != null) UiToolkitHost.ApplyAccessibility(root);
            if (GameSettings.Lang != lastLang)
            {
                lastLang = GameSettings.Lang;
                RefreshStaticLabels();
            }
        }

        void OnEnable()
        {
            active = this;
            hudFade = 0f;
            helpFade = 0f;
            promptFade = 0f;
            actionFade = 0f;
            crashFade = 0f;
            idleFor = 0f;
        }

        void OnDisable()
        {
            if (active == this) active = null;
            SetHelp(false);
            ClosedByStartFrame = -1;
            if (root != null) root.style.display = DisplayStyle.None;
        }

        static float StepFade(float current, float target, float speed, float dt)
        {
            if (GameSettings.ReduceMotion) return target;
            if (Mathf.Approximately(current, target)) return target;
            float next = Mathf.Lerp(current, target, 1f - Mathf.Exp(-speed * dt));
            return Mathf.Abs(next - target) < 0.004f ? target : next;
        }

        void Update()
        {
            float udt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (rider && rider.Body)
            {
                speedShown = Mathf.Lerp(speedShown, rider.SpeedKmh, 1f - Mathf.Exp(-12f * Time.deltaTime));
                bool airborne = !rider.Grounded && !rider.Carried && !rider.Crashed && !rider.WingOpen && !rider.Wingsuit;
                airFor = airborne ? airFor + Time.deltaTime : 0f;
                if (Time.timeScale > 0.01f && !GameMenu.IsOpen && !MapView.IsOpen)
                    RunTelemetry.Sample(rider, Time.deltaTime);
            }

            if (GameMenu.IsOpen || GameMenu.PhotoModeActive || MapView.IsOpen || !rider || !rider.Body)
            {
                hudFade = 0f;
                helpFade = 0f;
                if (root != null) root.style.display = DisplayStyle.None;
                return;
            }

            if (root != null && root.style.display == DisplayStyle.None)
                root.style.display = DisplayStyle.Flex;

            PadNav.ReadDevice();
            bool villageMenu = village && village.Open != InteractionSystem.Screen_.None;
            var mode = GameSettings.Hud;
            hudFade = StepFade(hudFade, 1f, FadeSpeed, udt);
            fullFade = StepFade(fullFade, mode == GameSettings.HudMode.Full || villageMenu ? 1f : 0f, FadeSpeed, udt);
            speedFade = StepFade(speedFade, !villageMenu && mode != GameSettings.HudMode.Off ? 1f : 0f, FadeSpeed, udt);
            helpFade = StepFade(helpFade, help ? 1f : 0f, 15f, udt);
            crashFade = StepFade(crashFade, rider.Crashed ? 1f : 0f, 14f, udt);

            if (ShouldCloseHelp(help, MapView.IsOpen, InteractionSystem.MenuOpen))
            {
                SetHelp(false);
            }
            else
            {
                HandleHelpInput();
            }

            // Route new village messages into the shared toast stack.
            if (village && village.MessageAt > lastVillageMsgAt && !string.IsNullOrEmpty(village.Message))
            {
                lastVillageMsgAt = village.MessageAt;
                UiToast.Show(village.Message, ToastKind.Info, MessageSeconds);
            }

            // Contextual idle detection: gently dim corner cards while standing still.
            bool busyAction = !rider.Grounded || rider.SpeedKmh > 1.2f || rider.Carried || rider.Crashed || rider.Braking
                              || villageMenu || help || RadialWheel.IsOpen || RaceCourses.Live
                              || (lifts && lifts.Prompt.Length > 0) || (village && village.Prompt.Length > 0);
            idleFor = busyAction ? 0f : idleFor + udt;
            float targetCtx = ContextualOpacity(GameSettings.AutoFadeHud, idleFor, busyAction);
            contextFade = StepFade(contextFade, targetCtx, 4f, udt);

            UpdateHudVisuals(villageMenu, udt);
        }

        void HandleHelpInput()
        {
            var pad = Gamepad.current;
            if (help && pad != null && (pad.startButton.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame || pad.buttonSouth.wasPressedThisFrame))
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
            else if (!MapView.IsOpen && !InteractionSystem.MenuOpen && !RadialWheel.IsOpen && keys.hKey.wasPressedThisFrame)
            {
                SetHelp(true);
            }
        }

        // ---------- Visual Tree Construction ----------

        void BuildUi()
        {
            doc = UiToolkitHost.CreateDocument(transform, "Prototype HUD UI", 100f);
            root = doc.rootVisualElement;
            root.AddToClassList("root-layer");
            root.pickingMode = PickingMode.Ignore;
            lastLang = GameSettings.Lang;

            hudLayer = new VisualElement { name = "hud-layer", pickingMode = PickingMode.Ignore };
            hudLayer.style.position = Position.Absolute;
            hudLayer.style.left = 0;
            hudLayer.style.top = 0;
            hudLayer.style.right = 0;
            hudLayer.style.bottom = 0;
            root.Add(hudLayer);

            BuildScrims();
            BuildTopLeft();
            BuildNews();
            BuildTopRight();
            BuildBottomLeft();
            BuildBottomRight();
            BuildBottomCenter();
            BuildHelpOverlay();
            RefreshStaticLabels();
        }

        /// <summary>Soft shade in the corners, so bare numbers read over snow without boxes round them.</summary>
        void BuildScrims()
        {
            if (!scrimTexture)
            {
                const int size = 64;
                scrimTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "HUD corner shade", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                        float near = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1.25f * (1f - Mathf.Sqrt(u * u + v * v))));
                        pixels[y * size + x] = new Color32(8, 14, 26, (byte)(near * 170f));
                    }
                scrimTexture.SetPixels32(pixels);
                scrimTexture.Apply(false, true);
            }
            for (int i = 0; i < scrims.Length; i++)
            {
                // Centred on its corner: only a quarter of the round shade is on screen.
                var shade = scrims[i] = new VisualElement { pickingMode = PickingMode.Ignore };
                shade.style.position = Position.Absolute;
                shade.style.width = 1240;
                shade.style.height = 760;
                if (i % 2 == 0) shade.style.left = -620; else shade.style.right = -620;
                if (i < 2) shade.style.top = -380; else shade.style.bottom = -380;
                shade.style.backgroundImage = new StyleBackground(scrimTexture);
                hudLayer.Add(shade);
            }
        }

        void Shade(int corner, float alpha)
        {
            scrims[corner].style.display = alpha > 0.01f ? DisplayStyle.Flex : DisplayStyle.None;
            scrims[corner].style.opacity = alpha;
        }

        void BuildTopLeft()
        {
            // Score & combo card (matching 06_oyun_hud.png).
            scoreCard = new VisualElement { pickingMode = PickingMode.Ignore };
            scoreCard.AddToClassList("hud-bare");
            scoreCard.style.width = 260;

            // One column down the left: the score, a race while it runs, then the news. Each pushes the next
            // down, so nothing can lie over anything else, and the middle of the view stays clear.
            leftColumn = new VisualElement { pickingMode = PickingMode.Ignore };
            leftColumn.style.position = Position.Absolute;
            leftColumn.style.left = 40;
            leftColumn.style.top = 34;
            leftColumn.style.maxWidth = 460;
            leftColumn.style.alignItems = Align.FlexStart;
            hudLayer.Add(leftColumn);
            leftColumn.Add(scoreCard);
            newsFeed = new VisualElement { pickingMode = PickingMode.Ignore };
            newsFeed.style.alignItems = Align.FlexStart;
            newsFeed.style.marginTop = 8;

            var topLine = new VisualElement { pickingMode = PickingMode.Ignore };
            topLine.style.flexDirection = FlexDirection.Row;
            topLine.style.justifyContent = Justify.SpaceBetween;
            topLine.style.alignItems = Align.Center;
            scoreCard.Add(topLine);

            scoreTitleLbl = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("PUAN", "SCORE")));
            scoreTitleLbl.AddToClassList("hud-label");
            topLine.Add(scoreTitleLbl);

            // Compact snow coins readout on the top-right of the score card.
            var coinRow = new VisualElement { pickingMode = PickingMode.Ignore };
            coinRow.style.flexDirection = FlexDirection.Row;
            coinRow.style.alignItems = Align.Center;
            topLine.Add(coinRow);

            var cDot = new VisualElement { pickingMode = PickingMode.Ignore };
            cDot.style.width = 7;
            cDot.style.height = 7;
            UiToolkitHost.SetRadius(cDot, 4);
            cDot.style.backgroundColor = AlpinePalette.Orange;
            cDot.style.marginRight = 6;
            coinRow.Add(cDot);

            coinsValLbl = UiToolkitHost.UseBodyBold(new Label("0"));
            coinsValLbl.style.fontSize = 15;
            coinsValLbl.style.color = AlpinePalette.Snow;
            coinRow.Add(coinsValLbl);

            var numRow = new VisualElement { pickingMode = PickingMode.Ignore };
            numRow.style.flexDirection = FlexDirection.Row;
            numRow.style.alignItems = Align.FlexEnd;
            numRow.style.marginTop = 2;
            scoreRow = numRow;
            scoreCard.Add(numRow);

            scoreValLbl = UiToolkitHost.UseDisplayFont(new Label("0"), extraBold: true);
            scoreValLbl.AddToClassList("hud-big-num");
            scoreValLbl.style.fontSize = 34;
            numRow.Add(scoreValLbl);

            comboMulLbl = UiToolkitHost.UseDisplayFont(new Label(""), extraBold: true);
            comboMulLbl.style.fontSize = 22;
            comboMulLbl.style.color = AlpinePalette.Orange;
            comboMulLbl.style.marginLeft = 14;
            comboMulLbl.style.marginBottom = 4;
            numRow.Add(comboMulLbl);

            // The level, and how far it is to the next.
            levelLbl = UiToolkitHost.UseDisplayFont(new Label(""));
            levelLbl.AddToClassList("hud-label");
            levelLbl.style.marginTop = 2;
            scoreCard.Add(levelLbl);
            var levelBar = new VisualElement { pickingMode = PickingMode.Ignore };
            levelBar.style.height = 4;
            levelBar.style.marginTop = 4;
            levelBar.style.overflow = Overflow.Hidden;
            levelBar.style.backgroundColor = new Color(1f, 1f, 1f, 0.16f);
            UiToolkitHost.SetRadius(levelBar, 2);
            scoreCard.Add(levelBar);
            levelFill = new VisualElement { pickingMode = PickingMode.Ignore };
            levelFill.style.height = Length.Percent(100);
            levelFill.style.backgroundColor = AlpinePalette.Ice;
            levelBar.Add(levelFill);

            // Combo progress bar.
            var barBg = new VisualElement { pickingMode = PickingMode.Ignore };
            comboBarBg = barBg;
            barBg.style.height = 3;
            UiToolkitHost.SetRadius(barBg, 2);
            barBg.style.backgroundColor = new Color(1f, 1f, 1f, 0.16f);
            barBg.style.marginTop = 6;
            barBg.style.overflow = Overflow.Hidden;
            scoreCard.Add(barBg);

            comboBarFill = new VisualElement { pickingMode = PickingMode.Ignore };
            comboBarFill.style.height = Length.Percent(100);
            comboBarFill.style.width = Length.Percent(0);
            comboBarFill.style.backgroundColor = AlpinePalette.Orange;
            barBg.Add(comboBarFill);

            pointsGain = new Gain(newsFeed, AlpinePalette.Success);
            coinsGain = new Gain(newsFeed, AlpinePalette.Orange);

            // Race standings card tucked cleanly under top-left score card.
            raceCard = new VisualElement { pickingMode = PickingMode.Ignore };
            raceCard.AddToClassList("hud-card");
            raceCard.style.marginTop = 14;
            raceCard.style.minWidth = 280;
            raceCard.style.borderLeftWidth = 4;
            raceCard.style.borderLeftColor = AlpinePalette.RedPiste;
            raceCard.style.display = DisplayStyle.None;
            leftColumn.Add(raceCard);
            leftColumn.Add(newsFeed);

            raceTitleLbl = UiToolkitHost.UseDisplayFont(new Label(""));
            raceTitleLbl.style.fontSize = 18;
            raceTitleLbl.style.color = AlpinePalette.Ice;
            raceCard.Add(raceTitleLbl);

            raceLineLbl = UiToolkitHost.UseDisplayFont(new Label(""));
            raceLineLbl.style.fontSize = 26;
            raceLineLbl.style.color = AlpinePalette.Snow;
            raceCard.Add(raceLineLbl);

            raceRowsHost = new VisualElement { pickingMode = PickingMode.Ignore };
            raceRowsHost.style.marginTop = 6;
            raceCard.Add(raceRowsHost);

            for (int i = 0; i < 8; i++)
            {
                var r = new VisualElement { pickingMode = PickingMode.Ignore };
                r.style.flexDirection = FlexDirection.Row;
                r.style.alignItems = Align.Center;
                r.style.height = 24;
                r.style.paddingLeft = 6;
                r.style.paddingRight = 6;
                UiToolkitHost.SetRadius(r, 4);
                r.style.display = DisplayStyle.None;

                var rk = UiToolkitHost.UseBodyBold(new Label(""));
                rk.style.width = 28;
                rk.style.fontSize = 15;
                r.Add(rk);

                var dt = new VisualElement { pickingMode = PickingMode.Ignore };
                dt.style.width = 8;
                dt.style.height = 8;
                UiToolkitHost.SetRadius(dt, 4);
                dt.style.marginRight = 8;
                r.Add(dt);

                var nm = new Label("");
                nm.style.flexGrow = 1;
                nm.style.fontSize = 15;
                r.Add(nm);

                var tm = UiToolkitHost.UseBodyBold(new Label(""));
                tm.style.fontSize = 15;
                tm.style.unityTextAlign = TextAnchor.MiddleRight;
                r.Add(tm);

                raceRowsHost.Add(r);
                raceRowPool.Add((r, rk, dt, nm, tm));
            }
        }

        void BuildNews()
        {
            // Piste pill badge (matching 06_oyun_hud.png).
            pistePill = new VisualElement { pickingMode = PickingMode.Ignore };
            pistePill.style.flexDirection = FlexDirection.Row;
            pistePill.style.alignItems = Align.Center;
            pistePill.style.marginTop = 4;
            // It sits with the map and the weather, top right (BuildTopRight).

            pisteShape = new PisteShapeElement();
            pisteShape.style.width = 16;
            pisteShape.style.height = 16;
            pisteShape.style.marginRight = 10;
            pistePill.Add(pisteShape);

            pistePillLbl = UiToolkitHost.UseBodyBold(new Label(""));
            pistePillLbl.AddToClassList("piste-pill__text");
            pistePill.Add(pistePillLbl);

            // Trick / Boundary / Crash announcement banner (upper band, never obscures center landing view).
            trickBanner = new VisualElement { pickingMode = PickingMode.Ignore };
            trickBanner.AddToClassList("trick-banner");
            trickBanner.style.display = DisplayStyle.None;
            newsFeed.Add(trickBanner);

            bannerTitleLbl = UiToolkitHost.UseDisplayFont(new Label(""), extraBold: true);
            bannerTitleLbl.AddToClassList("trick-banner__title");
            trickBanner.Add(bannerTitleLbl);

            bannerSubLbl = new Label("");
            bannerSubLbl.AddToClassList("trick-banner__sub");
            trickBanner.Add(bannerSubLbl);

            bannerPtsLbl = UiToolkitHost.UseDisplayFont(new Label(""), extraBold: true);
            bannerPtsLbl.AddToClassList("trick-banner__pts");
            trickBanner.Add(bannerPtsLbl);

            // Toast notification stack (pre-allocated pool of 4 pills).
            toastStack = new VisualElement { pickingMode = PickingMode.Ignore };
            toastStack.style.alignItems = Align.FlexStart;
            newsFeed.Add(toastStack);

            for (int i = 0; i < UiToast.Capacity; i++)
            {
                var pill = new VisualElement { pickingMode = PickingMode.Ignore };
                pill.AddToClassList("toast-pill");
                pill.style.display = DisplayStyle.None;

                var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                dot.AddToClassList("toast-dot");
                pill.Add(dot);

                var lbl = new Label("");
                lbl.AddToClassList("toast-text");
                lbl.style.whiteSpace = WhiteSpace.Normal;
                lbl.style.flexShrink = 1;
                pill.Add(lbl);

                toastStack.Add(pill);
                toastPool.Add((pill, dot, lbl));
            }
        }

        /// <summary>Bottom edge of the top-right map/weather card in panel pixels (0 until laid out).</summary>
        public static float CondCardBottom;

        void BuildTopRight()
        {
            condCard = new VisualElement { pickingMode = PickingMode.Ignore };
            condCard.AddToClassList("hud-bare");
            condCard.style.position = Position.Absolute;
            condCard.style.right = 40;
            condCard.style.top = 34;
            condCard.style.alignItems = Align.FlexEnd;
            hudLayer.Add(condCard);
            // Other top-right cards (the daily goal) stack under this one, whatever its height.
            condCard.RegisterCallback<GeometryChangedEvent>(_ => CondCardBottom = condCard.worldBound.yMax);

            condMetaLbl = UiToolkitHost.UseDisplayFont(new Label(""));
            condMetaLbl.style.fontSize = 20;
            condMetaLbl.style.color = AlpinePalette.Snow;
            condCard.Add(condMetaLbl);

            condSkyLbl = new Label("");
            condSkyLbl.style.fontSize = 14;
            condSkyLbl.style.color = AlpinePalette.Snow;
            condSkyLbl.style.marginTop = 2;
            condCard.Add(condSkyLbl);
            condCard.Add(pistePill);
        }

        void BuildBottomLeft()
        {
            // Altitude + snow/wind conditions card (matching 06_oyun_hud.png).
            altCard = new VisualElement { pickingMode = PickingMode.Ignore };
            altCard.AddToClassList("hud-bare");
            altCard.style.position = Position.Absolute;
            altCard.style.left = 40;
            altCard.style.bottom = 76;
            altCard.style.width = 400;
            altCard.style.flexDirection = FlexDirection.Row;
            altCard.style.justifyContent = Justify.SpaceBetween;
            hudLayer.Add(altCard);

            var leftCol = new VisualElement { pickingMode = PickingMode.Ignore };
            leftCol.style.flexGrow = 1;
            altCard.Add(leftCol);

            altTitleLbl = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("RAKIM", "ALTITUDE")));
            altTitleLbl.AddToClassList("hud-label");
            leftCol.Add(altTitleLbl);

            altValLbl = UiToolkitHost.UseDisplayFont(new Label("0 m"), extraBold: true);
            altValLbl.style.fontSize = 44;
            altValLbl.style.color = AlpinePalette.Snow;
            altValLbl.style.marginTop = 2;
            altValLbl.style.marginBottom = 8;
            leftCol.Add(altValLbl);

            windValLbl = AddTelemetryLine(leftCol, GameSettings.T("Rüzgâr", "Wind"), "0 km/sa");
            weatherValLbl = AddTelemetryLine(leftCol, GameSettings.T("Hava", "Sky"), "-");
            weatherValLbl.parent.style.display = DisplayStyle.None;   // the top right corner says it already

            // Vertical altitude bar on right side of altitude card.
            var barCol = new VisualElement { pickingMode = PickingMode.Ignore };
            barCol.style.width = 48;
            barCol.style.alignItems = Align.Center;
            barCol.style.justifyContent = Justify.SpaceBetween;
            barCol.style.marginLeft = 8;
            barCol.style.display = DisplayStyle.None;   // the number says it; the map shows the mountain
            altCard.Add(barCol);

            altMaxLbl = new Label("2.600");
            altMaxLbl.style.fontSize = 12;
            altMaxLbl.style.color = AlpinePalette.Slate;
            barCol.Add(altMaxLbl);

            altBar = new AltitudeBarElement();
            altBar.style.width = 20;
            altBar.style.flexGrow = 1;
            altBar.style.marginTop = 4;
            altBar.style.marginBottom = 4;
            barCol.Add(altBar);

            altMinLbl = new Label("990");
            altMinLbl.style.fontSize = 12;
            altMinLbl.style.color = AlpinePalette.Slate;
            barCol.Add(altMinLbl);

            // Compact bottom-left device-aware keycap hints strip.
            quickHintsRow = new VisualElement { pickingMode = PickingMode.Ignore };
            quickHintsRow.style.position = Position.Absolute;
            quickHintsRow.style.left = 40;
            quickHintsRow.style.bottom = 30;
            quickHintsRow.style.flexDirection = FlexDirection.Row;
            quickHintsRow.style.alignItems = Align.Center;
            hudLayer.Add(quickHintsRow);

            lastPadHintsState = !PadNav.UsingPad; // force first build
            RebuildQuickHints();
        }

        Label AddTelemetryLine(VisualElement parent, string key, string initial)
        {
            var r = new VisualElement { pickingMode = PickingMode.Ignore };
            r.style.flexDirection = FlexDirection.Row;
            r.style.marginTop = 2;
            parent.Add(r);

            var k = new Label(key);
            k.style.width = 58;
            k.style.fontSize = 14;
            k.style.color = new Color(1f, 1f, 1f, 0.8f);
            r.Add(k);

            var v = new Label(initial);
            v.style.fontSize = 14;
            v.style.color = AlpinePalette.Snow;
            r.Add(v);
            return v;
        }

        void BuildBottomRight()
        {
            speedWrap = new VisualElement { pickingMode = PickingMode.Ignore };
            speedWrap.style.position = Position.Absolute;
            speedWrap.style.right = 40;
            speedWrap.style.bottom = 34;
            speedWrap.style.alignItems = Align.FlexEnd;
            hudLayer.Add(speedWrap);

            // Live action / air-trick chip hovering just above the speedometer.
            actionChip = new VisualElement { pickingMode = PickingMode.Ignore };
            actionChip.AddToClassList("piste-pill");
            actionChip.style.marginBottom = 10;
            actionChip.style.opacity = 0f;
            speedWrap.Add(actionChip);

            actionStripe = new VisualElement { pickingMode = PickingMode.Ignore };
            actionStripe.style.width = 4;
            actionStripe.style.height = 16;
            UiToolkitHost.SetRadius(actionStripe, 2);
            actionStripe.style.backgroundColor = AlpinePalette.Orange;
            actionStripe.style.marginRight = 8;
            actionChip.Add(actionStripe);

            actionLbl = UiToolkitHost.UseDisplayFont(new Label(""));
            actionLbl.style.fontSize = 18;
            actionLbl.style.color = AlpinePalette.Snow;
            actionLbl.style.letterSpacing = 1;
            actionChip.Add(actionLbl);

            // Speedometer card with 270° radial arc (exact match to 06_oyun_hud.png).
            speedCard = new VisualElement { pickingMode = PickingMode.Ignore };
            speedCard.AddToClassList("hud-bare");
            speedCard.style.width = 236;
            speedCard.style.height = 186;
            speedCard.style.paddingTop = 12;
            speedCard.style.paddingBottom = 10;
            speedCard.style.paddingLeft = 16;
            speedCard.style.paddingRight = 16;
            speedWrap.Add(speedCard);

            var topRow = new VisualElement { pickingMode = PickingMode.Ignore };
            topRow.style.flexDirection = FlexDirection.Row;
            topRow.style.justifyContent = Justify.SpaceBetween;
            speedCard.Add(topRow);

            speedTitleLbl = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("HIZ", "SPEED")));
            speedTitleLbl.AddToClassList("hud-label");
            speedTitleLbl.style.display = DisplayStyle.None;   // "km/h" under the number is title enough
            topRow.Add(speedTitleLbl);

            speedPeakLbl = new Label(GameSettings.T("Maks 0", "Max 0"));
            speedPeakLbl.style.fontSize = 14;
            speedPeakLbl.style.color = AlpinePalette.Snow;
            topRow.Add(speedPeakLbl);

            var dialWrap = new VisualElement { pickingMode = PickingMode.Ignore };
            dialWrap.style.flexGrow = 1;
            dialWrap.style.alignItems = Align.Center;
            dialWrap.style.justifyContent = Justify.Center;
            speedCard.Add(dialWrap);

            speedArc = new SpeedArcElement();
            speedArc.style.position = Position.Absolute;
            speedArc.style.left = 18;
            speedArc.style.right = 18;
            speedArc.style.top = -4;
            speedArc.style.bottom = -6;
            dialWrap.Add(speedArc);

            speedValLbl = UiToolkitHost.UseDisplayFont(new Label("0"), extraBold: true);
            speedValLbl.style.fontSize = 56;
            speedValLbl.style.color = AlpinePalette.Snow;
            speedValLbl.style.marginTop = 10;
            dialWrap.Add(speedValLbl);

            speedUnitLbl = new Label("km/sa");
            speedUnitLbl.style.fontSize = 15;
            speedUnitLbl.style.color = AlpinePalette.Snow;
            speedUnitLbl.style.marginTop = -8;
            dialWrap.Add(speedUnitLbl);
        }

        void BuildBottomCenter()
        {
            var stack = new VisualElement { pickingMode = PickingMode.Ignore };
            stack.style.position = Position.Absolute;
            stack.style.left = 0;
            stack.style.right = 0;
            stack.style.bottom = 32;
            stack.style.alignItems = Align.Center;
            hudLayer.Add(stack);

            // Accessibility audio caption pill.
            subtitlePill = new VisualElement { pickingMode = PickingMode.Ignore };
            subtitlePill.AddToClassList("subtitle-bar");
            subtitlePill.style.marginBottom = 10;
            subtitlePill.style.display = DisplayStyle.None;
            stack.Add(subtitlePill);

            subtitleLbl = new Label("");
            subtitleLbl.AddToClassList("subtitle-text");
            subtitlePill.Add(subtitleLbl);

            // Contextual interaction prompt card.
            promptCard = new VisualElement { pickingMode = PickingMode.Ignore };
            promptCard.AddToClassList("hud-card");
            promptCard.style.paddingTop = 10;
            promptCard.style.paddingBottom = 10;
            promptCard.style.paddingLeft = 22;
            promptCard.style.paddingRight = 22;
            promptCard.style.alignItems = Align.Center;
            promptCard.style.display = DisplayStyle.None;
            stack.Add(promptCard);

            promptBarBg = new VisualElement { pickingMode = PickingMode.Ignore };
            promptBarBg.style.width = 360;
            promptBarBg.style.height = 5;
            UiToolkitHost.SetRadius(promptBarBg, 3);
            promptBarBg.style.backgroundColor = new Color(1f, 1f, 1f, 0.16f);
            promptBarBg.style.marginBottom = 8;
            promptBarBg.style.display = DisplayStyle.None;
            promptCard.Add(promptBarBg);

            promptBarFill = new VisualElement { pickingMode = PickingMode.Ignore };
            promptBarFill.style.height = Length.Percent(100);
            promptBarFill.style.backgroundColor = AlpinePalette.Orange;
            promptBarBg.Add(promptBarFill);

            promptRowsHost = new VisualElement { pickingMode = PickingMode.Ignore };
            promptRowsHost.style.flexDirection = FlexDirection.Row;
            promptRowsHost.style.flexWrap = Wrap.Wrap;
            promptRowsHost.style.justifyContent = Justify.Center;
            promptRowsHost.style.alignItems = Align.Center;
            promptCard.Add(promptRowsHost);
        }

        void BuildHelpOverlay()
        {
            helpOverlay = new VisualElement { name = "help-overlay", pickingMode = PickingMode.Position };
            helpOverlay.AddToClassList("root-layer");
            helpOverlay.style.display = DisplayStyle.None;
            root.Add(helpOverlay);
            BuildHelpPage();
        }

        void BuildHelpPage()
        {
            helpOverlay.Clear();
            helpColumnsHost = UiToolkitHost.MakePage(helpOverlay, GameSettings.T("KONTROLLER", "CONTROLS"), ControlHints.HelpNote, out var buttons, out var hints);
            helpCard = helpColumnsHost.parent;
            helpColumnsHost.style.flexDirection = FlexDirection.Row;
            helpColumnsHost.style.alignItems = Align.FlexStart;
            buttons.Add(UiToolkitHost.MakeButton(GameSettings.T("Kapat", "Close"), () => SetHelp(false), primary: true));
            hints.Add(UiToolkitHost.MakeHintItem("H / Esc", GameSettings.T("Kapat", "Close")));
            lastHelpPadState = !(Gamepad.current != null);
            RebuildHelpColumns();
        }

        void RebuildHelpColumns()
        {
            bool pad = Gamepad.current != null;
            if (pad == lastHelpPadState) return;
            lastHelpPadState = pad;
            helpColumnsHost.Clear();

            int colCount = pad ? 4 : 3;
            var cols = new VisualElement[colCount];
            for (int c = 0; c < colCount; c++)
            {
                cols[c] = UiToolkitHost.MakeCard(helpColumnsHost, null);
                cols[c].style.flexGrow = 1;
                cols[c].style.flexBasis = 0;
                if (c < colCount - 1) cols[c].style.marginRight = 18;
            }

            void AddGroups((int column, string title, (string, string)[] keys)[] groups)
            {
                foreach (var (colIdx, title, keys) in groups)
                {
                    if (colIdx < 0 || colIdx >= colCount) continue;
                    var heading = UiToolkitHost.MakeHeading(title);
                    heading.style.marginTop = cols[colIdx].childCount > 0 ? 14 : 0;
                    heading.style.marginBottom = 6;
                    cols[colIdx].Add(heading);
                    foreach (var (k, act) in keys)
                    {
                        var row = new VisualElement();
                        row.AddToClassList("key-row");
                        var keyHost = new VisualElement();
                        keyHost.AddToClassList("key-row__keys");
                        keyHost.Add(UiToolkitHost.MakeKeycap(k));
                        row.Add(keyHost);
                        var words = new Label(act);
                        words.AddToClassList("key-row__text");
                        row.Add(words);
                        cols[colIdx].Add(row);
                    }
                }
            }

            AddGroups(ControlHints.Help);
            if (pad) AddGroups(ControlHints.PadHelp);
        }

        void RefreshStaticLabels()
        {
            if (scoreTitleLbl != null) scoreTitleLbl.text = GameSettings.T("PUAN", "SCORE");
            foreach (var (value, key) in new[] { (windValLbl, GameSettings.T("Rüzgâr", "Wind")), (weatherValLbl, GameSettings.T("Hava", "Sky")) })
                if (value != null) value.parent.Q<Label>().text = key;
            if (altTitleLbl != null) altTitleLbl.text = GameSettings.T("RAKIM", "ALTITUDE");
            if (speedTitleLbl != null) speedTitleLbl.text = GameSettings.T("HIZ", "SPEED");
            if (speedUnitLbl != null) speedUnitLbl.text = GameSettings.SpeedUnit.ToLowerInvariant();
            lastPadHintsState = !PadNav.UsingPad;       // rebuild the corner hints in the new language
            if (helpColumnsHost != null) { BuildHelpPage(); lastHelpPadState = !lastHelpPadState; RebuildHelpColumns(); }
        }

        void RebuildQuickHints()
        {
            if (lastPadHintsState == PadNav.UsingPad) return;
            lastPadHintsState = PadNav.UsingPad;
            quickHintsRow.Clear();
            var hints = PadNav.UsingPad ? ControlHints.PadHudHints : ControlHints.HudHints;
            for (int i = 0; i < hints.Length; i++)
                quickHintsRow.Add(UiToolkitHost.MakeHintItem(hints[i].key, hints[i].label));
        }

        // ---------- Per-frame HUD Update (Zero Allocations) ----------

        void UpdateHudVisuals(bool villageMenu, float udt)
        {
            // An open wheel or page has the screen to itself: its own key hints stand where the corner ones are.
            wheelFade = StepFade(wheelFade, RadialWheel.IsOpen || MetaHubUi.IsOpen || help ? 1f : 0f, 18f, udt);
            float cornerAlpha = hudFade * (1f - wheelFade) * fullFade * contextFade;
            bool showCorners = cornerAlpha > 0.01f;

            scoreCard.style.display = showCorners ? DisplayStyle.Flex : DisplayStyle.None;
            condCard.style.display = showCorners ? DisplayStyle.Flex : DisplayStyle.None;
            altCard.style.display = (!villageMenu && showCorners) ? DisplayStyle.Flex : DisplayStyle.None;

            if (showCorners)
            {
                scoreCard.style.opacity = cornerAlpha;
                condCard.style.opacity = cornerAlpha;
                altCard.style.opacity = cornerAlpha;
                UpdateScoreAndCoins();
                UpdatePlaceAndAltitude();
                UpdateConditions();
            }

            Shade(0, cornerAlpha);
            Shade(1, cornerAlpha);
            Shade(2, villageMenu ? 0f : cornerAlpha);
            Shade(3, hudFade * speedFade * (help ? 0f : contextFade));

            UpdateBanners(villageMenu);
            UpdateRaceCard();
            UpdateToasts();

            // Speedometer & live action chip.
            float spdAlpha = hudFade * (1f - wheelFade) * speedFade * (help ? 0f : contextFade);
            if (spdAlpha > 0.01f)
            {
                speedWrap.style.display = DisplayStyle.Flex;
                speedWrap.style.opacity = spdAlpha;
                UpdateSpeed(udt);
            }
            else
            {
                speedWrap.style.display = DisplayStyle.None;
            }

            // Contextual interaction prompt & quick hints.
            if (!villageMenu && !help)
            {
                UpdatePrompt(udt);
                UpdateSubtitles();
                RebuildQuickHints();
                float hintsAlpha = hudFade * (1f - wheelFade) * fullFade * contextFade * (1f - promptFade * 0.75f);
                quickHintsRow.style.display = hintsAlpha > 0.02f ? DisplayStyle.Flex : DisplayStyle.None;
                quickHintsRow.style.opacity = hintsAlpha * 0.90f;
            }
            else
            {
                promptCard.style.display = DisplayStyle.None;
                quickHintsRow.style.display = DisplayStyle.None;
                subtitlePill.style.display = DisplayStyle.None;
            }

            // H Controls overlay.
            if (helpFade > 0.01f)
            {
                RebuildHelpColumns();
                helpOverlay.style.display = DisplayStyle.Flex;
                helpOverlay.style.opacity = helpFade;
                helpOverlay.pickingMode = help ? PickingMode.Position : PickingMode.Ignore;
                if (!GameSettings.ReduceMotion)
                    helpCard.style.translate = new Translate(0f, (1f - helpFade) * 14f);
            }
            else
            {
                helpOverlay.style.display = DisplayStyle.None;
            }
        }

        void UpdateScoreAndCoins()
        {
            if (scoreText.Stale(rider.Score))
            {
                scoreText.Text = rider.Score.ToString("N0", Turkish);
                scoreValLbl.text = scoreText.Text;
            }
            int levelKey = RiderLevel.Points * 2 + (GameSettings.Lang == GameSettings.Language.English ? 1 : 0);      // the word changes with the language
            if (levelShown != levelKey)
            {
                levelShown = levelKey;
                levelLbl.text = GameSettings.T("SEVİYE ", "LEVEL ") + RiderLevel.Level;
                levelFill.style.width = Length.Percent(RiderLevel.Progress * 100f);
            }
            int money = Wallet.Coins;
            if (coinsText.Stale(money))
            {
                coinsText.Text = money.ToString("N0", Turkish);
                coinsValLbl.text = coinsText.Text;
            }

            int combo = RunTelemetry.ComboCount;
            if (comboText.Stale(combo))
            {
                comboText.Text = combo > 1 ? "x" + RiderMotor.ChainFactor(combo).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : "";
                comboMulLbl.text = comboText.Text;
            }
            // Nothing earned yet: nothing to show but the coins.
            bool earned = rider.Score > 0 || combo > 1;
            scoreRow.style.display = scoreTitleLbl.style.display = earned ? DisplayStyle.Flex : DisplayStyle.None;
            comboBarBg.style.display = combo > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            float pct = combo > 0 ? Mathf.Clamp01(RunTelemetry.ComboTimer / RunTelemetry.ComboWindowSeconds) * 100f : 0f;
            comboBarFill.style.width = Length.Percent(pct);
            UpdateGains(money);
        }

        Gain pointsGain, coinsGain;
        int coinsBefore = -1, levelShown = -1;
        float trickShownAt = -1f, wheelFade;

        /// <summary>One thing just earned, as a small line under the score: "+250 Backflip", "+25 coins". Points and coins look the same.</summary>
        sealed class Gain
        {
            public const float Life = 2.2f;
            readonly VisualElement row;
            readonly Label number, what;
            int amount;
            float at = -100f;

            public Gain(VisualElement under, Color colour)
            {
                row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.marginTop = 4;
                row.style.display = DisplayStyle.None;
                number = UiToolkitHost.UseDisplayFont(new Label(""), extraBold: true);
                number.style.fontSize = 24;
                number.style.color = colour;
                number.style.marginRight = 10;
                row.Add(number);
                what = new Label("");
                what.style.fontSize = 16;
                what.style.color = AlpinePalette.Snow;
                row.Add(what);
                under.Add(row);
            }

            /// <summary>Shows a gain; one still on screen with the same words grows instead of starting over.</summary>
            public void Show(int more, string words, float now, bool add)
            {
                bool on = now - at < Life - 0.35f;
                amount = add && on ? amount + more : more;
                at = on ? now - 0.18f : now;
                number.text = "+" + UiKit.FormatNumber(amount);
                what.text = words;
            }

            public void Step(float now)
            {
                float alpha = Fade(now - at, Life);
                row.style.display = alpha > 0.01f ? DisplayStyle.Flex : DisplayStyle.None;
                row.style.opacity = alpha;
            }
        }

        void UpdateGains(int money)
        {
            float now = Time.time;
            bool say = GameSettings.Notices != GameSettings.NoticeMode.Off;
            if (say && GameSettings.Notices == GameSettings.NoticeMode.Compact && rider.LastTrickAt > trickShownAt
                && now - rider.LastTrickAt < 1f && !string.IsNullOrEmpty(rider.LastTrick.Name))
                pointsGain.Show(rider.LastTrick.Points, rider.LastTrick.Name, now, add: false);
            trickShownAt = rider.LastTrickAt;
            if (coinsBefore >= 0 && money > coinsBefore && say)
                coinsGain.Show(money - coinsBefore, GameSettings.T("kar parası", "snow coins"), now, add: true);
            coinsBefore = money;
            pointsGain.Step(now);
            coinsGain.Step(now);
        }

        void UpdatePlaceAndAltitude()
        {
            var position = rider.transform.position;
            int piste = MountainShape.PisteAt(position.x, position.z, out float onPiste);
            var map = MountainShape.Map;
            var town = map.SiteNear(new Vector2(position.x, position.z));
            bool inTown = (new Vector2(position.x, position.z) - town.At).magnitude < town.Radius + 10f;
            bool start = map.Id == MapId.Zirve && new Vector2(position.x, position.z).magnitude < 40f;
            string summit = null;
            foreach (var other in map.Summits)
                if ((new Vector2(position.x, position.z) - other.at).magnitude < 40f) summit = other.name;
            bool onRun = !inTown && !start && summit == null && piste >= 0 && onPiste > 0.5f;

            string place;
            Grade grade = Grade.Blue;
            if (inTown) place = SignTranslations.Localize(town.Name);
            else if (start) place = GameSettings.T("Zirve", "Summit");
            else if (summit != null) place = summit;
            else if (onRun)
            {
                string raw = MountainShape.Pistes[piste].Name;
                if (placeName.Stale(raw)) placeName.Text = SignTranslations.Localize(raw).Replace('–', '-');
                place = placeName.Text;
                grade = MountainShape.Pistes[piste].Grade;
            }
            else place = GameSettings.T("Pist dışı", "Off-piste");

            pisteShape.SetState(grade, onRun, GameSettings.ColorBlind);
            var pillKey = (place, grade, onRun);
            if (pistePillCache.Stale(pillKey))
            {
                pistePillCache.Text = onRun ? $"{place}  ·  {AlpinePalette.GradeLabel(grade)}" : place;
                pistePillLbl.text = pistePillCache.Text;
            }

            int alt = Mathf.RoundToInt(map.Altitude(position.y));
            if (altitudeText.Stale(alt))
            {
                altitudeText.Text = UiKit.FormatNumber(alt) + " m";
                altValLbl.text = altitudeText.Text;
            }

            // Map elevation bounds for the vertical altitude progress bar.
            var (minAlt, maxAlt) = MountainShape.AltitudeRange;
            altBar.SetProgress(Mathf.InverseLerp(minAlt, maxAlt, alt));
            if (altMaxText.Stale(Mathf.RoundToInt(maxAlt)))
                altMaxLbl.text = altMaxText.Text = UiKit.FormatNumber(Mathf.RoundToInt(maxAlt));
            if (altMinText.Stale(Mathf.RoundToInt(minAlt)))
                altMinLbl.text = altMinText.Text = UiKit.FormatNumber(Mathf.RoundToInt(minAlt));

            int windKmh = Mathf.RoundToInt(rider.Wind.magnitude * 3.6f);
            if (windText.Stale(windKmh))
            {
                windText.Text = $"{windKmh} " + GameSettings.T("km/sa", "km/h");
                windValLbl.text = windText.Text;
            }
        }

        void UpdateConditions()
        {
            var map = MountainShape.Map;
            if (metaText.Stale(map.Name))
            {
                metaText.Text = map.Name.ToUpper(Turkish);
                condMetaLbl.text = metaText.Text;
            }
            if (environment)
            {
                int k = (int)environment.time * 100 + (int)environment.weather;
                if (skyKey.Stale(k))
                {
                    skyKey.Text = $"{SkyState.Name(environment.time)}  ·  {SkyState.Name(environment.weather)}";
                    condSkyLbl.text = skyKey.Text;
                    weatherValLbl.text = skyKey.Text;
                }
            }
        }

        void UpdateSpeed(float udt)
        {
            int shown = Mathf.RoundToInt(GameSettings.ShownSpeed(speedShown));
            if (speedText.Stale(shown))
            {
                speedText.Text = shown.ToString();
                speedValLbl.text = speedText.Text;
            }

            int peak = Mathf.RoundToInt(GameSettings.ShownSpeed(RunTelemetry.TopSpeedKmh));
            if (peakSpeedText.Stale(peak))
            {
                peakSpeedText.Text = GameSettings.T($"Maks {peak}", $"Max {peak}");
                speedPeakLbl.text = peakSpeedText.Text;
            }

            string unit = GameSettings.SpeedUnit;
            if (!ReferenceEquals(unit, speedUnitFrom))
            {
                speedUnitFrom = unit;
                speedUnitLbl.text = unit.ToLowerInvariant();
            }

            float norm = Mathf.Clamp01(speedShown / 120f);
            Color arcCol = norm > 0.72f ? Color.Lerp(AlpinePalette.Orange, SpeedHot, (norm - 0.72f) / 0.28f) : AlpinePalette.Orange;
            speedArc.SetFill(speedShown > 0.5f ? norm : 0f, arcCol);

            // Live action / air-trick chip above speedometer.
            string liveAir = LiveAirTrick();
            string act = liveAir.Length > 0 ? liveAir : Action();
            if (act.Length > 0)
            {
                lastAction = act;
                actionFade = StepFade(actionFade, 1f, 15f, udt);
            }
            else
            {
                actionFade = StepFade(actionFade, 0f, 11f, udt);
            }

            if (actionFade > 0.01f && lastAction.Length > 0)
            {
                bool isAir = liveAir.Length > 0;
                actionChip.style.opacity = actionFade;
                actionStripe.style.backgroundColor = isAir ? AlpinePalette.Success : AlpinePalette.Orange;
                actionLbl.text = lastAction;
                actionLbl.style.color = isAir ? AlpinePalette.Snow : AlpinePalette.Orange;
                if (!GameSettings.ReduceMotion)
                    actionChip.style.translate = new Translate(0f, (1f - actionFade) * 6f);
            }
            else
            {
                actionChip.style.opacity = 0f;
            }
        }

        void UpdateBanners(bool villageMenu)
        {
            if (villageMenu || help)
            {
                trickBanner.style.display = DisplayStyle.None;
                return;
            }

            float edge = Time.time - rider.BoundaryHitAt;
            float trick = Time.time - rider.LastTrickAt;

            if (edge < 1.6f)
            {
                ShowBanner(GameSettings.T("KAYAK ALANI SINIRI", "SKI AREA BOUNDARY"),
                    "",
                    "", AlpinePalette.Warning, Fade(edge + 0.15f, 1.75f) * hudFade);
            }
            else if (GameSettings.Notices == GameSettings.NoticeMode.Full && trick < 2.5f && !string.IsNullOrEmpty(rider.LastTrick.Name))
            {
                if (trickPointsText.Stale(rider.LastTrick.Points))
                    trickPointsText.Text = $"+{UiKit.FormatNumber(rider.LastTrick.Points)}";
                if (!ReferenceEquals(rider.LastTrick.Name, trickNameFrom))
                {
                    trickNameFrom = rider.LastTrick.Name;
                    trickNameUpper = trickNameFrom.ToUpper(Turkish);
                }
                ShowBanner(trickNameUpper,
                    GameSettings.T("Temiz iniş", "Clean landing"),
                    trickPointsText.Text, AlpinePalette.Success, Fade(trick, 2.5f) * hudFade);
            }
            else
            {
                trickBanner.style.display = DisplayStyle.None;
            }
        }

        void ShowBanner(string title, string sub, string pts, Color accent, float alpha)
        {
            if (alpha <= 0.01f)
            {
                trickBanner.style.display = DisplayStyle.None;
                return;
            }
            trickBanner.style.display = DisplayStyle.Flex;
            trickBanner.style.opacity = alpha;
            trickBanner.style.borderTopWidth = 3;
            trickBanner.style.borderTopColor = accent;
            trickBanner.EnableInClassList("trick-banner--small", true);
            bannerSubLbl.style.display = string.IsNullOrEmpty(sub) ? DisplayStyle.None : DisplayStyle.Flex;
            bannerTitleLbl.text = title;
            bannerSubLbl.text = sub;
            bannerPtsLbl.text = pts;
            bannerPtsLbl.style.display = string.IsNullOrEmpty(pts) ? DisplayStyle.None : DisplayStyle.Flex;
            bannerPtsLbl.style.color = accent;
            if (!GameSettings.ReduceMotion)
                trickBanner.style.translate = new Translate(0f, (1f - alpha) * -10f);
        }

        void UpdateRaceCard()
        {
            float left = RaceCourses.ShownUntil - Time.time;
            if (RaceCourses.Title == null || left <= 0f || help)
            {
                raceCard.style.display = DisplayStyle.None;
                return;
            }

            int rowsCount = Mathf.Min(RaceCourses.StandingCount, raceRowPool.Count);
            float alpha = (RaceCourses.Live || rowsCount > 0 && left > 0.6f ? 1f : Mathf.Clamp01(left / 0.6f)) * hudFade;
            raceCard.style.display = DisplayStyle.Flex;
            raceCard.style.opacity = alpha;
            raceTitleLbl.text = RaceCourses.Title;
            raceLineLbl.text = RaceCourses.Line ?? "";

            for (int i = 0; i < raceRowPool.Count; i++)
            {
                var slot = raceRowPool[i];
                if (i >= rowsCount)
                {
                    slot.row.style.display = DisplayStyle.None;
                    continue;
                }
                var data = RaceCourses.StandingAt(i);
                slot.row.style.display = DisplayStyle.Flex;
                slot.row.style.backgroundColor = data.IsLocal ? new Color(1f, 1f, 1f, 0.09f) : Color.clear;

                if (data.Status == RacerStatus.Finished)
                {
                    slot.rank.style.display = DisplayStyle.Flex;
                    slot.dot.style.display = DisplayStyle.None;
                    slot.rank.text = data.RankText;
                    slot.rank.style.color = data.Rank == 1 ? GoldRank : data.Rank == 2 ? SilverRank : data.Rank == 3 ? BronzeRank : Color.white;
                }
                else if (data.Status == RacerStatus.Racing && data.Rank > 0)
                {
                    // Racing the rivals: the place held at this moment.
                    slot.rank.style.display = DisplayStyle.Flex;
                    slot.dot.style.display = DisplayStyle.None;
                    slot.rank.text = data.RankText;
                    slot.rank.style.color = data.IsLocal ? AlpinePalette.Orange : AlpinePalette.Snow;
                }
                else if (data.Status == RacerStatus.Racing)
                {
                    slot.rank.style.display = DisplayStyle.None;
                    slot.dot.style.display = DisplayStyle.Flex;
                    slot.dot.style.backgroundColor = NameTag.ColourOf(data.Id);
                }
                else
                {
                    slot.rank.style.display = DisplayStyle.Flex;
                    slot.dot.style.display = DisplayStyle.None;
                    slot.rank.text = "-";
                    slot.rank.style.color = AlpinePalette.Slate;
                }

                slot.name.text = data.NameText;
                slot.name.style.color = data.IsLocal ? AlpinePalette.Orange : data.Status == RacerStatus.Abandoned ? AlpinePalette.Slate : AlpinePalette.Snow;
                slot.time.text = data.TimeText;
                slot.time.style.color = data.Status == RacerStatus.Finished ? AlpinePalette.Snow : AlpinePalette.Slate;
            }
        }

        GameSettings.NoticeMode lastToastMode;

        /// <summary>Which of the waiting messages are drawn: all of them, the newest two, or only warnings.</summary>
        public static bool ToastShown(ToastKind kind, int index, int count, GameSettings.NoticeMode mode) => mode switch
        {
            GameSettings.NoticeMode.Full => true,
            GameSettings.NoticeMode.Compact => kind == ToastKind.Warning || index >= count - 2,
            _ => kind == ToastKind.Warning
        };

        void UpdateToasts()
        {
            float now = Time.unscaledTime;
            UiToast.Prune(now);
            int count = UiToast.Count;
            var mode = GameSettings.Notices;
            if (UiToast.Version != lastToastVersion || mode != lastToastMode)
            {
                lastToastVersion = UiToast.Version;
                lastToastMode = mode;
                for (int i = 0; i < toastPool.Count; i++)
                {
                    var slot = toastPool[i];
                    if (i < count && ToastShown(UiToast.Get(i).Kind, i, count, mode))
                    {
                        var item = UiToast.Get(i);
                        slot.pill.EnableInClassList("toast-pill--small", mode != GameSettings.NoticeMode.Full);
                        slot.pill.style.display = DisplayStyle.Flex;
                        slot.dot.style.backgroundColor = AlpinePalette.ToastColor(item.Kind);
                        slot.text.text = item.Text;
                    }
                    else
                    {
                        slot.pill.style.display = DisplayStyle.None;
                    }
                }
            }
            for (int i = 0; i < count && i < toastPool.Count; i++)
            {
                var item = UiToast.Get(i);
                float life = mode == GameSettings.NoticeMode.Full ? item.Duration : Mathf.Min(item.Duration, 2.6f);
                float a = Fade(now - item.CreatedAt, life) * hudFade * (1f - wheelFade);
                toastPool[i].pill.style.opacity = a;
            }
        }

        void UpdatePrompt(float udt)
        {
            string activePrompt = "";
            float activeProgress = -1f;
            if (lifts && lifts.Prompt.Length > 0)
            {
                activePrompt = lifts.Prompt;
                activeProgress = lifts.Riding ? lifts.Progress : -1f;
            }
            else if (village && village.Prompt.Length > 0)
            {
                activePrompt = village.Prompt;
            }

            if (activePrompt.Length > 0)
            {
                if (activePrompt != shownPrompt) RebuildPromptDom(activePrompt);
                lastPromptProgress = activeProgress;
                promptFade = StepFade(promptFade, 1f, 14f, udt);
            }
            else
            {
                promptFade = StepFade(promptFade, 0f, 12f, udt);
            }

            if (promptFade > 0.01f && choices != null && choices.Count > 0)
            {
                promptCard.style.display = DisplayStyle.Flex;
                promptCard.style.opacity = promptFade * hudFade;
                if (!GameSettings.ReduceMotion)
                    promptCard.style.translate = new Translate(0f, (1f - promptFade) * 10f);

                if (lastPromptProgress >= 0f)
                {
                    promptBarBg.style.display = DisplayStyle.Flex;
                    promptBarFill.style.width = Length.Percent(Mathf.Clamp01(lastPromptProgress) * 100f);
                }
                else
                {
                    promptBarBg.style.display = DisplayStyle.None;
                }
            }
            else
            {
                promptCard.style.display = DisplayStyle.None;
            }
        }

        void RebuildPromptDom(string prompt)
        {
            shownPrompt = prompt;
            choices = Parse(prompt);
            promptRowsHost.Clear();

            for (int i = 0; i < choices.Count; i++)
            {
                if (i > 0)
                {
                    var sep = new VisualElement { pickingMode = PickingMode.Ignore };
                    sep.style.width = 1;
                    sep.style.height = 20;
                    sep.style.backgroundColor = new Color(1f, 1f, 1f, 0.20f);
                    sep.style.marginLeft = 14;
                    sep.style.marginRight = 14;
                    promptRowsHost.Add(sep);
                }

                var item = new VisualElement { pickingMode = PickingMode.Ignore };
                item.style.flexDirection = FlexDirection.Row;
                item.style.alignItems = Align.Center;
                var choice = choices[i];
                if (choice.Keys != null)
                {
                    for (int k = 0; k < choice.Keys.Length; k++)
                    {
                        if (k > 0)
                        {
                            var orLbl = new Label(GameSettings.T("veya", "or"));
                            orLbl.style.fontSize = 14;
                            orLbl.style.color = AlpinePalette.Slate;
                            orLbl.style.marginRight = 8;
                            item.Add(orLbl);
                        }
                        item.Add(UiToolkitHost.MakeKeycap(KeyLabel(choice.Keys[k])));
                    }
                }
                var actLbl = new Label(Sentence(choice.Action));
                actLbl.style.fontSize = 17;
                actLbl.style.color = AlpinePalette.Snow;
                item.Add(actLbl);
                promptRowsHost.Add(item);
            }
        }

        void UpdateSubtitles()
        {
            if (!GameSettings.Subtitles)
            {
                subtitlePill.style.display = DisplayStyle.None;
                return;
            }

            string cue = "";
            if (rider.Crashed) cue = GameSettings.T("[Düşüş]", "[Fall]");
            else if (village && village.heli && village.heli.Flying) cue = GameSettings.T("[Helikopter]", "[Helicopter]");
            else if (lifts && lifts.Riding) cue = GameSettings.T("[Lift makaraları]", "[Lift wheels]");
            else if (rider.Rocketing) cue = GameSettings.T("[Roket motoru]", "[Rocket]");
            else if (rider.Grinding) cue = GameSettings.T("[Ray]", "[Rail grind]");
            else if (rider.Wind.magnitude > 9f || rider.SpeedKmh > 65f) cue = GameSettings.T("[Sert rüzgâr]", "[Strong wind]");
            else if (rider.Braking && rider.SpeedKmh > 12f) cue = GameSettings.T("[Sert fren]", "[Hard stop]");

            if (subtitleText.Stale(cue))
            {
                subtitleText.Text = cue;
                subtitleLbl.text = cue;
            }
            subtitlePill.style.display = string.IsNullOrEmpty(cue) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        static float Fade(float age, float life) => Mathf.Clamp01(Mathf.Min(age / 0.18f, (life - age) / 0.35f));

        /// <summary>What the gauge says under the speed: only what cannot be seen on the figure itself (no "tuck", "turn", "brake").</summary>
        string Action()
        {
            if (!rider.Rocketing || rider.Grounded) return "";
            int fuel = Mathf.RoundToInt(rider.RocketFuel / WingsuitPhysics.RocketSeconds * 100f);
            if (rocketText.Stale(fuel)) rocketText.Text = GameSettings.T($"ROKET %{fuel}", $"ROCKET {fuel}%");
            return rocketText.Text;
        }

        GameSettings.Language airTrickLang;

        string LiveAirTrick()
        {
            if (airFor <= AirDelay || rider.Tricks == null) return "";
            int spinSteps = Mathf.FloorToInt(Mathf.Abs(rider.Tricks.Spin) / 180f) * 180;
            int flipSteps = Mathf.RoundToInt(Mathf.Abs(rider.Tricks.Flip) / 360f);
            bool grab = rider.Grabbing || rider.Tricks.GrabTime >= 0.35f;
            if (spinSteps == 0 && flipSteps == 0 && !grab) return "";
            int signedFlip = rider.Tricks.Flip >= 0f ? flipSteps : -flipSteps;
            var key = (spinSteps, signedFlip, grab ? (int)rider.Tricks.CurrentGrab : -1);
            if (airTrickText.Stale(key) || airTrickLang != GameSettings.Lang)
            {
                string partFlip = flipSteps == 0 ? "" : (flipSteps == 1 ? "" : flipSteps + "x ") + (signedFlip > 0 ? GameSettings.T("ÖN TAKLA", "FRONTFLIP") : GameSettings.T("ARKA TAKLA", "BACKFLIP"));
                string partSpin = spinSteps > 0 ? spinSteps.ToString() : "";
                string partGrab = grab ? TrickTracker.GrabName(rider.Tricks.CurrentGrab).ToUpperInvariant() : "";
                string joined = partFlip;
                if (partSpin.Length > 0) joined = joined.Length > 0 ? joined + "  ·  " + partSpin : partSpin;
                if (partGrab.Length > 0) joined = joined.Length > 0 ? joined + "  ·  " + partGrab : partGrab;
                airTrickText.Text = joined; airTrickLang = GameSettings.Lang;
            }
            return airTrickText.Text ?? "";
        }

        // ---------- Prompt Parser (Public API preserved for HintTests & UiTests) ----------

        static readonly HashSet<string> KeyNames = new()
        {
            "F", "Z", "P", "E", "B", "H", "M", "R", "V", "X", "Y", "L", "O", "N", "J", "U", "Shift", "Boşluk", "Esc", "Fare", "fare", "Space", "Mouse", "mouse", "Wheel"
        };

        /// <summary>One line of a prompt: the keys to press (or none) and what they do.</summary>
        public readonly struct Choice
        {
            public readonly string[] Keys;      // null for a plain sentence
            public readonly string Action;
            public Choice(string[] keys, string action) { Keys = keys; Action = action; }
        }

        static readonly string[] BetweenChoices = { "  •  " }, BetweenKeys = { " veya ", " or " };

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

        static string KeyLabel(string key) => key == "fare" ? "Fare" : key == "mouse" ? "Mouse" : key;

        static string Sentence(string words) =>
            string.IsNullOrEmpty(words) ? words : char.ToUpper(words[0], Turkish) + words.Substring(1);
    }
}
