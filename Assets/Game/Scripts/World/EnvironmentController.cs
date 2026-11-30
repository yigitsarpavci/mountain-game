using UnityEngine;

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
            StarsId = Shader.PropertyToID("_Stars");

        ParticleSystem snowfall, sparkles;
        float sparklePending;
        Material sky;
        float pending;

        void Start()
        {
            Current = SkyState.Compose(time, weather);
            snowfall = ParticleFactory.Create("Snowfall", transform, flakeMaterial, 6000, 0f,
                                              ParticleSystemSimulationSpace.World);
            sparkles = ParticleFactory.Create("Ice Sparkles", transform, flakeMaterial, 220, 0f,
                                              ParticleSystemSimulationSpace.World);
            // Work on a copy, so playing never changes the saved sky material.
            if (RenderSettings.skybox) RenderSettings.skybox = sky = new Material(RenderSettings.skybox);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            gameObject.AddComponent<FlagFlutter>();
            FireFlicker.LightAll();
            Apply();
        }

        void Update()
        {
            if (EnvironmentInput.NextTimePressed()) time = (TimeOfDay)(((int)time + 1) % 4);
            if (EnvironmentInput.NextWeatherPressed()) weather = (Weather)(((int)weather + 1) % 5);

            Current = SkyState.Lerp(Current, SkyState.Compose(time, weather), 1f - Mathf.Exp(-1.6f * Time.deltaTime));
            Apply();
        }

        void Apply()
        {
            var s = Current;
            sun.color = s.Sun;
            sun.intensity = s.SunIntensity;
            sun.shadowStrength = s.ShadowStrength;
            sun.transform.rotation = Quaternion.Euler(s.SunElevation, s.SunAzimuth, 0f);
            // Light from above is bluer and stronger than light bounced off the ground.
            RenderSettings.ambientSkyColor = s.Ambient * 1.12f;
            RenderSettings.ambientEquatorColor = s.Ambient * 0.94f;
            RenderSettings.ambientGroundColor = s.Ambient * 0.72f;
            Shader.SetGlobalFloat(NightId, s.Night);
            if (flare)
            {
                // The flare sits in the sun's direction, so it needs a clear sky and a sun.
                float clear = Mathf.InverseLerp(0.45f, 1f, s.ShadowStrength) * (1f - s.Night);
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

            // The wind slowly swings round and gusts.
            float swing = Mathf.PerlinNoise(Time.time * 0.05f, 4.2f) * 90f
                          + (Mathf.PerlinNoise(Time.time * 0.31f, 12.6f) - 0.5f) * 24f;
            rider.Wind = Breeze.Wind = Quaternion.Euler(0f, 40f + swing, 0f) * Vector3.forward
                                       * (s.WindSpeed * Breeze.Gust(Time.time));
            rider.SnowFrictionScale = s.SnowFriction;
        }

        /// <summary>
        /// On a cold clear day, tiny ice crystals hang in the air and catch the sun for an
        /// instant: most visible looking toward it.
        /// </summary>
        void Sparkle()
        {
            float clear = Mathf.InverseLerp(0.5f, 1f, Current.ShadowStrength) * (1f - Current.Night);
            if (clear <= 0f) return;
            var eye = view.transform;
            float towardSun = Mathf.Clamp01(Vector3.Dot(eye.forward, -sun.transform.forward) * 0.5f + 0.5f);
            sparklePending += (14f + 70f * towardSun * towardSun) * clear * Time.deltaTime;
            for (; sparklePending >= 1f; sparklePending -= 1f)
            {
                var at = eye.position + eye.forward * Random.Range(3f, 15f)
                         + eye.right * Random.Range(-7f, 7f) + Vector3.up * Random.Range(-2f, 4f)
                         + rider.Body.linearVelocity * 0.35f;
                sparkles.Emit(new ParticleSystem.EmitParams
                {
                    position = at,
                    velocity = rider.Wind * 0.15f + Random.insideUnitSphere * 0.12f,
                    startSize = Random.Range(0.008f, 0.028f),
                    startLifetime = Random.Range(0.18f, 0.55f),
                    startColor = Color.Lerp(Color.white, Current.Sun, 0.5f)
                }, 1);
            }
        }

        bool wasIndoors;

        void LateUpdate()
        {
            // Under a roof nothing falls and nothing glitters.
            bool indoors = view && IndoorArea.At(view.transform.position, 0.3f);
            if (indoors && !wasIndoors)
            {
                snowfall.Clear();
                if (sparkles) sparkles.Clear();
            }
            wasIndoors = indoors;
            if (indoors) return;
            Sparkle();
            // Snow comes in waves: thick for a while, then thinning out.
            float squall = 0.55f + 0.9f * Mathf.PerlinNoise(Time.time * 0.11f, 21.3f);
            pending += Current.SnowPerSecond * squall * Time.deltaTime;
            var eye = view.transform;
            // Spawn ahead of where the camera is heading, so fast riding stays inside the snowfall.
            var centre = eye.position + eye.forward * 11f + rider.Body.linearVelocity * 0.8f;

            for (; pending >= 1f; pending -= 1f)
            {
                var at = centre + new Vector3(Random.Range(-17f, 17f), Random.Range(-4f, 11f), Random.Range(-17f, 17f));
                snowfall.Emit(new ParticleSystem.EmitParams
                {
                    position = at,
                    velocity = rider.Wind * Random.Range(0.7f, 1.2f)
                               + new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(-2.6f, -1.2f), Random.Range(-0.5f, 0.5f)),
                    startSize = Random.Range(0.035f, 0.085f),
                    startLifetime = Random.Range(2.2f, 3.4f),
                    startColor = Color.Lerp(Color.white, new Color(0.45f, 0.52f, 0.7f), Current.Night)
                }, 1);
            }
        }
    }
}
