using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Real snowmaking runs mostly at night and in the cold early morning; by midday the guns on
    /// open runs are throttled or off. Scales a gun plume's emission by time of day and air
    /// temperature (wet-bulb too warm above about -2 C) so riders aren't skiing through a
    /// constant blizzard of sprites at noon.
    /// </summary>
    [RequireComponent(typeof(ParticleSystem))]
    public sealed class SnowGunPlume : MonoBehaviour
    {
        ParticleSystem ps;
        EnvironmentController env;
        float baseRate;
        float nextCheck;

        void Awake()
        {
            ps = GetComponent<ParticleSystem>();
            baseRate = ps.emission.rateOverTime.constant;
        }

        /// <summary>0..1 output of a gun at this hour and air temperature.</summary>
        public static float Output(float hours, float airTempC)
        {
            // Full from dusk to mid-morning, a trickle in the middle of the ski day.
            float day = Mathf.InverseLerp(8.5f, 10f, hours) * (1f - Mathf.InverseLerp(15.5f, 17f, hours));
            float byTime = Mathf.Lerp(1f, 0.12f, day);
            float cold = Mathf.InverseLerp(0f, -3f, airTempC);
            return byTime * cold;
        }

        void Update()
        {
            if (Time.time < nextCheck) return;
            nextCheck = Time.time + 2f + Random.value;
            if (!env) env = FindAnyObjectByType<EnvironmentController>();
            float hours = env ? env.Hours : SkyState.DayHour;
            float temp = env ? env.LocalAirTempC : -6f;
            var emission = ps.emission;
            emission.rateOverTime = baseRate * Output(hours, temp);
        }
    }
}
