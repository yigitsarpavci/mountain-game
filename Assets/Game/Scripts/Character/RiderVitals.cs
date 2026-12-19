using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Pure physiological fatigue model for a skier/rider: builds over long aggressive runs,
    /// deep powder ploughing, poling/climbing, and crashes; recovers when resting or riding lifts.
    /// Drives upright stance, heavier breathing, and slower poling.
    /// </summary>
    public struct RiderFatigue
    {
        public float Level; // 0 = fresh .. 1 = exhausted

        public float StanceUpright => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.95f, Level));
        public float BreathRateScale => Mathf.Lerp(1f, 2.05f, Level);
        public float PolingSlowdown => Mathf.Lerp(0f, 0.36f, Level);

        public void OnCrash(float severity)
        {
            Level = Mathf.Clamp01(Level + 0.14f + 0.16f * Mathf.Clamp01(severity));
        }

        public void Reset() => Level = 0f;

        public void Step(float speed, float edgeAbs, float sinkDepth, bool pushing, bool herringbone,
                         bool climbing, bool carried, bool sitting, float altitudeM, float dt)
        {
            if (dt <= 0f) return;
            float altFactor = 1f + Mathf.Clamp01((altitudeM - 1600f) / 1400f) * 0.25f;

            if (carried || sitting)
            {
                Level = Mathf.MoveTowards(Level, 0f, dt * 0.085f);
                return;
            }

            float carveLoad = Mathf.InverseLerp(5f, 22f, speed) * (0.35f + 0.65f * Mathf.Clamp01(edgeAbs));
            float powderLoad = Mathf.InverseLerp(0.06f, 0.34f, sinkDepth) * Mathf.InverseLerp(1.5f, 11f, speed);
            float effort = carveLoad * 0.014f
                         + powderLoad * 0.036f
                         + (pushing ? 0.022f : 0f)
                         + (herringbone ? 0.042f : 0f)
                         + (climbing ? 0.038f : 0f);

            if (effort > 0.004f)
            {
                Level = Mathf.Clamp01(Level + effort * altFactor * dt);
            }
            else
            {
                // Recover noticeably when stopped or gliding gently on flats.
                float restShare = 1f - Mathf.InverseLerp(0.6f, 5f, speed);
                float recoverRate = Mathf.Lerp(0.012f, 0.065f, restShare) / altFactor;
                Level = Mathf.MoveTowards(Level, 0f, recoverRate * dt);
            }
        }
    }

    /// <summary>
    /// Tracks snow and fog buildup on the rider's goggles from powder face shots and crashes,
    /// plus the hand-wipe animation that clears the lens.
    /// </summary>
    public struct GoggleSnowState
    {
        public const float WipeDuration = 0.68f;
        /// <summary>Most of the lens snow can ever cover; the view always stays readable.</summary>
        public const float MaxBuildup = 0.36f;

        public float Buildup;       // 0 = clear .. 1 = heavy snow/fog on lens
        public float WipeProgress;  // 0 = idle, 0..1 while hand wipes across goggles
        float autoWipeTimer;
        float buildupBeforeWipe;

        public bool Wiping => WipeProgress > 0f;

        /// <summary>Horizontal wipe sweep (0 left -> 1 right) active during the middle of the hand motion.</summary>
        public float WipeSweep => Wiping ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.22f, 0.78f, WipeProgress)) : 0f;

        public void AddSplash(float amount)
        {
            Buildup = Mathf.Min(MaxBuildup, Buildup + Mathf.Max(0f, amount));
            autoWipeTimer = 0f;
        }

        public bool StartWipe()
        {
            if (Wiping || Buildup < 0.06f) return false;
            WipeProgress = 0.0001f;
            buildupBeforeWipe = Buildup;
            autoWipeTimer = 0f;
            return true;
        }

        public void Clear()
        {
            Buildup = 0f;
            WipeProgress = 0f;
            autoWipeTimer = 0f;
        }

        public void Step(float speed, float edgeAbs, float sinkDepth, float snowfall,
                         bool indoors, bool hasGoggles, bool canWipe, float dt)
        {
            if (dt <= 0f) return;
            if (!hasGoggles)
            {
                Buildup = Mathf.MoveTowards(Buildup, 0f, dt * 1.2f);
                WipeProgress = 0f;
                return;
            }

            if (Wiping)
            {
                WipeProgress += dt / WipeDuration;
                float clear = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.78f, WipeProgress));
                Buildup = Mathf.Min(Buildup, buildupBeforeWipe * (1f - clear * 0.96f));
                if (WipeProgress >= 1f)
                {
                    WipeProgress = 0f;
                    Buildup = Mathf.Min(Buildup, 0.02f);
                }
                return;
            }

            if (indoors)
            {
                Buildup = Mathf.MoveTowards(Buildup, 0f, dt * 0.28f);
                autoWipeTimer = 0f;
                return;
            }

            // Powder face shots: deep snow + speed + carving sprays snow straight onto the goggles.
            float faceShot = Mathf.InverseLerp(0.11f, 0.34f, sinkDepth)
                             * Mathf.InverseLerp(4.5f, 14f, speed)
                             * (0.35f + 0.65f * Mathf.Clamp01(edgeAbs));
            float snowDrift = Mathf.Clamp01(snowfall) * Mathf.InverseLerp(6f, 22f, speed) * 0.025f;
            // Spray and the wind of riding balance out: a powder run dusts the lens to a steady light level. (It used to
            // pile up in two seconds and be wiped off again, over and over, so at speed the view kept clouding and clearing.)
            float steady = faceShot * 0.18f;
            if (Buildup < steady) Buildup = Mathf.MoveTowards(Buildup, steady, 0.05f * dt);
            else if (snowDrift > 0.001f) Buildup = Mathf.Min(MaxBuildup, Buildup + snowDrift * dt);
            else
            {
                // Passive blow-off and slow melt in clear air.
                float blowOff = 0.014f + 0.016f * Mathf.InverseLerp(5f, 24f, speed);
                Buildup = Mathf.MoveTowards(Buildup, 0f, blowOff * dt);
            }

            // Automatically wipe goggles shortly after heavy buildup once the rider is steady.
            if (canWipe && Buildup >= 0.34f)
            {
                float delay = speed < 2.5f ? 0.85f : 2.1f;
                autoWipeTimer += dt;
                if (autoWipeTimer >= delay) StartWipe();
            }
            else
            {
                autoWipeTimer = 0f;
            }
        }
    }

    /// <summary>
    /// Tracks snow sticking to the rider's jacket, pants, and gloves after falls and deep powder runs,
    /// fading gradually as it shakes off in the wind or melts indoors.
    /// </summary>
    public struct SnowCoatState
    {
        public float Jacket;
        public float Pants;
        public float Gloves;

        public float MaxAmount => Mathf.Max(Jacket, Mathf.Max(Pants, Gloves));

        public void OnFall(float severity, float powderDepth)
        {
            float s = Mathf.Clamp01(severity);
            float p = Mathf.Clamp01(powderDepth);
            float baseCoat = Mathf.Lerp(0.45f, 0.92f, s) * Mathf.Lerp(0.85f, 1.18f, p);
            Jacket = Mathf.Clamp01(Mathf.Max(Jacket, baseCoat));
            Pants = Mathf.Clamp01(Mathf.Max(Pants, baseCoat * 1.08f));
            Gloves = Mathf.Clamp01(Mathf.Max(Gloves, baseCoat * 1.12f));
        }

        public void OnWipeGoggles()
        {
            Gloves = Mathf.Clamp01(Gloves + 0.14f);
        }

        /// <summary>Getting up and brushing it off: most of what stuck falls away in a second or two.</summary>
        public void Shake(float dt)
        {
            float left = Mathf.Exp(-0.75f * dt);
            Jacket *= left; Pants *= left; Gloves *= Mathf.Exp(-0.95f * dt);
        }

        public void Clear() => Jacket = Pants = Gloves = 0f;

        public void Step(float speed, float sinkDepth, bool indoors, float dt)
        {
            if (dt <= 0f) return;
            if (indoors)
            {
                float melt = dt * 0.18f;
                Jacket = Mathf.MoveTowards(Jacket, 0f, melt);
                Pants = Mathf.MoveTowards(Pants, 0f, melt);
                Gloves = Mathf.MoveTowards(Gloves, 0f, melt * 1.2f);
                return;
            }

            // Deep powder dusts pants and gloves subtly even without falling.
            float powder = Mathf.InverseLerp(0.12f, 0.35f, sinkDepth) * Mathf.InverseLerp(3f, 14f, speed);
            if (powder > 0.01f)
            {
                Pants = Mathf.Max(Pants, Mathf.Min(0.34f, Pants + powder * 0.16f * dt));
                Jacket = Mathf.Max(Jacket, Mathf.Min(0.12f, Jacket + powder * 0.13f * dt));
                Gloves = Mathf.Max(Gloves, Mathf.Min(0.26f, Gloves + powder * 0.15f * dt));
            }

            // Dry snow shakes off faster at high speed, and melts gradually in the sun.
            float shake = 0.045f + 0.085f * Mathf.InverseLerp(4f, 22f, speed);
            Jacket = Mathf.MoveTowards(Jacket, 0f, shake * dt);
            Pants = Mathf.MoveTowards(Pants, 0f, shake * 0.85f * dt);
            Gloves = Mathf.MoveTowards(Gloves, 0f, shake * 1.15f * dt);
        }
    }

    /// <summary>
    /// Pure cold-air breath vapour visibility model: stronger in freezing air, mornings, and nights,
    /// clearest when stopped/slow, and amplified when the rider is fatigued.
    /// </summary>
    public static class RiderBreathModel
    {
        public static float VapourStrength(float airTempC, float hours, float night, float speed, float fatigue, bool indoors)
        {
            if (indoors) return 0f;
            // Visible below ~+2 C, dense below -8 C.
            float cold = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.5f, -10f, airTempC));
            if (cold <= 0.01f) return 0f;
            // Crisp morning (05:00..09:30) and night air show vapour more clearly against dark/low-sun backdrops.
            float morning = 1f - Mathf.Clamp01(Mathf.Abs(hours - 7.0f) / 2.6f);
            float timeBoost = 1f + 0.35f * Mathf.Clamp01(night) + 0.25f * morning;
            // Most visible when stopped or gliding slowly; high-speed slipstream disperses it.
            float calm = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.8f, 11f, speed));
            float effortBoost = 1f + 0.75f * Mathf.Clamp01(fatigue);
            return Mathf.Clamp01(cold * calm * timeBoost * effortBoost);
        }
    }
}
