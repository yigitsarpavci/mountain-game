using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Mountain
{
    /// <summary>
    /// Applies the time of day and weather to the scene: sun, sky, fog, falling snow,
    /// wind and the rider's headlamp. Changes blend over a couple of seconds.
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

        public SkyState Current { get; private set; }

        static readonly int NightId = Shader.PropertyToID("_MountainNight"), HorizonId = Shader.PropertyToID("_Horizon"),
            ZenithId = Shader.PropertyToID("_Zenith"), SunColourId = Shader.PropertyToID("_SunColor"),
            SunDirectionId = Shader.PropertyToID("_SunDirection"), SunStrengthId = Shader.PropertyToID("_SunStrength"),
            StarsId = Shader.PropertyToID("_Stars"), SunMixId = Shader.PropertyToID("_TerrainSunMix"),
            TerrainShadowId = Shader.PropertyToID("_TerrainShadowStrength"), SunLocalId = Shader.PropertyToID("_SunLocalScale");
        float localSun = -1f;      // how much of the sun gets past the ridges to the rider, eased

        ParticleSystem snowfall, sparkles;
        float sparklePending;
        Material sky, originalSky, flakeSheet;
        Volume gradeVolume;
        ColorAdjustments colorGrade;
        WhiteBalance whiteBalance;
        SplitToning splitToning;
        Bloom bloom;
        float pending;

        /// <summary>Changes the hour and the weather at once, with no slow turning from the old.</summary>
        public void Set(TimeOfDay hour, Weather sky)
        {
            time = hour;
            weather = sky;
            Current = SkyState.Compose(time, weather);
        }

        void Start()
        {
            Current = SkyState.Compose(time, weather);
            snowfall = ParticleFactory.Create("Snowfall", transform, flakeMaterial, 12000, 0f,
                                              ParticleSystemSimulationSpace.World);
            ShapeFlakes();
            sparkles = ParticleFactory.Create("Ice Sparkles", transform, flakeMaterial, 220, 0f,
                                              ParticleSystemSimulationSpace.World);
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
                var profile = gradeVolume.profile;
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
            if (!sky) return;
            if (RenderSettings.skybox == sky) RenderSettings.skybox = originalSky;
            Destroy(sky);
        }

        void Update()
        {
            // Playing together, the host chooses the hour and the weather.
            bool mine = !NetSession.Online || NetSession.IsHost;
            bool menuBusy = GameMenu.IsOpen || GameMenu.ClosedFrame == Time.frameCount
                            || MapView.IsOpen || PrototypeHud.HelpOpen || InteractionSystem.MenuOpen;
            if (mine && !menuBusy)
            {
                bool changed = false;
                if (EnvironmentInput.NextTimePressed()) { time = (TimeOfDay)(((int)time + 1) % 4); changed = true; }
                if (EnvironmentInput.NextWeatherPressed()) { weather = (Weather)(((int)weather + 1) % 5); changed = true; }
                if (changed && NetSession.IsHost) NetSession.BroadcastSky();
            }

            Current = SkyState.Lerp(Current, SkyState.Compose(time, weather), 1f - Mathf.Exp(-1.6f * Time.deltaTime));
            Apply();
        }

        void Apply()
        {
            var s = Current;
            sun.color = s.Sun;
            sun.intensity = s.SunIntensity;
            // Moonlight casts only a faint shadow, nothing like the sun's.
            // Never wholly black: the snow all round throws light back up into every shadow.
            sun.shadowStrength = s.ShadowStrength * Mathf.Lerp(0.88f, 0.18f, s.Night);
            // In the shade of a far ridge, what the near shadows cannot reach: the sun on the
            // rider and everything near them is dimmed, and the snow shaders are told by how much.
            var here = rider ? rider.transform.position : view ? view.transform.position : Vector3.zero;
            float shaded = Mathf.Lerp(1f, TerrainShade.SunAt(here, s.Hour), sun.shadowStrength);
            localSun = localSun < 0f ? shaded : Mathf.MoveTowards(localSun, shaded, 1.8f * Time.deltaTime);
            sun.intensity *= localSun;
            Shader.SetGlobalVector(SunMixId, s.Hour);
            Shader.SetGlobalFloat(TerrainShadowId, sun.shadowStrength);
            Shader.SetGlobalFloat(SunLocalId, localSun);
            // Beams of sunlight need a sun and a clear sky.
            SunShaftsFeature.Strength = Mathf.InverseLerp(0.45f, 1f, s.ShadowStrength) * (1f - s.Night) * localSun;
            sun.transform.rotation = Quaternion.Euler(s.SunElevation, s.SunAzimuth, 0f);
            // Light from above is bluer and stronger than light bounced off the ground.
            RenderSettings.ambientSkyColor = s.Ambient * 1.12f;
            RenderSettings.ambientEquatorColor = s.Ambient * 0.94f;
            RenderSettings.ambientGroundColor = s.Ambient * 0.72f;
            Shader.SetGlobalFloat(NightId, s.Night);
            if (flare)
            {
                // The flare sits in the sun's direction, so it needs a clear sky and a sun.
                float clear = Mathf.InverseLerp(0.45f, 1f, s.ShadowStrength) * (1f - s.Night) * localSun;
                flare.intensity = clear;
                flare.enabled = clear > 0.02f;
            }
            if (sky)
            {
                var deep = s.Sky * new Color(0.42f, 0.6f, 0.95f);
                sky.SetColor(HorizonId, s.Sky);
                sky.SetColor(ZenithId, Color.Lerp(s.Sky, deep, s.ShadowStrength));
                sky.SetColor(SunColourId, s.Sun);
                sky.SetVector(SunDirectionId, -sun.transform.forward);
                sky.SetFloat(SunStrengthId, s.ShadowStrength * Mathf.Lerp(1f, 0.35f, s.Night));
                sky.SetFloat(StarsId, s.Night * s.ShadowStrength);
            }
            RenderSettings.fogColor = s.Sky;
            RenderSettings.fogStartDistance = s.FogStart;
            RenderSettings.fogEndDistance = s.FogEnd;
            view.backgroundColor = s.Sky;
            if (headlamp)
            {
                headlamp.intensity = 55f * s.Night;
                headlamp.enabled = s.Night > 0.05f;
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
                splitToning.highlights.Override(s.HighlightTone);
                splitToning.balance.Override(s.ToneBalance);
            }
            if (bloom) bloom.intensity.Override(s.BloomIntensity);

            // The wind slowly swings round and gusts.
            float swing = Mathf.PerlinNoise(Time.time * 0.05f, 4.2f) * 90f
                          + (Mathf.PerlinNoise(Time.time * 0.31f, 12.6f) - 0.5f) * 24f;
            rider.Wind = Breeze.Wind = Quaternion.Euler(0f, 40f + swing, 0f) * Vector3.forward
                                       * (s.WindSpeed * Breeze.Gust(Time.time));
            rider.SnowFrictionScale = s.SnowFriction;
            rider.SnowHardness = s.SnowHardness;
        }

        /// <summary>
        /// On a cold clear day, tiny ice crystals hang in the air and catch the sun for an
        /// instant: most visible looking toward it.
        /// </summary>
        void Sparkle()
        {
            float clear = Mathf.InverseLerp(0.5f, 1f, Current.ShadowStrength) * (1f - Current.Night);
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

        bool wasIndoors;
        float indoorAmount;
        static readonly int IndoorId = Shader.PropertyToID("_MountainIndoor"),
                            RoomToLocalId = Shader.PropertyToID("_MountainRoomToLocal"), RoomSizeId = Shader.PropertyToID("_MountainRoomSize");

        Color SnowParticleTint() =>
            Color.Lerp(Color.Lerp(Color.white, Current.Sky, 0.24f), new Color(0.45f, 0.52f, 0.7f), Current.Night);

        void LateUpdate()
        {
            var riderVel = rider && rider.Body ? rider.Body.linearVelocity : Vector3.zero;
            // The lamp looks the way the rider is going, not the way the body faces: on a board the
            // body stands sideways and riding switch it faces backwards, and the light went with it.
            if (headlamp && rider)
            {
                var flat = new Vector3(riderVel.x, 0f, riderVel.z);
                float yaw = flat.sqrMagnitude > 2f ? Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg : rider.Heading;
                headlamp.transform.rotation = Quaternion.Euler(17f, yaw, 0f);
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
            }
            wasIndoors = indoors;
            // Eased, so stepping through a door does not flick the reflections over.
            indoorAmount = Mathf.MoveTowards(indoorAmount, indoors ? 1f : 0f, Time.deltaTime * 2.5f);
            Shader.SetGlobalFloat(IndoorId, indoorAmount);
            if (indoors || !view) return;
            Sparkle();
            // Snow comes in waves: thick for a while, then thinning out.
            float squall = 0.55f + 0.9f * Mathf.PerlinNoise(Time.time * 0.11f, 21.3f);
            int count = SnowSprayPhysics.ConsumePending(ref pending, Current.SnowPerSecond * squall, Time.deltaTime, 180);
            var eye = view.transform;
            // Spawn ahead of where the camera is heading, so fast riding stays inside the snowfall.
            var centre = eye.position + eye.forward * 11f + riderVel * 0.8f;

            var flakeTint = SnowParticleTint();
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
                    size = Random.Range(0.025f, 0.05f);
                    life = Random.Range(1.2f, 2f);
                }
                else if (layer < 0.68f)
                {
                    at = centre + new Vector3(Random.Range(-17f, 17f), Random.Range(-4f, 11f), Random.Range(-17f, 17f));
                    // A few big wet clumps among many small grains.
                    size = Random.value < 0.12f ? Random.Range(0.09f, 0.15f) : Random.Range(0.035f, 0.08f);
                    life = Random.Range(2.2f, 3.4f);
                }
                else
                {
                    var ring = Random.insideUnitCircle.normalized * Random.Range(18f, 46f);
                    at = eye.position + eye.forward * 18f + riderVel * 0.8f
                         + new Vector3(ring.x, Random.Range(-6f, 16f), ring.y);
                    size = Random.Range(0.06f, 0.11f);
                    life = Random.Range(2.8f, 4f);
                }
                var wind = rider ? rider.Wind : Breeze.Wind;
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
