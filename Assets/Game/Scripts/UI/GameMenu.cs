using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Mountain
{
    /// <summary>
    /// Modern alpine Start, Pause, Settings, Stats, Online and Wardrobe menus built on Unity 6
    /// UI Toolkit (UIDocument + USS + runtime PanelSettings). Preserves every action, shortcut
    /// and public API while adding smooth unscaled transitions, device-aware keycap prompts,
    /// contextual settings descriptions, live run stats on Pause, Photo Mode, and UI audio cues.
    /// </summary>
    [DefaultExecutionOrder(-50)]     // sees Esc before the map or a village window closes on it
    public partial class GameMenu : MonoBehaviour
    {
        public enum Page { Closed, Start, Pause, Settings, Stats, Online, Wardrobe, Credits }

        /// <summary>Set by tests and tools: never show the start menu.</summary>
        public static bool SkipStartMenu;

        public static bool IsOpen => instance && instance.page != Page.Closed;
        /// <summary>Frame in which the menu closed, so the key that closed it does nothing else.</summary>
        public static int ClosedFrame { get; private set; } = -1;

        public static Page Current => instance ? instance.page : Page.Closed;
        public static GameSettings.SettingsGroup CurrentSettingsTab => instance ? instance.settingsTab : GameSettings.SettingsGroup.Display;

        /// <summary>True when the pointer is hovering an interactive menu/wardrobe surface.</summary>
        public static bool PointerOverUi => instance && instance.pointerOverUi;

        /// <summary>True when clean Photo Mode (HUD hidden, world frozen for screenshots) is active.</summary>
        public static bool PhotoModeActive => instance && instance.photoMode;

        static GameMenu instance;
        static bool startShown;

        Page page = Page.Closed, back = Page.Pause;
        GameSettings.SettingsGroup settingsTab = GameSettings.SettingsGroup.Display;
        bool otherWindowOpen;
        bool overlayPaused;
        bool helpFromPause;
        bool startFromPause;
        bool photoMode;
        bool pointerOverUi;
        float timeScaleBefore = 1f;

        UIDocument document;
        VisualElement root, pageHost, animContainer, backdropDim, leftScrim, bottomScrim, footerBar, photoHint;
        readonly List<Action> refreshers = new();
        NetSession.Phase shownPhase;
        TextField nameField, codeField;
        bool suppressNextTransition;

        // Smooth unscaled page entrance transition (runs while Time.timeScale == 0).
        bool transActive;
        float transElapsed, transDuration = 0.18f;
        Vector2 transFromOffset;

        // Unified keyboard + gamepad + mouse focus navigation for the current page.
        struct FocusEntry
        {
            public VisualElement Element;
            public string FocusClass;
            public Action OnActivate;
            public Action<int> OnAdjust;     // left (-1) / right (+1) for sliders, pickers, toggles
            public Action OnFocus;           // e.g. update contextual description card
        }

        readonly List<FocusEntry> focusItems = new();
        int focusedIndex = -1;
        Vector2 heldNavDir;
        float navRepeatAt;
        bool lastPadState;

        // Settings contextual description card elements.
        Label descTitleLabel, descBodyLabel;

        // Quit two-click arming.
        const float QuitArmSeconds = 3f;
        float quitArmedUntil;
        VisualElement quitRow;
        Label quitLabel;
        string quitIdleText;

        // Settings reset-all confirmation (press R twice within 3 s).
        const float ResetArmSeconds = 3f;
        float resetArmedUntil;
        VisualElement resetBtn;
        Label resetPromptLabel;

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
            BuildDocument();
            GameSettings.Changed += OnSettingsChanged;
            // The editor starts straight in the game, so automated play tests are not blocked by a menu.
            if (!Application.isEditor && !SkipStartMenu && !startShown) Open(Page.Start);
            else Show(Page.Closed);
            startShown = true;
        }

        void OnDestroy()
        {
            GameSettings.Changed -= OnSettingsChanged;
            if (instance != this) return;
            PhotoStudio.EndSession();
            MetaHubUi.CloseIfOpen();
            WardrobeStage.Close();
            if (page != Page.Closed || photoMode || overlayPaused) Resume();
            instance = null;
        }

        void OnSettingsChanged()
        {
            if (root != null) UiToolkitHost.ApplyAccessibility(root);
        }

        static bool OtherWindowOpen() => MapView.IsOpen || InteractionSystem.MenuOpen || PrototypeHud.HelpOpen || RadialWheel.Busy || MetaHubUi.IsOpen;

        bool TypingInField()
        {
            if (root == null || root.focusController == null) return false;
            var focused = root.focusController.focusedElement;
            return focused == nameField || focused == codeField || focused is TextField;
        }

        void Update()
        {
            float udt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            StepPageTransition(udt);

            if (page == Page.Online && instance == this)
            {
                var phase = NetSession.Instance.State;
                if (phase != shownPhase)
                {
                    if (nameField != null) NetSession.OwnName = nameField.value;
                    shownPhase = phase;
                    suppressNextTransition = true;
                    BuildPage();
                }
                for (int i = 0; i < refreshers.Count; i++) refreshers[i]();
            }

            GameSettings.FollowScreen();
            if (quitLabel != null && Time.unscaledTime >= quitArmedUntil) DisarmQuit();
            if (resetArmedUntil > 0f && Time.unscaledTime >= resetArmedUntil) DisarmReset();

            if (MetaHubUi.IsOpen || MetaHubUi.ClosedFrame == Time.frameCount)
            {
                HoldForOverlay();
                return;
            }

            var keys = Keyboard.current;
            var pad = Gamepad.current;
            bool esc = keys != null && keys.escapeKey.wasPressedThisFrame;
            bool padBack = pad != null && pad.buttonEast.wasPressedThisFrame;
            bool padStart = pad != null && pad.startButton.wasPressedThisFrame;

            if (photoMode)
            {
                bool exitPhoto = esc || padBack || padStart
                    || (keys != null && keys.hKey.wasPressedThisFrame)
                    || (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame);
                if (exitPhoto) ExitPhotoMode();
                HoldForOverlay();
                return;
            }

            if (page == Page.Closed)
            {
                if (helpFromPause && !PrototypeHud.HelpOpen)
                {
                    helpFromPause = false;
                    if (!MapView.IsOpen) { Open(Page.Pause); return; }
                }
                if ((esc || padStart) && !otherWindowOpen && !OtherWindowOpen()) Open(Page.Pause);
            }
            else
            {
                PadNav.ReadDevice();
                if (PadNav.UsingPad != lastPadState)
                {
                    lastPadState = PadNav.UsingPad;
                    RebuildFooter();
                }

                bool typing = TypingInField();
                if (esc || (!typing && padBack) || (padStart && page == Page.Pause))
                {
                    UiAudio.Play(UiAudio.Cue.Back);
                    if (page == Page.Settings || page == Page.Stats || page == Page.Online) Show(back);
                    else if (page == Page.Credits) Show(Page.Start);
                    else if (page == Page.Wardrobe) LeaveWardrobe();
                    else if (page == Page.Pause) Close();
                    else if (page == Page.Start && startFromPause) Show(Page.Pause);
                }
                else if (!typing)
                {
                    HandlePageShortcuts(keys, pad);
                    HandleFocusNavigation(keys, pad);
                }
            }
            HoldForOverlay();
        }

        void HandlePageShortcuts(Keyboard keys, Gamepad pad)
        {
            if (page == Page.Pause)
            {
                if (keys != null && keys.mKey.wasPressedThisFrame)
                {
                    UiAudio.Play(UiAudio.Cue.Click);
                    Close();
                    MapView.OpenIfClosed();
                }
                return;
            }

            if (page != Page.Settings) return;

            if (keys != null && keys.rKey.wasPressedThisFrame)
            {
                UiAudio.Play(UiAudio.Cue.Click);
                ArmOrResetSettings();
                return;
            }

            int delta = 0;
            if (keys != null)
            {
                if (keys.qKey.wasPressedThisFrame) delta = -1;
                else if (keys.eKey.wasPressedThisFrame) delta = 1;
            }
            if (delta == 0 && pad != null)
            {
                if (pad.leftShoulder.wasPressedThisFrame) delta = -1;
                else if (pad.rightShoulder.wasPressedThisFrame) delta = 1;
            }
            if (delta != 0)
            {
                int count = GameSettings.SettingsGroups.Length;
                int next = ((int)settingsTab + delta + count) % count;
                SwitchSettingsTab((GameSettings.SettingsGroup)next, delta);
            }
        }

        void HandleFocusNavigation(Keyboard keys, Gamepad pad)
        {
            if (focusItems.Count == 0) return;

            Vector2 dir = Vector2.zero;
            if (keys != null)
            {
                if (keys.upArrowKey.isPressed || keys.wKey.isPressed) dir.y += 1f;
                if (keys.downArrowKey.isPressed || keys.sKey.isPressed) dir.y -= 1f;
                if (keys.rightArrowKey.isPressed || keys.dKey.isPressed) dir.x += 1f;
                if (keys.leftArrowKey.isPressed || keys.aKey.isPressed) dir.x -= 1f;
            }
            if (pad != null && dir.sqrMagnitude < 0.01f)
            {
                var d = pad.dpad.ReadValue();
                var s = pad.leftStick.ReadValue();
                if (d.sqrMagnitude > 0.25f) dir = d;
                else if (s.sqrMagnitude > 0.36f) dir = s;
            }

            Vector2 step = Vector2.zero;
            if (dir.sqrMagnitude > 0.25f)
            {
                var snapped = Mathf.Abs(dir.x) > Mathf.Abs(dir.y)
                    ? new Vector2(Mathf.Sign(dir.x), 0f)
                    : new Vector2(0f, Mathf.Sign(dir.y));
                if (snapped != heldNavDir)
                {
                    step = snapped;
                    navRepeatAt = Time.unscaledTime + 0.34f;
                }
                else if (Time.unscaledTime >= navRepeatAt)
                {
                    step = snapped;
                    navRepeatAt = Time.unscaledTime + 0.12f;
                }
                heldNavDir = snapped;
            }
            else
            {
                heldNavDir = Vector2.zero;
            }

            if (step.y != 0f)
            {
                int delta = step.y > 0f ? -1 : 1;
                int next = focusedIndex < 0 ? 0 : (focusedIndex + delta + focusItems.Count) % focusItems.Count;
                SetFocusIndex(next, playSound: true);
            }
            else if (step.x != 0f && focusedIndex >= 0 && focusedIndex < focusItems.Count)
            {
                var item = focusItems[focusedIndex];
                if (item.OnAdjust != null)
                {
                    UiAudio.Play(UiAudio.Cue.Click);
                    item.OnAdjust(step.x > 0f ? 1 : -1);
                }
                else if (page == Page.Wardrobe)
                {
                    int delta = step.x > 0f ? 1 : -1;
                    int next = (focusedIndex + delta + focusItems.Count) % focusItems.Count;
                    SetFocusIndex(next, playSound: true);
                }
            }

            bool submit = (keys != null && (keys[Key.Enter].wasPressedThisFrame || keys[Key.NumpadEnter].wasPressedThisFrame))
                          || (pad != null && pad.buttonSouth.wasPressedThisFrame);
            if (submit && focusedIndex >= 0 && focusedIndex < focusItems.Count)
            {
                var item = focusItems[focusedIndex];
                if (item.OnActivate != null)
                {
                    UiAudio.Play(UiAudio.Cue.Click);
                    item.OnActivate();
                }
                else if (item.OnAdjust != null)
                {
                    UiAudio.Play(UiAudio.Cue.Click);
                    item.OnAdjust(1);
                }
            }
        }

        void SetFocusIndex(int index, bool playSound)
        {
            if (index < 0 || index >= focusItems.Count) return;
            if (focusedIndex == index) return;
            if (focusedIndex >= 0 && focusedIndex < focusItems.Count)
            {
                var old = focusItems[focusedIndex];
                old.Element?.RemoveFromClassList(old.FocusClass);
            }
            focusedIndex = index;
            var cur = focusItems[focusedIndex];
            cur.Element?.AddToClassList(cur.FocusClass);
            cur.OnFocus?.Invoke();
            if (playSound) UiAudio.Play(UiAudio.Cue.Hover);
        }

        int RegisterFocus(VisualElement el, string focusClass, Action onActivate, Action<int> onAdjust = null, Action onFocus = null)
        {
            int idx = focusItems.Count;
            focusItems.Add(new FocusEntry
            {
                Element = el,
                FocusClass = focusClass,
                OnActivate = onActivate,
                OnAdjust = onAdjust,
                OnFocus = onFocus
            });
            el.RegisterCallback<PointerEnterEvent>(_ =>
            {
                if (!TypingInField()) SetFocusIndex(idx, playSound: true);
            });
            return idx;
        }

        void SwitchSettingsTab(GameSettings.SettingsGroup target, int direction)
        {
            if (settingsTab == target) return;
            UiAudio.Play(UiAudio.Cue.Tab);
            settingsTab = target;
            transFromOffset = new Vector2(direction * 18f, 0f);
            transDuration = 0.16f;
            BuildPage();
        }

        void EnterPhotoMode()
        {
            UiAudio.Play(UiAudio.Cue.Click);
            photoMode = true;
            page = Page.Closed;
            pageHost.Clear();
            footerBar.Clear();
            backdropDim.style.display = DisplayStyle.None;
            leftScrim.style.display = DisplayStyle.None;
            bottomScrim.style.display = DisplayStyle.None;
            PhotoStudio.Begin();
            photoHint.style.display = PhotoStudio.IsActive ? DisplayStyle.None : DisplayStyle.Flex;
            root.style.display = DisplayStyle.Flex;
            GameSettings.MenuLite(false);
            UnityEngine.Cursor.visible = PhotoStudio.IsActive;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
        }

        void ExitPhotoMode()
        {
            UiAudio.Play(UiAudio.Cue.Back);
            photoMode = false;
            PhotoStudio.EndSession();
            photoHint.style.display = DisplayStyle.None;
            Open(Page.Pause);
        }

        void HoldForOverlay()
        {
            bool want = page == Page.Closed && !photoMode && (MapView.IsOpen || PrototypeHud.HelpOpen);
            if (want == overlayPaused) return;
            overlayPaused = want;
            if (want)
            {
                timeScaleBefore = RadialWheel.Unslowed(Time.timeScale > 0f ? Time.timeScale : 1f);
                Time.timeScale = 0f;
                AudioListener.pause = true;
            }
            else if (page == Page.Closed && !photoMode) Resume();
        }

        void OnApplicationPause(bool paused) { if (paused) GameSettings.SaveNow(); }
        void OnApplicationQuit() => GameSettings.SaveNow();

        void LateUpdate()
        {
            otherWindowOpen = OtherWindowOpen();
        }

        public static void OpenPause()
        {
            if (instance && instance.page == Page.Closed) instance.Open(Page.Pause);
        }

        /// <summary>Closes whatever page is open and lets the world run (tools and checks).</summary>
        public static void CloseIfOpen()
        {
            if (instance && (instance.page != Page.Closed || instance.photoMode)) instance.Close();
        }

        /// <summary>Straight to the settings page (tools and checks).</summary>
        /// <summary>Hides the menu's own page while a full page opened from it (goals) lies on top.</summary>
        public static void Cover(bool covered)
        {
            if (instance && instance.root != null) instance.root.style.visibility = covered ? Visibility.Hidden : Visibility.Visible;
        }

        public static void OpenSettings()
        {
            if (!instance) return;
            instance.Open(Page.Pause);
            instance.Show(Page.Settings);
        }

        void Open(Page target)
        {
            if (page == Page.Closed && !photoMode)
            {
                if (!overlayPaused) timeScaleBefore = RadialWheel.Unslowed(Time.timeScale > 0f ? Time.timeScale : 1f);
                overlayPaused = false;
                Time.timeScale = 0f;
                AudioListener.pause = true;
                PrototypeHud.CloseHelp();
                if (MapView.IsOpen) MapView.CloseIfOpen();
                InteractionSystem.CloseMenus();
            }
            photoMode = false;
            PhotoStudio.EndSession();
            MetaHubUi.CloseIfOpen();
            if (photoHint != null) photoHint.style.display = DisplayStyle.None;
            Show(target);
        }

        void Close()
        {
            photoMode = false;
            PhotoStudio.EndSession();
            MetaHubUi.CloseIfOpen();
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
            Page previous = page;
            if (page == Page.Settings && target != Page.Settings)
            {
                DisarmReset();
                GameSettings.SaveNow();
            }
            if (page == Page.Online && target != Page.Online && nameField != null) NetSession.OwnName = nameField.value;
            if ((target == Page.Settings || target == Page.Stats || target == Page.Online)
                && page != Page.Settings && page != Page.Stats && page != Page.Online)
                back = page;
            if (target == Page.Start) startFromPause = page == Page.Pause;

            page = target;
            pointerOverUi = false;
            if (target != Page.Wardrobe) WardrobeStage.Close();

            bool visible = target != Page.Closed;
            root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;

            // Keep the live 3D mountain crisp on Start, Settings, and Wardrobe.
            bool keepSharp = target == Page.Start || target == Page.Wardrobe || target == Page.Settings;
            GameSettings.MenuLite(visible && !keepSharp);

            ConfigureBackdrop(target);
            if (!visible)
            {
                focusItems.Clear();
                focusedIndex = -1;
                return;
            }

            UnityEngine.Cursor.visible = true;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            lastPadState = PadNav.UsingPad;

            bool entering = previous == Page.Closed;
            bool leftAligned = target == Page.Start || target == Page.Pause || target == Page.Wardrobe;
            transFromOffset = leftAligned ? new Vector2(-20f, 0f) : new Vector2(0f, -12f);
            transDuration = entering ? 0.20f : 0.16f;
            suppressNextTransition = false;

            BuildPage();
        }

        void ConfigureBackdrop(Page target)
        {
            bool isStart = target == Page.Start;
            bool isPause = target == Page.Pause;
            bool isWardrobe = target == Page.Wardrobe;

            backdropDim.style.display = (!isStart && !isWardrobe && target != Page.Closed) ? DisplayStyle.Flex : DisplayStyle.None;

            backdropDim.EnableInClassList("backdrop-dim--heavy", target == Page.Stats || target == Page.Online || target == Page.Credits);

            leftScrim.style.display = (isStart || isPause || isWardrobe) ? DisplayStyle.Flex : DisplayStyle.None;
            leftScrim.style.width = Length.Percent(isStart ? 66f : isWardrobe ? 44f : 52f);

            bottomScrim.style.display = (isStart || isPause) ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void StartPageTransition()
        {
            if (animContainer == null) return;
            if (suppressNextTransition || GameSettings.ReduceMotion)
            {
                transActive = false;
                animContainer.style.opacity = 1f;
                animContainer.style.translate = new Translate(0f, 0f);
                return;
            }
            transActive = true;
            transElapsed = 0f;
            animContainer.style.opacity = 0f;
            animContainer.style.translate = new Translate(transFromOffset.x, transFromOffset.y);
        }

        void StepPageTransition(float udt)
        {
            if (!transActive || animContainer == null) return;
            transElapsed += udt;
            float u = Mathf.Clamp01(transElapsed / Mathf.Max(0.05f, transDuration));
            float ease = MenuEase.OutCubic(u);
            animContainer.style.opacity = ease;
            animContainer.style.translate = new Translate(transFromOffset.x * (1f - ease), transFromOffset.y * (1f - ease));
            if (u >= 1f)
            {
                transActive = false;
                animContainer.style.opacity = 1f;
                animContainer.style.translate = new Translate(0f, 0f);
            }
        }

        // ---------- Document setup ----------

        void BuildDocument()
        {
            document = UiToolkitHost.CreateDocument(transform, "Game Menu UI", 1000f);
            root = document.rootVisualElement;
            root.AddToClassList("root-layer");
            root.pickingMode = PickingMode.Ignore;

            backdropDim = new VisualElement { name = "backdrop-dim", pickingMode = PickingMode.Position };
            backdropDim.AddToClassList("backdrop-dim");
            root.Add(backdropDim);

            leftScrim = new VisualElement { name = "scrim-left", pickingMode = PickingMode.Ignore };
            leftScrim.AddToClassList("scrim-left");
            leftScrim.style.backgroundImage = new StyleBackground(UiToolkitHost.LeftScrimTexture);
            root.Add(leftScrim);

            bottomScrim = new VisualElement { name = "scrim-bottom", pickingMode = PickingMode.Ignore };
            bottomScrim.AddToClassList("scrim-bottom");
            bottomScrim.style.backgroundImage = new StyleBackground(UiToolkitHost.BottomScrimTexture);
            root.Add(bottomScrim);

            animContainer = new VisualElement { name = "page-anim", pickingMode = PickingMode.Ignore };
            animContainer.style.position = Position.Absolute;
            animContainer.style.left = 0;
            animContainer.style.top = 0;
            animContainer.style.right = 0;
            animContainer.style.bottom = 0;
            root.Add(animContainer);

            pageHost = new VisualElement { name = "page-host", pickingMode = PickingMode.Ignore };
            pageHost.style.position = Position.Absolute;
            pageHost.style.left = 0;
            pageHost.style.top = 0;
            pageHost.style.right = 0;
            pageHost.style.bottom = 0;
            animContainer.Add(pageHost);

            footerBar = new VisualElement { name = "footer-hints", pickingMode = PickingMode.Ignore };
            footerBar.AddToClassList("footer-hints");
            root.Add(footerBar);

            // Subtle minimal badge for Photo Mode (bottom-right, unobtrusive).
            photoHint = new VisualElement { name = "photo-hint", pickingMode = PickingMode.Ignore };
            photoHint.style.position = Position.Absolute;
            photoHint.style.right = 40;
            photoHint.style.bottom = 28;
            photoHint.style.flexDirection = FlexDirection.Row;
            photoHint.style.alignItems = Align.Center;
            photoHint.style.display = DisplayStyle.None;
            photoHint.Add(UiToolkitHost.MakeHintItem("Esc", GameSettings.T("Fotoğraf modundan çık", "Exit photo mode")));
            root.Add(photoHint);
        }

        // ---------- Page Dispatcher ----------

        void BuildPage()
        {
            pageHost.Clear();
            refreshers.Clear();
            focusItems.Clear();
            focusedIndex = -1;
            nameField = null;
            codeField = null;
            descTitleLabel = null;
            descBodyLabel = null;
            quitRow = null;
            quitLabel = null;
            resetBtn = null;
            resetPromptLabel = null;
            resetArmedUntil = 0f;

            int initialFocus = 0;
            switch (page)
            {
                case Page.Start: BuildStart(); break;
                case Page.Pause: BuildPause(); break;
                case Page.Settings: BuildSettings(); break;
                case Page.Stats: BuildStats(); break;
                case Page.Credits: BuildCredits(); break;
                case Page.Online: BuildOnline(); break;
                case Page.Wardrobe: initialFocus = BuildWardrobe(); break;
            }

            RebuildFooter();
            if (focusItems.Count > 0)
                SetFocusIndex(Mathf.Clamp(initialFocus, 0, focusItems.Count - 1), playSound: false);

            StartPageTransition();
            suppressNextTransition = false;
        }

        // ---------- 01. START MENU (Matches 01_ana_menu.png) ----------

        void BuildStart()
        {
            string here = SceneManager.GetActiveScene().name;
            bool been = GameSave.Load(here, out _);
            var env = FindAnyObjectByType<EnvironmentController>();
            var rider = FindAnyObjectByType<RiderMotor>();
            var map = MountainShape.Map;
            string mapTitle = map != null ? map.Name : here;
            int alt = rider && map != null ? Mathf.RoundToInt(map.Altitude(rider.transform.position.y)) : 1620;

            // Top-right version tag.
            string ver = string.IsNullOrEmpty(Application.version) ? "0.1" : Application.version;
            var verLbl = new Label("v" + ver);
            verLbl.style.position = Position.Absolute;
            verLbl.style.top = 32;
            verLbl.style.right = 48;
            verLbl.style.fontSize = 15;
            verLbl.style.color = new Color(0.75f, 0.83f, 0.93f, 0.70f);
            pageHost.Add(verLbl);

            var credits = MakeActionButton(GameSettings.T("Emeği Geçenler", "Credits"), () => Show(Page.Credits), primary: false);
            RegisterFocus(credits, "nav-btn--focused", () => Show(Page.Credits));
            credits.style.position = Position.Absolute;
            credits.style.right = 48;
            credits.style.top = 60;
            TrackPointerSurface(credits);
            pageHost.Add(credits);

            // Left-aligned main menu column over the live 3D mountain.
            var col = new VisualElement();
            col.style.position = Position.Absolute;
            col.style.left = 112;
            col.style.top = 92;
            col.style.width = 508;
            TrackPointerSurface(col);
            pageHost.Add(col);

            var title = UiToolkitHost.UseDisplayFont(new Label("MOUNTAIN"), extraBold: true);
            title.AddToClassList("hero-title");
            col.Add(title);

            var sub = new Label(GameSettings.T("Kayak  ·  Snowboard  ·  Lift  ·  Köy", "Ski  ·  Snowboard  ·  Lifts  ·  Village"));
            sub.AddToClassList("hero-subtitle");
            col.Add(sub);

            string playLabel = been
                ? GameSettings.T("Devam Et", "Continue")
                : GameSettings.T($"{here}'{Locative(here)} Başla", $"Start at {here}");
            string playMeta = $"{mapTitle}  ·  {UiKit.FormatNumber(alt)} m";
            NavItem(col, playLabel, Close, meta: playMeta);

            if (been)
                NavItem(col, GameSettings.T("Zirveden Yeniden Başla", "Start Over at Summit"), () => { Close(); SaveKeeper.StartAfresh(); });


            NavItem(col, GameSettings.T("Gardırop", "Wardrobe"), () => { wardrobeFromShop = false; wardrobeSays = ""; Show(Page.Wardrobe); });
            NavItem(col, GameSettings.T("Ayarlar", "Settings"), () => Show(Page.Settings));
            NavItem(col, GameSettings.T("Arkadaşlarla Oyna", "Play With Friends"), () => Show(Page.Online));
            NavItem(col, GameSettings.T("İstatistikler", "Statistics"), () => Show(Page.Stats));
            QuitNavItem(col, GameSettings.T("Çıkış", "Quit"));

            // Bottom-left last save / career summary card (matches 01_ana_menu.png).
            var saveCard = new VisualElement();
            saveCard.AddToClassList("alpine-card");
            saveCard.style.position = Position.Absolute;
            saveCard.style.left = 112;
            saveCard.style.bottom = 64;
            saveCard.style.width = 480;
            saveCard.style.paddingTop = 16;
            saveCard.style.paddingBottom = 16;
            saveCard.style.paddingLeft = 22;
            saveCard.style.paddingRight = 22;
            pageHost.Add(saveCard);

            var saveKicker = UiToolkitHost.UseDisplayFont(new Label(been ? GameSettings.T("SON KAYIT", "LAST SAVE") : GameSettings.T("BAŞLANGIÇ", "START")));
            saveKicker.AddToClassList("hud-label");
            saveCard.Add(saveKicker);

            var saveLine1 = UiToolkitHost.UseBodyBold(new Label($"{mapTitle}  ·  {UiKit.FormatNumber(alt)} m  ·  {UiKit.FormatNumber(Wallet.Coins)} " + GameSettings.T("kar parası", "coins")));
            saveLine1.style.fontSize = 18;
            saveLine1.style.color = AlpinePalette.Snow;
            saveLine1.style.marginTop = 4;
            saveCard.Add(saveLine1);

            var saveLine2 = new Label(GameSettings.T($"Toplam puan: {UiKit.FormatNumber(PlayerStats.PointsTotal)}  ·  En yüksek hız: {Mathf.RoundToInt(GameSettings.ShownSpeed(PlayerStats.TopSpeedKmh))} {GameSettings.SpeedUnit.ToLowerInvariant()}",
                                                     $"Total score: {UiKit.FormatNumber(PlayerStats.PointsTotal)}  ·  Top speed: {Mathf.RoundToInt(GameSettings.ShownSpeed(PlayerStats.TopSpeedKmh))} {GameSettings.SpeedUnit.ToLowerInvariant()}"));
            saveLine2.style.fontSize = 15;
            saveLine2.style.color = AlpinePalette.Ice;
            saveLine2.style.marginTop = 2;
            saveCard.Add(saveLine2);

            // Bottom-right weather & conditions card (matches 01_ana_menu.png).
            if (env)
            {
                var wxCard = new VisualElement();
                wxCard.AddToClassList("alpine-card");
                wxCard.style.position = Position.Absolute;
                wxCard.style.right = 48;
                wxCard.style.bottom = 86;
                wxCard.style.minWidth = 340;
                wxCard.style.paddingTop = 16;
                wxCard.style.paddingBottom = 16;
                wxCard.style.paddingLeft = 22;
                wxCard.style.paddingRight = 22;
                pageHost.Add(wxCard);

                string skyTitle = $"{SkyState.Name(env.time).ToUpper(UiKit.Turkish)}  ·  {SkyState.Name(env.weather).ToUpper(UiKit.Turkish)}";
                var wxHead = UiToolkitHost.UseDisplayFont(new Label(skyTitle));
                wxHead.style.fontSize = 22;
                wxHead.style.color = AlpinePalette.Snow;
                wxCard.Add(wxHead);

                int windKmh = rider ? Mathf.RoundToInt(rider.Wind.magnitude * 3.6f) : 12;
                var wxSub = new Label(GameSettings.T($"Rüzgâr {windKmh} km/sa  ·  {mapTitle} açık",
                                                     $"Wind {windKmh} km/h  ·  {mapTitle} open"));
                wxSub.style.fontSize = 15;
                wxSub.style.color = AlpinePalette.Ice;
                wxSub.style.marginTop = 3;
                wxCard.Add(wxSub);
            }
        }

        // ---------- 02. PAUSE MENU (Matches 02_duraklat.png) ----------

        void BuildPause()
        {
            var env = FindAnyObjectByType<EnvironmentController>();
            var rider = FindAnyObjectByType<RiderMotor>();
            var map = MountainShape.Map;
            string mapTitle = map != null ? map.Name : SceneManager.GetActiveScene().name;
            string placeSub = mapTitle;
            if (rider && map != null)
            {
                int alt = Mathf.RoundToInt(map.Altitude(rider.transform.position.y));
                int piste = MountainShape.PisteAt(rider.transform.position.x, rider.transform.position.z, out float onP);
                string spot = (piste >= 0 && onP > 0.5f)
                    ? $"{MountainShape.Pistes[piste].Name} ({AlpinePalette.GradeLabel(MountainShape.Pistes[piste].Grade).ToLower(UiKit.Turkish)})"
                    : GameSettings.T("Serbest alan", "Backcountry");
                placeSub = $"{mapTitle}  ·  {spot}  ·  {UiKit.FormatNumber(alt)} m";
            }

            // Left menu card (matches 02_duraklat.png).
            var card = new VisualElement();
            card.AddToClassList("alpine-card");
            card.style.position = Position.Absolute;
            card.style.left = 96;
            card.style.top = 72;
            card.style.width = 480;
            card.style.paddingTop = 26;
            card.style.paddingBottom = 22;
            TrackPointerSurface(card);
            pageHost.Add(card);

            var title = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("DURAKLATILDI", "PAUSED")), extraBold: true);
            title.AddToClassList("screen-title");
            title.style.fontSize = 54;
            card.Add(title);

            var sub = new Label(placeSub);
            sub.AddToClassList("screen-subtitle");
            sub.style.marginBottom = 14;
            card.Add(sub);

            NavItem(card, GameSettings.T("Devam Et", "Resume"), Close, compact: true);
            NavItem(card, GameSettings.T("Dağ Kartı ve Görevler", "Mountain Pass & Goals"), () => MetaHubUi.Open(), compact: true);
            NavItem(card, GameSettings.T("Gardırop", "Wardrobe"), () => { wardrobeFromShop = false; wardrobeSays = ""; Show(Page.Wardrobe); }, compact: true);
            NavItem(card, GameSettings.T("Başlangıca Dön", "Respawn"), () => { Close(); FindAnyObjectByType<RiderMotor>()?.Respawn(); }, compact: true);
            NavItem(card, GameSettings.T("Fotoğraf Modu", "Photo Mode"), EnterPhotoMode, compact: true);

            card.Add(Hairline());

            NavItem(card, GameSettings.T("Ayarlar", "Settings"), () => Show(Page.Settings), compact: true);
            NavItem(card, GameSettings.T("Arkadaşlarla Oyna", "Play With Friends"), () => Show(Page.Online), compact: true);
            NavItem(card, GameSettings.T("İstatistikler", "Statistics"), () => Show(Page.Stats), compact: true);

            card.Add(Hairline());

            NavItem(card, GameSettings.T("Ana Menü", "Main Menu"), () => Show(Page.Start), compact: true, muted: true);
            QuitNavItem(card, GameSettings.T("Oyundan Çık", "Quit Game"), compact: true);

            // Right card 1: "BU İNİŞ" live run telemetry (exact match to 02_duraklat.png).
            var runCard = new VisualElement();
            runCard.AddToClassList("alpine-card");
            runCard.style.position = Position.Absolute;
            runCard.style.left = 620;
            runCard.style.top = 72;
            runCard.style.width = 450;
            runCard.style.paddingTop = 24;
            runCard.style.paddingBottom = 20;
            pageHost.Add(runCard);

            var runHead = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("BU İNİŞ", "THIS RUN")));
            runHead.AddToClassList("hud-label");
            runHead.style.fontSize = 17;
            runHead.style.marginBottom = 10;
            runCard.Add(runHead);

            string speedUnit = GameSettings.Mph ? "mph" : GameSettings.T("km/sa", "km/h");
            float topSpd = GameSettings.ShownSpeed(RunTelemetry.TopSpeedKmh);
            string distStr = RunTelemetry.DistanceMetres >= 1000f
                ? (RunTelemetry.DistanceMetres / 1000f).ToString("0.0", UiKit.Turkish) + " km"
                : Mathf.RoundToInt(RunTelemetry.DistanceMetres).ToString("N0", UiKit.Turkish) + " m";
            int livePts = rider ? rider.Score : RunTelemetry.RunPoints;

            RunStatRow(runCard, GameSettings.T("Süre", "Duration"), RunTelemetry.FormatDuration(RunTelemetry.ElapsedSeconds));
            RunStatRow(runCard, GameSettings.T("En yüksek hız", "Top speed"), $"{Mathf.RoundToInt(topSpd)} {speedUnit}");
            RunStatRow(runCard, GameSettings.T("Mesafe", "Distance"), distStr);
            RunStatRow(runCard, GameSettings.T("Dikey", "Vertical"), $"-{Mathf.RoundToInt(RunTelemetry.VerticalDescentMetres).ToString("N0", UiKit.Turkish)} m");
            RunStatRow(runCard, GameSettings.T("Hava süresi", "Airtime"), RunTelemetry.AirtimeSeconds.ToString("0.0", UiKit.Turkish) + GameSettings.T(" sn", " s"));
            RunStatRow(runCard, GameSettings.T("Puan", "Score"), UiKit.FormatNumber(livePts), isLast: true, highlight: true);

            // Right card 2: Compact Mountain & Map quick overview card (pause -> map flow).
            var mapCard = new VisualElement();
            mapCard.AddToClassList("alpine-card");
            mapCard.style.position = Position.Absolute;
            mapCard.style.left = 620;
            mapCard.style.top = 468;
            mapCard.style.width = 450;
            mapCard.style.paddingTop = 20;
            mapCard.style.paddingBottom = 20;
            pageHost.Add(mapCard);

            var mapHead = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("DAĞ DURUMU", "MOUNTAIN")));
            mapHead.AddToClassList("hud-label");
            mapHead.style.fontSize = 16;
            mapCard.Add(mapHead);

            string skyInfo = env ? $"{SkyState.Name(env.time)}  ·  {SkyState.Name(env.weather)}" : mapTitle;
            var mapMeta = new Label($"{mapTitle}  ·  {skyInfo}");
            mapMeta.style.fontSize = 18;
            mapMeta.style.color = AlpinePalette.Ice;
            mapMeta.style.marginTop = 8;
            mapMeta.style.whiteSpace = WhiteSpace.Normal;
            mapCard.Add(mapMeta);

            var daily = DailyConditions.Today();
            var pass = LiftPassProgression.Evaluate(map);
            var metaLine = new Label($"{LiftPassProgression.TierName(pass.Tier)}  ·  {daily.Title}");
            metaLine.style.fontSize = 18;
            metaLine.style.whiteSpace = WhiteSpace.Normal;
            metaLine.style.color = AlpinePalette.Orange;
            metaLine.style.marginTop = 10;
            metaLine.style.marginBottom = 8;
            mapCard.Add(metaLine);
        }

        void RunStatRow(VisualElement parent, string name, string value, bool isLast = false, bool highlight = false)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.alignItems = Align.Center;
            row.style.height = 46;
            if (!isLast)
            {
                row.style.borderBottomWidth = 1;
                row.style.borderBottomColor = new Color(0.957f, 0.969f, 0.980f, 0.14f);
            }

            var l = new Label(name);
            l.style.fontSize = 18;
            l.style.color = AlpinePalette.Ice;
            row.Add(l);

            var v = UiToolkitHost.UseDisplayFont(new Label(value));
            v.style.fontSize = 26;
            v.style.color = highlight ? AlpinePalette.Orange : AlpinePalette.Snow;
            row.Add(v);
            parent.Add(row);
        }

        // ---------- 03. SETTINGS (Matches 03_ayarlar_*.png) ----------

        void BuildSettings()
        {
            var wrap = new VisualElement();
            wrap.style.position = Position.Absolute;
            wrap.style.left = 96;
            wrap.style.right = 96;
            wrap.style.top = 52;
            wrap.style.bottom = 96;
            TrackPointerSurface(wrap);
            pageHost.Add(wrap);

            // Title row.
            var headRow = new VisualElement();
            headRow.style.flexDirection = FlexDirection.Row;
            headRow.style.justifyContent = Justify.SpaceBetween;
            headRow.style.alignItems = Align.FlexEnd;
            headRow.style.marginBottom = 8;
            wrap.Add(headRow);

            var title = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("AYARLAR", "SETTINGS")), extraBold: true);
            title.AddToClassList("screen-title");
            headRow.Add(title);

            // Tab bar (Görüntü, Ses, Kontroller, Oyun) with orange active underline.
            var tabs = new VisualElement();
            tabs.AddToClassList("settings-tabs");
            wrap.Add(tabs);

            foreach (var group in GameSettings.SettingsGroups)
            {
                var target = group;
                bool active = target == settingsTab;
                var tab = new VisualElement();
                tab.AddToClassList("settings-tab");
                if (active) tab.AddToClassList("settings-tab--active");
                var tl = UiToolkitHost.UseDisplayFont(new Label(GameSettings.GroupName(target)));
                tl.AddToClassList("settings-tab__label");
                tab.Add(tl);
                tab.RegisterCallback<ClickEvent>(_ => SwitchSettingsTab(target, target > settingsTab ? 1 : -1));
                tab.RegisterCallback<PointerEnterEvent>(_ => UiAudio.Play(UiAudio.Cue.Hover));
                tabs.Add(tab);
            }

            // Two-column body: rows on left, contextual live description card on right.
            var body = new VisualElement();
            body.style.flexDirection = FlexDirection.Row;
            body.style.justifyContent = Justify.SpaceBetween;
            body.style.flexGrow = 1;
            wrap.Add(body);

            var rowsCol = new VisualElement();
            rowsCol.style.width = 830;
            body.Add(rowsCol);

            var descCard = new VisualElement();
            descCard.AddToClassList("desc-card");
            descCard.style.alignSelf = Align.FlexStart;
            descCard.style.marginTop = 4;
            body.Add(descCard);

            descTitleLabel = UiToolkitHost.UseDisplayFont(new Label(""));
            descTitleLabel.AddToClassList("desc-card__title");
            descCard.Add(descTitleLabel);

            descBodyLabel = new Label("");
            descBodyLabel.AddToClassList("desc-card__body");
            descCard.Add(descBodyLabel);

            switch (settingsTab)
            {
                case GameSettings.SettingsGroup.Display:
                    BuildDisplayTab(rowsCol);
                    break;
                case GameSettings.SettingsGroup.Audio:
                    BuildAudioTab(rowsCol);
                    break;
                case GameSettings.SettingsGroup.Controls:
                    BuildControlsTab(rowsCol);
                    break;
                case GameSettings.SettingsGroup.Gameplay:
                    BuildGameplayTab(rowsCol);
                    break;
            }

            // Bottom action strip (Reset + Back).
            var actionRow = new VisualElement();
            actionRow.style.flexDirection = FlexDirection.Row;
            actionRow.style.justifyContent = Justify.SpaceBetween;
            actionRow.style.alignItems = Align.Center;
            actionRow.style.marginTop = 10;
            wrap.Add(actionRow);

            var resetGroup = new VisualElement();
            resetGroup.style.flexDirection = FlexDirection.Row;
            resetGroup.style.alignItems = Align.Center;
            actionRow.Add(resetGroup);

            resetBtn = MakeActionButton(GameSettings.T("Varsayılana Dön (R)", "Reset to Defaults (R)"), ArmOrResetSettings, primary: false);
            resetGroup.Add(resetBtn);

            resetPromptLabel = UiToolkitHost.UseBodyBold(new Label(GameSettings.T("Tekrar R: sıfırla", "R again: reset")));
            resetPromptLabel.style.fontSize = UiToolkitHost.ScaledFont(18f);
            resetPromptLabel.style.color = AlpinePalette.Warning;
            resetPromptLabel.style.marginLeft = 18;
            resetPromptLabel.style.display = DisplayStyle.None;
            resetPromptLabel.pickingMode = PickingMode.Ignore;
            resetGroup.Add(resetPromptLabel);

            var backBtn = MakeActionButton(GameSettings.T("Geri", "Back"), () => Show(back), primary: true);
            backBtn.style.minWidth = 180;
            actionRow.Add(backBtn);
        }

        void SetDescription(string title, string body)
        {
            if (descTitleLabel != null) descTitleLabel.text = title.ToUpper(UiKit.Turkish);
            if (descBodyLabel != null) descBodyLabel.text = body;
        }

        void BuildDisplayTab(VisualElement col)
        {
            PickerSetting(col,
                GameSettings.T("Hazır grafik ayarı", "Graphics preset"),
                new[] { GameSettings.T("Düşük", "Low"), GameSettings.T("Orta (M2 Air önerilen)", "Medium (M2 Air recommended)"), GameSettings.T("Yüksek", "High") },
                () => (int)GameSettings.Quality,
                i => GameSettings.Quality = (GameSettings.Graphics)i,
                GameSettings.T("Oyun takılıyorsa düşür.",
                               "Lower this if the game stutters."));

            PickerSetting(col,
                GameSettings.T("Kare hızı sınırı", "Frame rate limit"),
                new[] { "VSync", "30 FPS", "60 FPS", GameSettings.T("Sınırsız", "Unlimited") },
                () => (int)GameSettings.Frames,
                i => GameSettings.Frames = (GameSettings.FrameLimit)i,
                GameSettings.T("Düşük sınır pili korur, bilgisayarı serin tutar.",
                               "A lower limit saves battery and runs cooler."));

            if (GameSettings.CanChooseWindow)
            {
                PickerSetting(col,
                    GameSettings.T("Ekran modu", "Display mode"),
                    new[] { GameSettings.T("Pencereli", "Windowed"), GameSettings.T("Tam ekran", "Fullscreen") },
                    () => GameSettings.Fullscreen ? 1 : 0,
                    i => GameSettings.Fullscreen = i == 1,
                    GameSettings.T("Tam ekran ya da pencere.",
                                   "Fullscreen or windowed."));
            }

            SliderSetting(col,
                GameSettings.T("Görüş açısı (FOV)", "Field of view (FOV)"),
                GameSettings.MinFov, GameSettings.MaxFov, 2f,
                () => GameSettings.FieldOfView,
                v => GameSettings.FieldOfView = v,
                v => Mathf.RoundToInt(v) + "°",
                GameSettings.T("Geniş açı daha hızlı hissettirir.",
                               "Wider feels faster."));

            PickerSetting(col,
                GameSettings.T("Gözlük camı filtresi", "Goggle lens tint"),
                new[] { GameSettings.T("Şeffaf", "Clear"), GameSettings.T("Turuncu (kontrast)", "Amber (contrast)"), GameSettings.T("Pembe (sis)", "Rose (flat light)") },
                () => (int)GameSettings.Lens,
                i => GameSettings.Lens = (GameSettings.GoggleLens)i,
                GameSettings.T("Düz ışıkta tümsekleri seçmeyi kolaylaştırır.",
                               "Makes bumps easier to read in flat light."));

            PickerSetting(col,
                GameSettings.T("Metin boyutu", "Text size"),
                new[] { GameSettings.T("Normal (%100)", "Normal (100%)"), GameSettings.T("Büyük (%112)", "Large (112%)"), GameSettings.T("Çok büyük (%124)", "Extra Large (124%)") },
                () => (int)GameSettings.TextSize,
                i => { GameSettings.TextSize = (GameSettings.TextScaleOption)i; suppressNextTransition = true; BuildPage(); },
                GameSettings.T("Menü ve göstergelerdeki yazı boyutu.",
                               "Size of menu and HUD text."));

            ToggleSetting(col,
                GameSettings.T("Azaltılmış hareket", "Reduce motion"),
                () => GameSettings.ReduceMotion,
                v => GameSettings.ReduceMotion = v,
                GameSettings.T("Menü animasyonlarını kapatır.",
                               "Turns off menu animations."));
        }

        void BuildAudioTab(VisualElement col)
        {
            SliderSetting(col,
                GameSettings.T("Ana ses", "Master volume"),
                0f, 1f, 0.05f,
                () => GameSettings.Volume,
                v => GameSettings.Volume = v,
                v => Mathf.RoundToInt(v * 100f) + "%",
                GameSettings.T("Bütün sesler.",
                               "All sounds."));

            SliderSetting(col,
                GameSettings.T("Efektler", "Sound effects"),
                0f, 1f, 0.05f,
                () => GameSettings.Effects,
                v => GameSettings.Effects = v,
                v => Mathf.RoundToInt(v * 100f) + "%",
                GameSettings.T("Kayak, iniş, motor ve çarpma sesleri.",
                               "Skis, landings, engines and crashes."));

            SliderSetting(col,
                GameSettings.T("Rüzgâr ve ortam", "Wind & ambience"),
                0f, 1f, 0.05f,
                () => GameSettings.Ambience,
                v => GameSettings.Ambience = v,
                v => Mathf.RoundToInt(v * 100f) + "%",
                GameSettings.T("Rüzgâr ve çevre sesleri.",
                               "Wind and mountain sounds."));

            ToggleSetting(col,
                GameSettings.T("Menü sesleri", "Menu sounds"),
                () => GameSettings.UiAudio,
                v => GameSettings.UiAudio = v,
                GameSettings.T("Menülerde tık sesleri.",
                               "Clicks in the menus."));

            ToggleSetting(col,
                GameSettings.T("Ses altyazıları", "Sound captions"),
                () => GameSettings.Subtitles,
                v => GameSettings.Subtitles = v,
                GameSettings.T("Önemli sesleri ekranda yazıyla gösterir.",
                               "Shows captions for important sounds."));
        }

        void BuildControlsTab(VisualElement col)
        {
            SliderSetting(col,
                GameSettings.T("Kamera hassasiyeti", "Camera sensitivity"),
                GameSettings.MinSensitivity, GameSettings.MaxSensitivity, 0.1f,
                () => GameSettings.Sensitivity,
                v => GameSettings.Sensitivity = v,
                v => v.ToString("0.00") + "x",
                GameSettings.T("Fare ve sağ çubukla bakış hızı.",
                               "Look speed for mouse and right stick."));

            ToggleSetting(col,
                GameSettings.T("Y eksenini ters çevir", "Invert Y-axis"),
                () => GameSettings.InvertY,
                v => GameSettings.InvertY = v,
                GameSettings.T("Yukarı itince aşağı bakar.",
                               "Push up to look down."));

            ToggleSetting(col,
                GameSettings.T("Oyun kolu titreşimi", "Gamepad rumble"),
                () => GameSettings.Rumble,
                v => GameSettings.Rumble = v,
                GameSettings.T("Sert iniş, ray ve düşüşlerde titrer.",
                               "Rumbles on hard landings, rails and crashes."));

            // Action row to open full controls overlay (H).
            var row = MakeSettingRowContainer(col, GameSettings.T("Tuş ve oyun kolu listesi", "Key & gamepad bindings"),
                GameSettings.T("Oyundayken H ile de açılır.",
                               "You can also press H while playing."));
            var btn = MakeActionButton(GameSettings.T("Kontrolleri Göster (H)", "View Controls (H)"), () =>
            {
                Close();
                helpFromPause = true;
                PrototypeHud.OpenHelp();
            }, primary: false);
            btn.style.height = 38;
            row.Add(btn);
            RegisterFocus(row, "setting-row--focused", () => { Close(); helpFromPause = true; PrototypeHud.OpenHelp(); },
                onFocus: () => SetDescription(GameSettings.T("Tuş ve oyun kolu listesi", "Key & gamepad bindings"),
                    GameSettings.T("Oyundayken H ile de açılır.",
                                   "You can also press H while playing.")));
        }

        void BuildGameplayTab(VisualElement col)
        {
            PickerSetting(col,
                GameSettings.T("Kamera açısı (F5)", "Camera view (F5)"),
                new[] { GameSettings.T("Takip (arkadan)", "Chase (behind)"), GameSettings.T("Birinci şahıs (kask)", "First person (helmet)") },
                () => FollowCamera.ShowsFirstPerson ? 1 : 0,
                i => FollowCamera.SetFirstPerson(i == 1),
                GameSettings.T("Arkadan ya da kaskın içinden.",
                               "From behind or through your own eyes."));

            ToggleSetting(col,
                GameSettings.T("Ekranda buğu ve kar", "Fog and snow on screen"),
                () => GameSettings.ScreenSnow,
                v => GameSettings.ScreenSnow = v,
                GameSettings.T("Gözlükte buz ve kar birikir. Kapatırsan görüş temiz kalır.",
                               "Frost and snow build up on your goggles. Off keeps the view clear."));

            ToggleSetting(col,
                GameSettings.T("Kamera sarsıntısı", "Camera shake"),
                () => GameSettings.CameraShake,
                v => GameSettings.CameraShake = v,
                GameSettings.T("Hızda ve sert inişlerde sarsılır. Miden bulanıyorsa kapat.",
                               "Shakes at speed and on hard landings. Turn off if it makes you queasy."));

            ToggleSetting(col,
                GameSettings.T("Gözlüğü göster (birinci şahıs)", "Show goggles (first person)"),
                () => GameSettings.GoggleFrame,
                v => GameSettings.GoggleFrame = v,
                GameSettings.T("Birinci şahısta gözlüğün çerçevesi görünür.",
                               "Shows the goggle frame in first person."));

            PickerSetting(col,
                GameSettings.T("HUD görünürlüğü", "HUD visibility"),
                new[] { GameSettings.T("Tam", "Full"), GameSettings.T("Sade", "Minimal"), GameSettings.T("Kapalı (Zen)", "Off (Zen)") },
                () => (int)GameSettings.Hud,
                i => GameSettings.Hud = (GameSettings.HudMode)i,
                GameSettings.T("Sade: sadece hız ve uyarılar. Kapalı: boş ekran.",
                               "Minimal: speed and warnings only. Off: a clean screen."));

            PickerSetting(col,
                GameSettings.T("Bildirimler", "Notices"),
                new[] { GameSettings.T("Tam", "Full"), GameSettings.T("Sade", "Compact"), GameSettings.T("Kapalı", "Off") },
                () => (int)GameSettings.Notices,
                i => GameSettings.Notices = (GameSettings.NoticeMode)i,
                GameSettings.T("Sade: numara ve para tek satır. Kapalı: sadece uyarılar.",
                               "Compact: tricks and coins on one line. Off: warnings only."));

            ToggleSetting(col,
                GameSettings.T("Durunca göstergeler solsun", "Fade HUD when idle"),
                () => GameSettings.AutoFadeHud,
                v => GameSettings.AutoFadeHud = v,
                GameSettings.T("Durunca göstergeler solar.",
                               "The HUD fades when you stop."));

            PickerSetting(col,
                GameSettings.T("Hız birimi", "Speed unit"),
                new[] { GameSettings.T("Metrik (km/sa, m)", "Metric (km/h, m)"), GameSettings.T("İngiliz (mph)", "Imperial (mph)") },
                () => GameSettings.Mph ? 1 : 0,
                i => GameSettings.Mph = i == 1,
                GameSettings.T("Hız ve mesafe birimi.",
                               "Units for speed and distance."));

            PickerSetting(col,
                GameSettings.T("Renk körü modu", "Color-blind mode"),
                new[] { GameSettings.T("Kapalı", "Off"), "Deuteranopia", "Protanopia", "Tritanopia" },
                () => (int)GameSettings.ColorBlind,
                i => GameSettings.ColorBlind = (GameSettings.ColorBlindMode)i,
                GameSettings.T("Pist renklerini ayırt etmeyi kolaylaştırır, simge ekler.",
                               "Easier piste colours, with a shape for each grade."));

            PickerSetting(col,
                GameSettings.T("Dil", "Language"),
                new[] { "Türkçe", "English" },
                () => (int)GameSettings.Lang,
                i => { GameSettings.Lang = (GameSettings.Language)i; suppressNextTransition = true; BuildPage(); },
                GameSettings.T("Oyunun dili.",
                               "Game language."));
        }

        // ---------- 04. STATS ----------

        /// <summary>Who made what; the recordings under CC-BY may only be used with these lines shown.</summary>
        void BuildCredits()
        {
            var card = new VisualElement();
            card.AddToClassList("alpine-card");
            card.style.position = Position.Absolute;
            card.style.left = 140;
            card.style.right = 140;
            card.style.top = 54;
            TrackPointerSurface(card);
            pageHost.Add(card);
            var title = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("EMEĞİ GEÇENLER", "CREDITS")), extraBold: true);
            title.AddToClassList("screen-title");
            title.style.fontSize = 52;
            title.style.marginBottom = 14;
            card.Add(title);
            void Part(string head, params string[] lines)
            {
                var label = UiToolkitHost.UseDisplayFont(new Label(head));
                label.AddToClassList("section-label");
                card.Add(label);
                foreach (var line in lines)
                {
                    var text = new Label(line);
                    text.style.fontSize = 17;
                    text.style.color = AlpinePalette.Snow;
                    text.style.whiteSpace = WhiteSpace.Normal;
                    text.style.marginBottom = 5;
                    card.Add(text);
                }
            }
            Part(GameSettings.T("OYUN", "GAME"), "Yiğit Sarp Avcı");
            Part(GameSettings.T("SES KAYITLARI", "SOUND RECORDINGS"),
                "\"Strong Blizzard\"  ·  ZwelinSounds  ·  freesound.org/s/608281  ·  CC BY 3.0",
                "\"Fr, Ski lift, chairlift arriving at the top\"  ·  Dan_AudioFile  ·  freesound.org/s/631820  ·  CC BY 4.0",
                "\"Fr, Ski lift, drag lift, by the motor\"  ·  Dan_AudioFile  ·  freesound.org/s/631819  ·  CC BY 4.0",
                "\"Bodyfall (Mixed)\"  ·  EvanBoyerman  ·  freesound.org/s/372224  ·  CC BY 3.0",
                GameSettings.T("Kayıtlar kısaltıldı ve döngüye alındı.", "Recordings were trimmed and looped."),
                "BigSoundBank (Joseph Sardin), kyles, mshahen, lwdickens, Sacha.Julien, 21100495  ·  CC0");
            Part(GameSettings.T("MODELLER, DOKULAR, YAZI TİPLERİ", "MODELS, TEXTURES, FONTS"),
                "Poly Haven  ·  Quaternius  ·  MakeHuman  ·  CC0",
                GameSettings.T("Uzak dağlar: AWS Terrain Tiles (Mapzen)  ·  registry.opendata.aws/terrain-tiles", "Distant mountains: AWS Terrain Tiles (Mapzen)  ·  registry.opendata.aws/terrain-tiles"),
                "Barlow, The Barlow Project Authors  ·  SIL Open Font License 1.1");
            var backBtn = MakeActionButton(GameSettings.T("Geri", "Back"), () => Show(Page.Start), primary: true);
            backBtn.style.alignSelf = Align.FlexEnd;
            RegisterFocus(backBtn, "nav-btn--focused", () => Show(Page.Start));
            card.Add(backBtn);
        }

        void BuildStats()
        {
            var card = new VisualElement();
            card.AddToClassList("alpine-card");
            card.style.position = Position.Absolute;
            card.style.left = 140;
            card.style.right = 140;
            card.style.top = 54;
            card.style.bottom = 96;
            card.style.justifyContent = Justify.SpaceBetween;
            TrackPointerSurface(card);
            pageHost.Add(card);

            var topWrap = new VisualElement();
            card.Add(topWrap);

            var kicker = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("KARİYER", "CAREER")));
            kicker.AddToClassList("kicker");
            topWrap.Add(kicker);

            var title = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("İSTATİSTİKLER", "STATISTICS")), extraBold: true);
            title.AddToClassList("screen-title");
            title.style.fontSize = 52;
            title.style.marginBottom = 14;
            topWrap.Add(title);

            string unit = GameSettings.Mph ? "mph" : GameSettings.T("km/sa", "km/h");
            float speed = PlayerStats.TopSpeedKmh * (GameSettings.Mph ? 0.6214f : 1f);
            var culture = UiKit.Turkish;
            string N(float v) => v.ToString("N0", culture);
            string Km(float metres) => metres >= 1000f ? (metres / 1000f).ToString("0.0", culture) + " km" : N(metres) + " m";
            string FormatTime(float seconds)
            {
                int m = Mathf.FloorToInt(seconds / 60f), h = m / 60;
                return h > 0 ? GameSettings.T($"{h} sa {m % 60} dk", $"{h} h {m % 60} min") : GameSettings.T($"{m} dk", $"{m} min");
            }

            // Hero KPI row (4 cards).
            var kpiRow = new VisualElement();
            kpiRow.style.flexDirection = FlexDirection.Row;
            kpiRow.style.justifyContent = Justify.SpaceBetween;
            kpiRow.style.marginBottom = 14;
            topWrap.Add(kpiRow);

            KpiBox(kpiRow, GameSettings.T("EN YÜKSEK HIZ", "TOP SPEED"), $"{N(speed)} {unit}", highlight: false);
            KpiBox(kpiRow, GameSettings.T("İNİLEN YÜKSEKLİK", "VERTICAL SKIED"), Km(PlayerStats.Descent), highlight: false);
            KpiBox(kpiRow, GameSettings.T("TOPLAM PUAN", "TOTAL POINTS"), N(PlayerStats.PointsTotal), highlight: true);
            KpiBox(kpiRow, GameSettings.T("OYUN SÜRESİ", "TIME PLAYED"), FormatTime(PlayerStats.PlayTime), highlight: false, isLast: true);

            // Records 2-column grid.
            var recHead = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("REKORLAR VE ÖZET", "RECORDS & SUMMARY")));
            recHead.AddToClassList("section-label");
            topWrap.Add(recHead);

            StatPairRow(topWrap,
                GameSettings.T("En uzun atlayış", "Longest jump"), PlayerStats.LongestJump.ToString("0.0", culture) + " m",
                GameSettings.T("En uzun havada", "Longest airtime"), PlayerStats.LongestAir.ToString("0.0", culture) + GameSettings.T(" sn", " s"));
            StatPairRow(topWrap,
                GameSettings.T("Atlayış", "Jumps"), N(PlayerStats.Jumps),
                GameSettings.T("Düşme", "Falls"), N(PlayerStats.Falls));
            StatPairRow(topWrap,
                GameSettings.T("Lift binişi", "Lift rides"), N(PlayerStats.LiftRides),
                GameSettings.T("En iyi tur puanı", "Best run points"), N(PlayerStats.BestRunPoints));
            StatPairRow(topWrap,
                GameSettings.T("Kazanılan kar parası", "Coins earned"), N(PlayerStats.Earned),
                GameSettings.T("Harcanan kar parası", "Coins spent"), N(PlayerStats.SpentCoins));

            // Per-sport 4x2 grid.
            var sportHead = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("SPOR BAŞINA SÜRE VE MESAFE", "TIME & DISTANCE PER SPORT")));
            sportHead.AddToClassList("section-label");
            topWrap.Add(sportHead);

            var sports = new (MoveKind kind, string tr, string en)[]
            {
                (MoveKind.Ski, "Kayak", "Ski"), (MoveKind.Snowboard, "Snowboard", "Snowboard"),
                (MoveKind.Walk, "Yürüyüş", "Walking"), (MoveKind.Sled, "Kızak", "Sled"),
                (MoveKind.Horse, "At", "Horse"), (MoveKind.Snowmobile, "Kar motoru", "Snowmobile"),
                (MoveKind.Atv, "ATV", "ATV"), (MoveKind.Car, "Araba", "Car")
            };

            for (int r = 0; r < 2; r++)
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.marginBottom = 8;
                topWrap.Add(row);
                for (int c = 0; c < 4; c++)
                {
                    var s = sports[r * 4 + c];
                    var box = new VisualElement();
                    box.AddToClassList("alpine-subcard");
                    box.style.flexGrow = 1;
                    box.style.flexBasis = 0;
                    box.style.paddingTop = 10;
                    box.style.paddingBottom = 10;
                    box.style.paddingLeft = 14;
                    box.style.paddingRight = 14;
                    if (c < 3) box.style.marginRight = 10;

                    var sn = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T(s.tr, s.en).ToUpper(UiKit.Turkish)));
                    sn.style.fontSize = 15;
                    sn.style.color = AlpinePalette.Orange;
                    box.Add(sn);

                    var sm = UiToolkitHost.UseBodyBold(new Label($"{FormatTime(PlayerStats.TimeIn(s.kind))}  ·  {Km(PlayerStats.DistanceIn(s.kind))}"));
                    sm.style.fontSize = 17;
                    sm.style.color = AlpinePalette.Snow;
                    sm.style.marginTop = 2;
                    box.Add(sm);
                    row.Add(box);
                }
            }

            var bottom = new VisualElement();
            bottom.style.flexDirection = FlexDirection.Row;
            bottom.style.justifyContent = Justify.FlexEnd;
            card.Add(bottom);

            var backBtn = MakeActionButton(GameSettings.T("Geri", "Back"), () => Show(back), primary: true);
            backBtn.style.minWidth = 180;
            bottom.Add(backBtn);
            RegisterFocus(backBtn, "action-btn--focused", () => Show(back));
        }

        void KpiBox(VisualElement parent, string heading, string value, bool highlight, bool isLast = false)
        {
            var box = new VisualElement();
            box.AddToClassList("alpine-subcard");
            box.style.flexGrow = 1;
            box.style.flexBasis = 0;
            box.style.borderTopWidth = 3;
            box.style.borderTopColor = highlight ? AlpinePalette.Orange : new Color(0.663f, 0.788f, 0.910f, 0.45f);
            if (!isLast) box.style.marginRight = 12;

            var v = UiToolkitHost.UseDisplayFont(new Label(value), extraBold: true);
            v.style.fontSize = 36;
            v.style.color = highlight ? AlpinePalette.Orange : AlpinePalette.Snow;
            box.Add(v);

            var h = UiToolkitHost.UseDisplayFont(new Label(heading));
            h.AddToClassList("hud-label");
            h.style.marginTop = 2;
            box.Add(h);
            parent.Add(box);
        }

        void StatPairRow(VisualElement parent, string nA, string vA, string nB, string vB)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.marginBottom = 6;
            parent.Add(row);

            void Cell(string n, string v, bool rightGap)
            {
                var cell = new VisualElement();
                cell.style.flexGrow = 1;
                cell.style.flexBasis = 0;
                cell.style.flexDirection = FlexDirection.Row;
                cell.style.justifyContent = Justify.SpaceBetween;
                cell.style.alignItems = Align.Center;
                cell.style.height = 40;
                cell.style.paddingLeft = 16;
                cell.style.paddingRight = 16;
                UiToolkitHost.SetRadius(cell, 8);
                cell.style.backgroundColor = new Color(1f, 1f, 1f, 0.045f);
                if (rightGap) cell.style.marginRight = 12;

                var nl = new Label(n);
                nl.style.fontSize = 17;
                nl.style.color = AlpinePalette.Ice;
                cell.Add(nl);

                var vl = UiToolkitHost.UseDisplayFont(new Label(v));
                vl.style.fontSize = 22;
                vl.style.color = AlpinePalette.Snow;
                cell.Add(vl);
                row.Add(cell);
            }
            Cell(nA, vA, true);
            Cell(nB, vB, false);
        }

        // ---------- 05. ONLINE ----------

        void BuildOnline()
        {
            var net = NetSession.Instance;
            shownPhase = net.State;

            var card = new VisualElement();
            card.AddToClassList("alpine-card");
            card.style.position = Position.Absolute;
            card.style.width = 760;
            card.style.left = Length.Percent(50);
            card.style.top = 74;
            card.style.translate = new Translate(Length.Percent(-50), 0);
            TrackPointerSurface(card);
            pageHost.Add(card);

            var kicker = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("ÇOK OYUNCULU", "MULTIPLAYER")));
            kicker.AddToClassList("kicker");
            card.Add(kicker);

            var title = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("ARKADAŞLARLA OYNA", "PLAY WITH FRIENDS")), extraBold: true);
            title.AddToClassList("screen-title");
            title.style.fontSize = 50;
            title.style.marginBottom = 14;
            card.Add(title);

            // Profile name card.
            var nameCard = new VisualElement();
            nameCard.AddToClassList("alpine-subcard");
            nameCard.style.flexDirection = FlexDirection.Row;
            nameCard.style.alignItems = Align.Center;
            nameCard.style.justifyContent = Justify.SpaceBetween;
            nameCard.style.marginBottom = 12;
            card.Add(nameCard);

            var nameLbl = new Label(GameSettings.T("Adın", "Your name"));
            nameLbl.style.fontSize = 19;
            nameLbl.style.color = AlpinePalette.Ice;
            nameCard.Add(nameLbl);

            nameField = new TextField { maxLength = NetSession.MaxNameLength, value = NetSession.OwnName };
            nameField.AddToClassList("text-input-field");
            nameField.style.width = 430;
            nameField.RegisterValueChangedCallback(evt => NetSession.OwnName = evt.newValue);
            nameCard.Add(nameField);

            // Session status & code card.
            bool hasCode = NetSession.Online || net.State == NetSession.Phase.Hosting;
            var statusCard = new VisualElement();
            statusCard.AddToClassList("alpine-subcard");
            statusCard.style.marginBottom = 14;
            card.Add(statusCard);

            var statusHead = new VisualElement();
            statusHead.style.flexDirection = FlexDirection.Row;
            statusHead.style.alignItems = Align.Center;
            statusCard.Add(statusHead);

            var dot = new VisualElement();
            dot.style.width = 10;
            dot.style.height = 10;
            UiToolkitHost.SetRadius(dot, 5);
            dot.style.marginRight = 10;
            dot.style.backgroundColor = NetSession.Online ? AlpinePalette.Success : hasCode ? AlpinePalette.Orange : AlpinePalette.Slate;
            statusHead.Add(dot);

            var statusLbl = new Label(net.Status);
            statusLbl.style.fontSize = 19;
            statusLbl.style.color = AlpinePalette.Snow;
            statusHead.Add(statusLbl);

            Label codeLbl = null;
            if (hasCode)
            {
                var codeTray = new VisualElement();
                codeTray.style.backgroundColor = new Color(0.03f, 0.05f, 0.09f, 0.90f);
                UiToolkitHost.SetRadius(codeTray, 10);
                codeTray.style.paddingTop = 10;
                codeTray.style.paddingBottom = 10;
                codeTray.style.marginTop = 10;
                codeTray.style.alignItems = Align.Center;
                statusCard.Add(codeTray);

                codeLbl = UiToolkitHost.UseDisplayFont(new Label(net.Code), extraBold: true);
                codeLbl.style.fontSize = 48;
                codeLbl.style.color = AlpinePalette.Orange;
                codeLbl.style.letterSpacing = 6;
                codeTray.Add(codeLbl);
            }

            var playersLbl = new Label("");
            playersLbl.style.fontSize = 16;
            playersLbl.style.color = AlpinePalette.Ice;
            playersLbl.style.marginTop = 8;
            statusCard.Add(playersLbl);

            int shownPlayers = -1, shownNames = -1;
            string shownStatus = null, shownCode = null;
            refreshers.Add(() =>
            {
                string st = net.Status;
                if (st != shownStatus) { shownStatus = st; statusLbl.text = st; }
                if (codeLbl != null)
                {
                    string c = NetSession.Online || net.State == NetSession.Phase.Hosting ? net.Code : "";
                    if (c != shownCode) { shownCode = c; codeLbl.text = c; }
                }
                int count = NetSession.Online ? net.Players : 0;
                int ver = NetSession.NamesVersion;
                if (count == shownPlayers && ver == shownNames) return;
                shownPlayers = count;
                shownNames = ver;
                if (count <= 0) { playersLbl.text = ""; return; }
                var list = new List<string>(count) { NetSession.NameOf(NetSession.LocalId) };
                foreach (var id in net.Others.Keys) list.Add(NetSession.NameOf(id));
                playersLbl.text = GameSettings.T($"{count} oyuncu", $"{count} players") + "  ·  " + string.Join(", ", list);
            });

            if (NetSession.Online)
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.marginBottom = 14;
                card.Add(row);

                var copyBtn = MakeActionButton(GameSettings.T("Kodu Kopyala", "Copy Code"), () =>
                {
                    GUIUtility.systemCopyBuffer = net.Code;
                    UiToast.Show(GameSettings.T("Davet kodu kopyalandı", "Invite code copied"), ToastKind.Success, 2.2f);
                }, primary: true);
                copyBtn.style.flexGrow = 1;
                copyBtn.style.marginRight = 12;
                row.Add(copyBtn);
                RegisterFocus(copyBtn, "action-btn--focused", () =>
                {
                    GUIUtility.systemCopyBuffer = net.Code;
                    UiToast.Show(GameSettings.T("Davet kodu kopyalandı", "Invite code copied"), ToastKind.Success, 2.2f);
                });

                var leaveBtn = MakeActionButton(GameSettings.T("Oyundan Ayrıl", "Leave Game"), () =>
                {
                    if (nameField != null) NetSession.OwnName = nameField.value;
                    net.Leave();
                    suppressNextTransition = true;
                    BuildPage();
                }, primary: false, danger: true);
                leaveBtn.style.flexGrow = 1;
                row.Add(leaveBtn);
                RegisterFocus(leaveBtn, "action-btn--focused", () =>
                {
                    if (nameField != null) NetSession.OwnName = nameField.value;
                    net.Leave();
                    suppressNextTransition = true;
                    BuildPage();
                });
            }
            else
            {
                bool starting = net.State == NetSession.Phase.Starting;

                var hostCard = new VisualElement();
                hostCard.AddToClassList("alpine-subcard");
                hostCard.style.marginBottom = 12;
                card.Add(hostCard);

                var hh = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("ODA KUR", "HOST SESSION")));
                hh.AddToClassList("hud-label");
                hh.style.color = AlpinePalette.Orange;
                hh.style.marginBottom = 8;
                hostCard.Add(hh);

                Action doHost = () =>
                {
                    if (starting) return;
                    if (nameField != null) NetSession.OwnName = nameField.value;
                    net.Host();
                    suppressNextTransition = true;
                    BuildPage();
                };
                var hostBtn = MakeActionButton(GameSettings.T("Oyun Kur", "Host Game"), doHost, primary: true);
                hostBtn.SetEnabled(!starting);
                hostCard.Add(hostBtn);
                RegisterFocus(hostBtn, "action-btn--focused", doHost);

                var joinCard = new VisualElement();
                joinCard.AddToClassList("alpine-subcard");
                joinCard.style.marginBottom = 14;
                card.Add(joinCard);

                var jh = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("DAVET KODUYLA KATIL", "JOIN WITH INVITE CODE")));
                jh.AddToClassList("hud-label");
                jh.style.marginBottom = 8;
                joinCard.Add(jh);

                var joinRow = new VisualElement();
                joinRow.style.flexDirection = FlexDirection.Row;
                joinRow.style.alignItems = Align.Center;
                joinCard.Add(joinRow);

                codeField = new TextField { maxLength = 12, value = "" };
                codeField.AddToClassList("text-input-field");
                codeField.AddToClassList("code-input-field");
                codeField.style.flexGrow = 1;
                codeField.style.marginRight = 12;
                codeField.RegisterValueChangedCallback(evt =>
                {
                    string clean = evt.newValue.ToUpperInvariant();
                    if (clean != evt.newValue) codeField.SetValueWithoutNotify(clean);
                });
                joinRow.Add(codeField);

                Action doJoin = () =>
                {
                    if (starting) return;
                    if (nameField != null) NetSession.OwnName = nameField.value;
                    net.Join(codeField != null ? codeField.value : "");
                    suppressNextTransition = true;
                    BuildPage();
                };
                var joinBtn = MakeActionButton(GameSettings.T("Katıl", "Join"), doJoin, primary: true);
                joinBtn.style.minWidth = 150;
                joinBtn.SetEnabled(!starting);
                joinRow.Add(joinBtn);
                RegisterFocus(joinBtn, "action-btn--focused", doJoin);
            }

            var bottom = new VisualElement();
            bottom.style.flexDirection = FlexDirection.Row;
            bottom.style.justifyContent = Justify.FlexEnd;
            card.Add(bottom);

            var backBtn = MakeActionButton(GameSettings.T("Geri", "Back"), () => Show(back), primary: false);
            backBtn.style.minWidth = 170;
            bottom.Add(backBtn);
            RegisterFocus(backBtn, "action-btn--focused", () => Show(back));
        }

        // ---------- Footer Hints (Device-Aware Keyboard / Gamepad) ----------

        void RebuildFooter()
        {
            if (footerBar == null) return;
            footerBar.Clear();
            if (page == Page.Closed) return;

            bool pad = PadNav.UsingPad;
            var left = new VisualElement();
            left.AddToClassList("hint-group");
            footerBar.Add(left);

            var right = new VisualElement();
            right.AddToClassList("hint-group");
            footerBar.Add(right);

            switch (page)
            {
                case Page.Start:
                    left.Add(UiToolkitHost.MakeHintItem(pad ? "D-Pad" : "W / S", GameSettings.T("Gezin", "Navigate")));
                    left.Add(UiToolkitHost.MakeHintItem(pad ? "A" : "Enter", GameSettings.T("Seç", "Select")));
                    if (startFromPause)
                        left.Add(UiToolkitHost.MakeHintItem(pad ? "B" : "Esc", GameSettings.T("Geri", "Back")));
                    break;

                case Page.Pause:
                    left.Add(UiToolkitHost.MakeHintItem(pad ? "B / Start" : "Esc", GameSettings.T("Devam", "Resume")));
                    left.Add(UiToolkitHost.MakeHintItem(pad ? "A" : "Enter", GameSettings.T("Seç", "Select")));
                    break;

                case Page.Settings:
                    left.Add(UiToolkitHost.MakeHintItem(pad ? "LB / RB" : "Q / E", GameSettings.T("Sekme", "Tab")));
                    left.Add(UiToolkitHost.MakeHintItem(pad ? "D-Pad" : "A / D", GameSettings.T("Değiştir", "Adjust")));
                    left.Add(UiToolkitHost.MakeHintItem(pad ? "B" : "Esc", GameSettings.T("Geri", "Back")));
                    break;

                case Page.Wardrobe:
                    left.Add(UiToolkitHost.MakeHintItem(pad ? "Sağ Çubuk" : "Q / E", GameSettings.T("Döndür", "Rotate")));
                    left.Add(UiToolkitHost.MakeHintItem(pad ? "A" : "Enter", GameSettings.T("Giy / Seç", "Equip")));
                    left.Add(UiToolkitHost.MakeHintItem(pad ? "B" : "Esc", GameSettings.T("Kaydet ve çık", "Save & exit")));
                    break;

                default:
                    left.Add(UiToolkitHost.MakeHintItem(pad ? "B" : "Esc", GameSettings.T("Geri", "Back")));
                    break;
            }
        }

        // ---------- Reusable Modern Control Builders ----------

        void TrackPointerSurface(VisualElement surface)
        {
            surface.pickingMode = PickingMode.Position;
            surface.RegisterCallback<PointerEnterEvent>(_ => pointerOverUi = true);
            surface.RegisterCallback<PointerLeaveEvent>(_ => pointerOverUi = false);
        }

        VisualElement Hairline()
        {
            var line = new VisualElement { pickingMode = PickingMode.Ignore };
            line.AddToClassList("hairline");
            return line;
        }

        VisualElement NavItem(VisualElement parent, string text, Action onClick, string meta = null, bool compact = false, bool muted = false, bool danger = false)
        {
            var btn = new VisualElement();
            btn.AddToClassList("nav-btn");
            if (compact) btn.AddToClassList("nav-btn--compact");
            if (muted) btn.AddToClassList("nav-btn--muted");
            if (danger) btn.AddToClassList("nav-btn--danger");

            var lbl = UiToolkitHost.UseDisplayFont(new Label(text));
            lbl.AddToClassList("nav-btn__label");
            lbl.style.fontSize = UiToolkitHost.ScaledFont(compact ? 25f : 31f);
            lbl.pickingMode = PickingMode.Ignore;
            btn.Add(lbl);

            if (!string.IsNullOrEmpty(meta))
            {
                var ml = new Label(meta);
                ml.AddToClassList("nav-btn__meta");
                ml.pickingMode = PickingMode.Ignore;
                btn.Add(ml);
            }

            btn.RegisterCallback<ClickEvent>(_ => { UiAudio.Play(UiAudio.Cue.Click); onClick(); });
            RegisterFocus(btn, "nav-btn--focused", onClick);
            parent.Add(btn);
            return btn;
        }

        void QuitNavItem(VisualElement parent, string label, bool compact = false)
        {
            VisualElement row = null;
            Label textLbl = null;
            Action act = () => ArmOrQuit(row, textLbl, label);

            row = new VisualElement();
            row.AddToClassList("nav-btn");
            row.AddToClassList("nav-btn--muted");
            row.AddToClassList("nav-btn--danger");
            if (compact) row.AddToClassList("nav-btn--compact");

            textLbl = UiToolkitHost.UseDisplayFont(new Label(label));
            textLbl.AddToClassList("nav-btn__label");
            textLbl.style.fontSize = UiToolkitHost.ScaledFont(compact ? 25f : 31f);
            textLbl.pickingMode = PickingMode.Ignore;
            row.Add(textLbl);

            row.RegisterCallback<ClickEvent>(_ => { UiAudio.Play(UiAudio.Cue.Click); act(); });
            RegisterFocus(row, "nav-btn--focused", act);
            parent.Add(row);
        }

        VisualElement MakeActionButton(string text, Action onClick, bool primary, bool danger = false)
        {
            var btn = new VisualElement();
            btn.AddToClassList("action-btn");
            if (primary) btn.AddToClassList("action-btn--primary");
            if (danger) btn.AddToClassList("action-btn--danger");

            var lbl = UiToolkitHost.UseBodyBold(new Label(text));
            lbl.AddToClassList("action-btn__label");
            lbl.pickingMode = PickingMode.Ignore;
            btn.Add(lbl);

            btn.RegisterCallback<ClickEvent>(_ => { UiAudio.Play(UiAudio.Cue.Click); onClick(); });
            btn.RegisterCallback<PointerEnterEvent>(_ => UiAudio.Play(UiAudio.Cue.Hover));
            return btn;
        }

        VisualElement MakeSettingRowContainer(VisualElement parent, string label, string description)
        {
            var row = new VisualElement();
            row.AddToClassList("setting-row");

            var lbl = new Label(label);
            lbl.AddToClassList("setting-row__label");
            lbl.style.fontSize = UiToolkitHost.ScaledFont(20f);
            lbl.pickingMode = PickingMode.Ignore;
            row.Add(lbl);

            parent.Add(row);
            return row;
        }

        void PickerSetting(VisualElement parent, string label, string[] options, Func<int> get, Action<int> set, string description)
        {
            var row = MakeSettingRowContainer(parent, label, description);
            var ctrl = new VisualElement();
            ctrl.AddToClassList("setting-row__control");
            row.Add(ctrl);

            var leftBtn = new VisualElement();
            leftBtn.AddToClassList("picker-arrow");
            var leftLbl = new Label("<");
            leftLbl.AddToClassList("picker-arrow__label");
            leftLbl.pickingMode = PickingMode.Ignore;
            leftBtn.Add(leftLbl);

            var valLbl = UiToolkitHost.UseBodyBold(new Label(""));
            valLbl.AddToClassList("picker-value");
            valLbl.style.fontSize = UiToolkitHost.ScaledFont(20f);
            valLbl.pickingMode = PickingMode.Ignore;

            var rightBtn = new VisualElement();
            rightBtn.AddToClassList("picker-arrow");
            var rightLbl = new Label(">");
            rightLbl.AddToClassList("picker-arrow__label");
            rightLbl.pickingMode = PickingMode.Ignore;
            rightBtn.Add(rightLbl);

            ctrl.Add(leftBtn);
            ctrl.Add(valLbl);
            ctrl.Add(rightBtn);

            void Refresh()
            {
                int idx = Mathf.Clamp(get(), 0, options.Length - 1);
                valLbl.text = options[idx];
            }

            void Step(int dir)
            {
                int next = (get() + dir + options.Length) % options.Length;
                set(next);
                Refresh();
            }

            leftBtn.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); UiAudio.Play(UiAudio.Cue.Click); Step(-1); });
            rightBtn.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); UiAudio.Play(UiAudio.Cue.Click); Step(1); });
            row.RegisterCallback<ClickEvent>(_ => { UiAudio.Play(UiAudio.Cue.Click); Step(1); });

            Refresh();
            refreshers.Add(Refresh);
            RegisterFocus(row, "setting-row--focused", () => Step(1), Step, () => SetDescription(label, description));
        }

        void ToggleSetting(VisualElement parent, string label, Func<bool> get, Action<bool> set, string description)
        {
            var row = MakeSettingRowContainer(parent, label, description);
            var wrap = new VisualElement();
            wrap.AddToClassList("toggle-wrap");
            row.Add(wrap);

            var pill = new VisualElement();
            pill.AddToClassList("toggle-pill");
            pill.pickingMode = PickingMode.Ignore;
            var thumb = new VisualElement { pickingMode = PickingMode.Ignore };
            thumb.AddToClassList("toggle-thumb");
            pill.Add(thumb);
            wrap.Add(pill);

            var stateLbl = new Label("");
            stateLbl.AddToClassList("toggle-state");
            stateLbl.pickingMode = PickingMode.Ignore;
            wrap.Add(stateLbl);

            void Refresh()
            {
                bool on = get();
                pill.EnableInClassList("toggle-pill--on", on);
                stateLbl.text = on ? GameSettings.T("Açık", "On") : GameSettings.T("Kapalı", "Off");
                stateLbl.style.color = on ? AlpinePalette.Snow : AlpinePalette.Slate;
            }

            void Flip()
            {
                set(!get());
                Refresh();
            }

            row.RegisterCallback<ClickEvent>(_ => { UiAudio.Play(UiAudio.Cue.Click); Flip(); });
            Refresh();
            refreshers.Add(Refresh);
            RegisterFocus(row, "setting-row--focused", Flip, dir => { set(dir > 0); Refresh(); }, () => SetDescription(label, description));
        }

        void SliderSetting(VisualElement parent, string label, float min, float max, float step, Func<float> get, Action<float> set, Func<float, string> format, string description)
        {
            var row = MakeSettingRowContainer(parent, label, description);
            var wrap = new VisualElement();
            wrap.AddToClassList("slider-wrap");
            row.Add(wrap);

            var hit = new VisualElement();
            hit.AddToClassList("slider-hit");
            wrap.Add(hit);

            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.AddToClassList("slider-track");
            hit.Add(track);

            var fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("slider-fill");
            track.Add(fill);

            var thumb = new VisualElement { pickingMode = PickingMode.Ignore };
            thumb.AddToClassList("slider-thumb");
            track.Add(thumb);

            var readout = UiToolkitHost.UseDisplayFont(new Label(""));
            readout.AddToClassList("slider-readout");
            readout.pickingMode = PickingMode.Ignore;
            wrap.Add(readout);

            void Refresh()
            {
                float v = Mathf.Clamp(get(), min, max);
                float pct = Mathf.InverseLerp(min, max, v) * 100f;
                fill.style.width = Length.Percent(pct);
                thumb.style.left = Length.Percent(pct);
                readout.text = format(v);
            }

            void SetFromPointer(float localX)
            {
                float w = Mathf.Max(1f, hit.resolvedStyle.width);
                float t = Mathf.Clamp01(localX / w);
                set(Mathf.Lerp(min, max, t));
                Refresh();
            }

            bool dragging = false;
            hit.RegisterCallback<PointerDownEvent>(e =>
            {
                dragging = true;
                hit.CapturePointer(e.pointerId);
                SetFromPointer(e.localPosition.x);
                UiAudio.Play(UiAudio.Cue.Click);
            });
            hit.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (dragging) SetFromPointer(e.localPosition.x);
            });
            hit.RegisterCallback<PointerUpEvent>(e =>
            {
                if (!dragging) return;
                dragging = false;
                if (hit.HasPointerCapture(e.pointerId)) hit.ReleasePointer(e.pointerId);
            });

            Refresh();
            refreshers.Add(Refresh);
            RegisterFocus(row, "setting-row--focused", null, dir =>
            {
                set(Mathf.Clamp(get() + dir * step, min, max));
                Refresh();
            }, () => SetDescription(label, description));
        }

        // ---------- Helpers & Turkish Grammar ----------

        /// <summary>Turkish "-da/-de" by the word's last vowel: Akdoruk'ta, Zirve'de.</summary>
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


        void ArmOrQuit(VisualElement row, Label label, string idle)
        {
            if (Time.unscaledTime < quitArmedUntil && quitLabel != null) { Quit(); return; }
            quitArmedUntil = Time.unscaledTime + QuitArmSeconds;
            quitRow = row;
            quitLabel = label;
            quitIdleText = idle;
            quitRow?.AddToClassList("nav-btn--armed");
            if (quitLabel != null) quitLabel.text = GameSettings.T("Emin misin? Tekrar bas", "Sure? Press again");
        }

        void DisarmQuit()
        {
            if (quitLabel != null && quitIdleText != null) quitLabel.text = quitIdleText;
            quitRow?.RemoveFromClassList("nav-btn--armed");
            quitRow = null;
            quitLabel = null;
            quitArmedUntil = 0f;
        }

        void ArmOrResetSettings()
        {
            if (resetArmedUntil > 0f && Time.unscaledTime < resetArmedUntil)
            {
                DisarmReset();
                GameSettings.ResetAll();
                FollowCamera.Fpv = false;
                UiToast.Show(GameSettings.T("Ayarlar sıfırlandı", "Settings reset"), ToastKind.Info, 2.4f);
                suppressNextTransition = true;
                BuildPage();
                return;
            }
            resetArmedUntil = Time.unscaledTime + ResetArmSeconds;
            resetBtn?.AddToClassList("action-btn--danger");
            if (resetPromptLabel != null)
            {
                resetPromptLabel.text = GameSettings.T("Tekrar R: sıfırla", "R again: reset");
                resetPromptLabel.style.display = DisplayStyle.Flex;
            }
        }

        void DisarmReset()
        {
            resetBtn?.RemoveFromClassList("action-btn--danger");
            if (resetPromptLabel != null) resetPromptLabel.style.display = DisplayStyle.None;
            resetArmedUntil = 0f;
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
