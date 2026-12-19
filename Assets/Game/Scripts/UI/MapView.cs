using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Mountain
{
    /// <summary>
    /// Interactive alpine resort piste map, opened with M. Supports mouse-wheel zoom,
    /// drag-to-pan, hover detail cards, click-to-teleport and map switching.
    /// Textures, catalog data, strings and styles are cached once.
    /// </summary>
    public class MapView : MonoBehaviour
    {
        const float MinDesignWidth = 1280f;
        public const string PictureName = "ResortMap";      // drawn ahead of time (ResortMapPicture)
        const int MapTextureHeight = 640;       // should that be missing, a plainer one is drawn on the spot
        const float DragThresholdSqr = 36f;     // 6 design units distinguishes a drag from a click

        public RiderMotor rider;

        public static bool IsOpen { get; private set; }

        readonly UiKit ui = new();
        Texture2D mapTexture;
        bool drawnHere;             // not the ready picture, which is not ours to destroy
        MapId builtFor;
        GameSettings.Language builtIn;      // names on the map are in the language it was made in
        MapCatalog catalog;
        MapViewport viewport = MapViewport.CreateDefault();

        // Pointer interaction state (drag vs click, current hover target).
        const float OpeningZoom = 2f;
        bool openOnRider;           // the first picture after opening
        bool pointerDown;
        bool dragged;
        Vector2 pointerDownPos;
        Vector2 lastDragPos;
        MapHover hovered;

        // Cached dynamic strings so OnGUI allocates zero garbage.
        CachedText<int> scaleBarText;
        CachedText<int> zoomPercentText;
        readonly List<PingEntry> pingBuffer = new(NetSession.MaxPlayers);
        readonly Dictionary<ulong, (int version, GameSettings.Language lang, bool online, string label)> pingNameCache = new();

        // Cached measured label widths for the active catalog (computed once when styles are ready).
        float[] landmarkTextWidths, liftTextWidths, pisteTextWidths;
        MapCatalog measuredFor;

        // Cached GUI styles (created once).
        GUIStyle pillStyle, liftPillStyle, smallButtonStyle;
        GUIStyle cardTitleStyle, cardSubStyle, cardLabelStyle, cardValueStyle, cardActionStyle;
        GUIStyle legendCountStyle, compassTextStyle;
        readonly GUIContent measureContent = new();

        // Palette constants.
        static readonly Color MapOceanBg = new(0.86f, 0.895f, 0.945f, 1f);
        static readonly Color BorderCol = new(0.55f, 0.68f, 0.84f, 0.28f);
        static readonly Color DividerCol = new(1f, 1f, 1f, 0.13f);
        static readonly Color PillBg = new(0.05f, 0.08f, 0.13f, 0.84f);
        static readonly Color PillHoverBg = new(0.11f, 0.17f, 0.27f, 0.96f);
        static readonly Color LiftPillBg = new(0.97f, 0.98f, 1f, 1f);
        static readonly Color LiftPillHoverBg = new(1f, 0.92f, 0.72f, 0.98f);
        static readonly Color DarkInk = new(0.08f, 0.11f, 0.17f, 1f);
        static readonly Color ControlBg = new(0.055f, 0.088f, 0.14f, 0.90f);
        static readonly Color HoverCardBg = new(0.04f, 0.065f, 0.108f, 0.96f);

        static string MouseHint => GameSettings.T("Tıkla: ışınlan / işaret   |   Sağ tık: işaret koy   |   Tekerlek: yakınlaştır   |   Sürükle: kaydır   |   M / Esc: kapat", "Click: teleport / mark   |   Right click: place a marker   |   Wheel: zoom   |   Drag: pan   |   M / Esc: close");
        static string PadHint => GameSettings.T("Sol çubuk: imleç   |   A: ışınlan / işaret   |   X: işaret   |   Sağ çubuk: kaydır   |   LT / RT: yakınlaştır   |   B: kapat", "Left stick: cursor   |   A: teleport / mark   |   X: mark   |   Right stick: pan   |   LT / RT: zoom   |   B: close");

        static string[] LegendPisteNames => GameSettings.Lang == GameSettings.Language.English ? LegendPisteNamesEn : LegendPisteNamesTr;
        static readonly string[] LegendPisteNamesTr = { "Mavi - Kolay", "Kırmızı - Orta", "Siyah - Zor", "Turuncu - Park", "Bağlantı Yolu" };
        static readonly string[] LegendPisteNamesEn = { "Blue - Easy", "Red - Moderate", "Black - Hard", "Orange - Park", "Link Road" };
        static readonly Grade[] LegendPisteGrades =
        {
            Grade.Blue, Grade.Red, Grade.Black, Grade.Park, Grade.Road
        };
        static readonly LiftKind[] LegendLiftKinds =
        {
            LiftKind.Gondola, LiftKind.Chair, LiftKind.TBar, LiftKind.Platter, LiftKind.RopeTow
        };
        static string[] LegendLiftNames => GameSettings.Lang == GameSettings.Language.English ? LegendLiftNamesEn : LegendLiftNamesTr;
        static readonly string[] LegendLiftNamesTr = { "Teleferik", "Telesiyej", "T-bar", "Tabak Lifti", "İp Lifti" };
        static readonly string[] LegendLiftNamesEn = { "Gondola", "Chairlift", "T-bar", "Platter Lift", "Rope Tow" };

        void Awake() => useGUILayout = false;

        void OnDisable()
        {
            if (IsOpen) GameSettings.MenuLite(false);
            IsOpen = false;
            pointerDown = false;
            dragged = false;
        }

        void OnDestroy()
        {
            if (mapTexture && drawnHere) Destroy(mapTexture);
        }

        /// <summary>
        /// Decides whether Gamepad Start should toggle the map: always closes the map if open,
        /// but never opens the map when another menu or help overlay is open or just closed by Start.
        /// </summary>
        public static bool ShouldStartToggleMap(bool mapOpen, bool menuOpen, bool helpOpen, bool closedOtherThisFrame) =>
            mapOpen || (!menuOpen && !helpOpen && !closedOtherThisFrame);

        Vector2 padCursor = new(-1f, -1f);
        bool padClick, padSwitch, padPing;

        /// <summary>Moves the pad cursor (design units) and notes A, X and Y for this frame's drawing.</summary>
        void StepPad(Gamepad pad)
        {
            if (padCursor.x < 0f) padCursor = new Vector2(ui.Width * 0.5f, ui.Height * 0.5f);
            var move = pad.leftStick.ReadValue();
            if (move.sqrMagnitude > 0.02f)
                padCursor += new Vector2(move.x, -move.y) * Mathf.Lerp(380f, 1100f, move.magnitude) * Time.unscaledDeltaTime;
            padCursor = new Vector2(Mathf.Clamp(padCursor.x, 0f, ui.Width), Mathf.Clamp(padCursor.y, 0f, ui.Height));
            padClick = pad.buttonSouth.wasPressedThisFrame;
            padSwitch = pad.buttonNorth.wasPressedThisFrame;
            padPing = pad.buttonWest.wasPressedThisFrame;
        }

        bool PadClicked(Rect rect)
        {
            if (!padClick || Event.current.type != EventType.Repaint || !rect.Contains(padCursor)) return false;
            padClick = false;
            return true;
        }

        float warmAt = -1f;

        void Update()
        {
            // The relief is painted once per map: do it a moment after loading, while the
            // game is still settling, rather than as a hitch the first time M is pressed.
            if (warmAt < 0f) warmAt = Time.unscaledTime + 3f;
            else if (warmAt > 0f && Time.unscaledTime > warmAt) { warmAt = 0f; EnsureMapBuilt(); }
            if (GameMenu.IsOpen || GameMenu.ClosedFrame == Time.frameCount) return;
            // On a pad the map is reached from the pause menu (Start); Start or B closes it.
            if (IsOpen && Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame) { Show(false); return; }
            if (IsOpen && Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame)
            {
                bool closedOther = InteractionSystem.ClosedByStartFrame == Time.frameCount
                                || PrototypeHud.ClosedByStartFrame == Time.frameCount;
                if (ShouldStartToggleMap(IsOpen, InteractionSystem.MenuOpen, PrototypeHud.HelpOpen, closedOther))
                    Show(!IsOpen);
            }
            var keys = Keyboard.current;
            if (keys == null) return;
            if (keys.mKey.wasPressedThisFrame && (IsOpen || (!InteractionSystem.MenuOpen && !RadialWheel.IsOpen))) Show(!IsOpen);
            else if (IsOpen && keys.escapeKey.wasPressedThisFrame) Show(false);
        }

        public static void OpenIfClosed()
        {
            var map = FindAnyObjectByType<MapView>();
            if (map && !IsOpen) map.Show(true);
        }

        public static void CloseIfOpen()
        {
            var map = FindAnyObjectByType<MapView>();
            if (map && IsOpen) map.Show(false);
        }

        public void Show(bool open)
        {
            IsOpen = open;
            if (open) PrototypeHud.CloseHelp();
            pointerDown = false;
            dragged = false;
            hovered = default;
            // The map covers the screen: the world behind it is drawn small and without shadows.
            GameSettings.MenuLite(open);
            if (!open) return;
            EnsureMapBuilt();
            viewport.Reset();
            openOnRider = true;
            BuildPage();
        }

        void EnsureMapBuilt()
        {
            var id = MountainShape.Map.Id;
            if (mapTexture && catalog != null && builtFor == id && builtIn == GameSettings.Lang) return;
            if (mapTexture && drawnHere) Destroy(mapTexture);

            catalog = MapCatalog.Build();
            mapTexture = Resources.Load<Texture2D>(PictureName);
            drawnHere = !mapTexture;
            if (drawnHere)
            {
                int width = Mathf.RoundToInt(MapTextureHeight * MapData.Aspect);
                mapTexture = new Texture2D(width, MapTextureHeight, TextureFormat.RGBA32, true)
                {
                    name = $"ResortMap_{id}",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Trilinear,
                    anisoLevel = 4
                };
                mapTexture.SetPixels32(MapData.Paint32(width, MapTextureHeight, catalog.LiftTowerWorldPoints));
                mapTexture.Apply(true, true);
            }
            builtFor = id;
            builtIn = GameSettings.Lang;
        }

        void EnsureStyles()
        {
            if (pillStyle != null) return;
            pillStyle = new GUIStyle
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Overflow,
                normal = { textColor = Color.white }
            };
            liftPillStyle = new GUIStyle
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Overflow,
                normal = { textColor = DarkInk }
            };
            smallButtonStyle = new GUIStyle
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };
            cardTitleStyle = new GUIStyle
            {
                fontSize = 20,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Overflow,
                normal = { textColor = Color.white }
            };
            cardSubStyle = new GUIStyle
            {
                fontSize = 14,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Overflow,
                normal = { textColor = UiKit.Soft }
            };
            cardLabelStyle = new GUIStyle
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = UiKit.Soft }
            };
            cardValueStyle = new GUIStyle
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = Color.white }
            };
            cardActionStyle = new GUIStyle
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = UiKit.Accent }
            };
            legendCountStyle = new GUIStyle
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight,
                normal = { textColor = UiKit.Soft }
            };
            compassTextStyle = new GUIStyle
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };

            // The faces of the rest of the menus, rather than one thickened by the machine.
            var bold = Resources.Load<Font>("Fonts/Barlow-Bold");
            var plain = Resources.Load<Font>("Fonts/Barlow-Medium");
            foreach (var style in new[] { pillStyle, liftPillStyle, smallButtonStyle, cardTitleStyle, cardSubStyle, cardLabelStyle,
                                          cardValueStyle, cardActionStyle, legendCountStyle, compassTextStyle })
            {
                var face = style.fontStyle == FontStyle.Bold ? bold : plain;
                if (!face) continue;
                style.font = face;
                style.fontStyle = FontStyle.Normal;
            }
        }

        float MeasureStyle(GUIStyle style, string text)
        {
            measureContent.text = text;
            return style.CalcSize(measureContent).x;
        }

        void EnsureMeasuredWidths()
        {
            if (measuredFor == catalog && landmarkTextWidths != null) return;
            measuredFor = catalog;
            landmarkTextWidths = new float[catalog.Landmarks.Length];
            for (int i = 0; i < catalog.Landmarks.Length; i++)
                landmarkTextWidths[i] = MeasureStyle(pillStyle, catalog.Landmarks[i].ShortLabel);
            liftTextWidths = new float[catalog.Lifts.Length];
            for (int l = 0; l < catalog.Lifts.Length; l++)
                liftTextWidths[l] = MeasureStyle(liftPillStyle, catalog.Lifts[l].Name);
            pisteTextWidths = new float[catalog.Pistes.Length];
            for (int p = 0; p < catalog.Pistes.Length; p++)
                pisteTextWidths[p] = MeasureStyle(pillStyle, catalog.Pistes[p].BadgeText);
        }

        void OnGUI()
        {
            if (GameMenu.IsOpen || !IsOpen) return;
            var e = Event.current;
            var type = e.type;
            if (type != EventType.Repaint && type != EventType.MouseDown && type != EventType.MouseUp
                && type != EventType.MouseDrag && type != EventType.ScrollWheel)
                return;

            EnsureMapBuilt();
            EnsureStyles();

            GUI.depth = -10;
            ui.Begin(MinDesignWidth);

            // On a pad a cursor stands in for the mouse: the left stick moves it, A clicks.
            PadNav.ReadDevice();
            bool onPad = PadNav.UsingPad && Gamepad.current != null;
            if (onPad && type == EventType.Repaint) StepPad(Gamepad.current);
            var mouse = onPad ? padCursor : e.mousePosition;
            // The title, buttons, legend and hints are a page like the Esc menu's (BuildPage); the map fills the frame it leaves.
            if (!MapFrame(out var mapRect)) return;
            var whole = new Rect(0f, 0f, ui.Width, ui.Height);
            var localView = new Rect(0f, 0f, mapRect.width, mapRect.height);
            if (openOnRider)
            {
                // Four mountains at once are a tangle of names: it opens on the one you are on. Zooming out shows them all.
                openOnRider = false;
                if (rider) viewport.FocusOn(MapData.ToMap(rider.transform.position), OpeningZoom, localView, MapData.Aspect);
            }
            float aspect = MapData.Aspect;

            // Floating zoom control rects (in design space) so input checks stay clear of map drag/click.
            var zoomGroupRect = new Rect(mapRect.xMax - 196f, mapRect.yMax - 52f, 184f, 40f);
            var btnZoomOut = new Rect(zoomGroupRect.x, zoomGroupRect.y, 38f, 40f);
            var btnReset = new Rect(zoomGroupRect.x + 42f, zoomGroupRect.y, 48f, 40f);
            var btnZoomIn = new Rect(zoomGroupRect.x + 94f, zoomGroupRect.y, 38f, 40f);
            var btnLocate = new Rect(zoomGroupRect.x + 136f, zoomGroupRect.y, 48f, 40f);

            // Handle mouse wheel zoom and drag-to-pan / click-to-teleport on the map viewport.
            if (HandleMapInput(e, mouse, mapRect, localView, zoomGroupRect, aspect)) return;
            if (onPad && type == EventType.Repaint)
            {
                // Right stick pans, the triggers zoom about the middle; A on a lift station takes you there.
                var gamepad = Gamepad.current;
                var pan = gamepad.rightStick.ReadValue();
                if (pan.sqrMagnitude > 0.04f) viewport.PanBy(new Vector2(-pan.x, pan.y) * 700f * Time.unscaledDeltaTime, localView, aspect);
                float zoom = gamepad.rightTrigger.ReadValue() - gamepad.leftTrigger.ReadValue();
                if (Mathf.Abs(zoom) > 0.1f)
                    viewport.ZoomAround(Mathf.Pow(2f, zoom * 1.6f * Time.unscaledDeltaTime), localView.center, localView, aspect);
                if (padPing && mapRect.Contains(mouse) && !zoomGroupRect.Contains(mouse))
                {
                    padPing = false;
                    PingAtLocal(mouse - mapRect.position, localView, aspect);
                }
                if (padClick && mapRect.Contains(mouse) && !zoomGroupRect.Contains(mouse))
                {
                    padClick = false;
                    var picked = catalog.FindHover(mouse - mapRect.position, localView, aspect, viewport);
                    if (picked.Valid && picked.CanTeleport && rider)
                    {
                        rider.TravelTo(catalog.StationFor(picked, viewport.LocalToUv(mouse - mapRect.position, localView, aspect)));
                        Show(false);
                        return;
                    }
                    PingAtLocal(mouse - mapRect.position, localView, aspect);
                }
            }

            if (type == EventType.Repaint)
            {
                bool overZoom = zoomGroupRect.Contains(mouse);
                hovered = !dragged && !overZoom && mapRect.Contains(mouse)
                    ? catalog.FindHover(mouse - mapRect.position, localView, aspect, viewport)
                    : default;
            }


            // 3. Interactive map canvas (clipped texture + design-space vector overlays).
            DrawMapCanvas(mapRect, localView, aspect);

            // 4. Floating zoom & locate controls over bottom-right of mapRect.
            DrawZoomControls(btnZoomOut, btnReset, btnZoomIn, btnLocate, mouse, localView, aspect);

            if (onPad && type == EventType.Repaint)
            {
                ui.Panel(new Rect(padCursor.x - 9f, padCursor.y - 9f, 18f, 18f), UiKit.Accent);
                ui.Panel(new Rect(padCursor.x - 4f, padCursor.y - 4f, 8f, 8f), DarkInk);
                padClick = false;       // a press that hit nothing is spent
                padPing = false;
            }

            // 7. Floating hover card (drawn last so it stays cleanly above everything).
            if (type == EventType.Repaint && !dragged && hovered.Valid)
                DrawHoverCard(hovered, mouse, whole);
        }

        /// <summary>Returns true if a teleport closed the map on this event.</summary>
        bool HandleMapInput(Event e, Vector2 mouse, Rect mapRect, Rect localView, Rect zoomGroupRect, float aspect)
        {
            var type = e.type;
            if (type == EventType.ScrollWheel && mapRect.Contains(mouse))
            {
                viewport.ApplyScroll(e.delta.y, mouse - mapRect.position, localView, aspect);
                e.Use();
                return false;
            }

            if (type == EventType.MouseDown && e.button == 1 && mapRect.Contains(mouse) && !zoomGroupRect.Contains(mouse))
            {
                PingAtLocal(mouse - mapRect.position, localView, aspect);
                e.Use();
                return false;
            }

            if (type == EventType.MouseDown && e.button == 0 && mapRect.Contains(mouse) && !zoomGroupRect.Contains(mouse))
            {
                pointerDown = true;
                dragged = false;
                pointerDownPos = mouse;
                lastDragPos = mouse;
                e.Use();
                return false;
            }

            if (type == EventType.MouseDrag && pointerDown && e.button == 0)
            {
                if (!dragged && (mouse - pointerDownPos).sqrMagnitude >= DragThresholdSqr)
                    dragged = true;
                if (dragged)
                    viewport.PanBy(mouse - lastDragPos, localView, aspect);
                lastDragPos = mouse;
                e.Use();
                return false;
            }

            if (type == EventType.MouseUp && pointerDown && e.button == 0)
            {
                bool wasClick = !dragged;
                pointerDown = false;
                dragged = false;
                if (wasClick && mapRect.Contains(mouse) && !zoomGroupRect.Contains(mouse))
                {
                    var picked = catalog.FindHover(mouse - mapRect.position, localView, aspect, viewport);
                    if (picked.Valid && picked.CanTeleport && rider)
                    {
                        rider.TravelTo(catalog.StationFor(picked, viewport.LocalToUv(mouse - mapRect.position, localView, aspect)));
                        Show(false);
                        e.Use();
                        return true;
                    }
                    PingAtLocal(mouse - mapRect.position, localView, aspect);
                }
                e.Use();
            }
            return false;
        }

        // ---------- The page round the map ----------

        UIDocument pageDoc;
        VisualElement mapFrame;

        /// <summary>The frame the page leaves for the map, in this screen's own units.</summary>
        bool MapFrame(out Rect rect)
        {
            rect = default;
            if (mapFrame == null || mapFrame.panel == null) return false;
            var at = mapFrame.worldBound;
            float across = pageDoc.rootVisualElement.worldBound.width;
            if (!(at.width > 10f) || !(at.height > 10f) || !(across > 10f)) return false;     // not laid out yet
            float k = ui.Width / across;
            rect = new Rect(at.x * k, at.y * k, at.width * k, at.height * k);
            return true;
        }

        void BuildPage()
        {
            if (!pageDoc) pageDoc = UiToolkitHost.CreateDocument(transform, "Map UI", 900f);
            var root = pageDoc.rootVisualElement;
            root.Clear();
            root.AddToClassList("root-layer");
            root.pickingMode = PickingMode.Ignore;

            var body = UiToolkitHost.MakePage(root, catalog.HeaderTitle, $"{catalog.ElevationRangeText}  ·  {catalog.PisteSummaryText}",
                                              out var buttons, out var hints);
            body.style.flexDirection = FlexDirection.Row;
            buttons.Add(UiToolkitHost.MakeButton(GameSettings.T("Kapat", "Close"), () => Show(false), primary: true));

            bool onPad = PadNav.UsingPad && Gamepad.current != null;
            string said = !onPad ? MouseHint : PadHint;
            foreach (var part in said.Split('|'))
            {
                int colon = part.IndexOf(':');
                if (colon > 0) hints.Add(UiToolkitHost.MakeHintItem(part[..colon].Trim(), part[(colon + 1)..].Trim()));
            }

            mapFrame = new VisualElement { pickingMode = PickingMode.Ignore };
            mapFrame.style.flexGrow = 1;
            mapFrame.style.marginRight = 18;
            body.Add(mapFrame);

            var legend = UiToolkitHost.MakeCard(body, null);
            legend.style.width = 340;
            legend.style.flexShrink = 0;
            legend.style.alignSelf = Align.FlexStart;

            legend.Add(UiToolkitHost.MakeHeading(GameSettings.T("PİSTLER", "PISTES")));
            for (int i = 0; i < LegendPisteGrades.Length; i++)
            {
                var swatch = new VisualElement();
                swatch.style.width = 26;
                swatch.style.height = 8;
                swatch.style.backgroundColor = MapData.RunColour(LegendPisteGrades[i]);
                UiToolkitHost.SetRadius(swatch, 4);
                LegendRow(legend, swatch, LegendPisteNames[i], CountForGrade(LegendPisteGrades[i]));
            }
            LegendHeading(legend, GameSettings.T("LİFTLER", "LIFTS"));
            for (int i = 0; i < LegendLiftKinds.Length; i++)
                LegendRow(legend, Badge(MapIcons.ForLift(LegendLiftKinds[i]), LegendLiftKinds[i] == LiftKind.Gondola
                    ? new Color(0.72f, 0.14f, 0.15f) : new Color(0.20f, 0.29f, 0.43f)), LegendLiftNames[i]);
            LegendHeading(legend, GameSettings.T("NOKTALAR", "PLACES"));
            void Place(MapLandmarkKind kind, string name) => LegendRow(legend, Badge(MapIcons.ForLandmark(kind), MapCatalog.LandmarkAccent(kind)), name);
            Place(MapLandmarkKind.Summit, GameSettings.T("Zirve / İstasyon", "Summit / Station"));
            Place(MapLandmarkKind.Village, GameSettings.T("Çarşı / Köy", "Market / Village"));
            Place(MapLandmarkKind.Casino, GameSettings.T("Kumarhane", "Casino"));
            Place(MapLandmarkKind.Cafe, GameSettings.T("Kar Kafe", "Snow Cafe"));
            Place(MapLandmarkKind.Helipad, "Heli-Ski");
            Place(MapLandmarkKind.Sport, GameSettings.T("Spor Alanı", "Sports Area"));
            LegendRow(legend, Badge(MapIcons.PlayerArrow, Color.clear), GameSettings.T("Sen", "You"));
        }

        static void LegendHeading(VisualElement legend, string text)
        {
            var line = new VisualElement();
            line.AddToClassList("hairline");
            legend.Add(line);
            var heading = UiToolkitHost.MakeHeading(text);
            heading.style.marginBottom = 6;
            legend.Add(heading);
        }

        static VisualElement Badge(Texture2D icon, Color colour)
        {
            var badge = new VisualElement();
            badge.style.width = badge.style.height = 26;
            badge.style.backgroundColor = colour;
            badge.style.alignItems = Align.Center;
            badge.style.justifyContent = Justify.Center;
            UiToolkitHost.SetRadius(badge, 13);
            var picture = new VisualElement();
            picture.style.width = picture.style.height = colour.a > 0f ? 17 : 24;
            picture.style.backgroundImage = new StyleBackground(icon);
            badge.Add(picture);
            return badge;
        }

        static void LegendRow(VisualElement legend, VisualElement mark, string name, string count = null)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.height = 32;
            mark.style.marginRight = 12;
            row.Add(mark);
            var words = new Label(name);
            words.style.fontSize = 18;
            words.style.color = AlpinePalette.Snow;
            words.style.flexGrow = 1;
            row.Add(words);
            if (count != null)
            {
                var number = UiToolkitHost.UseBodyBold(new Label(count));
                number.style.fontSize = 18;
                number.style.color = AlpinePalette.Ice;
                row.Add(number);
            }
            legend.Add(row);
        }

        void LateUpdate()
        {
            if (!pageDoc) return;
            var shown = IsOpen && !GameMenu.IsOpen ? DisplayStyle.Flex : DisplayStyle.None;
            if (pageDoc.rootVisualElement.style.display != shown) pageDoc.rootVisualElement.style.display = shown;
        }

        void DrawMapCanvas(Rect mapRect, Rect localView, float aspect)
        {
            ui.Flat(mapRect, MapOceanBg);

            // Hardware-clip ONLY the zoomed relief texture inside BeginGroup (no matrix rotation inside group).
            GUI.BeginGroup(mapRect);
            var imgRect = viewport.ImageRectLocal(localView, aspect);
            GUI.DrawTexture(imgRect, mapTexture, ScaleMode.StretchToFill, false);
            GUI.EndGroup();

            // Draw overlays in clean unclipped design space (clipOffset == 0 so RotateMatrix is exact).
            EnsureMeasuredWidths();
            catalog.EnsureLayout(localView, aspect, viewport, hovered, landmarkTextWidths, liftTextWidths, pisteTextWidths);
            var baseMatrix = GUI.matrix;
            DrawLiftsOverlay(mapRect, localView, aspect, baseMatrix);
            DrawPisteLabelsOverlay(mapRect, baseMatrix);
            DrawLandmarksOverlay(mapRect, localView, aspect);
            DrawPlayerMarker(mapRect, localView, aspect, baseMatrix);
            DrawPingsOverlay(mapRect, localView, aspect);
            DrawCompass(mapRect);
            DrawScaleBar(mapRect, localView, aspect);

            DrawFrameOutline(mapRect, BorderCol);
        }

        void DrawLiftsOverlay(Rect mapRect, Rect localView, float aspect, Matrix4x4 baseMatrix)
        {
            var lifts = catalog.Lifts;
            var labels = catalog.LiftLabels;

            for (int l = 0; l < lifts.Length; l++)
            {
                var lift = lifts[l];
                bool isHovered = hovered.Kind == MapHoverKind.Lift && hovered.Index == l;
                var botLocal = catalog.LiftLocalPosition(l, localView, aspect, viewport);

                // Bottom boarding station type icon badge.
                if (IsInside(botLocal, localView, 14f, 14f))
                {
                    var bot = mapRect.position + botLocal;
                    float badge = isHovered ? 24f : 19f;
                    var rimCol = isHovered ? UiKit.Accent : Color.white;
                    var fillCol = lift.Kind == LiftKind.Gondola
                        ? new Color(0.72f, 0.14f, 0.15f, 0.96f)
                        : new Color(0.11f, 0.17f, 0.26f, 0.94f);
                    DrawCircleIcon(bot, badge, fillCol, rimCol, MapIcons.ForLift(lift.Kind), Color.white);
                }

                // Highlight top station ring when hovered.
                if (isHovered)
                {
                    var topLocal = viewport.UvToLocal(lift.TopUv, localView, aspect);
                    if (IsInside(topLocal, localView, 14f, 14f))
                    {
                        var top = mapRect.position + topLocal;
                        DrawTinted(new Rect(top.x - 11f, top.y - 11f, 22f, 22f), MapIcons.Ring, UiKit.Accent);
                    }
                }

                // Lift name placed by the overlap-free layout solver.
                var placed = labels[l];
                if (!placed.Visible) continue;

                float textW = liftTextWidths[l];
                float iconS = 13f;
                float pillW = placed.Width;
                float pillH = placed.Height;
                var mid = mapRect.position + placed.Center;
                GUI.matrix = MapViewport.RotateMatrix(baseMatrix, mid, placed.AngleDeg);
                var pill = new Rect(mid.x - pillW * 0.5f, mid.y - pillH * 0.5f, pillW, pillH);
                ui.Panel(new Rect(pill.x - 1f, pill.y - 1f, pill.width + 2f, pill.height + 2f),
                         isHovered ? UiKit.Accent : new Color(0.08f, 0.12f, 0.18f, 0.45f));
                ui.Panel(pill, isHovered ? LiftPillHoverBg : LiftPillBg);
                DrawTinted(new Rect(pill.x + 4f, pill.y + (pillH - iconS) * 0.5f, iconS, iconS),
                           MapIcons.ForLift(lift.Kind), DarkInk);
                GUI.Label(new Rect(pill.x + iconS + 8f, pill.y, textW + 4f, pillH), lift.Name, liftPillStyle);
                GUI.matrix = baseMatrix;
            }
        }

        void DrawPisteLabelsOverlay(Rect mapRect, Matrix4x4 baseMatrix)
        {
            var pistes = catalog.Pistes;
            var labels = catalog.PisteLabels;

            for (int p = 0; p < pistes.Length; p++)
            {
                var placed = labels[p];
                if (!placed.Visible) continue;

                var piste = pistes[p];
                bool isHovered = hovered.Kind == MapHoverKind.Piste && hovered.Index == p;
                float textW = pisteTextWidths[p];
                float dotS = 10f;
                float pillW = placed.Width;
                float pillH = placed.Height;

                var pos = mapRect.position + placed.Center;
                GUI.matrix = MapViewport.RotateMatrix(baseMatrix, pos, placed.AngleDeg);
                var pill = new Rect(pos.x - pillW * 0.5f, pos.y - pillH * 0.5f, pillW, pillH);
                var gradeCol = MapData.RunColour(piste.Grade);
                ui.Panel(new Rect(pill.x - 1f, pill.y - 1f, pill.width + 2f, pill.height + 2f),
                         isHovered ? UiKit.Accent : new Color(1f, 1f, 1f, 0.35f));
                ui.Panel(pill, isHovered ? PillHoverBg : PillBg);

                var dotRect = new Rect(pill.x + 5f, pill.y + (pillH - dotS) * 0.5f, dotS, dotS);
                DrawTinted(new Rect(dotRect.x - 1f, dotRect.y - 1f, dotS + 2f, dotS + 2f), MapIcons.Circle, Color.white);
                DrawTinted(dotRect, MapIcons.Circle, gradeCol);

                GUI.Label(new Rect(pill.x + dotS + 10f, pill.y, textW + 4f, pillH), piste.BadgeText, pillStyle);
                GUI.matrix = baseMatrix;
            }
        }

        void DrawLandmarksOverlay(Rect mapRect, Rect localView, float aspect)
        {
            var landmarks = catalog.Landmarks;
            var labels = catalog.LandmarkLabels;

            for (int i = 0; i < landmarks.Length; i++)
            {
                var lm = landmarks[i];
                bool isHovered = hovered.Kind == MapHoverKind.Landmark && hovered.Index == i;
                var localPos = catalog.LandmarkLocalPosition(i, localView, aspect, viewport);
                if (!IsInside(localPos, localView, 16f, 16f)) continue;

                var pos = mapRect.position + localPos;
                bool major = lm.Kind is MapLandmarkKind.Summit or MapLandmarkKind.Village or MapLandmarkKind.HeliDrop;
                float size = isHovered ? 30f : major ? 26f : 22f;
                var accent = MapCatalog.LandmarkAccent(lm.Kind);
                var rim = isHovered ? UiKit.Accent : Color.white;
                DrawCircleIcon(pos, size, accent, rim, MapIcons.ForLandmark(lm.Kind), Color.white);

                var placed = labels[i];
                if (!placed.Visible) continue;

                float textW = landmarkTextWidths[i];
                float pillW = placed.Width;
                float pillH = placed.Height;
                var center = mapRect.position + placed.Center;
                var pill = new Rect(center.x - pillW * 0.5f, center.y - pillH * 0.5f, pillW, pillH);
                ui.Panel(new Rect(pill.x - 1f, pill.y - 1f, pill.width + 2f, pill.height + 2f),
                         isHovered ? UiKit.Accent : new Color(1f, 1f, 1f, 0.35f));
                ui.Panel(pill, isHovered ? PillHoverBg : PillBg);
                GUI.Label(new Rect(pill.x + 7f, pill.y, textW + 2f, pillH), lm.ShortLabel, pillStyle);
            }
        }

        void DrawPlayerMarker(Rect mapRect, Rect localView, float aspect, Matrix4x4 baseMatrix)
        {
            if (!rider) return;
            var uv = MapData.ToMap(rider.transform.position);
            var localPos = viewport.UvToLocal(uv, localView, aspect);
            if (!IsInside(localPos, localView, 14f, 14f)) return;

            var pos = mapRect.position + localPos;

            // Gentle pulsing beacon ring so the player spots themselves instantly.
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.4f);
            float ringSize = Mathf.Lerp(32f, 44f, pulse);
            DrawTinted(new Rect(pos.x - ringSize * 0.5f, pos.y - ringSize * 0.5f, ringSize, ringSize),
                       MapIcons.Ring, new Color(1f, 0.82f, 0.14f, Mathf.Lerp(0.75f, 0.18f, pulse)));

            // Rotated navigation arrow pointing along rider.Heading.
            float arrowSize = 32f;
            GUI.matrix = MapViewport.RotateMatrix(baseMatrix, pos, rider.Heading);
            GUI.DrawTexture(new Rect(pos.x - arrowSize * 0.5f, pos.y - arrowSize * 0.5f, arrowSize, arrowSize),
                            MapIcons.PlayerArrow, ScaleMode.StretchToFill, true);
            GUI.matrix = baseMatrix;
        }

        void PingAtLocal(Vector2 localPos, Rect localView, float aspect)
        {
            var uv = viewport.LocalToUv(localPos, localView, aspect);
            var xz = MapData.FromMap(new Vector2(Mathf.Clamp01(uv.x), Mathf.Clamp01(uv.y)));
            PingSystem.PlaceAt(MountainShape.OnSnow(xz));
        }

        string PingLabel(ulong sender)
        {
            bool online = NetSession.Online;
            int version = NetSession.NamesVersion;
            var lang = GameSettings.Lang;
            if (pingNameCache.TryGetValue(sender, out var cached)
                && cached.version == version && cached.lang == lang && cached.online == online)
                return cached.label;
            string label = online || !string.IsNullOrEmpty(NetSession.OwnName)
                ? NetSession.NameOf(sender)
                : GameSettings.T("İşaret", "Ping");
            pingNameCache[sender] = (version, lang, online, label);
            return label;
        }

        void DrawPingsOverlay(Rect mapRect, Rect localView, float aspect)
        {
            int count = PingSystem.GetActiveForCurrentMap(pingBuffer);
            if (count == 0) return;

            float now = Time.unscaledTime;
            for (int i = 0; i < count; i++)
            {
                var ping = pingBuffer[i];
                var uv = MapData.ToMap(ping.Position);
                var localPos = viewport.UvToLocal(uv, localView, aspect);
                if (!IsInside(localPos, localView, 12f, 12f)) continue;

                float remaining = PingBoard.Remaining(ping, now);
                float fade = Mathf.Clamp01(remaining / 0.7f);
                var colour = NameTag.ColourOf(ping.Sender);
                var pos = mapRect.position + localPos;

                float pulse = (now * 1.4f + ping.Sender * 0.37f) % 1f;
                float ringSize = Mathf.Lerp(16f, 44f, pulse);
                DrawTinted(new Rect(pos.x - ringSize * 0.5f, pos.y - ringSize * 0.5f, ringSize, ringSize),
                           MapIcons.Ring, new Color(colour.r, colour.g, colour.b, (1f - pulse) * 0.9f * fade));
                DrawTinted(new Rect(pos.x - 8f, pos.y - 8f, 16f, 16f), MapIcons.Circle, new Color(1f, 1f, 1f, fade));
                DrawTinted(new Rect(pos.x - 6f, pos.y - 6f, 12f, 12f), MapIcons.Circle, new Color(colour.r, colour.g, colour.b, fade));

                string label = PingLabel(ping.Sender);
                float textW = MeasureStyle(pillStyle, label);
                float pillW = textW + 14f;
                float pillH = 20f;
                var pill = new Rect(Mathf.Clamp(pos.x - pillW * 0.5f, mapRect.x + 6f, mapRect.xMax - pillW - 6f),
                                    Mathf.Clamp(pos.y - 30f, mapRect.y + 6f, mapRect.yMax - pillH - 6f), pillW, pillH);
                ui.Alpha = fade;
                ui.Panel(new Rect(pill.x - 1f, pill.y - 1f, pill.width + 2f, pill.height + 2f), colour);
                ui.Panel(pill, PillBg);
                var prevCol = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, fade);
                GUI.Label(new Rect(pill.x + 7f, pill.y, textW + 2f, pillH), label, pillStyle);
                GUI.color = prevCol;
                ui.Alpha = 1f;
            }
        }

        void DrawCompass(Rect mapRect)
        {
            var bg = new Rect(mapRect.x + 12f, mapRect.y + 12f, 58f, 66f);
            ui.Panel(bg, ControlBg);
            DrawTinted(new Rect(bg.x + 9f, bg.y + 18f, 40f, 40f), MapIcons.Compass, Color.white);
            GUI.Label(new Rect(bg.x, bg.y + 2f, bg.width, 18f), GameSettings.T("K", "N"), compassTextStyle);
        }

        void DrawScaleBar(Rect mapRect, Rect localView, float aspect)
        {
            float worldWidth = MapData.MaxX - MapData.MinX;
            viewport.ScaleBar(localView, aspect, worldWidth, 110f, out int metres, out float barUnits);
            barUnits = Mathf.Clamp(barUnits, 44f, 170f);

            if (scaleBarText.Stale(metres)) scaleBarText.Text = MapCatalog.FormatMetres(metres);
            int zoomPct = Mathf.RoundToInt(viewport.Zoom * 100f);
            if (zoomPercentText.Stale(zoomPct)) zoomPercentText.Text = $"%{zoomPct}";

            float boxW = barUnits + 84f;
            var box = new Rect(mapRect.x + 12f, mapRect.yMax - 52f, boxW, 40f);
            ui.Panel(box, ControlBg);

            // Ruled cartographic scale bar.
            float bx = box.x + 12f, by = box.y + 24f;
            ui.Flat(new Rect(bx, by, barUnits, 4f), Color.white);
            ui.Flat(new Rect(bx + barUnits * 0.5f, by, barUnits * 0.5f, 4f), UiKit.Accent);
            ui.Flat(new Rect(bx, by - 4f, 2f, 8f), Color.white);
            ui.Flat(new Rect(bx + barUnits - 2f, by - 4f, 2f, 8f), Color.white);

            GUI.Label(new Rect(bx, box.y + 4f, barUnits, 18f), scaleBarText.Text, compassTextStyle);
            GUI.Label(new Rect(box.xMax - 64f, box.y, 56f, box.height), zoomPercentText.Text, legendCountStyle);
        }

        void DrawZoomControls(Rect btnOut, Rect btnReset, Rect btnIn, Rect btnLocate,
                              Vector2 mouse, Rect localView, float aspect)
        {
            var center = new Vector2(localView.width * 0.5f, localView.height * 0.5f);
            if (DrawMiniButton(btnOut, "-", mouse))
                viewport.ZoomAround(0.75f, center, localView, aspect);
            if (DrawMiniButton(btnReset, "1:1", mouse))
                viewport.Reset();
            if (DrawMiniButton(btnIn, "+", mouse))
                viewport.ZoomAround(1.33f, center, localView, aspect);

            // Locate player button uses the cached PlayerArrow texture so no exotic glyph is needed.
            bool overLocate = btnLocate.Contains(mouse);
            ui.Panel(btnLocate, overLocate ? UiKit.Accent : ControlBg);
            GUI.DrawTexture(new Rect(btnLocate.center.x - 11f, btnLocate.center.y - 11f, 22f, 22f),
                            MapIcons.PlayerArrow, ScaleMode.StretchToFill, true);
            if ((GUI.Button(btnLocate, GUIContent.none, GUIStyle.none) || PadClicked(btnLocate)) && rider)
                viewport.FocusOn(MapData.ToMap(rider.transform.position), 2.1f, localView, aspect);
        }

        bool DrawMiniButton(Rect rect, string label, Vector2 mouse)
        {
            bool over = rect.Contains(mouse);
            ui.Panel(rect, over ? UiKit.Accent : ControlBg);
            smallButtonStyle.normal.textColor = over ? DarkInk : Color.white;
            GUI.Label(rect, label, smallButtonStyle);
            smallButtonStyle.normal.textColor = Color.white;
            return GUI.Button(rect, GUIContent.none, GUIStyle.none) || PadClicked(rect);
        }

        string CountForGrade(Grade grade) => grade switch
        {
            Grade.Blue => catalog.BlueCountText,
            Grade.Red => catalog.RedCountText,
            Grade.Black => catalog.BlackCountText,
            Grade.Park => catalog.ParkCountText,
            _ => catalog.RoadCountText
        };

        void DrawHoverCard(MapHover hover, Vector2 mouse, Rect bounds)
        {
            float titleW = MeasureStyle(cardTitleStyle, hover.Title);
            float subW = MeasureStyle(cardSubStyle, hover.Subtitle);
            float cardW = Mathf.Clamp(Mathf.Max(268f, Mathf.Max(titleW, subW) + 74f), 268f, 360f);
            float cardH = 166f;

            float cx = mouse.x + 18f;
            float cy = mouse.y + 18f;
            if (cx + cardW > bounds.xMax - 12f) cx = mouse.x - cardW - 16f;
            if (cy + cardH > bounds.yMax - 12f) cy = mouse.y - cardH - 16f;
            cx = Mathf.Clamp(cx, bounds.x + 10f, bounds.xMax - cardW - 10f);
            cy = Mathf.Clamp(cy, bounds.y + 10f, bounds.yMax - cardH - 10f);

            var card = new Rect(cx, cy, cardW, cardH);
            ui.Sheet(card, HoverCardBg);
            DrawFrameOutline(card, new Color(1f, 1f, 1f, 0.22f));

            // Coloured top accent strip.
            ui.Flat(new Rect(card.x + 6f, card.y, card.width - 12f, 4f), hover.AccentColor);

            // Header badge + Title + Subtitle.
            var badgeCenter = new Vector2(card.x + 28f, card.y + 34f);
            if (hover.Kind == MapHoverKind.Piste)
            {
                DrawTinted(new Rect(badgeCenter.x - 13f, badgeCenter.y - 13f, 26f, 26f), MapIcons.Circle, Color.white);
                DrawTinted(new Rect(badgeCenter.x - 11f, badgeCenter.y - 11f, 22f, 22f), MapIcons.Circle, hover.AccentColor);
            }
            else if (hover.Kind == MapHoverKind.Lift)
            {
                DrawCircleIcon(badgeCenter, 28f, hover.AccentColor, Color.white, MapIcons.ForLift(hover.LiftKind), Color.white);
            }
            else
            {
                DrawCircleIcon(badgeCenter, 28f, hover.AccentColor, Color.white, MapIcons.ForLandmark(hover.LandmarkKind), Color.white);
            }

            GUI.Label(new Rect(card.x + 50f, card.y + 14f, cardW - 62f, 24f), hover.Title, cardTitleStyle);
            GUI.Label(new Rect(card.x + 50f, card.y + 38f, cardW - 62f, 20f), hover.Subtitle, cardSubStyle);

            ui.Flat(new Rect(card.x + 14f, card.y + 64f, cardW - 28f, 1f), DividerCol);

            // Two metrics side by side (Length & Height Drop / Rise / Altitude).
            float halfW = (cardW - 28f) * 0.5f;
            GUI.Label(new Rect(card.x + 14f, card.y + 72f, halfW, 16f), hover.Metric1Label, cardLabelStyle);
            GUI.Label(new Rect(card.x + 14f, card.y + 88f, halfW, 24f), hover.Metric1Value, cardValueStyle);

            GUI.Label(new Rect(card.x + 14f + halfW, card.y + 72f, halfW, 16f), hover.Metric2Label, cardLabelStyle);
            GUI.Label(new Rect(card.x + 14f + halfW, card.y + 88f, halfW, 24f), hover.Metric2Value, cardValueStyle);

            // Elevation line + Action hint bar.
            GUI.Label(new Rect(card.x + 14f, card.y + 114f, cardW - 28f, 18f), hover.AltitudeLine, cardSubStyle);

            var actionRect = new Rect(card.x + 12f, card.yMax - 28f, cardW - 24f, 20f);
            ui.Panel(actionRect, new Color(1f, 1f, 1f, 0.07f));
            cardActionStyle.normal.textColor = hover.CanTeleport ? UiKit.Accent : UiKit.Soft;
            GUI.Label(actionRect, hover.ActionHint, cardActionStyle);
        }

        void DrawCircleIcon(Vector2 center, float diameter, Color bg, Color rim, Texture2D icon, Color iconTint)
        {
            float r = diameter * 0.5f;
            DrawTinted(new Rect(center.x - r, center.y - r + 1.5f, diameter, diameter), MapIcons.Circle, new Color(0f, 0f, 0f, 0.32f));
            DrawTinted(new Rect(center.x - r - 1.5f, center.y - r - 1.5f, diameter + 3f, diameter + 3f), MapIcons.Circle, rim);
            DrawTinted(new Rect(center.x - r, center.y - r, diameter, diameter), MapIcons.Circle, bg);
            float iconSize = diameter * 0.64f;
            DrawTinted(new Rect(center.x - iconSize * 0.5f, center.y - iconSize * 0.5f, iconSize, iconSize), icon, iconTint);
        }

        void DrawFrameOutline(Rect r, Color colour)
        {
            ui.Flat(new Rect(r.x, r.y, r.width, 1.5f), colour);
            ui.Flat(new Rect(r.x, r.yMax - 1.5f, r.width, 1.5f), colour);
            ui.Flat(new Rect(r.x, r.y, 1.5f, r.height), colour);
            ui.Flat(new Rect(r.xMax - 1.5f, r.y, 1.5f, r.height), colour);
        }

        static void DrawTinted(Rect rect, Texture2D texture, Color colour)
        {
            var prev = GUI.color;
            GUI.color = colour;
            GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, true);
            GUI.color = prev;
        }

        static bool IsInside(Vector2 localPos, Rect localView, float padX, float padY) =>
            localPos.x >= padX && localPos.x <= localView.width - padX
            && localPos.y >= padY && localPos.y <= localView.height - padY;
    }
}
