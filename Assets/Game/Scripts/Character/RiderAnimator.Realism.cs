using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Section A realism for the local rider: fatigue, goggle snow and the hand wipe, snow stuck to clothes,
    /// cold-air breath, stiff ski-boot walk, shoulder carry and the binding click. Pure state structs live in
    /// RiderVitals.cs; this part only feeds them and writes the pose cues. No per-frame allocations.
    /// </summary>
    public partial class RiderAnimator
    {
        RiderFatigue fatigueState;
        GoggleSnowState goggleState;
        SnowCoatState coatState;
        RiderRealismEffects realismFx;
        RiderLook realismLook;
        EnvironmentController realismEnv;
        bool realismEnvLooked, wasCrashedRealism, wasWipingRealism;
        float lastCoatApplied = -1f, clickClock = 2f, brushing;
        MoveKind lastKindRealism = MoveKind.Walk;

        /// <summary>0..1 tiredness of the local rider (read by tests and the HUD if wanted).</summary>
        public float Fatigue => fatigueState.Level;
        /// <summary>0..1 snow on the goggle lens.</summary>
        public float GoggleBuildup => goggleState.Buildup;
        /// <summary>0..1 snow stuck to the clothes.</summary>
        public float SnowOnClothes => coatState.MaxAmount;

        /// <summary>A respawn or a long jump somewhere else: the snow on the goggles and the clothes is left behind.</summary>
        void ForgetWeatherOfTheLastPlace()
        {
            goggleState.Clear();
            coatState.Clear();
            lastCoatApplied = -1f;
            wasCrashedRealism = false;
        }

        void OnGearFetched()
        {
            if (realismFx) realismFx.PlayGearPickup();
        }

        static bool HeadwearBuilderGoggles(HeadwearStyle style)
        {
            HeadwearBuilder.Visible(style, false, out _, out bool goggles, out _, out _, out _);
            return goggles;
        }

        /// <summary>Snowfall as the goggle model sees it, 0..1: the sky rate at this altitude over the heaviest storm (1500/s),
        /// scaled so heavy snow at speed needs a wipe about every 40 to 60 s; zero when screen snow is switched off.</summary>
        public static float GoggleSnowfall(float skySnowPerSecond, float altitudeMultiplier, bool screenSnow)
            => screenSnow ? Mathf.Clamp01(skySnowPerSecond * altitudeMultiplier / 1500f) * 0.8f : 0f;

        void StepRealism(float dt, float speed, bool skiing, bool sliding, bool grounded, bool crashed)
        {
            if (!motor || !Application.isPlaying || dt <= 0f) return;
            if (!realismEnvLooked) { realismEnv = FindAnyObjectByType<EnvironmentController>(); realismEnvLooked = true; }
            if (!realismLook) realismLook = motor.GetComponent<RiderLook>();
            if (!realismFx)
            {
                realismFx = gameObject.GetComponent<RiderRealismEffects>();
                if (!realismFx) realismFx = gameObject.AddComponent<RiderRealismEffects>();
                realismFx.Initialize(this);
            }

            bool indoors = IndoorArea.At(motor.transform.position) != null;
            float edgeAbs = Mathf.Abs(motor.Edge);
            float sink = motor.SinkDepth;
            bool seated = motor.Seated || motor.Carried;

            // Fatigue builds on long carves, deep powder and climbing; resting on a chair lift recovers.
            fatigueState.Step(speed, edgeAbs, sink, motor.Pushing, motor.Herringbone, motor.Climbing,
                              motor.Carried, motor.Sitting, motor.AltitudeM, dt);

            if (crashed && !wasCrashedRealism)
            {
                float sev = motor.Fall != null ? motor.Fall.Severity : 0.5f;
                float powder = motor.Fall != null ? Mathf.Clamp01(motor.Fall.PowderDepth / 0.6f) : 0f;
                fatigueState.OnCrash(sev);
                goggleState.AddSplash(0.25f + 0.55f * sev + 0.2f * powder);
                coatState.OnFall(sev, powder);
            }
            if (crashed) brushing = 1.8f;
            else if (brushing > 0f) { brushing -= dt; coatState.Shake(dt); }
            wasCrashedRealism = crashed;

            // Goggles are drawn over a helmet or a beanie alike (HeadwearBuilder.Visible).
            bool hasGoggles = realismLook && HeadwearBuilderGoggles(realismLook.Style.Headwear);
            float snowfall = realismEnv
                ? GoggleSnowfall(realismEnv.Current.SnowPerSecond, AlpineAtmosphere.AltitudeSnowfallMultiplier(realismEnv.LocalAltitudeM), GameSettings.ScreenSnow)
                : 0f;
            bool canWipe = !crashed && grounded && !motor.Carried && !motor.Grinding && pose.Air < 0.2f && speed < 30f;     // a gloved swipe works riding along too, not only stood still
            goggleState.Step(speed, edgeAbs, crashed ? 0f : sink, snowfall, indoors, hasGoggles, canWipe, dt);
            bool wiping = goggleState.Wiping;
            if (wiping && !wasWipingRealism) coatState.OnWipeGoggles();
            wasWipingRealism = wiping;
            coatState.Step(speed, crashed ? 0f : sink, indoors, dt);

            // Pose cues (the poser ignores them where they do not apply).
            float fatigueCue = fatigueState.StanceUpright;
            pose.Fatigue = Blend(pose.Fatigue, fatigueCue, 1.5f);
            pose.GoggleWipe = wiping ? goggleState.WipeProgress : 0f;

            bool walkingGait = motor.Kind == MoveKind.Walk && !crashed && !seated;
            pose.SkiBoots = Blend(pose.SkiBoots, walkingGait && motor.StoredGear == MoveKind.Ski ? 1f : 0f, 8f);

            // Turn initiation: a tall, light moment as the edges flip through flat.
            float unweightTarget = skiing && grounded && !crashed && speed > 4f
                ? (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.08f, 0.38f, edgeAbs))) * Mathf.InverseLerp(4f, 12f, speed) * 0.8f
                : 0f;
            pose.Unweight = Blend(pose.Unweight, unweightTarget, 9f);
            float skidTarget = skiing && grounded && !crashed ? Mathf.Max(Mathf.InverseLerp(1.5f, 5f, motor.SlipSpeed), motor.EdgeSkid) : 0f;
            pose.Skid = Blend(pose.Skid, Mathf.Clamp01(skidTarget), 8f);

            // Clicking into the bindings after putting the skis on while standing.
            if (motor.Kind == MoveKind.Ski && lastKindRealism == MoveKind.Walk && speed < 1.5f && grounded)
            {
                clickClock = 0f;
                realismFx.PlayBindingClick();
            }
            lastKindRealism = motor.Kind;
            if (clickClock < 0.8f) clickClock += dt;
            pose.BindingClick = clickClock < 0.8f && motor.Kind == MoveKind.Ski ? clickClock / 0.8f : 0f;

            // Effects.
            float hours = realismEnv ? realismEnv.Hours : 12f;
            float night = realismEnv ? realismEnv.Current.Night : 0f;
            if (head && !crashed)
                realismFx.StepBreath(head, motor.Body.linearVelocity, motor.Wind, pose.Breath, motor.AirTempC,
                                     hours, night, fatigueState.Level, indoors || FollowCamera.InFirstPerson, dt);
            // A fall leaves what is on the lens there, and adds to it: it must not vanish on the way down and come back after.
            bool overlayHidden = GameMenu.IsOpen || MapView.IsOpen || Time.timeScale <= 0f || !GameSettings.ScreenSnow;
            realismFx.StepGoggleOverlay(goggleState, FollowCamera.InFirstPerson, overlayHidden, night);
            float coat = coatState.MaxAmount;
            if (Mathf.Abs(coat - lastCoatApplied) > 0.01f || (coat <= 0.001f && lastCoatApplied != 0f))
            {
                lastCoatApplied = coat <= 0.001f ? 0f : coat;
                realismFx.ApplySnowCoat(this, coatState);
            }
        }
    }
}
