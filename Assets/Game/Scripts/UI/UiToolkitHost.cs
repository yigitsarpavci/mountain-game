using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Mountain
{
    /// <summary>Toast severity tint for non-intrusive top-band notifications.</summary>
    public enum ToastKind { Info, Success, Warning, Error }

    /// <summary>One active notification in the toast queue.</summary>
    public struct ToastItem
    {
        public string Text;
        public ToastKind Kind;
        public float CreatedAt;
        public float Duration;
    }

    /// <summary>
    /// Shared notification bus for modern toast messages (village messages, personal records,
    /// photo-mode status, radial wheel notices). Fixed-size ring buffer: zero per-frame allocations.
    /// </summary>
    public static class UiToast
    {
        public const int Capacity = 4;
        static readonly ToastItem[] items = new ToastItem[Capacity];
        static int count;
        static int version;

        public static int Version => version;
        public static int Count => count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Array.Clear(items, 0, items.Length);
            count = 0;
            version = 0;
        }

        public static void Clear()
        {
            count = 0;
            version++;
        }

        public static void Show(string text, ToastKind kind = ToastKind.Info, float duration = 3.0f)
        {
            ShowAt(text, kind, Time.unscaledTime, duration);
        }

        /// <summary>Testable overload with explicit unscaled timestamp.</summary>
        public static void ShowAt(string text, ToastKind kind, float now, float duration = 3.0f)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            duration = Mathf.Max(0.8f, duration);
            // Deduplicate identical active message by refreshing its timer.
            for (int i = 0; i < count; i++)
            {
                if (items[i].Text == text)
                {
                    items[i].Kind = kind;
                    items[i].CreatedAt = now;
                    items[i].Duration = duration;
                    version++;
                    return;
                }
            }
            if (count >= Capacity)
            {
                for (int i = 1; i < Capacity; i++) items[i - 1] = items[i];
                count = Capacity - 1;
            }
            items[count++] = new ToastItem { Text = text, Kind = kind, CreatedAt = now, Duration = duration };
            version++;
        }

        public static void Prune(float now)
        {
            int write = 0;
            bool removed = false;
            for (int i = 0; i < count; i++)
            {
                if (now - items[i].CreatedAt < items[i].Duration) items[write++] = items[i];
                else removed = true;
            }
            if (removed)
            {
                count = write;
                version++;
            }
        }

        public static ToastItem Get(int index) => items[index];
    }

    /// <summary>
    /// Color-blind-safe palette and shape symbols for piste difficulty grades.
    /// Ensures difficulty is never communicated by color alone.
    /// </summary>
    public static class AlpinePalette
    {
        public static readonly Color Night = new(0.055f, 0.090f, 0.149f, 0.84f);       // #0E1726
        public static readonly Color Panel2 = new(0.086f, 0.133f, 0.212f, 0.88f);      // #162236
        public static readonly Color Snow = new(0.957f, 0.969f, 0.980f, 1f);           // #F4F7FA
        public static readonly Color Ice = new(0.663f, 0.788f, 0.910f, 1f);            // #A9C9E8
        public static readonly Color Slate = new(0.541f, 0.592f, 0.671f, 1f);          // #8A97AB
        public static readonly Color Orange = new(1.000f, 0.416f, 0.102f, 1f);         // #FF6A1A
        public static readonly Color FocusBlue = new(0.180f, 0.545f, 1.000f, 1f);      // #2E8BFF
        public static readonly Color RedPiste = new(0.898f, 0.220f, 0.231f, 1f);       // #E5383B
        public static readonly Color BlackPiste = new(0.067f, 0.067f, 0.067f, 1f);     // #111111
        public static readonly Color Success = new(0.239f, 0.863f, 0.592f, 1f);        // #3DDC97
        public static readonly Color Warning = new(1.000f, 0.773f, 0.259f, 1f);        // #FFC542

        /// <summary>Color-blind adapted piste color.</summary>
        public static Color PisteColor(Grade grade, GameSettings.ColorBlindMode mode)
        {
            if (mode == GameSettings.ColorBlindMode.Off)
            {
                return grade switch
                {
                    Grade.Blue => FocusBlue,
                    Grade.Red => RedPiste,
                    Grade.Black => BlackPiste,
                    Grade.Park => Orange,
                    _ => Ice
                };
            }
            // Okabe-Ito / high-separation categorical palette tuned per deficiency.
            return mode switch
            {
                GameSettings.ColorBlindMode.Tritanopia => grade switch
                {
                    Grade.Blue => new Color(0.00f, 0.62f, 0.68f, 1f),
                    Grade.Red => new Color(0.92f, 0.26f, 0.34f, 1f),
                    Grade.Black => BlackPiste,
                    Grade.Park => new Color(0.98f, 0.68f, 0.74f, 1f),
                    _ => Ice
                },
                _ => grade switch // Deuteranopia & Protanopia: blue vs bright vermilion-orange vs yellow-gold vs black
                {
                    Grade.Blue => new Color(0.18f, 0.56f, 1.00f, 1f),
                    Grade.Red => new Color(0.96f, 0.55f, 0.08f, 1f),
                    Grade.Black => BlackPiste,
                    Grade.Park => new Color(0.95f, 0.86f, 0.22f, 1f),
                    _ => Ice
                }
            };
        }

        /// <summary>Localized Turkish/English grade label.</summary>
        public static string GradeLabel(Grade grade) => grade switch
        {
            Grade.Blue => GameSettings.T("Mavi", "Blue"),
            Grade.Red => GameSettings.T("Kırmızı", "Red"),
            Grade.Black => GameSettings.T("Siyah", "Black"),
            Grade.Park => GameSettings.T("Park", "Park"),
            _ => ""
        };

        /// <summary>Color for toast severity indicator dot.</summary>
        public static Color ToastColor(ToastKind kind) => kind switch
        {
            ToastKind.Success => Success,
            ToastKind.Warning => Warning,
            ToastKind.Error => RedPiste,
            _ => Orange
        };
    }

    /// <summary>
    /// Subtle procedural UI feedback sounds (hover, click, tab switch, back/cancel).
    /// Uses AudioSource.ignoreListenerPause = true so menus stay tactile while paused.
    /// Zero external audio dependencies; generated once on first play.
    /// </summary>
    public static class UiAudio
    {
        public enum Cue { Hover, Click, Tab, Back }

        static AudioSource source;
        static AudioClip hoverClip, clickClip, tabClip, backClip;
        static float lastHoverAt = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            if (source) DestroyObj(source.gameObject);
            DestroyObj(hoverClip); DestroyObj(clickClip); DestroyObj(tabClip); DestroyObj(backClip);
            source = null;
            hoverClip = clickClip = tabClip = backClip = null;
            lastHoverAt = -1f;
        }

        static void DestroyObj(UnityEngine.Object o)
        {
            if (!o) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o);
        }

        public static void Play(Cue cue)
        {
            if (!Application.isPlaying || !GameSettings.UiAudio) return;
            bool mixerActive = AudioRouting.IsActive;
            float vol = mixerActive ? GameSettings.Volume * GameSettings.UiVolume : GameSettings.Volume * GameSettings.Effects;
            if (vol <= 0.001f) return;
            if (cue == Cue.Hover)
            {
                if (Time.unscaledTime - lastHoverAt < 0.035f) return;
                lastHoverAt = Time.unscaledTime;
            }
            EnsureReady();
            if (!source) return;
            var (clip, gain) = cue switch
            {
                Cue.Hover => (hoverClip, 0.22f),
                Cue.Click => (clickClip, 0.42f),
                Cue.Tab => (tabClip, 0.30f),
                _ => (backClip, 0.32f)
            };
            float scale = mixerActive && source.outputAudioMixerGroup != null ? 1f : vol;
            if (clip) source.PlayOneShot(clip, Mathf.Clamp01(gain * scale));
        }

        static void EnsureReady()
        {
            if (!source)
            {
                var go = new GameObject("UI Audio") { hideFlags = HideFlags.HideAndDontSave };
                UnityEngine.Object.DontDestroyOnLoad(go);
                source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.ignoreListenerPause = true;
                AudioRouting.Route(source, AudioBus.UI);
            }
            if (!hoverClip) hoverClip = SynthTone("ui_hover", 0.028f, 620f, 760f, 0.45f);
            if (!clickClip) clickClip = SynthTone("ui_click", 0.055f, 440f, 880f, 0.65f);
            if (!tabClip) tabClip = SynthTone("ui_tab", 0.045f, 520f, 680f, 0.50f);
            if (!backClip) backClip = SynthTone("ui_back", 0.058f, 520f, 320f, 0.55f);
        }

        static AudioClip SynthTone(string name, float seconds, float f0, float f1, float amp)
        {
            const int rate = 22050;
            int samples = Mathf.Max(64, Mathf.RoundToInt(seconds * rate));
            var data = new float[samples];
            float phase = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float env = Mathf.Sin(Mathf.Min(1f, t * 10f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - t, 2.2f);
                float freq = Mathf.Lerp(f0, f1, t);
                phase += 2f * Mathf.PI * freq / rate;
                data[i] = Mathf.Sin(phase) * env * amp;
            }
            var clip = AudioClip.Create(name, samples, 1, rate, false);
            clip.hideFlags = HideFlags.HideAndDontSave;
            clip.SetData(data, 0);
            return clip;
        }
    }

    /// <summary>
    /// Live current-run telemetry displayed on the Pause screen ("Bu İniş") and HUD peak readout.
    /// Updated from PrototypeHud without allocations.
    /// </summary>
    public static class RunTelemetry
    {
        public static float ElapsedSeconds { get; private set; }
        public static float TopSpeedKmh { get; private set; }
        public static float DistanceMetres { get; private set; }
        public static float VerticalDescentMetres { get; private set; }
        public static float AirtimeSeconds { get; private set; }
        public static int RunPoints { get; private set; }
        public static int ComboCount { get; private set; }
        public static float ComboTimer { get; private set; }
        public const float ComboWindowSeconds = RiderMotor.ChainSeconds;

        static Vector3 lastPos;
        static bool hasPos;
        static int lastScore;
        static int lastAwards;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Reset();

        public static void Reset()
        {
            ElapsedSeconds = 0f;
            TopSpeedKmh = 0f;
            DistanceMetres = 0f;
            VerticalDescentMetres = 0f;
            AirtimeSeconds = 0f;
            RunPoints = 0;
            ComboCount = 0;
            ComboTimer = 0f;
            hasPos = false;
            lastScore = 0;
            lastAwards = 0;
        }

        public static void Sample(RiderMotor rider, float dt)
        {
            if (!rider || !rider.Body || dt <= 0f) return;
            var pos = rider.transform.position;
            if (!hasPos)
            {
                lastPos = pos;
                hasPos = true;
                lastScore = rider.Score;
                lastAwards = rider.Awards;
                return;
            }

            if (rider.Score < lastScore)
            {
                // New run / score reset.
                Reset();
                lastPos = pos;
                hasPos = true;
                lastScore = rider.Score;
                lastAwards = rider.Awards;
                return;
            }

            if (rider.Score > lastScore)
            {
                RunPoints += rider.Score - lastScore;
                lastScore = rider.Score;
            }
            if (rider.Awards > lastAwards)
            {
                lastAwards = rider.Awards;
                ComboCount = rider.Chain;
                ComboTimer = ComboWindowSeconds;
            }
            if (rider.Crashed)
            {
                ComboCount = 0;
                ComboTimer = 0f;
            }
            else if (ComboTimer > 0f)
            {
                ComboTimer = Mathf.Max(0f, ComboTimer - dt);
                if (ComboTimer <= 0f) ComboCount = 0;
            }

            var step = pos - lastPos;
            lastPos = pos;
            bool teleported = step.sqrMagnitude > 400f;
            if (!rider.Carried && !teleported)
            {
                ElapsedSeconds += dt;
                float speed = rider.SpeedKmh;
                if (speed > TopSpeedKmh) TopSpeedKmh = speed;
                DistanceMetres += step.magnitude;
                if (step.y < 0f) VerticalDescentMetres += -step.y;
                if (!rider.Grounded && !rider.Crashed && !rider.WingOpen && !rider.Wingsuit)
                    AirtimeSeconds += dt;
            }
        }

        public static string FormatDuration(float seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            int m = total / 60;
            int s = total % 60;
            return $"{m:00}:{s:00}";
        }
    }

    /// <summary>
    /// Runtime factory and shared style/font/gradient cache for Unity 6 UI Toolkit documents.
    /// Ensures every runtime UIDocument gets a valid PanelSettings, PanelTextSettings, SDF font
    /// assets (Barlow Condensed + Barlow), and MountainTheme.uss so text always renders crisply.
    /// </summary>
    public static class UiToolkitHost
    {
        static StyleSheet themeSheet;
        static ThemeStyleSheet defaultTheme;
        static PanelTextSettings textSettings;
        static Font displayBoldTtf, displayExtraBoldTtf, bodyRegularTtf, bodyMediumTtf, bodySemiBoldTtf, bodyBoldTtf;
        static FontAsset displayBoldAsset, displayExtraBoldAsset, bodyRegularAsset, bodyBoldAsset;
        static Texture2D leftScrimTex, bottomScrimTex;
        static bool loaded;

        public static FontDefinition DisplayFont => ToFontDef(displayBoldAsset, displayBoldTtf);
        public static FontDefinition DisplayExtraBoldFont => ToFontDef(displayExtraBoldAsset, displayExtraBoldTtf);
        public static FontDefinition BodyFont => ToFontDef(bodyRegularAsset, bodyRegularTtf);
        public static FontDefinition BodyBoldFont => ToFontDef(bodyBoldAsset, bodyBoldTtf);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            loaded = false;
            themeSheet = null;
            defaultTheme = null;
            textSettings = null;
            displayBoldTtf = displayExtraBoldTtf = bodyRegularTtf = bodyMediumTtf = bodySemiBoldTtf = bodyBoldTtf = null;
            displayBoldAsset = displayExtraBoldAsset = bodyRegularAsset = bodyBoldAsset = null;
            leftScrimTex = bottomScrimTex = null;
        }

        static void EnsureAssets()
        {
            if (loaded) return;
            loaded = true;

            defaultTheme = Resources.Load<ThemeStyleSheet>("MountainTheme");
            themeSheet = Resources.Load<StyleSheet>("MountainStyles");

            displayBoldTtf = Resources.Load<Font>("Fonts/BarlowCondensed-Bold") ?? UiKit.Typeface;
            displayExtraBoldTtf = Resources.Load<Font>("Fonts/BarlowCondensed-ExtraBold") ?? displayBoldTtf;
            bodyRegularTtf = Resources.Load<Font>("Fonts/Barlow-Regular") ?? UiKit.Typeface;
            bodyMediumTtf = Resources.Load<Font>("Fonts/Barlow-Medium") ?? bodyRegularTtf;
            bodySemiBoldTtf = Resources.Load<Font>("Fonts/Barlow-SemiBold") ?? bodyMediumTtf;
            bodyBoldTtf = Resources.Load<Font>("Fonts/Barlow-Bold") ?? bodySemiBoldTtf;

            bodyRegularAsset = MakeSdf(bodyRegularTtf);
            bodyBoldAsset = MakeSdf(bodyBoldTtf) ?? bodyRegularAsset;
            displayBoldAsset = MakeSdf(displayBoldTtf) ?? bodyBoldAsset;
            displayExtraBoldAsset = MakeSdf(displayExtraBoldTtf) ?? displayBoldAsset;

            textSettings = ScriptableObject.CreateInstance<PanelTextSettings>();
            textSettings.hideFlags = HideFlags.HideAndDontSave;
            if (bodyRegularAsset) textSettings.defaultFontAsset = bodyRegularAsset;
            var fallbacks = new List<FontAsset>();
            if (bodyBoldAsset && bodyBoldAsset != bodyRegularAsset) fallbacks.Add(bodyBoldAsset);
            if (displayBoldAsset) fallbacks.Add(displayBoldAsset);
            var fallbackOs = MakeSdf(UiKit.Typeface);
            if (fallbackOs) fallbacks.Add(fallbackOs);
            textSettings.fallbackFontAssets = fallbacks;
        }

        static FontAsset MakeSdf(Font ttf)
        {
            if (!ttf) return null;
            try
            {
                var fa = FontAsset.CreateFontAsset(ttf);
                if (fa) fa.hideFlags = HideFlags.HideAndDontSave;
                return fa;
            }
            catch
            {
                return null;
            }
        }

        static FontDefinition ToFontDef(FontAsset sdf, Font fallbackTtf)
        {
            if (sdf) return FontDefinition.FromSDFFont(sdf);
            if (fallbackTtf) return FontDefinition.FromFont(fallbackTtf);
            return default;
        }

        /// <summary>Creates a runtime UIDocument with properly initialized PanelSettings, fonts and theme.</summary>
        public static UIDocument CreateDocument(Transform parent, string name, float sortingOrder)
        {
            EnsureAssets();
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var doc = go.AddComponent<UIDocument>();

            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.name = name + " PanelSettings";
            ps.hideFlags = HideFlags.HideAndDontSave;
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1920, 1080);
            ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            ps.match = 0.5f;
            ps.sortingOrder = sortingOrder;
            ps.clearColor = false;
            ps.clearDepthStencil = true;
            if (defaultTheme) ps.themeStyleSheet = defaultTheme;
            if (textSettings) ps.textSettings = textSettings;

            doc.panelSettings = ps;
            doc.sortingOrder = sortingOrder;
            AttachTheme(doc.rootVisualElement);
            return doc;
        }

        public static void AttachTheme(VisualElement root)
        {
            if (root == null) return;
            EnsureAssets();
            if (themeSheet && !root.styleSheets.Contains(themeSheet))
                root.styleSheets.Add(themeSheet);
            root.style.unityFontDefinition = BodyFont;
            ApplyAccessibility(root);
        }

        /// <summary>Applies Reduce Motion and Text Scale accessibility classes/factors to a UI root.</summary>
        public static void ApplyAccessibility(VisualElement root)
        {
            if (root == null) return;
            root.EnableInClassList("reduce-motion", GameSettings.ReduceMotion);
            root.EnableInClassList("text-scale-large", GameSettings.TextSize == GameSettings.TextScaleOption.Large);
            root.EnableInClassList("text-scale-xlarge", GameSettings.TextSize == GameSettings.TextScaleOption.ExtraLarge);
        }

        /// <summary>Sets condensed display font on a label (titles, big numbers, menu rows).</summary>
        public static Label UseDisplayFont(Label label, bool extraBold = false)
        {
            EnsureAssets();
            label.style.unityFontDefinition = extraBold ? DisplayExtraBoldFont : DisplayFont;
            return label;
        }

        /// <summary>Sets bold body font on a label.</summary>
        public static Label UseBodyBold(Label label)
        {
            EnsureAssets();
            label.style.unityFontDefinition = BodyBoldFont;
            return label;
        }

        /// <summary>Smooth editorial left-to-right dark gradient scrim texture for Start/Pause screens.</summary>
        public static Texture2D LeftScrimTexture
        {
            get
            {
                if (leftScrimTex) return leftScrimTex;
                const int w = 128, h = 4;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
                    { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                for (int x = 0; x < w; x++)
                {
                    float u = x / (w - 1f);
                    float a = 1f - u * u * (3f - 2f * u);
                    a = Mathf.Clamp01(a * 0.92f);
                    var c = new Color(0.055f, 0.090f, 0.149f, a);
                    for (int y = 0; y < h; y++) tex.SetPixel(x, y, c);
                }
                tex.Apply();
                leftScrimTex = tex;
                return leftScrimTex;
            }
        }

        /// <summary>Subtle bottom-to-top dark gradient scrim texture for bottom metadata readability.</summary>
        public static Texture2D BottomScrimTexture
        {
            get
            {
                if (bottomScrimTex) return bottomScrimTex;
                const int w = 4, h = 64;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
                    { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                for (int y = 0; y < h; y++)
                {
                    float v = y / (h - 1f);
                    float a = (1f - v * v * (3f - 2f * v)) * 0.78f;
                    var c = new Color(0.055f, 0.090f, 0.149f, Mathf.Clamp01(a));
                    for (int x = 0; x < w; x++) tex.SetPixel(x, y, c);
                }
                tex.Apply();
                bottomScrimTex = tex;
                return bottomScrimTex;
            }
        }

        /// <summary>Builds a modern keycap badge element (border 1.5px, radius 6px).</summary>
        public static VisualElement MakeKeycap(string key)
        {
            var cap = new VisualElement();
            cap.AddToClassList("keycap");
            cap.pickingMode = PickingMode.Ignore;
            var lbl = new Label(key);
            lbl.AddToClassList("keycap__text");
            lbl.pickingMode = PickingMode.Ignore;
            UseBodyBold(lbl);
            cap.Add(lbl);
            return cap;
        }

        /// <summary>Builds a keycap + action hint pair for footers and HUD corners.</summary>
        public static VisualElement MakeHintItem(string key, string action)
        {
            var row = new VisualElement();
            row.AddToClassList("hint-item");
            row.pickingMode = PickingMode.Ignore;
            row.Add(MakeKeycap(key));
            var lbl = new Label(action);
            lbl.AddToClassList("hint-label");
            lbl.pickingMode = PickingMode.Ignore;
            row.Add(lbl);
            return row;
        }

        // ---------- A whole-screen page in the Esc menu's look, shared by every other big screen ----------

        /// <summary>
        /// Dims the game and lays out a page the way the Esc menu's own pages are: big title and subtitle top left,
        /// room for buttons top right, the content below, key hints along the bottom. Returns the content area.
        /// </summary>
        public static VisualElement MakePage(VisualElement root, string title, string subtitle,
                                             out VisualElement buttons, out VisualElement hints, bool dimmed = true)
        {
            if (dimmed)
            {
                var dim = new VisualElement { pickingMode = PickingMode.Position };
                dim.AddToClassList("backdrop-dim");
                root.Add(dim);
                foreach (var (name, texture) in new[] { ("scrim-left", LeftScrimTexture), ("scrim-bottom", BottomScrimTexture) })
                {
                    var scrim = new VisualElement { pickingMode = PickingMode.Ignore };
                    scrim.AddToClassList(name);
                    scrim.style.backgroundImage = new StyleBackground(texture);
                    root.Add(scrim);
                }
            }

            var page = new VisualElement { name = "page", pickingMode = PickingMode.Ignore };
            page.AddToClassList("page");
            root.Add(page);

            var head = new VisualElement { pickingMode = PickingMode.Ignore };
            head.AddToClassList("page__head");
            page.Add(head);

            var words = new VisualElement { pickingMode = PickingMode.Ignore };
            head.Add(words);
            var big = UseDisplayFont(new Label(title), extraBold: true);
            big.AddToClassList("screen-title");
            words.Add(big);
            if (!string.IsNullOrEmpty(subtitle))
            {
                var small = new Label(subtitle);
                small.AddToClassList("screen-subtitle");
                small.style.marginBottom = 0;
                words.Add(small);
            }

            buttons = new VisualElement { pickingMode = PickingMode.Ignore };
            buttons.style.flexDirection = FlexDirection.Row;
            head.Add(buttons);

            var body = new VisualElement { name = "page-body", pickingMode = PickingMode.Ignore };
            body.style.flexGrow = 1;
            body.style.flexShrink = 1;
            page.Add(body);

            var foot = new VisualElement { pickingMode = PickingMode.Ignore };
            foot.AddToClassList("footer-hints");
            root.Add(foot);
            hints = new VisualElement { pickingMode = PickingMode.Ignore };
            hints.AddToClassList("hint-group");
            foot.Add(hints);
            return body;
        }

        /// <summary>
        /// A place for a page's content that always fits: nothing in it is squeezed below its own text, and when
        /// it is taller than the screen leaves for it (a small window, a longer language) all of it gets smaller together.
        /// </summary>
        public static VisualElement MakeFitted(VisualElement body)
        {
            var inner = new VisualElement { name = "page-fit", pickingMode = PickingMode.Ignore };
            inner.AddToClassList("page-fit");
            inner.style.transformOrigin = new TransformOrigin(0f, 0f, 0f);
            body.Add(inner);
            float scale = 1f;
            void Fit()
            {
                float room = body.contentRect.height, tall = inner.layout.height;
                if (!(room > 1f) || !(tall > 1f)) return;
                // Smaller also means wider in the content's own units, so lines get fewer: step toward the fit.
                float wanted = Mathf.Clamp(Mathf.Min(1f, scale * Mathf.Sqrt(room / (tall * scale))), 0.5f, 1f);
                bool fits = tall * scale <= room + 0.5f;
                if (fits && (scale >= 1f || tall * scale > room * 0.96f)) return;
                if (Mathf.Abs(wanted - scale) < 0.002f) { if (fits) return; wanted = Mathf.Max(0.5f, scale - 0.004f); if (wanted == scale) return; }
                scale = wanted;
                inner.style.scale = new Scale(new Vector3(scale, scale, 1f));
                inner.style.width = Length.Percent(100f / scale);
            }
            body.RegisterCallback<GeometryChangedEvent>(_ => Fit());
            inner.RegisterCallback<GeometryChangedEvent>(_ => Fit());
            return inner;
        }

        /// <summary>The Esc menu's button.</summary>
        public static VisualElement MakeButton(string text, System.Action onClick, bool primary = false)
        {
            var btn = new VisualElement();
            btn.AddToClassList("action-btn");
            if (primary) btn.AddToClassList("action-btn--primary");
            var lbl = UseBodyBold(new Label(text));
            lbl.AddToClassList("action-btn__label");
            lbl.pickingMode = PickingMode.Ignore;
            btn.Add(lbl);
            btn.RegisterCallback<ClickEvent>(_ => { UiAudio.Play(UiAudio.Cue.Click); onClick(); });
            btn.RegisterCallback<PointerEnterEvent>(_ => UiAudio.Play(UiAudio.Cue.Hover));
            return btn;
        }

        /// <summary>The settings page's tab.</summary>
        public static VisualElement MakeTab(string text, bool active, System.Action onClick)
        {
            var tab = new VisualElement();
            tab.AddToClassList("settings-tab");
            if (active) tab.AddToClassList("settings-tab--active");
            var lbl = UseDisplayFont(new Label(text));
            lbl.AddToClassList("settings-tab__label");
            lbl.pickingMode = PickingMode.Ignore;
            tab.Add(lbl);
            tab.RegisterCallback<ClickEvent>(_ => onClick());
            tab.RegisterCallback<PointerEnterEvent>(_ => UiAudio.Play(UiAudio.Cue.Hover));
            return tab;
        }

        /// <summary>A card of the Esc menu with its heading.</summary>
        public static VisualElement MakeCard(VisualElement parent, string heading)
        {
            var card = new VisualElement { pickingMode = PickingMode.Ignore };
            card.AddToClassList("alpine-card");
            card.AddToClassList("page-card");
            parent.Add(card);
            if (!string.IsNullOrEmpty(heading)) card.Add(MakeHeading(heading));
            return card;
        }

        public static Label MakeHeading(string text)
        {
            var lbl = UseDisplayFont(new Label(text));
            lbl.AddToClassList("desc-card__title");
            lbl.pickingMode = PickingMode.Ignore;
            return lbl;
        }

        /// <summary>Scaled font size honoring GameSettings.TextScaleFactor.</summary>
        public static float ScaledFont(float baseSize) => Mathf.Round(baseSize * GameSettings.TextScaleFactor);

        public static void SetRadius(VisualElement el, float r)
        {
            el.style.borderTopLeftRadius = r;
            el.style.borderTopRightRadius = r;
            el.style.borderBottomLeftRadius = r;
            el.style.borderBottomRightRadius = r;
        }

        public static void SetBorder(VisualElement el, float width, Color color)
        {
            el.style.borderTopWidth = width;
            el.style.borderRightWidth = width;
            el.style.borderBottomWidth = width;
            el.style.borderLeftWidth = width;
            el.style.borderTopColor = color;
            el.style.borderRightColor = color;
            el.style.borderBottomColor = color;
            el.style.borderLeftColor = color;
        }
    }
}
