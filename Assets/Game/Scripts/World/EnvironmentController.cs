using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Mountain
{
    /// <summary>
    /// Runs the continuous 24-hour alpine day/night cycle and applies time of day and weather
    /// to the scene: sun/moon arc, sky, fog, falling snow, wind and the rider's headlamp.
    /// Pressing T smoothly fast-forwards to the next key hour; weather blends over ~2 seconds.
    /// </summary>
    public class EnvironmentController : MonoBehaviour
    {
        public RiderMotor rider;
        public Light sun, headlamp;
        public Camera view;
        public Material flakeMaterial;
        public UnityEngine.Rendering.LensFlareComponentSRP flare;
        public TimeOfDay time = TimeOfDay.Day;
        public Weather weather = Weather.Clear;

        [Tooltip("Real seconds for one full 24-hour mountain day (default 24 minutes).")]
        public float dayDurationSeconds = DayClock.DefaultDayDurationSeconds;
        [Tooltip("Duration of the smooth fast-forward sweep when pressing T.")]
        public float fastForwardSeconds = DayClock.DefaultFastForwardSeconds;
        [Tooltip("When true, the day clock keeps ticking continuously during play.")]
        public bool advanceClock = true;
        [Tooltip("Starting lunar phase in [0, 1): 0 = new moon, 0.25 = first quarter, 0.5 = full moon, 0.75 = last quarter.")]
        [Range(0f, 1f)] public float initialMoonPhase = 0.66f;
        [Tooltip("Blend downloaded Poly Haven CC0 HDRIs into the skybox and reflections.")]
        public bool useHdriSky = true;

        public SkyState Current { get; private set; }
        /// <summary>Continuous 24-hour clock in [0, 24).</summary>
        public float Hours => clockInitialised ? clock.Hours : SkyState.HourOf(time);
        /// <summary>Nearest discrete phase for the current continuous hour.</summary>
        public TimeOfDay NearestTime => clockInitialised ? clock.NearestTime : time;
        /// <summary>True while smoothly fast-forwarding to a target hour.</summary>
        public bool FastForwarding => clockInitialised && clock.FastForwarding;
        /// <summary>Current day count (increments at midnight, advancing lunar phase).</summary>
        public int DayIndex => clockInitialised ? clock.DayIndex : 0;
        /// <summary>Current local air temperature (C) at the rider/camera altitude.</summary>
        public float LocalAirTempC { get; private set; }
        /// <summary>Current real-world altitude (m) at the rider/camera position.</summary>
        public float LocalAltitudeM { get; private set; }
        /// <summary>Temperature-adjusted snow hardness [0..1] applied to the rider.</summary>
        public float LocalSnowHardness { get; private set; }
        /// <summary>0..1 cold-air breath condensation visibility at current temperature.</summary>
        public float BreathVapour { get; private set; }
        /// <summary>0..1 current goggle-edge frost buildup.</summary>
        public float GoggleFrost => goggleFrost ? goggleFrost.FrostAmount : 0f;

        /// <summary>
        /// Skybox reflection intensity dimmed at night so gondola glass and glossy surfaces
        /// never glow brightly in the dark.
        /// </summary>
        public static float ReflectionIntensityForNight(float night) =>
            Mathf.Lerp(1f, 0.06f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(night)));

        const float EnvRefreshInterval = 6f;
        const float EnvSkyDeltaThreshold = 0.045f;
        const float EnvNightDeltaThreshold = 0.08f;

        static readonly int NightId = Shader.PropertyToID("_MountainNight"), HorizonId = Shader.PropertyToID("_Horizon"),
            ZenithId = Shader.PropertyToID("_Zenith"), SunColourId = Shader.PropertyToID("_SunColor"),
            SunDirectionId = Shader.PropertyToID("_SunDirection"), SunStrengthId = Shader.PropertyToID("_SunStrength"),
            StarsId = Shader.PropertyToID("_Stars"), SunMixId = Shader.PropertyToID("_TerrainSunMix"),
            TerrainShadowId = Shader.PropertyToID("_TerrainShadowStrength"), SunLocalId = Shader.PropertyToID("_SunLocalScale"),
            HdriAId = Shader.PropertyToID("_HdriA"), HdriBId = Shader.PropertyToID("_HdriB"),
            HdriParamsId = Shader.PropertyToID("_HdriParams"), HaloParamsId = Shader.PropertyToID("_HaloParams"),
            AlpenglowColorId = Shader.PropertyToID("_AlpenglowColor"), MoonParamsId = Shader.PropertyToID("_MoonParams"),
            AlpenglowStrengthId = Shader.PropertyToID("_AlpenglowStrength"),
            ValleyInversionId = Shader.PropertyToID("_ValleyInversion"),
            ValleyFogCeilingId = Shader.PropertyToID("_ValleyFogCeiling"),
            ValleyFogColorId = Shader.PropertyToID("_ValleyFogColor"),
            FlatLightId = Shader.PropertyToID("_FlatLight"),
            AirTempId = Shader.PropertyToID("_MountainAirTempC");
        float localSun = -1f;      // how much of the sun gets past the ridges to the rider, eased

        DayClock clock;
        bool clockInitialised;
        TimeOfDay lastSyncedTime;
        WeatherProfile activeWeather;
        bool weatherInitialised;

        float envRefreshCooldown;
        Color lastEnvSky;
        float lastEnvNight = -1f;
        bool forceEnvRefresh;

        Texture2D[] hdriSlots;
        int boundHdriA = -1, boundHdriB = -1;
        HeadlampBeamEffect headlampBeam;
        ValleyCloudDeckEffect cloudDeck;
        AlpineWeatherVFX weatherVfx;
        GoggleFrostEffect goggleFrost;
        bool menuWasBusy;

        ParticleSystem snowfall, sparkles;
        float sparklePending;
        Material sky, originalSky, flakeSheet;
        Volume gradeVolume;
        UnityEngine.Rendering.VolumeProfile gradeProfile;     // the instanced copy, destroyed with us
        ColorAdjustments colorGrade;
        WhiteBalance whiteBalance;
        SplitToning splitToning;
        Bloom bloom;
        float pending;

        void EnsureInitialised()
        {
            if (!clockInitialised)
            {
                clock = DayClock.At(time);
                clockInitialised = true;
                lastSyncedTime = time;
            }
            if (!weatherInitialised)
            {
                activeWeather = WeatherProfile.For(weather);
                weatherInitialised = true;
            }
        }

        /// <summary>Changes the hour and the weather at once, with no slow turning from the old.</summary>
        public void Set(TimeOfDay hour, Weather sky) => SetHours(SkyState.HourOf(hour), sky);

        /// <summary>Snaps the continuous clock (0..24) and weather immediately.</summary>
        public void SetHours(float hour, Weather sky)
        {
            weather = sky;
            activeWeather = WeatherProfile.For(weather);
            weatherInitialised = true;
            SetHours(hour);
        }

        /// <summary>Snaps the continuous clock (0..24) immediately, keeping the current weather.</summary>
        public void SetHours(float hour)
        {
            if (!weatherInitialised)
            {
                activeWeather = WeatherProfile.For(weather);
                weatherInitialised = true;
            }
            clock.Snap(hour);
            clockInitialised = true;
            time = clock.NearestTime;
            lastSyncedTime = time;
            Current = SkyState.Compose(clock.Hours, activeWeather, CurrentMoonPhase());
            forceEnvRefresh = true;
        }

        float CurrentMoonPhase() => AlpineAtmosphere.MoonPhaseForDay(clock.DayIndex, initialMoonPhase);

        void LoadHdris()
        {
            if (!useHdriSky)
            {
                hdriSlots = null;
                return;
            }
            hdriSlots = new Texture2D[5];
            // Only pure-sky panoramas are drawn as the sky. The ground-level photos (snowy field,
            // snowy hillside, sunrise, overcast field) carried their own trees and hills, which
            // showed up as giant blurred trees on the horizon. Those slots stay empty, so the
            // procedural sky draws them.
            hdriSlots[AlpineAtmosphere.HdriSunset] = Resources.Load<Texture2D>("HDRI/qwantani_dusk_2_puresky_2k");
            hdriSlots[AlpineAtmosphere.HdriNight] = Resources.Load<Texture2D>("HDRI/rogland_moonlit_night_2k");
        }

        /// <summary>Smoothly fast-forwards forward along the day arc to a key time.</summary>
        public void FastForwardTo(TimeOfDay target)
        {
            EnsureInitialised();
            clock.FastForwardTo(target, fastForwardSeconds);
            time = clock.EffectiveTime;
            lastSyncedTime = time;
        }

        /// <summary>Smoothly fast-forwards forward along the day arc to any hour 0..24.</summary>
        public void FastForwardToHour(float targetHour)
        {
            EnsureInitialised();
            clock.FastForwardToHour(targetHour, fastForwardSeconds);
            time = clock.EffectiveTime;
            lastSyncedTime = time;
        }

        void Start()
        {
            EnsureInitialised();
            Current = SkyState.Compose(clock.Hours, activeWeather, CurrentMoonPhase());
            LoadHdris();
            snowfall = ParticleFactory.Create("Snowfall", transform, flakeMaterial, 12000, 0f,
                                              ParticleSystemSimulationSpace.World);
            ShapeFlakes();
            sparkles = ParticleFactory.Create("Ice Sparkles", transform, flakeMaterial, 220, 0f,
                                              ParticleSystemSimulationSpace.World);
            headlampBeam = HeadlampBeamEffect.AttachTo(headlamp);
            cloudDeck = ValleyCloudDeckEffect.Create(transform);
            weatherVfx = AlpineWeatherVFX.Create(transform, flakeMaterial);
            goggleFrost = GoggleFrostEffect.Create(transform);
            // Work on a copy, so playing never changes the saved sky material.
            if (RenderSettings.skybox)
            {
                originalSky = RenderSettings.skybox;
                RenderSettings.skybox = sky = new Material(originalSky);
            }
            // Work on a runtime copy of the global post-process profile so grading never edits the saved asset.
            foreach (var v in FindObjectsByType<Volume>(FindObjectsSortMode.None))
                if (v.isGlobal && v.sharedProfile) { gradeVolume = v; break; }
            if (gradeVolume)
            {
                var profile = gradeProfile = gradeVolume.profile;
                profile.TryGet(out colorGrade);
                profile.TryGet(out whiteBalance);
                profile.TryGet(out splitToning);
                profile.TryGet(out bloom);
            }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            gameObject.AddComponent<FlagFlutter>();
            FireFlicker.LightAll();
            WarmSnowLights.ApplyForCurrentMap();
            Apply();
            RefreshEnvironmentReflections(force: true);
            StartCoroutine(SeeEveryHour());
        }

        /// <summary>
        /// Draws each part of the day once, small and unseen, while the map is still opening. The lamps coming on at dusk
        /// need shaders the day never uses: built the first time the hour changed, they froze the game in the middle of a run.
        /// </summary>
        System.Collections.IEnumerator SeeEveryHour()
        {
            yield return null;
            if (!view) yield break;
            var small = RenderTexture.GetTemporary(256, 144, 24, RenderTextureFormat.DefaultHDR);
            foreach (TimeOfDay hour in System.Enum.GetValues(typeof(TimeOfDay)))
            {
                if (!view) break;
                Current = SkyState.Compose(SkyState.HourOf(hour), activeWeather, CurrentMoonPhase());
                Apply();
                var target = view.targetTexture;
                var turn = view.transform.rotation;
                view.targetTexture = small;
                view.Render();
                view.transform.rotation = turn * Quaternion.Euler(0f, 180f, 0f);
                view.Render();
                view.transform.rotation = turn;
                view.targetTexture = target;
                Current = SkyState.Compose(clock.Hours, activeWeather, CurrentMoonPhase());
                Apply();
                yield return null;
            }
            RenderTexture.ReleaseTemporary(small);
        }

        /// <summary>
        /// Real flake shapes instead of dots: a sheet of grains, dendrites, plates and wet clumps,
        /// each flake fluttering and turning as it falls, so close ones read as single crystals.
        /// </summary>
        void ShapeFlakes()
        {
            if (!flakeMaterial) return;
            flakeSheet = new Material(flakeMaterial) { name = "FlakeSheetRuntime" };
            flakeSheet.SetTexture(Shader.PropertyToID("_BaseMap"), SnowSpriteTexture.FlakeAtlas);
            snowfall.GetComponent<ParticleSystemRenderer>().sharedMaterial = flakeSheet;

            var sheet = snowfall.textureSheetAnimation;
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = 2;
            sheet.numTilesY = 2;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            // Mostly grains and clumps (what you see in a real snowfall), some crystals.
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 3.999f);
            sheet.cycleCount = 1;

            var spin = snowfall.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-1.6f, 1.6f);

            var flutter = snowfall.noise;
            flutter.enabled = true;
            flutter.strength = 0.45f;
            flutter.frequency = 0.7f;
            flutter.scrollSpeed = 0.4f;
            flutter.damping = true;
            flutter.quality = ParticleSystemNoiseQuality.Medium;

            // Soft fade in and out so flakes never pop at the edge of the cloud.
            var fade = snowfall.colorOverLifetime;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f),
                                     new GradientAlphaKey(0.9f, 0.75f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
        }

        void OnDestroy()
        {
            if (flakeSheet) Destroy(flakeSheet);
            if (gradeProfile) Destroy(gradeProfile);
            if (!sky) return;
            if (RenderSettings.skybox == sky) RenderSettings.skybox = originalSky;
            Destroy(sky);
        }

        void Update()
        {
            EnsureInitialised();
            // Playing together, the host chooses the hour and the weather.
            bool mine = !NetSession.Online || NetSession.IsHost;
            bool menuBusy = GameMenu.IsOpen || GameMenu.ClosedFrame == Time.frameCount
                            || MapView.IsOpen || PrototypeHud.HelpOpen || InteractionSystem.MenuOpen;
            menuWasBusy = menuBusy;

            // External writes to the public time field (e.g. NetSession.OnSky on a guest, or Inspector edits).
            if (time != lastSyncedTime)
            {
                clock.FastForwardTo(time, fastForwardSeconds);
                lastSyncedTime = time;
            }

            if (mine && !menuBusy)
            {
                bool changed = false;
                if (EnvironmentInput.NextTimePressed())
                {
                    time = clock.FastForwardNext(fastForwardSeconds);
                    lastSyncedTime = time;
                    changed = true;
                }
                if (EnvironmentInput.NextWeatherPressed())
                {
                    weather = (Weather)(((int)weather + 1) % 5);
                    changed = true;
                }
                if (changed && NetSession.IsHost) NetSession.BroadcastSky();
            }

            bool wasFastForwarding = clock.FastForwarding;
            clock.Step(Time.deltaTime, dayDurationSeconds, advanceClock);
            if (wasFastForwarding && !clock.FastForwarding) forceEnvRefresh = true;

            var effective = clock.EffectiveTime;
            if (effective != time)
            {
                time = effective;
                lastSyncedTime = time;
                if (NetSession.IsHost) NetSession.BroadcastSky();
            }

            // Smooth weather independently so sun/moon arc stays exact with zero pivot lag.
            var targetWeather = WeatherProfile.For(weather);
            activeWeather = WeatherProfile.Lerp(activeWeather, targetWeather, 1f - Mathf.Exp(-1.6f * Time.deltaTime));
            Current = SkyState.Compose(clock.Hours, activeWeather, CurrentMoonPhase());
            Apply();
            RefreshEnvironmentReflections(force: false);
        }

        void Apply()
        {
            var s = Current;
            var here = rider ? rider.transform.position : view ? view.transform.position : Vector3.zero;
            LocalAltitudeM = MountainShape.Map != null ? MountainShape.Map.Altitude(here.y) : AlpineAtmosphere.ReferenceAltitudeM;
            LocalAirTempC = AlpineAtmosphere.AirTemperatureAt(s.BaseAirTempC, LocalAltitudeM);
            LocalSnowHardness = AlpineAtmosphere.AltitudeSnowHardness(s.SnowHardness, LocalAirTempC, activeWeather.SnowSoften);
            BreathVapour = AlpineAtmosphere.BreathVapourStrength(LocalAirTempC);
            float localHalo = AlpineAtmosphere.EvaluateIceHalo(s.SunElevation, s.ShadowStrength, LocalAirTempC, s.Night, out float localSunDogs);

            if (sun)
            {
                sun.color = s.Sun;
                sun.intensity = s.SunIntensity;
                // High midday sun casts crisp shadows; low sun and moonlight soften them,
                // and twilight dissolves shadows smoothly into diffuse sky light.
                sun.shadowStrength = s.DirectShadowStrength;
                // In the shade of a far ridge, what the near shadows cannot reach: the sun on the
                // rider and everything near them is dimmed, and the snow shaders are told by how much.
                float shaded = Mathf.Lerp(1f, TerrainShade.SunAt(here, s.Hour), sun.shadowStrength);
                localSun = localSun < 0f ? shaded : Mathf.MoveTowards(localSun, shaded, 1.8f * Time.deltaTime);
                sun.intensity *= localSun;
                sun.transform.rotation = Quaternion.Euler(s.SunElevation, s.SunAzimuth, 0f);
            }
            else localSun = 1f;

            if (Application.isPlaying && Camera.main) { var eyeAt = Camera.main.transform.position; WarmSnowLights.Follow(new Vector2(eyeAt.x, eyeAt.z)); }
            float shadowApplied = sun ? sun.shadowStrength : s.DirectShadowStrength;
            Shader.SetGlobalVector(SunMixId, s.Hour);
            Shader.SetGlobalFloat(TerrainShadowId, shadowApplied);
            Shader.SetGlobalFloat(SunLocalId, localSun);
            Shader.SetGlobalFloat(AirTempId, LocalAirTempC);
            Shader.SetGlobalFloat(AlpenglowStrengthId, s.Alpenglow);
            Shader.SetGlobalColor(AlpenglowColorId, s.AlpenglowColor);
            float valleyCeilingY = cloudDeck ? cloudDeck.ValleyCeilingY : MountainShape.VillageHeight + 42f;
            Color valleyFogTint = Color.Lerp(Color.Lerp(s.Sky, Color.white, 0.35f), s.AlpenglowColor, s.Alpenglow * 0.35f);
            Shader.SetGlobalFloat(ValleyInversionId, s.ValleyInversion);
            Shader.SetGlobalFloat(ValleyFogCeilingId, valleyCeilingY);
            Shader.SetGlobalColor(ValleyFogColorId, valleyFogTint);
            Shader.SetGlobalFloat(FlatLightId, s.FlatLight);

            // Beams of sunlight and flare need a clear sky and the sun above the horizon.
            float sunClear = Mathf.InverseLerp(0.45f, 1f, s.ShadowStrength) * (1f - s.Night) * s.SunVisibility * localSun;
            SunShaftsFeature.Strength = sunClear;
            // Light from above is bluer and stronger than light bounced off the ground; under
            // overcast flat light, sky/equator/ground converge so terrain shading flattens.
            float flat = s.FlatLight;
            RenderSettings.ambientSkyColor = s.Ambient * Mathf.Lerp(1.12f, 1.02f, flat);
            RenderSettings.ambientEquatorColor = s.Ambient * Mathf.Lerp(0.94f, 0.99f, flat);
            RenderSettings.ambientGroundColor = s.Ambient * Mathf.Lerp(0.72f, 0.92f, flat);
            Shader.SetGlobalFloat(NightId, s.Night);
            if (flare)
            {
                flare.intensity = sunClear;
                flare.enabled = sunClear > 0.02f;
            }
            if (sky)
            {
                var deep = s.Sky * new Color(0.42f, 0.6f, 0.95f);
                sky.SetColor(HorizonId, s.Sky);
                sky.SetColor(ZenithId, Color.Lerp(s.Sky, deep, s.ShadowStrength));
                sky.SetColor(SunColourId, s.Sun);
                if (sun) sky.SetVector(SunDirectionId, -sun.transform.forward);
                sky.SetFloat(SunStrengthId, s.ShadowStrength * Mathf.Lerp(1f, 0.35f, s.Night) * s.DiscVisibility);
                sky.SetFloat(StarsId, s.Stars * s.ShadowStrength);
                sky.SetVector(HaloParamsId, new Vector4(localHalo, localSunDogs, s.Alpenglow, s.Whiteout));
                sky.SetColor(AlpenglowColorId, s.AlpenglowColor);
                sky.SetVector(MoonParamsId, new Vector4(s.MoonPhase, s.IsMoon ? 1f : 0f, s.MoonIllumination, 0f));
                ApplyHdriToSky(s);
            }
            // Aerial perspective: exponential haze that is nearly invisible close by and turns the far
            // ranges blue-grey. Morning valley inversion thickens fog when down in the basin while
            // leaving the upper mountain clear; blizzard whiteout compresses visibility in gusts.
            float valleyImmersion = AlpineAtmosphere.EvaluateValleyFogImmersion(here.y, valleyCeilingY, s.ValleyInversion);
            float gustWave = Breeze.Gust(Time.time);
            float whiteoutSqueeze = Mathf.Lerp(1f, Mathf.Lerp(0.88f, 0.52f, Mathf.Clamp01((gustWave - 0.7f) / 1.1f)), s.Whiteout);
            float effectiveFogEnd = s.FogEnd * whiteoutSqueeze;
            if (valleyImmersion > 0.01f)
                effectiveFogEnd = Mathf.Min(effectiveFogEnd, Mathf.Lerp(effectiveFogEnd, 145f, valleyImmersion));
            float clearAir = Mathf.InverseLerp(500f, 3000f, effectiveFogEnd);
            // Reflections come from a sky probe captured in daylight: at night glass and other glossy
            // surfaces would mirror a bright sky and look lit from inside. Dim them with the light.
            RenderSettings.reflectionIntensity = ReflectionIntensityForNight(s.Night);
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 3f / (Mathf.Max(effectiveFogEnd, 18f) * Mathf.Lerp(1f, 7.5f, clearAir));
            Color baseFogCol = Color.Lerp(s.Sky, s.Sky * new Color(0.86f, 0.93f, 1.04f), clearAir * (1f - s.Night));
            baseFogCol = Color.Lerp(baseFogCol, valleyFogTint, valleyImmersion * 0.55f);
            RenderSettings.fogColor = Color.Lerp(baseFogCol, Color.Lerp(baseFogCol, Color.white * (1f - s.Night * 0.8f), 0.35f), s.Whiteout * 0.45f);
            RenderSettings.fogStartDistance = Mathf.Lerp(s.FogStart, 8f, Mathf.Max(valleyImmersion * 0.7f, s.Whiteout * 0.8f));
            RenderSettings.fogEndDistance = effectiveFogEnd;
            if (view) view.backgroundColor = RenderSettings.fogColor;
            float lampGlow = PisteLighting.LampGlow(s.Night);
            if (headlamp)
            {
                headlamp.intensity = 55f * lampGlow;
                headlamp.enabled = lampGlow > 0.01f;
            }
            if (headlampBeam)
            {
                float beamHaze = 0.55f + Mathf.Clamp01(s.SnowPerSecond / 1200f) * 0.85f
                                 + valleyImmersion * 0.65f + s.Whiteout * 0.65f;
                var beamTint = headlamp ? headlamp.color : new Color(0.95f, 0.96f, 1f);
                headlampBeam.Apply(lampGlow, beamHaze, beamTint, wasIndoors);
            }
            if (colorGrade)
            {
                // A tinted goggle lens, as skiers wear on bright snow: it warms the picture and
                // brings out the bumps and shadows in the white. Off indoors.
                var lens = wasIndoors ? GameSettings.GoggleLens.Clear : GameSettings.Lens;
                var filter = lens switch
                {
                    GameSettings.GoggleLens.Amber => new Color(1f, 0.9f, 0.74f),
                    GameSettings.GoggleLens.Rose => new Color(1f, 0.85f, 0.88f),
                    _ => Color.white
                };
                float lensContrast = lens == GameSettings.GoggleLens.Clear ? 0f : 9f;
                colorGrade.postExposure.Override(s.Exposure + (lens == GameSettings.GoggleLens.Clear ? 0f : 0.12f));
                colorGrade.contrast.Override(s.Contrast + lensContrast);
                colorGrade.saturation.Override(s.Saturation + lensContrast * 0.5f);
                colorGrade.colorFilter.Override(filter);
            }
            if (whiteBalance)
            {
                whiteBalance.temperature.Override(s.Temperature);
                whiteBalance.tint.Override(s.Tint);
            }
            if (splitToning)
            {
                splitToning.shadows.Override(s.ShadowTone);
                splitToning.highlights.Override(Color.Lerp(s.HighlightTone, s.AlpenglowColor, s.Alpenglow * 0.25f));
                splitToning.balance.Override(s.ToneBalance);
            }
            if (bloom) bloom.intensity.Override(s.BloomIntensity);

            // The wind slowly swings round and gusts, blowing harder on exposed upper summits.
            float swing = Mathf.PerlinNoise(Time.time * 0.05f, 4.2f) * 90f
                          + (Mathf.PerlinNoise(Time.time * 0.31f, 12.6f) - 0.5f) * 24f;
            float altWind = AlpineAtmosphere.AltitudeWindMultiplier(LocalAltitudeM);
            var wind = Quaternion.Euler(0f, 40f + swing, 0f) * Vector3.forward * (s.WindSpeed * altWind * gustWave);
            Breeze.Wind = wind;
            if (rider)
            {
                rider.Wind = wind;
                rider.SnowFrictionScale = s.SnowFriction;
                rider.SnowHardness = LocalSnowHardness;
            }
            if (cloudDeck) cloudDeck.Apply(s, wind, wasIndoors);
            if (goggleFrost)
            {
                float localSnowRate = s.SnowPerSecond * AlpineAtmosphere.AltitudeSnowfallMultiplier(LocalAltitudeM);
                goggleFrost.Apply(LocalAirTempC, wind.magnitude, localSnowRate, s.Night, wasIndoors, menuWasBusy, Time.deltaTime);
            }
        }

        void ApplyHdriToSky(in SkyState s)
        {
            if (!useHdriSky || hdriSlots == null)
            {
                sky.SetVector(HdriParamsId, Vector4.zero);
                return;
            }
            AlpineAtmosphere.SelectHdriBlend(clock.Hours, activeWeather, s.Night,
                                             out int slotA, out int slotB,
                                             out float blend, out float weight, out float exposure);
            var texA = hdriSlots[slotA];
            var texB = hdriSlots[slotB];
            // Empty slots (no pure-sky panorama for that time) fade the photo in or out with the
            // blend instead of popping, e.g. day (procedural) into the dusk panorama.
            if (!texA && texB) { texA = texB; weight *= blend; blend = 0f; slotA = slotB; }
            else if (texA && !texB) { weight *= 1f - blend; blend = 0f; }
            if (!texB) texB = texA;
            if (!texA)
            {
                sky.SetVector(HdriParamsId, Vector4.zero);
                return;
            }
            if (boundHdriA != slotA) { sky.SetTexture(HdriAId, texA); boundHdriA = slotA; }
            if (boundHdriB != slotB) { sky.SetTexture(HdriBId, texB); boundHdriB = slotB; }
            float rotRad = s.SunAzimuth * Mathf.Deg2Rad * 0.25f;
            sky.SetVector(HdriParamsId, new Vector4(blend, weight, exposure, rotRad));
        }

        /// <summary>
        /// Updates the skybox reflection cubemap only when the sky has shifted noticeably and
        /// never more often than every few seconds, keeping reflections accurate without per-frame cost.
        /// </summary>
        void RefreshEnvironmentReflections(bool force)
        {
            if (!sky || !Application.isPlaying) return;
            if (!force && !forceEnvRefresh)
            {
                if (clock.FastForwarding) return;
                envRefreshCooldown -= Time.unscaledDeltaTime;
                if (envRefreshCooldown > 0f) return;
                float skyDiff = Mathf.Abs(Current.Sky.r - lastEnvSky.r)
                              + Mathf.Abs(Current.Sky.g - lastEnvSky.g)
                              + Mathf.Abs(Current.Sky.b - lastEnvSky.b);
                if (skyDiff < EnvSkyDeltaThreshold && Mathf.Abs(Current.Night - lastEnvNight) < EnvNightDeltaThreshold)
                    return;
            }
            forceEnvRefresh = false;
            envRefreshCooldown = EnvRefreshInterval;
            lastEnvSky = Current.Sky;
            lastEnvNight = Current.Night;
            DynamicGI.UpdateEnvironment();
        }

        /// <summary>
        /// On a cold clear day, tiny ice crystals hang in the air and catch the sun for an
        /// instant: most visible looking toward it.
        /// </summary>
        void Sparkle()
        {
            float clear = Mathf.InverseLerp(0.5f, 1f, Current.ShadowStrength) * (1f - Current.Night) * Current.SunVisibility;
            if (clear <= 0f || !sun || !sparkles) return;
            var eye = view.transform;
            var riderVel = rider && rider.Body ? rider.Body.linearVelocity : Vector3.zero;
            var wind = rider ? rider.Wind : Breeze.Wind;
            float towardSun = Mathf.Clamp01(Vector3.Dot(eye.forward, -sun.transform.forward) * 0.5f + 0.5f);
            // Few, and mostly looking toward the sun: up to 84 a second used to fill every view with
            // white specks that sat over the people and things in front of the camera.
            int count = SnowSprayPhysics.ConsumePending(ref sparklePending, (2f + 26f * towardSun * towardSun * towardSun) * clear, Time.deltaTime, 8);
            for (int i = 0; i < count; i++)
            {
                var at = eye.position + eye.forward * Random.Range(7f, 22f)
                         + eye.right * Random.Range(-7f, 7f) + Vector3.up * Random.Range(-2f, 4f)
                         + riderVel * 0.35f;
                sparkles.Emit(new ParticleSystem.EmitParams
                {
                    position = at,
                    velocity = wind * 0.15f + Random.insideUnitSphere * 0.12f,
                    startSize = Random.Range(0.006f, 0.016f),
                    startLifetime = Random.Range(0.18f, 0.55f),
                    startColor = Color.Lerp(Color.white, Current.Sun, 0.5f)
                }, 1);
            }
        }

        float lampSlope;
        RiderAnimator lampAnimator;
        RiderMotor lampAnimatorFor;
        /// <summary>Forehead lamp relative to the head centre, metres (a little up and forward).</summary>
        static readonly Vector3 HeadlampOffset = new(0f, 0.06f, 0.11f);

        bool wasIndoors;
        float indoorAmount;
        static readonly int IndoorId = Shader.PropertyToID("_MountainIndoor"),
                            RoomToLocalId = Shader.PropertyToID("_MountainRoomToLocal"), RoomSizeId = Shader.PropertyToID("_MountainRoomSize");

        Color SnowParticleTint() =>
            Color.Lerp(Color.Lerp(Color.white, Current.Sky, 0.24f), new Color(0.45f, 0.52f, 0.7f), Current.Night);

        void LateUpdate()
        {
            var riderVel = rider && rider.Body ? rider.Body.linearVelocity : Vector3.zero;
            if (headlamp && rider)
            {
                // The lamp sits on the forehead and shines where the head looks (the poser turns
                // the head to the gaze: down the hill on a board, over a shoulder riding switch,
                // toward the landing in a spin). It used to follow the travel direction and the
                // light swung away from the face in hard turns.
                if (lampAnimatorFor != rider) { lampAnimator = rider.GetComponent<RiderAnimator>(); lampAnimatorFor = rider; }
                if (!lampAnimator) lampAnimator = rider.GetComponentInChildren<RiderAnimator>();
                var lampHead = lampAnimator ? lampAnimator.head : null;
                if (lampHead)
                {
                    headlamp.transform.position = lampHead.position + lampHead.rotation * HeadlampOffset;
                    var look = Vector3.ProjectOnPlane(lampHead.forward, Vector3.up);
                    float yaw = look.sqrMagnitude > 1e-4f ? Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg : rider.Heading;
                    float pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(lampHead.forward.y, -1f, 1f)) * Mathf.Rad2Deg, -10f, 45f);
                    // Riding down a slope the head (and lamp) tips with it to watch the snow ahead:
                    // add most of the slope's fall along the look direction, so the beam lands on
                    // the hill below instead of shining out over it.
                    float slopeDown = 0f;
                    if (rider.Grounded && look.sqrMagnitude > 1e-4f)
                    {
                        var along = Vector3.ProjectOnPlane(look.normalized, rider.GroundNormal);
                        if (along.sqrMagnitude > 1e-4f) slopeDown = Mathf.Max(0f, -Mathf.Asin(Mathf.Clamp(along.normalized.y, -1f, 1f)) * Mathf.Rad2Deg);
                    }
                    lampSlope = Mathf.Lerp(lampSlope, slopeDown * 0.9f, 1f - Mathf.Exp(-4f * Time.deltaTime));
                    headlamp.transform.rotation = Quaternion.Euler(Mathf.Clamp(pitch + 17f + lampSlope, 5f, 65f), yaw, 0f);
                }
                else headlamp.transform.rotation = Quaternion.Euler(17f, rider.Heading, 0f);
            }
            // Under a roof nothing falls and nothing glitters.
            var room = view ? IndoorArea.At(view.transform.position, 0.3f) : null;
            bool indoors = room;
            // The room the camera is in keeps the sun out (Surface shader).
            if (room)
            {
                Shader.SetGlobalMatrix(RoomToLocalId, room.transform.worldToLocalMatrix);
                Shader.SetGlobalVector(RoomSizeId, room.size);
            }
            else Shader.SetGlobalVector(RoomSizeId, Vector4.zero);
            if (indoors && !wasIndoors)
            {
                snowfall.Clear();
                if (sparkles) sparkles.Clear();
                if (weatherVfx) weatherVfx.ClearAll();
            }
            wasIndoors = indoors;
            // Eased, so stepping through a door does not flick the reflections over.
            indoorAmount = Mathf.MoveTowards(indoorAmount, indoors ? 1f : 0f, Time.deltaTime * 2.5f);
            Shader.SetGlobalFloat(IndoorId, indoorAmount);
            if (indoors || !view) return;
            Sparkle();
            // Snow comes in waves and falls heavier higher up on the mountain (orographic lift).
            float squall = 0.55f + 0.9f * Mathf.PerlinNoise(Time.time * 0.11f, 21.3f);
            float altSnow = AlpineAtmosphere.AltitudeSnowfallMultiplier(LocalAltitudeM);
            int count = SnowSprayPhysics.ConsumePending(ref pending, Current.SnowPerSecond * altSnow * squall, Time.deltaTime, 220);
            var eye = view.transform;
            // Spawn ahead of where the camera is heading, so fast riding stays inside the snowfall.
            var centre = eye.position + eye.forward * 11f + riderVel * 0.8f;

            var flakeTint = SnowParticleTint();
            float coldDry = AlpineAtmosphere.SmoothRange(-1f, -11f, LocalAirTempC);
            float flakeSizeScale = Mathf.Lerp(1.12f, 0.78f, coldDry);
            var wind = rider ? rider.Wind : Breeze.Wind;
            for (int i = 0; i < count; i++)
            {
                // Three depths, as the eye sees a real snowfall: a few big soft flakes drifting
                // past right in front of the face, the main fall round the rider, and far out a
                // thick veil of tiny grains that greys the distance.
                float layer = Random.value;
                Vector3 at;
                float size, life;
                if (layer < 0.05f)
                {
                    at = eye.position + eye.forward * Random.Range(0.7f, 2.6f) + eye.right * Random.Range(-1.8f, 1.8f)
                         + Vector3.up * Random.Range(-0.6f, 2.2f) + riderVel * 0.25f;
                    size = Random.Range(0.025f, 0.05f) * flakeSizeScale;
                    life = Random.Range(1.2f, 2f);
                }
                else if (layer < 0.68f)
                {
                    at = centre + new Vector3(Random.Range(-17f, 17f), Random.Range(-4f, 11f), Random.Range(-17f, 17f));
                    // Warmer valley snow clumps together; freezing summit snow falls as finer dry grains.
                    float clumpChance = Mathf.Lerp(0.22f, 0.04f, coldDry);
                    size = (Random.value < clumpChance ? Random.Range(0.09f, 0.15f) : Random.Range(0.035f, 0.08f)) * flakeSizeScale;
                    life = Random.Range(2.2f, 3.4f);
                }
                else
                {
                    var ring = Random.insideUnitCircle.normalized * Random.Range(18f, 46f);
                    at = eye.position + eye.forward * 18f + riderVel * 0.8f
                         + new Vector3(ring.x, Random.Range(-6f, 16f), ring.y);
                    size = Random.Range(0.06f, 0.11f) * flakeSizeScale;
                    life = Random.Range(2.8f, 4f);
                }
                snowfall.Emit(new ParticleSystem.EmitParams
                {
                    position = at,
                    // Grains drop a little faster than the light crystals, and every flake wavers.
                    velocity = wind * Random.Range(0.7f, 1.2f)
                               + new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(-2.6f, -1.0f), Random.Range(-0.5f, 0.5f)),
                    startSize = size,
                    rotation = Random.Range(0f, 360f),
                    startLifetime = life,
                    startColor = flakeTint
                }, 1);
            }
            Spindrift(eye);
            if (weatherVfx) weatherVfx.Step(eye, rider, Current, wind, LocalAirTempC, LocalAltitudeM, flakeTint, indoors);
        }

        float driftPending;

        /// <summary>
        /// Blowing snow: in a real wind loose grains stream along the surface in low, fast
        /// ribbons even under a clear sky, thickest in the gusts.
        /// </summary>
        void Spindrift(Transform eye)
        {
            var wind = rider ? rider.Wind : Breeze.Wind;
            float strength = Mathf.InverseLerp(4f, 13f, new Vector2(wind.x, wind.z).magnitude);
            if (strength <= 0f) return;
            int count = SnowSprayPhysics.ConsumePending(ref driftPending, 260f * strength * strength, Time.deltaTime, 40);
            var flatForward = new Vector3(eye.forward.x, 0f, eye.forward.z).normalized;
            var driftTint = SnowParticleTint();
            for (int i = 0; i < count; i++)
            {
                var at = eye.position + flatForward * Random.Range(2f, 22f) + new Vector3(Random.Range(-16f, 16f), 0f, Random.Range(-16f, 16f));
                float ground = MountainShape.Height(at.x, at.z);
                // Ribbons: the grains travel in bands that come and go across the slope.
                if (Mathf.PerlinNoise(at.x * 0.08f + Time.time * 0.6f, at.z * 0.08f) < 0.45f) continue;
                at.y = ground + Random.Range(0.02f, 0.9f) * Random.value;
                snowfall.Emit(new ParticleSystem.EmitParams
                {
                    position = at,
                    velocity = wind * Random.Range(1.0f, 1.5f) + Vector3.up * Random.Range(-0.2f, 0.5f),
                    startSize = Random.Range(0.012f, 0.03f),
                    rotation = Random.Range(0f, 360f),
                    startLifetime = Random.Range(0.6f, 1.4f),
                    startColor = driftTint
                }, 1);
            }
        }
    }
}
