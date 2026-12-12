using UnityEngine;

namespace Mountain
{
    public enum TimeOfDay { Sunrise, Day, Sunset, Night }
    public enum Weather { Clear, Cloudy, Snowing, Blizzard, Foggy }

    /// <summary>Everything the time of day and the weather decide. No scene needed.</summary>
    public struct SkyState
    {
        public Color Sun, Ambient, Sky;
        public float SunIntensity, SunElevation, SunAzimuth, ShadowStrength;
        public float FogStart, FogEnd;
        public float SnowPerSecond, WindSpeed, SnowFriction;    // friction is a multiplier
        public float SnowHardness;                              // 0 soft and wet .. 1 frozen hard
        public float Night;                                     // 0 day .. 1 night
        public Vector4 Hour;                                    // how much of sunrise, day, sunset, night
        public float Exposure, Contrast, Saturation;            // URP ColorAdjustments
        public float Temperature, Tint;                         // URP WhiteBalance
        public Color ShadowTone, HighlightTone;                 // URP SplitToning
        public float ToneBalance, BloomIntensity;

        public static string Name(TimeOfDay time) => time switch
        {
            TimeOfDay.Sunrise => "Gün doğumu", TimeOfDay.Day => "Gündüz",
            TimeOfDay.Sunset => "Gün batımı", _ => "Gece"
        };

        public static string Name(Weather weather) => weather switch
        {
            Weather.Clear => "Açık", Weather.Cloudy => "Bulutlu", Weather.Snowing => "Kar yağışlı",
            Weather.Blizzard => "Tipi", _ => "Sisli"
        };

        public static SkyState Compose(TimeOfDay time, Weather weather)
        {
            var s = time switch
            {
                TimeOfDay.Sunrise => Light(new(1f, 0.66f, 0.42f), 0.95f, 11f, 105f, new(0.44f, 0.43f, 0.58f), new(0.94f, 0.72f, 0.64f), 0f),
                TimeOfDay.Day => Light(new(1f, 0.95f, 0.86f), 1.15f, 40f, -50f, new(0.45f, 0.55f, 0.7f), new(0.62f, 0.75f, 0.9f), 0f),
                TimeOfDay.Sunset => Light(new(1f, 0.47f, 0.24f), 1f, 8f, -105f, new(0.4f, 0.34f, 0.52f), new(0.87f, 0.51f, 0.41f), 0f),
                _ => Light(new(0.55f, 0.68f, 1f), 0.32f, 38f, 40f, new(0.13f, 0.18f, 0.32f), new(0.045f, 0.075f, 0.16f), 1f)
            };

            // sunlight left, greyness of the sky, fog distances, falling snow, wind, friction
            var (light, grey, fogStart, fogEnd, snow, wind, friction) = weather switch
            {
                Weather.Clear => (1f, 0f, 600f, 3900f, 0f, 1f, 1f),
                Weather.Cloudy => (0.5f, 0.65f, 300f, 2100f, 0f, 4f, 1f),
                Weather.Snowing => (0.48f, 0.7f, 45f, 420f, 800f, 4f, 1.25f),
                Weather.Blizzard => (0.28f, 0.88f, 6f, 130f, 1500f, 14f, 1.35f),
                _ => (0.55f, 0.82f, 5f, 105f, 0f, 1f, 1.05f)
            };

            s.SunIntensity *= light;
            s.ShadowStrength = light * light;                // under cloud they all but vanish
            s.Sky = Greyed(s.Sky, grey);
            s.Ambient = Greyed(s.Ambient, grey * 0.6f);
            s.FogStart = fogStart;
            s.FogEnd = fogEnd;
            s.SnowPerSecond = snow;
            s.WindSpeed = wind;
            s.SnowFriction = friction;
            // Frozen hard overnight and at dawn, softened by the sun through the day; under
            // cloud it stays as it was, and falling snow lays a soft layer over everything.
            float hardness = time switch { TimeOfDay.Sunrise => 0.78f, TimeOfDay.Day => 0.42f, TimeOfDay.Sunset => 0.22f, _ => 0.88f };
            if (weather is Weather.Cloudy or Weather.Foggy) hardness = Mathf.Lerp(hardness, 0.6f, 0.5f);
            if (weather is Weather.Snowing or Weather.Blizzard) hardness *= 0.35f;
            s.SnowHardness = hardness;
            s.Hour = time switch { TimeOfDay.Sunrise => new Vector4(1, 0, 0, 0), TimeOfDay.Day => new Vector4(0, 1, 0, 0),
                                   TimeOfDay.Sunset => new Vector4(0, 0, 1, 0), _ => new Vector4(0, 0, 0, 1) };

            // Filmic colour grade per hour: rose-gold dawn, crisp high-altitude day,
            // amber-copper alpenglow at dusk and cool moonlit night that lets warm lights pop.
            switch (time)
            {
                case TimeOfDay.Sunrise:
                    s.Exposure = 0.2f; s.Contrast = 11f; s.Saturation = 10f;
                    s.Temperature = 11f; s.Tint = 6f;
                    s.ShadowTone = new Color(0.42f, 0.46f, 0.64f);
                    s.HighlightTone = new Color(0.68f, 0.56f, 0.44f);
                    s.ToneBalance = 15f; s.BloomIntensity = 0.56f;
                    break;
                case TimeOfDay.Day:
                    // Lower than it was (0.4): the sunlit snow kept its shading instead of glaring white.
                    s.Exposure = 0.18f; s.Contrast = 13f; s.Saturation = 6f;
                    s.Temperature = -3f; s.Tint = -1f;
                    s.ShadowTone = new Color(0.45f, 0.51f, 0.62f);
                    s.HighlightTone = new Color(0.60f, 0.57f, 0.51f);
                    s.ToneBalance = 25f; s.BloomIntensity = 0.32f;
                    break;
                case TimeOfDay.Sunset:
                    s.Exposure = 0.2f; s.Contrast = 15f; s.Saturation = 14f;
                    s.Temperature = 18f; s.Tint = 9f;
                    s.ShadowTone = new Color(0.38f, 0.42f, 0.62f);
                    s.HighlightTone = new Color(0.72f, 0.53f, 0.38f);
                    s.ToneBalance = 10f; s.BloomIntensity = 0.62f;
                    break;
                default:
                    s.Exposure = 0.24f; s.Contrast = 16f; s.Saturation = 6f;
                    s.Temperature = -14f; s.Tint = -2f;
                    s.ShadowTone = new Color(0.36f, 0.44f, 0.62f);
                    s.HighlightTone = new Color(0.66f, 0.54f, 0.40f);
                    s.ToneBalance = 35f; s.BloomIntensity = 0.68f;
                    break;
            }
            // Overcast, snowfall and fog mute the grade and cool it slightly.
            s.Contrast = Mathf.Lerp(s.Contrast, 8f, grey * 0.45f);
            s.Saturation = Mathf.Lerp(s.Saturation, -6f, grey * 0.6f);
            s.Temperature = Mathf.Lerp(s.Temperature, Mathf.Min(s.Temperature, -4f), grey * 0.55f);
            s.Tint = Mathf.Lerp(s.Tint, 0f, grey * 0.6f);
            s.BloomIntensity = Mathf.Lerp(s.BloomIntensity, 0.35f, grey * 0.4f);
            return s;
        }

