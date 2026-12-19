using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Dominant snow surface classification across the mountain.
    /// Physical friction and edge-grip coefficients are calibrated from devir/ajan/duet/research/fizik.md.
    /// </summary>
    public enum SnowType
    {
        Groomed,
        Powder,
        WindCrust,
        Ice,
        Slush,
        Mogul,
        TreeWell
    }

    public static partial class SnowConditions
    {
        // Kinetic sliding friction coefficients (mu) from devir/ajan/duet/research/fizik.md (§1 & §8).
        public const float MuGroomed = 0.045f;      // packed winter piste (-3..-12 C)
        public const float MuIce = 0.030f;          // hard / glazed piste ice (low mu, low edge grip)
        public const float MuSlush = 0.072f;        // wet spring/afternoon snow (suction drag)
        public const float MuVeryWet = 0.095f;      // saturated heavy slush (LWC > 9%)
        public const float MuPowder = 0.065f;       // deep untracked powder (plus sink/plough drag)
        public const float MuWindCrust = 0.052f;    // wind-packed / sastrugi ridge crust (250-350 kg/m^3)
        public const float MuMogul = 0.054f;        // churned steep-run bumps
        public const float MuColdDry = 0.055f;      // very cold sandy winter snow (-14..-18 C)
        public const float MuTreeWell = 0.110f;     // deep loose evergreen tree-well hollow

        // Lateral edge-grip coefficients k_snow (F_grip_max = k_snow * N) from fizik.md §3 & §8.
        public const float GripGroomed = 1.20f;
        public const float GripIce = 0.55f;
        public const float GripSlush = 0.85f;
        public const float GripPowder = 0.70f;
        public const float GripWindCrust = 0.68f;
        public const float GripMogul = 0.96f;
        public const float GripTreeWell = 0.36f;

        /// <summary>Baseline kinetic sliding friction coefficient mu for a snow type (fizik.md).</summary>
        public static float FrictionMu(SnowType type) => type switch
        {
            SnowType.Ice => MuIce,
            SnowType.Slush => MuSlush,
            SnowType.Powder => MuPowder,
            SnowType.WindCrust => MuWindCrust,
            SnowType.Mogul => MuMogul,
            SnowType.TreeWell => MuTreeWell,
            _ => MuGroomed
        };

        /// <summary>Normalised friction multiplier relative to baseline groomed piste (mu = 0.045).</summary>
        public static float FrictionMultiplier(SnowType type) => FrictionMu(type) / MuGroomed;

        /// <summary>Maximum lateral edge grip coefficient k_snow for a snow type (fizik.md §3).</summary>
        public static float GripCoefficient(SnowType type) => type switch
        {
            SnowType.Ice => GripIce,
            SnowType.Slush => GripSlush,
            SnowType.Powder => GripPowder,
            SnowType.WindCrust => GripWindCrust,
            SnowType.Mogul => GripMogul,
            SnowType.TreeWell => GripTreeWell,
            _ => GripGroomed
        };

        /// <summary>Sideways skid friction mu_skid once lateral edge grip is exceeded (fizik.md §3).</summary>
        public static float SkidFriction(SnowType type) => type switch
        {
            SnowType.Ice => 0.20f,
            SnowType.WindCrust => 0.34f,
            SnowType.Slush => 0.52f,
            SnowType.Powder => 0.48f,
            SnowType.TreeWell => 0.62f,
            _ => 0.45f
        };

        /// <summary>
        /// Speed-dependent kinetic friction from fizik.md §1 (Frontiers 2021):
        /// skis stick slightly more below 5 m/s (+0.012 per m/s below 5 m/s).
        /// </summary>
        public static float KineticFriction(float muBase, float speedMetresPerSec) =>
            Mathf.Max(0.015f, muBase + Mathf.Max(0f, 0.012f * (5f - Mathf.Abs(speedMetresPerSec))));

        /// <summary>
        /// Temperature effect on dry/wet sliding friction (fizik.md §1):
        /// -2..0 C dry spring snow is fastest (~0.76x), -7..-12 C is optimal winter (~0.96x),
        /// very cold -15..-20 C turns "sandy" and slower (~1.22x), and above 0 C turns wet/suction (~1.55x+).
        /// </summary>
        public static float TemperatureFrictionMultiplier(float airTempC)
        {
            if (airTempC > 0f)
            {
                float wet = Mathf.Clamp01(airTempC / 5f);
                return Mathf.Lerp(1.05f, MuVeryWet / MuGroomed, wet);
            }
            if (airTempC >= -3f)
            {
                // Fast dry-ish spring snow around -1.5 C, warming towards sticky 0 C.
                float warm = Mathf.InverseLerp(-3f, 0f, airTempC);
                return Mathf.Lerp(0.95f, 0.80f, Mathf.Sin(warm * Mathf.PI * 0.72f));
            }
            if (airTempC >= -12f)
            {
                // Classic winter range: fastest around -8..-10 C.
                float mid = Mathf.InverseLerp(-3f, -12f, airTempC);
                return Mathf.Lerp(1.00f, 0.96f, mid);
            }
            // Very cold "sandy" dry crystals (-14..-22 C) increase dry friction.
            float cold = Mathf.Clamp01(Mathf.InverseLerp(-12f, -20f, airTempC));
            return Mathf.Lerp(0.96f, MuColdDry / MuGroomed, cold);
        }

        /// <summary>
        /// Full alpine snow evaluation including wind crust on exposed ridges, afternoon moguls
        /// on steep pistes, warm slush suction, icy scraped pitches, and spruce tree wells.
        /// </summary>
        /// <param name="groomed">Groomed piste coverage 0..1.</param>
        /// <param name="powder">Deep powder coverage 0..1.</param>
        /// <param name="slopeDegrees">Local terrain slope angle in degrees.</param>
        /// <param name="hardness">0 soft/wet .. 1 frozen hard.</param>
        /// <param name="windExposure">0 sheltered .. 1 wind-scoured ridge/crest.</param>
        /// <param name="sunExposure">0 shaded north face .. 1 sun-baked south aspect.</param>
        /// <param name="mogulIntensity">0 smooth .. 1 afternoon mogul field on steep runs/glades.</param>
        /// <param name="airTempC">Local air temperature in Celsius.</param>
        /// <param name="treeWell">0 open .. 1 deep spruce tree-well trap.</param>
        public static Feel At(float groomed, float powder, float slopeDegrees, float hardness,
                              float windExposure, float sunExposure, float mogulIntensity,
                              float airTempC, float treeWell = 0f)
        {
            groomed = Mathf.Clamp01(groomed);
            powder = Mathf.Clamp01(powder);
            hardness = Mathf.Clamp01(hardness);
            windExposure = Mathf.Clamp01(windExposure);
            sunExposure = Mathf.Clamp01(sunExposure);
            mogulIntensity = Mathf.Clamp01(mogulIntensity);
            treeWell = Mathf.Clamp01(treeWell);

            float loose = Mathf.Clamp01(1f - groomed - powder);

            // Ice: scraped-off groomed snow on steep pitches when cold/hard.
            float steep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(20f, 34f, slopeDegrees));
            float coldBoost = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-1f, -8f, airTempC));
            float ice = groomed * steep * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.90f, hardness))
                        * Mathf.Lerp(0.75f, 1.15f, coldBoost);
            ice = Mathf.Clamp01(ice);

            // Wind crust: wind-scoured exposed off-piste slopes and ridges (dense breakable slab).
            float windCrust = windExposure * (1f - groomed * 0.85f) * Mathf.Lerp(0.45f, 1f, hardness) * (1f - treeWell);
            windCrust = Mathf.Clamp01(windCrust);

            // Slush: warm sun-softened afternoon snow (stronger on sunny south aspects & warm air).
            float warm = Mathf.Max(
                Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.36f, 0.10f, hardness)),
                Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.5f, 3.5f, airTempC)) * (0.55f + 0.45f * sunExposure));
            float slush = Mathf.Clamp01(warm * (1f - powder * 0.72f) * (1f - ice) * (1f - windCrust * 0.5f));

            // Effective powder reduces where wind packs the snow into crust, deepens inside tree wells.
            float effPowder = Mathf.Clamp01(powder * (1f - windCrust * 0.55f) + treeWell * 0.65f);
            float packDepth = Mathf.Max(PackDepth(effPowder, hardness), treeWell * 0.85f);

            // Calibrated kinetic friction mu from fizik.md.
            float baseMu = MuGroomed;
            baseMu = Mathf.Lerp(baseMu, MuPowder, effPowder);
            baseMu = Mathf.Lerp(baseMu, MuWindCrust, windCrust * 0.75f);
            baseMu = Mathf.Lerp(baseMu, MuMogul, mogulIntensity * 0.65f);
            baseMu = Mathf.Lerp(baseMu, MuIce, ice);
            baseMu = Mathf.Lerp(baseMu, Mathf.Lerp(MuSlush, MuVeryWet, sunExposure * 0.6f), slush);
            baseMu = Mathf.Lerp(baseMu, MuTreeWell, treeWell);

            // Mild temperature modulation on dry snow (avoid double-counting slush).
            float tempScale = Mathf.Lerp(TemperatureFrictionMultiplier(airTempC), 1f, slush * 0.8f);
            float mu = Mathf.Clamp(baseMu * tempScale, 0.022f, 0.145f);

            // Calibrated edge grip relative to Groomed (GripGroomed = 1.20 -> 1.0).
            float gripK = GripGroomed;
            gripK = Mathf.Lerp(gripK, GripGroomed * 0.82f, loose);
            gripK = Mathf.Lerp(gripK, GripPowder, effPowder);
            gripK = Mathf.Lerp(gripK, GripWindCrust, windCrust * 0.85f);
            gripK = Mathf.Lerp(gripK, GripMogul, mogulIntensity * 0.55f);
            gripK = Mathf.Lerp(gripK, GripSlush, slush * 0.75f);
            gripK = Mathf.Lerp(gripK, GripIce, ice);
            gripK = Mathf.Lerp(gripK, GripTreeWell, treeWell);
            float grip = Mathf.Clamp(gripK / GripGroomed, 0.25f, 1.15f);

            float plough = loose * (1f - 0.7f * hardness) * 0.05f
                         + effPowder * 0.095f
                         + slush * 0.045f
                         + windCrust * 0.032f
                         + mogulIntensity * 0.018f
                         + treeWell * 0.28f;

            var type = Classify(ice, slush, windCrust, effPowder, mogulIntensity, treeWell);

            return new Feel
            {
                Grip = grip,
                Friction = mu / MuGroomed,
                Plough = plough,
                Ice = ice,
                Soft = Mathf.Clamp01(Mathf.Max(Mathf.Max(effPowder, treeWell), Mathf.Max(slush, loose * (1f - hardness)))),
                Powder = effPowder,
                Depth = packDepth,
                WindCrust = windCrust,
                Slush = slush,
                Mogul = mogulIntensity,
                TreeWell = treeWell,
                FrictionMu = mu,
                Type = type
            };
        }

        public static SnowType Classify(float ice, float slush, float windCrust, float powder, float mogul, float treeWell)
        {
            if (treeWell >= 0.35f) return SnowType.TreeWell;
            if (ice >= 0.42f) return SnowType.Ice;
            if (slush >= 0.42f) return SnowType.Slush;
            if (windCrust >= 0.45f) return SnowType.WindCrust;
            if (powder >= 0.38f) return SnowType.Powder;
            if (mogul >= 0.38f) return SnowType.Mogul;
            return SnowType.Groomed;
        }

        // ---- Diurnal snow evolution: corduroy wear, afternoon moguls, night grooming & snowfall refill ----

        /// <summary>
        /// 0..1 how developed afternoon moguls & pushed piste-edge piles are at this hour.
        /// Freshly groomed at dawn (07:30 -> 0), builds through midday and afternoon ski traffic
        /// (peaks ~16:30 -> 1.0), then night groomers smooth the runs back to 0 overnight (18:30..05:30).
        /// </summary>
        public static float AfternoonMogulBuild(float hours, float freshSnowCover = 0f)
        {
            float h = SkyState.WrapHour(hours);
            float build;
            if (h >= 7.5f && h <= 17.5f)
            {
                // Gradual morning wear, steeper bump formation after 11:00.
                float u = Mathf.InverseLerp(8.5f, 16.5f, h);
                build = u * u * (3f - 2f * u);
            }
            else if (h > 17.5f && h < 23.5f)
            {
                // Night snowcats progressively flatten runs from dusk through late evening.
                build = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(18.0f, 22.8f, h));
            }
            else
            {
                // Overnight & early dawn: freshly groomed and smooth.
                build = 0f;
            }
            // Heavy fresh snow softens sharp mogul ridges slightly, though bumps still lurk underneath.
            return Mathf.Clamp01(build * Mathf.Lerp(1f, 0.72f, Mathf.Clamp01(freshSnowCover)));
        }

        /// <summary>
        /// 0..1 crispness of snowcat corduroy ridges on groomed pistes.
        /// 1.0 right after night grooming (05:00..08:00), fades through the ski day as skiers carve it out
        /// (faster on steep pitches), gets blanketed by fresh snowfall, and resets overnight.
        /// </summary>
        public static float CorduroyFreshness(float hours, float freshSnowCover = 0f, float slopeDegrees = 15f)
        {
            float h = SkyState.WrapHour(hours);
            float dayWear;
            if (h >= 7.5f && h <= 17.5f)
            {
                float steepWear = Mathf.Lerp(0.85f, 1.35f, Mathf.InverseLerp(12f, 32f, slopeDegrees));
                float u = Mathf.Clamp01(Mathf.InverseLerp(7.8f, 15.8f, h) * steepWear);
                dayWear = u * u * (3f - 2f * u);
            }
            else if (h > 17.5f && h < 23.0f)
            {
                // Groomers roll fresh corduroy back across the pistes through the evening.
                dayWear = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(18.0f, 22.5f, h));
            }
            else
            {
                dayWear = 0f;
            }
            float baseFresh = Mathf.Lerp(1f, 0.14f, dayWear);
            // Fresh falling snow softly blankets corduroy grooves until groomers pass again.
            return Mathf.Clamp01(baseFresh * (1f - Mathf.Clamp01(freshSnowCover) * 0.78f));
        }

        /// <summary>True during dusk/night hours when snowcats actively groom and smooth pistes.</summary>
        public static bool IsNightGroomingWindow(float hours)
        {
            float h = SkyState.WrapHour(hours);
            return h >= 18.0f || h <= 6.8f;
        }

        /// <summary>
        /// Rate (metres per real second) at which new snowfall refills pressed tracks in SnowDeformField.
        /// Snowing (800/s) refills a 30 cm trench over ~4.5 minutes; Blizzard (1500/s) over ~2 minutes.
        /// </summary>
        public static float SnowfallFillRate(float snowPerSecond)
        {
            if (snowPerSecond <= 10f) return 0f;
            float norm = Mathf.Clamp01(snowPerSecond / 1500f);
            return Mathf.Lerp(0.00035f, 0.0025f, norm);
        }

        /// <summary>
        /// 0..1 scalloped sun-cup texture intensity on sun-baked afternoon off-piste snow.
        /// Needs clear/semi-clear sun, midday-to-sunset hours, and warmer snow.
        /// </summary>
        public static float SunCupStrength(float hours, float airTempC, float flatLight, float night)
        {
            if (night > 0.6f) return 0f;
            float h = SkyState.WrapHour(hours);
            float afternoon = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(11.0f, 15.5f, h))
                            * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(17.0f, 19.0f, h)));
            float warmth = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-5.0f, 2.0f, airTempC));
            float sunny = 1f - Mathf.Clamp01(flatLight) * 0.75f;
            return Mathf.Clamp01(afternoon * warmth * sunny * (1f - night));
        }

        /// <summary>
        /// Tree-well geometry around a spruce trunk: radius (m) and depth (m) of the soft sunken funnel.
        /// Returns 0..1 trap strength at <paramref name="distXZ"/> from the trunk centre.
        /// </summary>
        public static float TreeWellAt(float distXZ, float treeScale, float offPistePowder,
                                       out float wellRadius, out float wellDepth)
        {
            float s = Mathf.Clamp(treeScale, 0.55f, 1.8f);
            wellRadius = Mathf.Lerp(1.15f, 1.95f, Mathf.InverseLerp(0.6f, 1.6f, s));
            float snowFactor = Mathf.Clamp01(offPistePowder * 1.15f);
            wellDepth = Mathf.Lerp(0.48f, 0.92f, Mathf.InverseLerp(0.6f, 1.6f, s)) * snowFactor;
            if (snowFactor <= 0.05f || distXZ >= wellRadius) return 0f;
            float u = 1f - Mathf.Clamp01(distXZ / wellRadius);
            return u * u * (3f - 2f * u) * snowFactor;
        }

        /// <summary>
        /// Evaluates how strongly a steep off-piste turn/brake/landing triggers a small loose-snow sluff (0..1).
        /// </summary>
        public static float SluffTriggerStrength(float slopeDegrees, float powder, float speed,
                                                 float turnOrBrake, float freshSnowCover)
        {
            if (slopeDegrees < 25f || powder < 0.28f || speed < 2.5f) return 0f;
            float steep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(25f, 38f, slopeDegrees));
            float loose = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.28f, 0.85f, powder + freshSnowCover * 0.35f));
            float disturb = Mathf.Clamp01(turnOrBrake * 0.85f + Mathf.InverseLerp(3f, 14f, speed) * 0.35f);
            return Mathf.Clamp01(steep * loose * disturb);
        }

        /// <summary>
        /// True when a rider's load on an overhanging lee-side ridge cornice exceeds its fracture threshold.
        /// </summary>
        public static bool CorniceShouldCollapse(float overhangMetres, float distToLipEdge, float speed, float freshSnowCover)
        {
            if (overhangMetres < 0.45f) return false;
            float triggerZone = Mathf.Lerp(1.1f, 2.2f, Mathf.Clamp01(overhangMetres / 1.8f));
            if (distToLipEdge > triggerZone) return false;
            float load = (1f - distToLipEdge / triggerZone) + Mathf.Clamp01(speed / 12f) * 0.35f + freshSnowCover * 0.25f;
            return load >= 0.52f;
        }
    }
}
