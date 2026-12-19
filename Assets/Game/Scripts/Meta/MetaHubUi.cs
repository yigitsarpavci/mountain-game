using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Mountain
{
    /// <summary>
    /// Auto-spawns the lightweight Meta systems (Challenges, Route Markers, Ghost Replay,
    /// Photo Studio, Meta HUD & Pause Hub) on every gameplay scene without requiring scene rebuilds.
    /// </summary>
    public static class MetaBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Watch()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!UnityEngine.Object.FindAnyObjectByType<RiderMotor>()) return;
            if (UnityEngine.Object.FindAnyObjectByType<MetaHubUi>()) return;
            var go = new GameObject("Meta Systems",
                typeof(RunChallengeRunner),
                typeof(RouteMarkerSystem),
                typeof(GhostRunSystem),
                typeof(PhotoStudio),
                typeof(MetaHubUi));
            SceneManager.MoveGameObjectToScene(go, scene);
        }
    }

    /// <summary>
    /// Renders:
    /// 1. A compact, zero-allocation top-right in-game Meta HUD strip (Daily Goal / Pinned Challenge
    ///    progress, live Ghost split delta, and Session Marker status — auto-hidden in Minimal/Zen/menus).
    /// 2. The 3-tab Alpine Meta Hub modal opened from the Pause menu (Challenges & Daily Goals,
    ///    Daily Conditions & Ghost, Alpine Lift Pass progression).
    /// </summary>
    [DefaultExecutionOrder(-60)]    // consumes Esc before GameMenu (-50)
    public class MetaHubUi : MonoBehaviour
    {
        public enum Tab { Challenges = 0, DailyAndGhost = 1, LiftPass = 2 }

        public static MetaHubUi Instance { get; private set; }
        public static bool IsOpen => Instance && Instance.modalOpen;
        public static int ClosedFrame { get; private set; } = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            ClosedFrame = -1;
        }

        UIDocument hudDoc, modalDoc;
        VisualElement hudRoot, goalCard, goalBarFill, ghostCard, markerPill;
        Label goalKickerLbl, goalTitleLbl, goalValLbl, ghostTitleLbl, ghostDeltaLbl, markerLbl;

        VisualElement modalRoot, modalBody;
        Tab activeTab = Tab.Challenges;
        bool modalOpen;
        int cachedDayKey;

        CachedText<int> goalStamp, ghostStamp;
        CachedText<bool> markerCache;
        GameSettings.Language lastLang;

        void Awake()
        {
            Instance = this;
            cachedDayKey = DailyConditions.DayKeyFor(DateTime.Now.Date);
            lastLang = GameSettings.Lang;
            BuildHudStrip();
            BuildModal();
            GameSettings.Changed += OnSettingsChanged;
        }

        void OnDestroy()
        {
            GameSettings.Changed -= OnSettingsChanged;
            if (Instance == this) Instance = null;
        }

        void OnSettingsChanged()
        {
            if (hudRoot != null) UiToolkitHost.ApplyAccessibility(hudRoot);
            if (modalRoot != null) UiToolkitHost.ApplyAccessibility(modalRoot);
            if (GameSettings.Lang != lastLang)
            {
                lastLang = GameSettings.Lang;
                goalStamp = default;
                ghostStamp = default;
                markerCache = default;
                if (modalOpen) RebuildModalContent();
            }
        }

        public static void Open(Tab tab = Tab.Challenges)
        {
            if (!Instance) return;
            Instance.OpenModal(tab);
        }

        public static void CloseIfOpen()
        {
            if (Instance && Instance.modalOpen) Instance.CloseModal();
        }

        void OpenModal(Tab tab)
        {
            activeTab = tab;
            modalOpen = true;
            UiAudio.Play(UiAudio.Cue.Click);
            if (modalRoot != null) modalRoot.style.display = DisplayStyle.Flex;
            GameMenu.Cover(true);
            RebuildModalContent();
        }

        void CloseModal()
        {
            if (!modalOpen) return;
            modalOpen = false;
            ClosedFrame = Time.frameCount;
            UiAudio.Play(UiAudio.Cue.Back);
            if (modalRoot != null) modalRoot.style.display = DisplayStyle.None;
            GameMenu.Cover(false);
        }

        void Update()
        {
            if (modalOpen)
            {
                var kb = Keyboard.current;
                var pad = Gamepad.current;
                bool close = (kb != null && kb.escapeKey.wasPressedThisFrame)
                             || (pad != null && pad.buttonEast.wasPressedThisFrame);
                if (close)
                {
                    CloseModal();
                    return;
                }
                int delta = 0;
                if (kb != null)
                {
                    if (kb.qKey.wasPressedThisFrame) delta = -1;
                    else if (kb.eKey.wasPressedThisFrame) delta = 1;
                }
                if (delta == 0 && pad != null)
                {
                    if (pad.leftShoulder.wasPressedThisFrame) delta = -1;
                    else if (pad.rightShoulder.wasPressedThisFrame) delta = 1;
                }
                if (delta != 0)
                {
                    activeTab = (Tab)(((int)activeTab + delta + 3) % 3);
                    UiAudio.Play(UiAudio.Cue.Tab);
                    RebuildModalContent();
                }
            }

            UpdateHudStrip();
        }

        // ---------- Compact In-Game Meta HUD Strip (Zero Per-Frame Allocations) ----------

        VisualElement stripWrap;

        void UpdateHudStrip()
        {
            if (hudRoot == null) return;
            // Sit under the map/weather card (it grows with the weather line), never on top of it.
            if (stripWrap != null && PrototypeHud.CondCardBottom > 0f)
                stripWrap.style.top = Mathf.Max(114f, PrototypeHud.CondCardBottom + 12f);
            bool show = !modalOpen
                        && !RadialWheel.IsOpen
                        && !GameMenu.IsOpen
                        && !GameMenu.PhotoModeActive
                        && !MapView.IsOpen
                        && !PrototypeHud.HelpOpen
                        && !InteractionSystem.MenuOpen
                        && GameSettings.Hud == GameSettings.HudMode.Full;

            if (!show)
            {
                if (hudRoot.style.display != DisplayStyle.None) hudRoot.style.display = DisplayStyle.None;
                return;
            }
            if (hudRoot.style.display == DisplayStyle.None) hudRoot.style.display = DisplayStyle.Flex;

            // 1. Live Ghost Split card (priority when a ghost is active).
            bool ghostLive = GhostRunSystem.Playing;
            if (ghostLive)
            {
                ghostCard.style.display = DisplayStyle.Flex;
                goalCard.style.display = DisplayStyle.None;
                int tenth = GhostRunSystem.HasLiveSplit ? Mathf.RoundToInt(GhostRunSystem.LiveSplitDelta * 10f) : 99999;
                if (ghostStamp.Stale(tenth))
                {
                    ghostTitleLbl.text = string.IsNullOrEmpty(GhostRunSystem.ActiveGhostLabel)
                        ? GameSettings.T("HAYALET", "GHOST")
                        : GhostRunSystem.ActiveGhostLabel.ToUpper(UiKit.Turkish);
                    if (GhostRunSystem.HasLiveSplit)
                    {
                        float d = tenth * 0.1f;
                        string sign = d <= 0f ? "-" : "+";
                        ghostStamp.Text = $"{sign}{Mathf.Abs(d):0.0} " + GameSettings.T("sn", "s");
                        ghostDeltaLbl.text = ghostStamp.Text;
                        ghostDeltaLbl.style.color = d <= 0f ? AlpinePalette.Success : AlpinePalette.Warning;
                    }
                    else
                    {
                        ghostStamp.Text = GameSettings.T("Oynatılıyor (F6)", "Playing (F6)");
                        ghostDeltaLbl.text = ghostStamp.Text;
                        ghostDeltaLbl.style.color = AlpinePalette.Ice;
                    }
                }
            }
            else
            {
                ghostCard.style.display = DisplayStyle.None;
                UpdateGoalStrip();
            }

            // 2. Session drop-in marker indicator pill.
            bool hasMarker = RouteMarkerSystem.HasSessionMarker;
            if (markerCache.Stale(hasMarker))
            {
                markerCache.Text = hasMarker ? GameSettings.T("F3 · İşarete dön", "F3 · Back to marker") : "";
                markerPill.style.display = hasMarker ? DisplayStyle.Flex : DisplayStyle.None;
                if (hasMarker) markerLbl.text = markerCache.Text;
            }
        }

        void UpdateGoalStrip()
        {
            var map = MountainShape.Map;
            var mapId = map != null ? map.Id : MapId.Zirve;
            int pinned = RunChallenges.PinnedChallengeIndex;

            if (pinned >= 0 && pinned < RunChallenges.Catalog.Length)
            {
                goalCard.style.display = DisplayStyle.Flex;
                var def = RunChallenges.Catalog[pinned];
                var medal = RunChallenges.EarnedMedal(mapId, def.Id);
                float cur = RunChallenges.Live.ValueOf(def.Metric);
                float target = def.NextTarget(medal);
                float ratio = def.LowerIsBetter
                    ? (cur > 0f ? Mathf.Clamp01(target / Mathf.Max(cur, 0.1f)) : 0f)
                    : Mathf.Clamp01(cur / Mathf.Max(target, 0.01f));
                int stamp = pinned * 100000 + (int)medal * 10000 + Mathf.RoundToInt(cur * 10f);
                if (goalStamp.Stale(stamp))
                {
                    goalKickerLbl.text = GameSettings.T("TAKİPTEKİ GÖREV", "PINNED CHALLENGE");
                    goalTitleLbl.text = def.Title;
                    goalStamp.Text = $"{def.FormatValue(cur)} / {def.FormatValue(target)}";
                    goalValLbl.text = goalStamp.Text;
                    goalBarFill.style.width = Length.Percent(ratio * 100f);
                }
                return;
            }

            int dailyIdx = RunChallenges.NextUnfinishedDailyIndex(cachedDayKey);
            if (dailyIdx < 0)
            {
                goalCard.style.display = DisplayStyle.None;
                return;
            }

            goalCard.style.display = DisplayStyle.Flex;
            var goal = RunChallenges.GoalsForDay(cachedDayKey)[dailyIdx];
            float liveVal = RunChallenges.Live.ValueOf(goal.Metric);
            float pct = Mathf.Clamp01(liveVal / Mathf.Max(goal.Target, 0.01f));
            int dStamp = 500000 + dailyIdx * 10000 + Mathf.RoundToInt(liveVal * 10f);
            if (goalStamp.Stale(dStamp))
            {
                goalKickerLbl.text = GameSettings.T("GÜNÜN HEDEFİ", "DAILY GOAL");
                goalTitleLbl.text = goal.Title;
                goalStamp.Text = $"{Mathf.RoundToInt(pct * 100f)}%";
                goalValLbl.text = goalStamp.Text;
                goalBarFill.style.width = Length.Percent(pct * 100f);
            }
        }

        void BuildHudStrip()
        {
            hudDoc = UiToolkitHost.CreateDocument(transform, "Meta HUD Strip", 105f);
            hudRoot = hudDoc.rootVisualElement;
            hudRoot.AddToClassList("root-layer");
            hudRoot.pickingMode = PickingMode.Ignore;

            var wrap = stripWrap = new VisualElement { pickingMode = PickingMode.Ignore };
            wrap.style.position = Position.Absolute;
            wrap.style.right = 40;
            wrap.style.top = 114;
            wrap.style.width = 276;
            wrap.style.alignItems = Align.FlexEnd;
            hudRoot.Add(wrap);

            // Goal card.
            goalCard = new VisualElement { pickingMode = PickingMode.Ignore };
            goalCard.AddToClassList("hud-bare");
            goalCard.style.width = 276;
            goalCard.style.paddingTop = 10;
            goalCard.style.paddingBottom = 10;
            goalCard.style.paddingLeft = 14;
            goalCard.style.paddingRight = 14;
            goalCard.style.display = DisplayStyle.None;
            wrap.Add(goalCard);

            var topRow = new VisualElement { pickingMode = PickingMode.Ignore };
            topRow.style.flexDirection = FlexDirection.Row;
            topRow.style.justifyContent = Justify.SpaceBetween;
            topRow.style.alignItems = Align.Center;
            goalCard.Add(topRow);

            goalKickerLbl = UiToolkitHost.UseDisplayFont(new Label(""));
            goalKickerLbl.AddToClassList("hud-label");
            goalKickerLbl.style.fontSize = 12;
            topRow.Add(goalKickerLbl);

            goalValLbl = UiToolkitHost.UseBodyBold(new Label("0%"));
            goalValLbl.style.fontSize = 13;
            goalValLbl.style.color = AlpinePalette.Orange;
            topRow.Add(goalValLbl);

            goalTitleLbl = UiToolkitHost.UseBodyBold(new Label(""));
            goalTitleLbl.style.fontSize = 14;
            goalTitleLbl.style.color = AlpinePalette.Snow;
            goalTitleLbl.style.marginTop = 3;
            goalCard.Add(goalTitleLbl);

            var barBg = new VisualElement { pickingMode = PickingMode.Ignore };
            barBg.style.height = 3;
            barBg.style.marginTop = 6;
            barBg.style.backgroundColor = new Color(1f, 1f, 1f, 0.16f);
            UiToolkitHost.SetRadius(barBg, 2);
            barBg.style.overflow = Overflow.Hidden;
            goalCard.Add(barBg);

            goalBarFill = new VisualElement { pickingMode = PickingMode.Ignore };
            goalBarFill.style.height = Length.Percent(100);
            goalBarFill.style.width = Length.Percent(0);
            goalBarFill.style.backgroundColor = AlpinePalette.Orange;
            barBg.Add(goalBarFill);

            // Live Ghost card.
            ghostCard = new VisualElement { pickingMode = PickingMode.Ignore };
            ghostCard.AddToClassList("hud-bare");
            ghostCard.style.width = 276;
            ghostCard.style.paddingTop = 10;
            ghostCard.style.paddingBottom = 10;
            ghostCard.style.paddingLeft = 14;
            ghostCard.style.paddingRight = 14;
            ghostCard.style.display = DisplayStyle.None;
            wrap.Add(ghostCard);

            ghostTitleLbl = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("HAYALET", "GHOST")));
            ghostTitleLbl.AddToClassList("hud-label");
            ghostTitleLbl.style.fontSize = 13;
            ghostCard.Add(ghostTitleLbl);

            ghostDeltaLbl = UiToolkitHost.UseDisplayFont(new Label("0.0 sn"), extraBold: true);
            ghostDeltaLbl.style.fontSize = 26;
            ghostDeltaLbl.style.color = AlpinePalette.Success;
            ghostDeltaLbl.style.marginTop = 2;
            ghostCard.Add(ghostDeltaLbl);

            // Session marker pill.
            markerPill = new VisualElement { pickingMode = PickingMode.Ignore };
            markerPill.AddToClassList("piste-pill");
            markerPill.style.marginTop = 8;
            markerPill.style.display = DisplayStyle.None;
            wrap.Add(markerPill);

            var dot = new VisualElement { pickingMode = PickingMode.Ignore };
            dot.style.width = 8;
            dot.style.height = 8;
            UiToolkitHost.SetRadius(dot, 4);
            dot.style.backgroundColor = AlpinePalette.Orange;
            dot.style.marginRight = 8;
            markerPill.Add(dot);

            markerLbl = UiToolkitHost.UseBodyBold(new Label(""));
            markerLbl.style.fontSize = 13;
            markerLbl.style.color = AlpinePalette.Snow;
            markerPill.Add(markerLbl);
        }

        // ---------- 3-Tab Alpine Meta Hub Modal ----------

        void BuildModal()
        {
            modalDoc = UiToolkitHost.CreateDocument(transform, "Meta Hub Modal", 1050f);
            modalRoot = modalDoc.rootVisualElement;
            modalRoot.AddToClassList("root-layer");
            modalRoot.style.display = DisplayStyle.None;
        }

        void RebuildModalContent()
        {
            if (modalRoot == null) return;
            modalRoot.Clear();
            modalBody = UiToolkitHost.MakePage(modalRoot, GameSettings.T("DAĞ KARTI VE GÖREVLER", "MOUNTAIN PASS & GOALS"), null,
                                               out var buttons, out var hints);
            modalBody = UiToolkitHost.MakeFitted(modalBody);
            buttons.Add(UiToolkitHost.MakeButton(GameSettings.T("Geri", "Back"), CloseModal, primary: true));
            hints.Add(UiToolkitHost.MakeHintItem("Q / E", GameSettings.T("Sekme değiştir", "Switch tab")));
            hints.Add(UiToolkitHost.MakeHintItem("F2 · F3", GameSettings.T("İşaret koy / dön", "Set marker / return")));
            hints.Add(UiToolkitHost.MakeHintItem("F6", GameSettings.T("Hayalet tekrar", "Ghost replay")));
            hints.Add(UiToolkitHost.MakeHintItem("Esc", GameSettings.T("Geri", "Back")));

            var tabs = new VisualElement();
            tabs.AddToClassList("settings-tabs");
            modalBody.Add(tabs);
            void AddTab(Tab tab, string label) => tabs.Add(UiToolkitHost.MakeTab(label, tab == activeTab, () =>
            {
                if (activeTab == tab) return;
                activeTab = tab;
                UiAudio.Play(UiAudio.Cue.Tab);
                RebuildModalContent();
            }));
            AddTab(Tab.Challenges, GameSettings.T("Görevler", "Goals"));
            AddTab(Tab.DailyAndGhost, GameSettings.T("Günün Koşulları", "Daily Conditions"));
            AddTab(Tab.LiftPass, GameSettings.T("Dağ Kartı", "Lift Pass"));

            switch (activeTab)
            {
                case Tab.Challenges: BuildChallengesTab(); break;
                case Tab.DailyAndGhost: BuildDailyAndGhostTab(); break;
                case Tab.LiftPass: BuildLiftPassTab(); break;
            }
        }

        void BuildChallengesTab()
        {
            var map = MountainShape.Map;
            var mapId = map != null ? map.Id : MapId.Zirve;

            // Section 1: 3 Daily Goals.
            var dHead = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("GÜNÜN HEDEFLERİ", "TODAY'S GOALS")));
            dHead.AddToClassList("desc-card__title");
            modalBody.Add(dHead);

            var dailyRow = new VisualElement();
            dailyRow.style.flexDirection = FlexDirection.Row;
            dailyRow.style.justifyContent = Justify.SpaceBetween;
            dailyRow.style.marginBottom = 16;
            modalBody.Add(dailyRow);

            var goals = RunChallenges.GoalsForDay(cachedDayKey);
            for (int i = 0; i < goals.Length; i++)
            {
                var g = goals[i];
                bool done = RunChallenges.IsDailyDone(cachedDayKey, g.Id);
                var box = new VisualElement();
                box.AddToClassList("alpine-card");
                box.style.flexGrow = 1;
                box.style.flexBasis = 0;
                box.style.paddingTop = 18;
                box.style.paddingBottom = 18;
                box.style.paddingLeft = 22;
                box.style.paddingRight = 22;
                if (i < goals.Length - 1) box.style.marginRight = 14;
                dailyRow.Add(box);

                var lbl = UiToolkitHost.UseBodyBold(new Label(g.Title));
                lbl.style.fontSize = 20;
                lbl.style.whiteSpace = WhiteSpace.Normal;
                lbl.style.color = AlpinePalette.Snow;
                box.Add(lbl);

                var status = new Label(done
                    ? GameSettings.T("Tamamlandı", "Completed")
                    : $"+{g.CoinReward} " + GameSettings.T("kar parası", "coins"));
                status.style.fontSize = 16;
                status.style.color = done ? AlpinePalette.Success : AlpinePalette.Ice;
                status.style.marginTop = 4;
                box.Add(status);
            }

            // Section 2: 8 Curated Repeatable Challenges (2-column grid).
            var cHead = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("MEYDAN OKUMALAR", "CHALLENGES")));
            cHead.AddToClassList("desc-card__title");
            modalBody.Add(cHead);

            for (int r = 0; r < 2; r++)
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.marginBottom = 14;
                modalBody.Add(row);

                for (int c = 0; c < 4; c++)
                {
                    int idx = r * 4 + c;
                    if (idx >= RunChallenges.Catalog.Length) break;
                    var def = RunChallenges.Catalog[idx];
                    var medal = RunChallenges.EarnedMedal(mapId, def.Id);
                    float best = RunChallenges.BestValue(mapId, def.Id);
                    bool pinned = RunChallenges.PinnedChallengeIndex == idx;

                    var cell = new VisualElement();
                    cell.AddToClassList("alpine-card");
                    cell.style.flexGrow = 1;
                    cell.style.flexBasis = 0;
                    cell.style.paddingTop = 18;
                    cell.style.paddingBottom = 18;
                    cell.style.paddingLeft = 22;
                    cell.style.paddingRight = 22;
                    if (c < 3) cell.style.marginRight = 14;
                    row.Add(cell);

                    var topLine = new VisualElement();
                    topLine.style.flexDirection = FlexDirection.Row;
                    topLine.style.justifyContent = Justify.SpaceBetween;
                    topLine.style.alignItems = Align.Center;
                    cell.Add(topLine);

                    var tLbl = UiToolkitHost.UseBodyBold(new Label(def.Title));
                    tLbl.style.fontSize = 20;
                    tLbl.style.flexShrink = 1;
                    tLbl.style.whiteSpace = WhiteSpace.Normal;
                    tLbl.style.color = AlpinePalette.Snow;
                    topLine.Add(tLbl);

                    var mLbl = UiToolkitHost.UseDisplayFont(new Label(RunChallenges.MedalName(medal).ToUpper(UiKit.Turkish)));
                    mLbl.style.fontSize = 17;
                    mLbl.style.color = MedalColor(medal);
                    mLbl.style.flexShrink = 0;
                    mLbl.style.marginLeft = 10;
                    topLine.Add(mLbl);

                    var desc = new Label(def.Description);
                    desc.style.fontSize = 16;
                    desc.style.whiteSpace = WhiteSpace.Normal;
                    desc.style.flexGrow = 1;
                    desc.style.color = AlpinePalette.Ice;
                    desc.style.marginTop = 2;
                    cell.Add(desc);

                    var bot = new VisualElement();
                    bot.style.flexDirection = FlexDirection.Row;
                    bot.style.justifyContent = Justify.SpaceBetween;
                    bot.style.alignItems = Align.Center;
                    bot.style.marginTop = 6;
                    cell.Add(bot);

                    string bestStr = best > 0f ? def.FormatValue(best) : "-";
                    var stat = new Label(GameSettings.T($"En iyi  {bestStr}\nHedef  {def.FormatValue(def.NextTarget(medal))}",
                                                        $"Best  {bestStr}\nTarget  {def.FormatValue(def.NextTarget(medal))}"));
                    stat.style.fontSize = 15;
                    stat.style.whiteSpace = WhiteSpace.Normal;
                    stat.style.color = AlpinePalette.Snow;
                    stat.style.flexShrink = 1;
                    bot.Add(stat);

                    int capturedIdx = idx;
                    var pinBtn = UiToolkitHost.MakeButton(pinned ? GameSettings.T("Takipte", "Pinned") : GameSettings.T("Takip Et", "Pin"), () =>
                    {
                        RunChallenges.PinnedChallengeIndex = RunChallenges.PinnedChallengeIndex == capturedIdx ? -1 : capturedIdx;
                        RebuildModalContent();
                    }, primary: pinned);
                    pinBtn.style.height = 38;
                    pinBtn.style.paddingLeft = pinBtn.style.paddingRight = 16;
                    pinBtn.style.flexShrink = 0;
                    pinBtn.style.marginLeft = 10;
                    bot.Add(pinBtn);
                }
            }
        }

        void BuildDailyAndGhostTab()
        {
            var map = MountainShape.Map;
            var report = DailyConditions.ForDayKey(cachedDayKey, map);
            var env = FindAnyObjectByType<EnvironmentController>();
            var rider = FindAnyObjectByType<RiderMotor>();

            var cols = new VisualElement();
            cols.style.flexDirection = FlexDirection.Row;
            cols.style.alignItems = Align.FlexStart;
            modalBody.Add(cols);

            // Left column: Daily Alpine Conditions report.
            var left = new VisualElement();
            left.AddToClassList("alpine-card");
            left.style.flexGrow = 1;
            left.style.flexBasis = 0;
            left.style.marginRight = 14;
            left.style.paddingTop = 18;
            left.style.paddingBottom = 18;
            left.style.paddingLeft = 20;
            left.style.paddingRight = 20;
            cols.Add(left);

            var dk = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("DAĞ RAPORU", "MOUNTAIN REPORT")));
            dk.AddToClassList("desc-card__title");
            left.Add(dk);

            var dTitle = UiToolkitHost.UseDisplayFont(new Label(report.Title.ToUpper(UiKit.Turkish)), extraBold: true);
            dTitle.style.fontSize = 40;
            dTitle.style.color = AlpinePalette.Snow;
            dTitle.style.marginTop = 4;
            left.Add(dTitle);

            var dSum = new Label(report.Summary);
            dSum.style.fontSize = 19;
            dSum.style.color = AlpinePalette.Ice;
            dSum.style.whiteSpace = WhiteSpace.Normal;
            dSum.style.marginTop = 6;
            dSum.style.marginBottom = 14;
            left.Add(dSum);

            AddKvRow(left, GameSettings.T("Taze kar yağışı", "Fresh snowfall"), $"{report.FreshSnowCm} cm");
            AddKvRow(left, GameSettings.T("Zirve sıcaklığı", "Summit temperature"), $"{report.SummitTempC} °C");
            AddKvRow(left, GameSettings.T("Rüzgâr", "Wind"), $"{report.WindKmh} " + GameSettings.T("km/sa", "km/h"));
            AddKvRow(left, GameSettings.T("Günün pisti", "Featured piste"), report.FeaturedPisteName);

            var btnRow = new VisualElement();
            btnRow.style.flexDirection = FlexDirection.Row;
            btnRow.style.marginTop = 10;
            btnRow.style.flexWrap = Wrap.Wrap;
            left.Add(btnRow);

            var applyBtn = UiToolkitHost.MakeButton(GameSettings.T("Bugünün Havasıyla Oyna", "Play Today's Conditions"),
                                                    () => DailyConditions.Apply(report, env), primary: true);
            applyBtn.style.marginRight = 12;
            applyBtn.style.marginTop = 8;
            btnRow.Add(applyBtn);

            if (rider && map != null && report.FeaturedPisteIndex >= 0 && report.FeaturedPisteIndex < map.Pistes.Length)
            {
                var jumpBtn = UiToolkitHost.MakeButton(GameSettings.T("Günün Pistine Git", "Ski Featured Piste"), () =>
                {
                    CloseModal();
                    GameMenu.CloseIfOpen();
                    rider.TravelTo(Stations.PisteTop(report.FeaturedPisteIndex));
                });
                jumpBtn.style.marginTop = 8;
                btnRow.Add(jumpBtn);
            }

            // Right column: Best-Run Ghost & Session Marker.
            var right = new VisualElement();
            right.AddToClassList("alpine-card");
            right.style.flexGrow = 1;
            right.style.flexBasis = 0;
            right.style.paddingTop = 18;
            right.style.paddingBottom = 18;
            right.style.paddingLeft = 20;
            right.style.paddingRight = 20;
            cols.Add(right);

            var gk = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("HAYALET VE İŞARET", "GHOST & MARKER")));
            gk.AddToClassList("desc-card__title");
            right.Add(gk);

            var gDesc = new Label(GameSettings.T(
                "Rekor kırınca hayaletin kaydolur.  F6: son inişi izle  ·  F2: işaret koy  ·  F3: işarete dön",
                "Beat a record to save its ghost.  F6: replay last run  ·  F2: drop a marker  ·  F3: return to it"));
            gDesc.style.fontSize = 19;
            gDesc.style.color = AlpinePalette.Ice;
            gDesc.style.whiteSpace = WhiteSpace.Normal;
            gDesc.style.marginTop = 8;
            gDesc.style.marginBottom = 14;
            right.Add(gDesc);

            var ghostToggle = UiToolkitHost.MakeButton(GhostRunSystem.GhostEnabled
                ? GameSettings.T("Hayalet Yarışçı: Açık", "Ghost Skier: On")
                : GameSettings.T("Hayalet Yarışçı: Kapalı", "Ghost Skier: Off"), () =>
            {
                GhostRunSystem.GhostEnabled = !GhostRunSystem.GhostEnabled;
                RebuildModalContent();
            });
            ghostToggle.style.marginBottom = 14;
            right.Add(ghostToggle);

            if (map != null && map.Courses != null)
            {
                for (int i = 0; i < map.Courses.Length; i++)
                {
                    var c = map.Courses[i];
                    float best = RaceCourses.Best(c.Name);
                    bool hasGhost = GhostRunSystem.Instance && GhostRunSystem.Instance.GetBestGhost(map.Id.ToString(), c.Name) != null;
                    string val = best > 0f
                        ? RaceCourses.Clock(best) + (hasGhost ? GameSettings.T("  ·  Hayalet hazır", "  ·  Ghost ready") : "")
                        : GameSettings.T("Henüz süre yok", "No record yet");
                    AddKvRow(right, c.Name, val);
                }
            }
        }

        void BuildLiftPassTab()
        {
            var map = MountainShape.Map;
            var status = LiftPassProgression.Evaluate(map);

            var banner = new VisualElement();
            banner.AddToClassList("alpine-card");
            banner.style.paddingTop = 18;
            banner.style.paddingBottom = 18;
            banner.style.paddingLeft = 22;
            banner.style.paddingRight = 22;
            banner.style.marginBottom = 16;
            banner.style.borderLeftWidth = 5;
            banner.style.borderLeftColor = LiftPassProgression.TierColor(status.Tier);
            modalBody.Add(banner);

            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.alignItems = Align.Center;
            banner.Add(row);

            var tLbl = UiToolkitHost.UseDisplayFont(new Label(LiftPassProgression.TierName(status.Tier).ToUpper(UiKit.Turkish)), extraBold: true);
            tLbl.style.fontSize = 46;
            tLbl.style.color = LiftPassProgression.TierColor(status.Tier);
            row.Add(tLbl);

            string ptsStr = status.NextTierPoints > status.TierMinPoints
                ? $"{status.Points} / {status.NextTierPoints} XP"
                : $"{status.Points} XP (MAX)";
            var pLbl = UiToolkitHost.UseDisplayFont(new Label(ptsStr));
            pLbl.style.fontSize = 28;
            pLbl.style.color = AlpinePalette.Snow;
            row.Add(pLbl);

            var barBg = new VisualElement();
            barBg.style.height = 8;
            barBg.style.marginTop = 10;
            barBg.style.backgroundColor = new Color(1f, 1f, 1f, 0.14f);
            UiToolkitHost.SetRadius(barBg, 4);
            barBg.style.overflow = Overflow.Hidden;
            banner.Add(barBg);

            var barFill = new VisualElement();
            barFill.style.height = Length.Percent(100);
            barFill.style.width = Length.Percent(status.Progress01 * 100f);
            barFill.style.backgroundColor = LiftPassProgression.TierColor(status.Tier);
            barBg.Add(barFill);

            // 3 Summary metrics.
            var kpiRow = new VisualElement();
            kpiRow.style.flexDirection = FlexDirection.Row;
            kpiRow.style.marginBottom = 16;
            modalBody.Add(kpiRow);

            AddPassKpi(kpiRow, GameSettings.T("KEŞFEDİLEN PİSTLER", "DISCOVERED PISTES"), $"{status.DiscoveredPistes} / {status.TotalPistes}", last: false);
            AddPassKpi(kpiRow, GameSettings.T("KULLANILAN LİFTLER", "RIDDEN LIFTS"), $"{status.RiddenLifts} / {status.TotalLifts}", last: false);
            AddPassKpi(kpiRow, GameSettings.T("MADALYA YILDIZLARI", "MEDAL STARS"), $"{status.MedalStars} / {status.MaxMedalStars}", last: true);

            // Discovered pistes chip wrap.
            var pHead = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("PİSTLER", "PISTES")));
            pHead.AddToClassList("desc-card__title");
            modalBody.Add(pHead);

            var wrap = new VisualElement();
            wrap.style.flexDirection = FlexDirection.Row;
            wrap.style.flexWrap = Wrap.Wrap;
            modalBody.Add(wrap);

            if (map != null && map.Pistes != null)
            {
                int limit = Mathf.Min(map.Pistes.Length, 24);
                for (int i = 0; i < limit; i++)
                {
                    bool found = LiftPassProgression.IsPisteDiscovered(map.Id, i);
                    var chip = new Label(map.Pistes[i].Name);
                    chip.style.fontSize = 17;
                    chip.style.paddingTop = 8;
                    chip.style.paddingBottom = 8;
                    chip.style.paddingLeft = 14;
                    chip.style.paddingRight = 14;
                    chip.style.marginRight = 6;
                    chip.style.marginBottom = 6;
                    UiToolkitHost.SetRadius(chip, 5);
                    chip.style.backgroundColor = found ? new Color(0.24f, 0.86f, 0.59f, 0.22f) : new Color(1f, 1f, 1f, 0.06f);
                    chip.style.color = found ? AlpinePalette.Success : AlpinePalette.Ice;
                    wrap.Add(chip);
                }
            }
        }

        static void AddPassKpi(VisualElement parent, string label, string val, bool last)
        {
            var box = new VisualElement();
            box.AddToClassList("alpine-card");
            box.style.flexGrow = 1;
            box.style.flexBasis = 0;
            box.style.paddingTop = 12;
            box.style.paddingBottom = 12;
            box.style.paddingLeft = 16;
            box.style.paddingRight = 16;
            if (!last) box.style.marginRight = 10;
            parent.Add(box);

            var k = UiToolkitHost.UseDisplayFont(new Label(label));
            k.AddToClassList("hud-label");
            k.style.fontSize = 16;
            box.Add(k);

            var v = UiToolkitHost.UseDisplayFont(new Label(val), extraBold: true);
            v.style.fontSize = 40;
            v.style.color = AlpinePalette.Snow;
            v.style.marginTop = 2;
            box.Add(v);
        }

        static void AddKvRow(VisualElement parent, string key, string val)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.alignItems = Align.Center;
            row.style.minHeight = 46;
            row.style.borderBottomWidth = 1;
            row.style.borderBottomColor = new Color(1f, 1f, 1f, 0.10f);
            parent.Add(row);

            var k = new Label(key);
            k.style.fontSize = 18;
            k.style.color = AlpinePalette.Ice;
            k.style.flexShrink = 0;
            k.style.marginRight = 14;
            row.Add(k);

            var v = UiToolkitHost.UseBodyBold(new Label(val));
            v.style.flexShrink = 1;
            v.style.whiteSpace = WhiteSpace.Normal;
            v.style.unityTextAlign = TextAnchor.MiddleRight;
            v.style.fontSize = 19;
            v.style.color = AlpinePalette.Snow;
            row.Add(v);
        }

        static Color MedalColor(MedalTier tier) => tier switch
        {
            MedalTier.Gold => AlpinePalette.Warning,
            MedalTier.Silver => AlpinePalette.Snow,
            MedalTier.Bronze => new Color(0.86f, 0.56f, 0.34f, 1f),
            _ => AlpinePalette.Slate
        };
    }
}