        static SkyState Light(Color sun, float intensity, float elevation, float azimuth,
                              Color ambient, Color sky, float night) => new()
        {
            Sun = sun, SunIntensity = intensity, SunElevation = elevation, SunAzimuth = azimuth,
            Ambient = ambient, Sky = sky, Night = night
        };

        static Color Greyed(Color colour, float amount)
        {
            float v = colour.grayscale;
            return Color.Lerp(colour, new Color(v * 0.97f, v, v * 1.05f), amount);
        }

        public static SkyState Lerp(in SkyState a, in SkyState b, float t) => new()
        {
            Sun = Color.Lerp(a.Sun, b.Sun, t), Ambient = Color.Lerp(a.Ambient, b.Ambient, t),
            Sky = Color.Lerp(a.Sky, b.Sky, t),
            SunIntensity = Mathf.Lerp(a.SunIntensity, b.SunIntensity, t),
            SunElevation = Mathf.Lerp(a.SunElevation, b.SunElevation, t),
            SunAzimuth = Mathf.LerpAngle(a.SunAzimuth, b.SunAzimuth, t),
            ShadowStrength = Mathf.Lerp(a.ShadowStrength, b.ShadowStrength, t),
            FogStart = Mathf.Lerp(a.FogStart, b.FogStart, t), FogEnd = Mathf.Lerp(a.FogEnd, b.FogEnd, t),
            SnowPerSecond = Mathf.Lerp(a.SnowPerSecond, b.SnowPerSecond, t),
            WindSpeed = Mathf.Lerp(a.WindSpeed, b.WindSpeed, t),
            SnowFriction = Mathf.Lerp(a.SnowFriction, b.SnowFriction, t),
            SnowHardness = Mathf.Lerp(a.SnowHardness, b.SnowHardness, t),
            Night = Mathf.Lerp(a.Night, b.Night, t),
            Hour = Vector4.Lerp(a.Hour, b.Hour, t),
            Exposure = Mathf.Lerp(a.Exposure, b.Exposure, t),
            Contrast = Mathf.Lerp(a.Contrast, b.Contrast, t),
            Saturation = Mathf.Lerp(a.Saturation, b.Saturation, t),
            Temperature = Mathf.Lerp(a.Temperature, b.Temperature, t),
            Tint = Mathf.Lerp(a.Tint, b.Tint, t),
            ShadowTone = Color.Lerp(a.ShadowTone, b.ShadowTone, t),
            HighlightTone = Color.Lerp(a.HighlightTone, b.HighlightTone, t),
            ToneBalance = Mathf.Lerp(a.ToneBalance, b.ToneBalance, t),
            BloomIntensity = Mathf.Lerp(a.BloomIntensity, b.BloomIntensity, t)
        };
    }
}
