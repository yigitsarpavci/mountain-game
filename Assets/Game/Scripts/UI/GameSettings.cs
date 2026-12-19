using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Mountain
{
    /// <summary>
    /// The player's settings, kept between sessions in PlayerPrefs. Each change is applied at
    /// once; the parts of the game that care read the current value or listen to <see cref="Changed"/>.
    /// </summary>
    public static class GameSettings
    {
        public enum Graphics { Low = 0, Medium = 1, High = 2 }
        public enum Language { Turkish = 0, English = 1 }
        public enum HudMode { Full = 0, Minimal = 1, Off = 2 }
        /// <summary>How much is said on screen about tricks, coins and finds.</summary>
        public enum NoticeMode { Full = 0, Compact = 1, Off = 2 }
        public enum FrameLimit { ScreenSync = 0, Fps30 = 1, Fps60 = 2, Unlimited = 3 }
        /// <summary>The goggle lens the picture is seen through: clear, amber or rose (they lift contrast on the snow).</summary>
        public enum GoggleLens { Clear = 0, Amber = 1, Rose = 2 }
        /// <summary>Logical tabs in the settings menu.</summary>
        public enum SettingsGroup { Display = 0, Audio = 1, Controls = 2, Gameplay = 3 }
        /// <summary>Accessibility text scale multiplier for menus and HUD.</summary>
        public enum TextScaleOption { Normal = 0, Large = 1, ExtraLarge = 2 }
        /// <summary>Color-blind palette adaptation for piste badges and UI accents.</summary>
        public enum ColorBlindMode { Off = 0, Deuteranopia = 1, Protanopia = 2, Tritanopia = 3 }

        public static readonly SettingsGroup[] SettingsGroups =
        {
            SettingsGroup.Display, SettingsGroup.Audio, SettingsGroup.Controls, SettingsGroup.Gameplay
        };

        /// <summary>Localized tab title for each settings group.</summary>
        public static string GroupName(SettingsGroup group) => group switch
        {
            SettingsGroup.Display => T("Görüntü", "Display"),
            SettingsGroup.Audio => T("Ses", "Audio"),
            SettingsGroup.Controls => T("Kontroller", "Controls"),
            _ => T("Oyun", "Gameplay")
        };

        const string VolumeKey = "settings.volume", SensitivityKey = "settings.sensitivity",
                     GraphicsKey = "settings.graphics", ShakeKey = "settings.shake", LanguageKey = "settings.language", LangMigratedKey = "settings.langEnglishDefault",
                     FovKey = "settings.fov", InvertKey = "settings.invertY", UnitsKey = "settings.units",
                     HudKey = "settings.hud", FramesKey = "settings.frames",
                     EffectsKey = "settings.effects", AmbienceKey = "settings.ambience", RumbleKey = "settings.rumble",
                     MusicKey = "settings.music", VoiceKey = "settings.voice", UiVolumeKey = "settings.uiVolume",
                     LensKey = "settings.lens", GoggleFrameKey = "settings.goggleFrame",
                     TextScaleKey = "settings.textScale", ColorBlindKey = "settings.colorBlind",
                     ReduceMotionKey = "settings.reduceMotion", SubtitlesKey = "settings.subtitles",
                     UiAudioKey = "settings.uiAudio", AutoFadeHudKey = "settings.autoFadeHud";

        public const float MinSensitivity = 0.25f, MaxSensitivity = 3f;
        public const float MinFov = 50f, MaxFov = 90f;

        /// <summary>Raised after any setting changes (and once after loading).</summary>
        public static event Action Changed;

        static bool loaded;
        static float volume = 0.8f, sensitivity = 1f, fov = 60f, effects = 1f, ambience = 1f;
        static float music = 1f, voice = 1f, uiVolume = 1f;
        static bool shake = true, invertY, mph, rumble = true, goggleFrame = true;
        static bool reduceMotion, subtitles, uiAudio = true, autoFadeHud = true;
        static HudMode hud = HudMode.Full;
        static NoticeMode notices = NoticeMode.Compact;
        const string NoticesKey = "settings.notices";
        static FrameLimit frames = FrameLimit.ScreenSync;
        static GoggleLens lens = GoggleLens.Clear;
        static Graphics graphics = Graphics.High;
        static Language language = Language.English;
        static TextScaleOption textScale = TextScaleOption.Normal;
        static ColorBlindMode colorBlind = ColorBlindMode.Off;

        /// <summary>Master volume, 0..1.</summary>
        public static float Volume { get { Load(); return volume; } set => Set(ref volume, Mathf.Clamp01(value), VolumeKey); }
        /// <summary>Skis, steps, landings, engines and knocks, 0..1 (under the master volume).</summary>
        public static float Effects { get { Load(); return effects; } set => Set(ref effects, Mathf.Clamp01(value), EffectsKey); }
        /// <summary>Wind and the helicopter's rotor heard round you, 0..1.</summary>
        public static float Ambience { get { Load(); return ambience; } set => Set(ref ambience, Mathf.Clamp01(value), AmbienceKey); }
        /// <summary>Apres-ski and terrace music volume, 0..1 (routed to the Music mixer group).</summary>
        public static float Music { get { Load(); return music; } set => Set(ref music, Mathf.Clamp01(value), MusicKey); }
        /// <summary>Crowd voices, kids, talk and rider breathing volume, 0..1 (routed to the Voice mixer group).</summary>
        public static float Voice { get { Load(); return voice; } set => Set(ref voice, Mathf.Clamp01(value), VoiceKey); }
        /// <summary>Menu hover/click/tab audio volume, 0..1 (routed to the UI mixer group).</summary>
        public static float UiVolume { get { Load(); return uiVolume; } set => Set(ref uiVolume, Mathf.Clamp01(value), UiVolumeKey); }
        /// <summary>Whether a gamepad shakes on a crash, a hard landing or a rail.</summary>
        public static bool Rumble
        {
            get { Load(); return rumble; }
            set { Load(); if (rumble == value) return; rumble = value; PlayerPrefs.SetInt(RumbleKey, value ? 1 : 0); Apply(); }
        }

        /// <summary>Multiplies the camera's turning speed for mouse and stick.</summary>
        public static float Sensitivity
        {
            get { Load(); return sensitivity; }
            set => Set(ref sensitivity, Mathf.Clamp(value, MinSensitivity, MaxSensitivity), SensitivityKey);
        }

        /// <summary>The chase camera's field of view at rest, degrees; speed and the own-eyes view add to it.</summary>
        public static float FieldOfView
        {
            get { Load(); return fov; }
            set => Set(ref fov, Mathf.Clamp(value, MinFov, MaxFov), FovKey);
        }

        public static bool CameraShake
        {
            get { Load(); return shake; }
            set { Load(); if (shake == value) return; shake = value; PlayerPrefs.SetInt(ShakeKey, value ? 1 : 0); Apply(); }
        }

        /// <summary>Moving the mouse or stick up looks down, as in a flight game.</summary>
        public static bool InvertY
        {
            get { Load(); return invertY; }
            set { Load(); if (invertY == value) return; invertY = value; PlayerPrefs.SetInt(InvertKey, value ? 1 : 0); Apply(); }
        }

        /// <summary>Speeds in miles per hour instead of kilometres per hour.</summary>
        public static bool Mph
        {
            get { Load(); return mph; }
            set { Load(); if (mph == value) return; mph = value; PlayerPrefs.SetInt(UnitsKey, value ? 1 : 0); Apply(); }
        }

        /// <summary>How much of the on-screen display is drawn: all of it, only the essentials, or none.</summary>
        public static HudMode Hud
        {
            get { Load(); return hud; }
            set { Load(); if (hud == value) return; hud = value; PlayerPrefs.SetInt(HudKey, (int)value); Apply(); }
        }

        /// <summary>The goggle lens over the picture (EnvironmentController tints the grade by it).</summary>
        public static GoggleLens Lens
        {
            get { Load(); return lens; }
            set { Load(); if (lens == value) return; lens = value; PlayerPrefs.SetInt(LensKey, (int)value); Apply(); }
        }

        /// <summary>Shows the ski goggle frame, curved lens tint and meltwater droplets in first-person view.</summary>
        /// <summary>Snow building up on the goggles and powder whiteout over the screen in deep snow.</summary>
        public static bool ScreenSnow
        {
            get { if (!screenSnowLoaded) { screenSnow = PlayerPrefs.GetInt(ScreenSnowKey, 1) == 1; screenSnowLoaded = true; } return screenSnow; }
            set { screenSnow = value; screenSnowLoaded = true; PlayerPrefs.SetInt(ScreenSnowKey, value ? 1 : 0); unsaved = true; }
        }
        const string ScreenSnowKey = "settings.screenSnow";
        static bool screenSnow = true, screenSnowLoaded;

        public static bool GoggleFrame
        {
            get { Load(); return goggleFrame; }
            set { Load(); if (goggleFrame == value) return; goggleFrame = value; PlayerPrefs.SetInt(GoggleFrameKey, value ? 1 : 0); Apply(); }
        }

        /// <summary>How often a picture is drawn: in step with the screen (smoothest), capped, or as fast as it can.</summary>
        public static FrameLimit Frames
        {
            get { Load(); return frames; }
            set { Load(); if (frames == value) return; frames = value; PlayerPrefs.SetInt(FramesKey, (int)value); Apply(); }
        }

        /// <summary>Text and UI readability scale option.</summary>
        public static TextScaleOption TextSize
        {
            get { Load(); return textScale; }
            set { Load(); if (textScale == value) return; textScale = value; PlayerPrefs.SetInt(TextScaleKey, (int)value); Apply(); }
        }

        /// <summary>Numeric multiplier corresponding to <see cref="TextSize"/>.</summary>
        public static float TextScaleFactor => TextSize switch
        {
            TextScaleOption.Large => 1.12f,
            TextScaleOption.ExtraLarge => 1.24f,
            _ => 1f
        };

        /// <summary>Color-blind palette mode (also adds shape indicators to piste badges).</summary>
        public static ColorBlindMode ColorBlind
        {
            get { Load(); return colorBlind; }
            set { Load(); if (colorBlind == value) return; colorBlind = value; PlayerPrefs.SetInt(ColorBlindKey, (int)value); Apply(); }
        }

        /// <summary>Disables sliding/scaling UI transitions and eases HUD motion.</summary>
        public static bool ReduceMotion
        {
            get { Load(); return reduceMotion; }
            set { Load(); if (reduceMotion == value) return; reduceMotion = value; PlayerPrefs.SetInt(ReduceMotionKey, value ? 1 : 0); Apply(); }
        }

        /// <summary>Displays visual audio cues and sound captions on screen.</summary>
        public static bool Subtitles
        {
            get { Load(); return subtitles; }
            set { Load(); if (subtitles == value) return; subtitles = value; PlayerPrefs.SetInt(SubtitlesKey, value ? 1 : 0); Apply(); }
        }

        /// <summary>Subtle tactile audio clicks on menu hover, click, tab switch and back.</summary>
        public static bool UiAudio
        {
            get { Load(); return uiAudio; }
            set { Load(); if (uiAudio == value) return; uiAudio = value; PlayerPrefs.SetInt(UiAudioKey, value ? 1 : 0); Apply(); }
        }

        /// <summary>Gently fades peripheral HUD elements when stationary or not needed.</summary>
        public static NoticeMode Notices
        {
            get { Load(); return notices; }
            set { Load(); if (notices == value) return; notices = value; PlayerPrefs.SetInt(NoticesKey, (int)value); Apply(); }
        }

        public static bool AutoFadeHud
        {
            get { Load(); return autoFadeHud; }
            set { Load(); if (autoFadeHud == value) return; autoFadeHud = value; PlayerPrefs.SetInt(AutoFadeHudKey, value ? 1 : 0); Apply(); }
        }

        /// <summary>Whether the desktop game fills the screen. The Editor decides this itself.</summary>
        public static bool CanChooseWindow => !Application.isEditor;

        public static bool Fullscreen
        {
            get => Screen.fullScreen;
            set
            {
                if (!CanChooseWindow || Screen.fullScreen == value) return;
                if (value)
                {
                    var r = Screen.currentResolution;
                    Screen.SetResolution(r.width, r.height, FullScreenMode.FullScreenWindow);
                }
                else Screen.SetResolution(Mathf.RoundToInt(Screen.currentResolution.width * 0.75f),
                                          Mathf.RoundToInt(Screen.currentResolution.height * 0.75f), FullScreenMode.Windowed);
                Changed?.Invoke();
            }
        }

        /// <summary>Every setting back to how the game first starts.</summary>
        public static void ResetAll()
        {
            Load();
            volume = 0.8f; sensitivity = 1f; fov = 60f; shake = true; invertY = false; mph = false; effects = ambience = music = voice = uiVolume = 1f; rumble = true; goggleFrame = true;
            reduceMotion = false; subtitles = false; uiAudio = true; autoFadeHud = true;
            notices = NoticeMode.Compact; hud = HudMode.Full; frames = FrameLimit.ScreenSync; graphics = (Graphics)DefaultGraphics; lens = GoggleLens.Clear;
            textScale = TextScaleOption.Normal; colorBlind = ColorBlindMode.Off; language = Language.English;
            screenSnow = screenSnowLoaded = true; PlayerPrefs.DeleteKey(ScreenSnowKey);
            foreach (var key in new[] { VolumeKey, SensitivityKey, FovKey, ShakeKey, InvertKey, UnitsKey, HudKey, FramesKey, GraphicsKey, EffectsKey, AmbienceKey, MusicKey, VoiceKey, UiVolumeKey, RumbleKey, LensKey, GoggleFrameKey,
                                        TextScaleKey, ColorBlindKey, ReduceMotionKey, SubtitlesKey, UiAudioKey, AutoFadeHudKey, LanguageKey, NoticesKey })
                PlayerPrefs.DeleteKey(key);
            Apply();
        }

        /// <summary>Puts the frame limit into the engine (also called once at start by SmoothFrames).</summary>
        public static void ApplyFrames()
        {
            Load();
            QualitySettings.vSyncCount = frames == FrameLimit.ScreenSync ? 1 : 0;
            Application.targetFrameRate = frames switch { FrameLimit.Fps30 => 30, FrameLimit.Fps60 => 60, _ => -1 };
        }

        /// <summary>A speed in km/h shown in the chosen unit, and that unit's label.</summary>
        public static float ShownSpeed(float kmh) => Mph ? kmh * 0.621371f : kmh;
        public static string SpeedUnit => Mph ? "MPH" : T("KM/SA", "KM/H");

        public static Graphics Quality
        {
            get { Load(); return graphics; }
            set { Load(); if (graphics == value) return; graphics = value; PlayerPrefs.SetInt(GraphicsKey, (int)value); Apply(); }
        }

        public static Language Lang
        {
            get { Load(); return language; }
            set { Load(); if (language == value) return; language = value; PlayerPrefs.SetInt(LanguageKey, (int)value); Apply(); }
        }

        /// <summary>Picks the Turkish or the English text by the chosen language.</summary>
        public static string T(string turkish, string english) => Lang == Language.English ? english : turkish;

        static void Set(ref float field, float value, string key)
        {
            Load();
            if (Mathf.Approximately(field, value)) return;
            field = value;
            PlayerPrefs.SetFloat(key, value);
            Apply();
        }

        /// <summary>Forgets what was read so the next access reloads from PlayerPrefs (used by tests).</summary>
        public static void ReloadForTests() { loaded = false; }

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, volume));
            effects = Mathf.Clamp01(PlayerPrefs.GetFloat(EffectsKey, effects));
            ambience = Mathf.Clamp01(PlayerPrefs.GetFloat(AmbienceKey, ambience));
            music = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, music));
            voice = Mathf.Clamp01(PlayerPrefs.GetFloat(VoiceKey, voice));
            uiVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(UiVolumeKey, uiVolume));
            rumble = PlayerPrefs.GetInt(RumbleKey, 1) != 0;
            sensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(SensitivityKey, sensitivity), MinSensitivity, MaxSensitivity);
            shake = PlayerPrefs.GetInt(ShakeKey, 1) != 0;
            invertY = PlayerPrefs.GetInt(InvertKey, 0) != 0;
            mph = PlayerPrefs.GetInt(UnitsKey, 0) != 0;
            hud = (HudMode)Mathf.Clamp(PlayerPrefs.GetInt(HudKey, 0), 0, 2);
            notices = (NoticeMode)Mathf.Clamp(PlayerPrefs.GetInt(NoticesKey, 1), 0, 2);
            frames = (FrameLimit)Mathf.Clamp(PlayerPrefs.GetInt(FramesKey, 0), 0, 3);
            lens = (GoggleLens)Mathf.Clamp(PlayerPrefs.GetInt(LensKey, 0), 0, 2);
            goggleFrame = PlayerPrefs.GetInt(GoggleFrameKey, 1) != 0;
            fov = Mathf.Clamp(PlayerPrefs.GetFloat(FovKey, fov), MinFov, MaxFov);
            graphics = (Graphics)Mathf.Clamp(PlayerPrefs.GetInt(GraphicsKey, DefaultGraphics), 0, 2);
            // English is the default. A one-time migration moves players who saved Turkish before the
            // default changed to English; after that their own choice is respected.
            if (PlayerPrefs.GetInt(LangMigratedKey, 0) == 0)
            {
                PlayerPrefs.SetInt(LanguageKey, (int)Language.English);
                PlayerPrefs.SetInt(LangMigratedKey, 1);
                unsaved = true;
            }
            language = (Language)Mathf.Clamp(PlayerPrefs.GetInt(LanguageKey, 1), 0, 1);
            textScale = (TextScaleOption)Mathf.Clamp(PlayerPrefs.GetInt(TextScaleKey, 0), 0, 2);
            colorBlind = (ColorBlindMode)Mathf.Clamp(PlayerPrefs.GetInt(ColorBlindKey, 0), 0, 3);
            reduceMotion = PlayerPrefs.GetInt(ReduceMotionKey, 0) != 0;
            subtitles = PlayerPrefs.GetInt(SubtitlesKey, 0) != 0;
            uiAudio = PlayerPrefs.GetInt(UiAudioKey, 1) != 0;
            autoFadeHud = PlayerPrefs.GetInt(AutoFadeHudKey, 1) != 0;
        }

        const int DefaultGraphics = 2;

        /// <summary>Applies what the engine itself holds (volume, quality level) and tells listeners.</summary>
        public static void Apply()
        {
            Load();
            AudioListener.volume = AudioRouting.ApplySettings() ? 1f : volume;
            ApplyGraphics();
            if (Application.isPlaying) ApplyFrames();
            // Written out when the settings page is left, not on every step of a slider.
            unsaved = true;
            Changed?.Invoke();
        }

        static bool unsaved;

        /// <summary>Writes changed settings to disk (the browser keeps them only once saved).</summary>
        public static void SaveNow()
        {
            if (!unsaved) return;
            unsaved = false;
            PlayerPrefs.Save();
        }

        // The platform's own quality level stays (it picks the web or desktop pipeline); only a
        // copy of its pipeline asset is changed, so nothing on disk is ever touched.
        static UniversalRenderPipelineAsset original, copy;
        static float originalLodBias;

        static bool menuLite;

        static float adaptive = 1f;
        /// <summary>Share of the picture size the frame-time governor (AdaptiveResolution) allows, 0.6 to 1.</summary>
        public static float Adaptive
        {
            get => adaptive;
            set { value = Mathf.Clamp(value, 0.5f, 1f); if (Mathf.Approximately(adaptive, value)) return; adaptive = value; ApplyGraphics(); }
        }

        /// <summary>Steps of far detail the governor may take away, dearest and least missed first.</summary>
        public const int MostRelief = 3;
        static int relief;
        /// <summary>How many of those steps are taken: far shadows, then how far full models reach.</summary>
        public static int Relief
        {
            get => relief;
            set { value = Mathf.Clamp(value, 0, MostRelief); if (relief == value) return; relief = value; ApplyGraphics(); }
        }

        /// <summary>The frame time the player asked for when it is slower than the screen's, ms (0 if none).</summary>
        public static float FrameCapMs => frames == FrameLimit.Fps30 ? 1000f / 30f : 0f;

        /// <summary>
        /// Behind a full-screen menu the world is only a dim backdrop: draw it at half size
        /// without shadows so the menu is smooth, and back to normal when it closes.
        /// </summary>
        public static void MenuLite(bool on)
        {
            if (menuLite == on) return;
            menuLite = on;
            ApplyGraphics();
        }

        static void ApplyGraphics()
        {
            // Outside Play mode the quality settings belong to the project file: leave them alone.
            if (!Application.isPlaying) return;
            if (!copy)
            {
                original = QualitySettings.renderPipeline as UniversalRenderPipelineAsset
                           ?? GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
                if (!original) return;
                copy = UnityEngine.Object.Instantiate(original);
                copy.name = original.name + " (settings)";
                originalLodBias = QualitySettings.lodBias;
                QualitySettings.renderPipeline = copy;
            }
            var (scale, shadows, lod) = graphics switch
            {
                Graphics.Low => (0.7f, 0.5f, 0.6f),
                Graphics.Medium => (0.85f, 0.75f, 0.8f),
                _ => (1f, 1f, 1f)
            };
            // A Retina or 4K screen has far more pixels than the eye gains from: draw at most
            // about 1440 rows (on High) and let the upscale fill the rest. This is the biggest
            // single saving on a Mac laptop, where the picture is otherwise drawn at 2x.
            // High draws more rows than it did (1200): far trees, poles and ropes are a pixel or two
            // across, and at too few rows they broke up into a blurred, stepped mess.
            float rows = graphics == Graphics.High ? 1440f : graphics == Graphics.Medium ? 1080f : 800f;
            // The editor also draws the scene view and its own windows: a laptop GPU needs the lower cap there.
            if (Application.isEditor) rows = Mathf.Min(rows, 1080f);
            float cap = Screen.height > 0 ? Mathf.Min(1f, rows / Screen.height) : 1f;
            copy.renderScale = Mathf.Clamp(Mathf.Min(original.renderScale * scale, cap) * adaptive, 0.5f, 2f);
            // Temporal: each frame's samples are gathered over the last few, so a far branch or
            // cable thinner than a pixel stays put instead of crawling and flickering. STP does
            // that and the upscale together; at full size TAA does it alone.
            bool temporal = graphics == Graphics.High && !menuLite;
            copy.upscalingFilter = copy.renderScale < 0.99f
                ? (temporal ? UpscalingFilterSelection.STP : UpscalingFilterSelection.FSR)
                : UpscalingFilterSelection.Auto;
            copy.shadowDistance = menuLite ? 1f : original.shadowDistance * shadows;
            if (graphics == Graphics.High && !menuLite)
            {
                // Shadows out to 220 m (they stopped at 150, and past that everything stood flat
                // on the snow as if pasted on). A fourth cascade cost 4 ms in the casino: three,
                // their splits pulled in a little so the near ones stay as sharp as before.
                copy.shadowDistance = 220f;
                copy.shadowCascadeCount = 3;
                copy.cascade3Split = new Vector2(0.085f, 0.27f);
                if (relief > 0)
                {
                    // Under load: the same shadows near the rider, fewer far off.
                    copy.shadowDistance = relief switch { 1 => 150f, 2 => 110f, _ => 80f };
                    copy.shadowCascadeCount = 2;
                    copy.cascade2Split = relief switch { 1 => 0.16f, 2 => 0.2f, _ => 0.25f };
                }
            }
            else
            {
                copy.shadowCascadeCount = original.shadowCascadeCount;
            }
            if (menuLite) copy.renderScale = Mathf.Max(0.5f, copy.renderScale * 0.55f);
            // Multisampling an HDR frame costs a third of the frame time here; SMAA smooths the
            // edges in one cheap pass instead.
            copy.msaaSampleCount = 1;
            var cam = Camera.main;
            if (cam && cam.TryGetComponent<UniversalAdditionalCameraData>(out var camData))
            {
                camData.antialiasing = graphics == Graphics.Low ? AntialiasingMode.None
                                     : temporal ? AntialiasingMode.TemporalAntiAliasing
                                     : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                camData.antialiasingQuality = graphics == Graphics.High ? AntialiasingQuality.High : AntialiasingQuality.Medium;
            }
            float reach = relief switch { 0 => 1f, 1 => 0.88f, 2 => 0.74f, _ => 0.6f };
            QualitySettings.lodBias = originalLodBias * lod * reach;
            DistanceCuller.DetailScale = (graphics switch { Graphics.High => 1.3f, Graphics.Medium => 1.1f, _ => 1f }) * reach;
            screenRows = Screen.height;
        }

        static int screenRows;

        /// <summary>Called every frame by the menu: redoes the resolution cap when the window changes size.</summary>
        public static void FollowScreen()
        {
            if (copy && Screen.height != screenRows) ApplyGraphics();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplyAtStart()
        {
            loaded = false;
            Changed = null;
            copy = null;
            relief = 0;
            adaptive = 1f;
            Application.quitting -= PutBack;
            Application.quitting += PutBack;
            Apply();
        }

        // The Editor keeps the quality settings after Play ends: leave them pointing at the real
        // asset, not at a copy that is gone.
        static void PutBack()
        {
            if (copy && QualitySettings.renderPipeline == copy) QualitySettings.renderPipeline = original;
            copy = null;
        }
    }
}
