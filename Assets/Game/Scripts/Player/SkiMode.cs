using UnityEngine;

namespace Mountain
{
    public class SkiMode : ILocomotionMode
    {
        readonly SkiSettings s;
        float wobbleClock, jumpBuffer;
        float landingSettle, carveLoad, reboundWindow, supportLoad = 1f;
        float powderTurnLoad, surfYawRate;
        float flatLightShock, shockRumbleCooldown, bumpSign = 1f;
        Vector3 prevGroundNormal = Vector3.up;
        PowderSink sink;
        float lastSnowTime = -10f, lastAirTime = -10f;
        Vector3 prevSnowVelocity, prevSnowPosition;
        bool wasOnSnow;

        public MoveKind Kind { get; }
        public string DisplayName { get; }

        /// <summary>Skis and snowboard share the snow physics; only their tuning differs.</summary>
        public SkiMode(SkiSettings settings, MoveKind kind, string name)
        {
            s = settings;
            Kind = kind;
            DisplayName = name;
        }

        public void Tick(RiderMotor motor, RiderInput input, float dt)
        {
            if (motor.Grounded || (!motor.WingOpen && !motor.Wingsuit))
            {
                // Back on the snow the swing under the wing settles at once.
                float settle = 1f - Mathf.Exp(-8f * dt);
                motor.FlightBank = Mathf.Lerp(motor.FlightBank, 0f, settle);
                motor.FlightPitch = Mathf.Lerp(motor.FlightPitch, 0f, settle);
                motor.FlightBankRate = motor.FlightPitchRate = 0f;
            }
            if (motor.Grounded) TickSnow(motor, input, dt);
            else
            {
                // Leaving the snow cuts a push short; its look then fades rather than snaps.
                motor.Stroker.Step(false, false, false, false, 0f, s.pushMaxSpeed, 0f, false, dt);
                TickAir(motor, input, dt);
            }
        }

        void TickSnow(RiderMotor motor, RiderInput input, float dt)
        {
            var body = motor.Body;
            var normal = motor.GroundNormal;
            var velocity = body.linearVelocity;
            var alongGround = Vector3.ProjectOnPlane(velocity, normal);
            float speed = alongGround.magnitude;
            var pos = motor.transform.position;

            // Atmospheric state (altitude air density, local temperature, flat light, clothing drag).
            motor.SampleAtmosphere(out float altitudeM, out float airTempC, out float flatLight, out float clothingDrag);
            float airDensity = SkiPhysics.AirDensity(altitudeM);
            motor.AltitudeM = altitudeM;
            motor.AirTempC = airTempC;
            motor.FlatLight = flatLight;
            motor.AirDensity = airDensity;

            // What the snow is like here: cold dry corduroy, slick ice, wind crust, powder, or sticky wet slush.
            float powder = MountainShape.Powder(pos.x, pos.z);
            float groomed = MountainShape.Grooming(pos.x, pos.z).y;
            float slope = Mathf.Acos(Mathf.Clamp01(normal.y)) * Mathf.Rad2Deg;
            float windExp = MountainShape.WindExposure(pos.x, pos.z);
            float southExp = MountainShape.SouthFaceExposure(normal);
            var snowRealism = SnowRealismController.Instance;
            float mogul = MountainShape.MogulIntensity(pos.x, pos.z, slope, snowRealism ? snowRealism.AfternoonMogulBuild : 0f);
            float treeWell = snowRealism ? snowRealism.RiderTreeWell : 0f;
            var snow = SnowConditions.At(groomed, powder, slope, motor.SnowHardness, windExp, southExp, mogul, airTempC, treeWell);
            motor.Snow = snow;

            float now = Time.fixedTime;
            bool gap = !wasOnSnow || (now - lastSnowTime) > dt * 2.5f || (pos - prevSnowPosition).sqrMagnitude > 16f;
            if (gap)
            {
                bool freshLanding = !wasOnSnow && motor.LastLandingImpact > 2.2f && (now - lastAirTime) <= dt * 2.5f;
                float impact = freshLanding ? motor.LastLandingImpact : 0f;
                landingSettle = freshLanding ? Mathf.InverseLerp(2.2f, 9f, impact) : 0f;
                motor.LastLandingImpact = 0f;
                supportLoad = 1f;
                carveLoad = 0f;
                reboundWindow = 0f;
                powderTurnLoad = 0f;
                flatLightShock = 0f;
                prevGroundNormal = normal;
                if (freshLanding) sink.Hit(impact, powder);
                else { sink.Reset(); surfYawRate = 0f; }
                prevSnowVelocity = velocity;
                prevSnowPosition = pos;
            }
            else if (dt > 1e-4f)
            {
                // Smoothed terrain curvature load: firmer bite in troughs/halfpipe walls, lighter over crests.
                float staticNormal = Mathf.Max(2f, Mathf.Abs(Vector3.Dot(Physics.gravity, normal)));
                float feltNormal = Vector3.Dot((velocity - prevSnowVelocity) / dt - Physics.gravity, normal);
                float rawLoad = Mathf.Clamp(feltNormal / staticNormal, 0.55f, 1.55f);
                supportLoad = Mathf.Lerp(supportLoad, rawLoad, 1f - Mathf.Exp(-10f * dt));

                // Flat light hides terrain contrast so sudden rollers/compressions catch the rider stiff-legged.
                float normalRate = Vector3.Angle(prevGroundNormal, normal) / dt;
                bool contrastLens = GameSettings.Lens != GameSettings.GoggleLens.Clear;
                float effFlat = SkiPhysics.EffectiveFlatLight(flatLight, contrastLens);
                float shock = SkiPhysics.FlatLightBumpShock(effFlat, normalRate, rawLoad - 1f, speed, out _, out _, out _);
                if (shock > flatLightShock)
                {
                    flatLightShock = shock;
                    bumpSign = -bumpSign;
                    if (shock > 0.35f && shockRumbleCooldown <= 0f)
                    {
                        Rumble.Shake(shock * 0.22f, 0.1f, 0.08f);
                        shockRumbleCooldown = 0.28f;
                    }
                }
                else
                {
                    flatLightShock = Mathf.MoveTowards(flatLightShock, 0f, dt * 3.8f);
                }
                prevGroundNormal = normal;
            }
            if (shockRumbleCooldown > 0f) shockRumbleCooldown = Mathf.Max(0f, shockRumbleCooldown - dt);
            motor.BumpShock = flatLightShock;
            wasOnSnow = true;
            lastSnowTime = now;
            if (landingSettle > 0f) landingSettle = Mathf.MoveTowards(landingSettle, 0f, dt / 0.24f);

            motor.Braking = input.Throttle < 0f;
            // What W can do depends on the slope the skis point up.
            float rise = Uphill.Angle(motor.ForwardOn(normal));
            float power = Uphill.SkatePower(rise);
            // Every push is a whole stroke: once begun it runs to its end, and near the
            // fastest a push can take you they come further apart rather than getting shorter.
            // Under the wing W is speed for the take-off run, not skating or a V-step climb.
            motor.Stroker.Step(input.Throttle > 0f && !motor.WingOpen, true, motor.Braking, false,
                               Vector3.Dot(alongGround, motor.ForwardOn(normal)), s.pushMaxSpeed, rise, Kind == MoveKind.Ski, dt, motor.PolesStowed);
            bool herringbone = motor.Stroker.HerringboneDrive;
            float climbPace = herringbone && motor.PolesStowed ? Uphill.SideStepSpeed(rise, PushStroker.HerringboneCyclesPerSecond)
                            : herringbone ? Uphill.HerringboneSpeed(Mathf.Clamp(rise, Uphill.HerringboneFrom, Uphill.HerringboneLimit)) : 0f;
            motor.Herringbone = motor.Stroker.Herringbone;
            motor.FlipRate = 0f;
            motor.Pushing = motor.Stroker.Active;
            // The skis take a moment to come round and bite, and to release again. Which way
            // they swing follows the steering, or else the turn already being made.
            if (motor.BrakeAmount < 0.15f)
            {
                if (Mathf.Abs(input.Steer) > 0.1f) motor.BrakeSide = Mathf.Sign(input.Steer);
                else if (Mathf.Abs(motor.Edge) > 0.15f) motor.BrakeSide = Mathf.Sign(motor.Edge);
            }
            motor.BrakeAmount = Mathf.MoveTowards(motor.BrakeAmount, motor.Braking ? 1f : 0f,
                                                  (motor.Braking ? 2.8f : 4.5f) * dt);
            // Under the wing W crouches into the run-up, skis parallel, and the canopy pulls a little.
            bool wingRun = motor.WingOpen && input.Throttle > 0f;
            bool wantsTuck = motor.Stroker.Tucking || wingRun;
            motor.Tuck = Mathf.MoveTowards(motor.Tuck, wantsTuck ? 1f : 0f, s.tuckRate * dt);

            // Deep powder sink depth: planes up at speed, sinks deep when slow, bounces through turns.
            float turnPressure = SkiPhysics.PowderTurnPressure(speed, motor.YawRate, motor.Edge);
            bool loadedPowderTurn = powder > 0.2f && speed > 4.5f && !motor.Braking && turnPressure > 0.32f;
            if (loadedPowderTurn)
                powderTurnLoad = Mathf.MoveTowards(powderTurnLoad, turnPressure * powder, 2.2f * dt);
            else
            {
                if (powderTurnLoad > 0.25f && (Mathf.Abs(input.Steer) < 0.2f || input.Steer * motor.Edge < -0.05f))
                {
                    sink.Rebound(powderTurnLoad);
                    powderTurnLoad = 0f;
                }
                else powderTurnLoad = Mathf.MoveTowards(powderTurnLoad, 0f, 1.8f * dt);
            }
            float targetSink = SkiPhysics.PowderTargetSink(snow.Depth, speed, s.skiWidth, turnPressure, motor.BrakeAmount, s.powderFloat);
            sink.Step(targetSink, Mathf.Max(PowderSink.MaxSink, snow.Depth * 1.2f), true, dt);
            motor.SinkDepth = sink.Depth;
            motor.SinkVelocity = sink.Velocity;
            float surf = Mathf.Clamp01(powder * Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(sink.Depth / 0.40f)));

            wobbleClock += dt;
            // Linked S-turn rebound: flex stored in a clean carve briskly unweights the edge switch.
            bool carving = Kind != MoveKind.Sled && !motor.Braking && !herringbone && !motor.WingOpen;
            float cleanCarve = carving
                ? Mathf.InverseLerp(0.32f, 0.75f, Mathf.Abs(motor.Edge))
                  * Mathf.InverseLerp(7f, 16f, speed)
                  * (1f - Mathf.InverseLerp(s.carveSlip, s.skidSlip, motor.SlipSpeed))
                  * (1f - 0.65f * surf)
                : 0f;
            carveLoad = Mathf.MoveTowards(carveLoad, cleanCarve, (cleanCarve > carveLoad ? 2.6f : 3.4f) * dt);
            bool switchingEdge = carving && input.Steer * motor.Edge < -0.05f;
            if (switchingEdge && carveLoad > 0.2f) reboundWindow = Mathf.Max(reboundWindow, 0.18f * carveLoad);
            else reboundWindow = Mathf.Max(0f, reboundWindow - dt);

            // Crisper edge initiation on hardpack; slower, weighted surf roll in deep powder.
            float engageRate = s.edgeEngageRate * Mathf.Lerp(1.22f, 1f, Mathf.InverseLerp(4f, 16f, speed))
                               * Mathf.Lerp(1f, 0.56f, surf)
                               * Mathf.Lerp(1f, 0.72f, landingSettle)
                               * (reboundWindow > 0f ? 1.18f : 1f);
            float releaseRate = s.edgeReleaseRate
                                * Mathf.Lerp(1f, 0.62f, surf)
                                * (switchingEdge ? 1f + 0.38f * carveLoad : 1f);
            motor.Edge = SkiPhysics.UpdateEdge(motor.Edge, input.Steer, engageRate, releaseRate, dt);

            // Wider skis and snowboards plane earlier and float higher in deep powder.
            float effectiveWidth = s.skiWidth * Mathf.Clamp(s.powderFloat, 0.5f, 2f);
            float powderFloat = SkiPhysics.PowderFloat(speed, powder, effectiveWidth);
            float loadScale = Kind != MoveKind.Sled
                ? Mathf.Lerp(0.86f, 1.14f, Mathf.InverseLerp(0.65f, 1.35f, supportLoad))
                : 1f;
            float normalAccel = Mathf.Abs(Vector3.Dot(Physics.gravity, normal)) * loadScale * (1f - 0.14f * powderFloat);
            float hardpackLock = Kind == MoveKind.Ski && !motor.Braking ? Mathf.Lerp(1f, 1.08f, groomed * Mathf.Abs(motor.Edge)) : 1f;
            float powderBite = Mathf.Lerp(1f, 0.76f, surf);

            // Sidecut radius vs edge angle sets carve radius; over-edging past snow grip (especially on ice) washes out into a skid.
            var carve = SkiPhysics.EvaluateCarve(s, speed, Mathf.Abs(motor.Edge), normalAccel, snow,
                                                 loadScale, hardpackLock, powderBite, motor.Braking, Kind == MoveKind.Sled);
            motor.CarveRadius = carve.CarveRadius;
            motor.EdgeSkid = carve.SkidFactor;

            float bumpGripScale = 1f - flatLightShock * 0.28f;
            float bumpScrub = flatLightShock * (0.35f + 0.04f * Mathf.Min(speed, 24f));
            float bumpYaw = !motor.Braking && !herringbone && !motor.WingOpen ? flatLightShock * 7.5f * bumpSign : 0f;

            float wobble = !motor.Braking && !herringbone && !motor.WingOpen
                ? SkiPhysics.SpeedWobble(speed, motor.Edge, wobbleClock, snow.Ice)
                  * (Kind == MoveKind.Ski ? 1f : 0.6f) * (1f - landingSettle) * (1f - powder)
                : 0f;
            float edgeSign = motor.Edge == 0f ? 0f : Mathf.Sign(motor.Edge);
            float wantedYaw = edgeSign * carve.YawRateDeg
                              * (1f - s.tuckTurnPenalty * motor.Tuck)
                              * Mathf.Lerp(1f, 0.82f, surf)
                              + wobble + bumpYaw;
            surfYawRate = surf > 0.01f
                ? Mathf.Lerp(surfYawRate, wantedYaw, 1f - Mathf.Exp(-Mathf.Lerp(28f, 6.5f, surf) * dt))
                : wantedYaw;
            motor.YawRate = surfYawRate;
            motor.Heading += motor.YawRate * dt;

            // On a board, sliding backwards is riding switch: the stance (which foot is in
            // front on the board) never changes. RiderAnimator sets PoseInput.Switch from the
            // travel direction, and the pose opens the shoulders toward the end that leads.
            // (It used to spin Heading 180 deg after 0.3 s, which swapped regular/goofy.)

            var forward = motor.ForwardOn(normal);
            var right = Vector3.Cross(normal, forward);
            var local = new Vector2(Vector3.Dot(alongGround, right), Vector3.Dot(alongGround, forward));
            motor.SlipSpeed = Mathf.Abs(local.x);

            // Flat skis can drift a little sideways; engaged edges hold up to k_snow*N, washing out to mu_skid*N if over-edged.
            float bite = carve.LateralGrip * bumpGripScale;
            float baseRetention = motor.Braking ? 0f : SkiPhysics.SlipRetention(s, local.x, motor.Edge, speed);
            float retention = Mathf.Lerp(baseRetention, s.skidRetention, carve.SkidFactor * 0.85f);
            local = SkiPhysics.ApplyEdgeGrip(local, bite, retention, dt);

            // Calibrated snow friction mu(v, T): cold dry snow glides fast, wet slush creates capillary suction.
            float gearMuScale = s.snowFriction / 0.056f;
            float muSpeed = SnowConditions.KineticFriction(snow.FrictionMu * gearMuScale, speed);
            float kindOfSki = s.Resistance(powder);
            float totalMu = muSpeed * motor.SnowFrictionScale * SkiPhysics.PowderDragScale(speed, powder, effectiveWidth) * kindOfSki;
            float wetSuction = SkiPhysics.WetSnowSuctionDecel(speed, snow.Slush, Mathf.Abs(motor.Edge));
            float extraDecel = SkiPhysics.BrakeDeceleration(s, motor.BrakeAmount, speed)
                               + (motor.Braking ? 0f : SkiPhysics.SkidDeceleration(s, motor.SlipSpeed, motor.Edge, speed) * (1f - 0.45f * surf))
                               + SkiPhysics.PowderSinkDecel(speed, sink.Depth, powder)
                               + wetSuction + bumpScrub;
            local.y = SkiPhysics.ApplyResistance(local.y, totalMu, normalAccel, 0f, extraDecel, dt);
            local.y = SnowConditions.Plough(local.y, snow.Plough * SkiPhysics.PowderPloughScale(speed, powder, effectiveWidth), dt);

            // Aerodynamic drag from stance CdA (tuck/mid/upright + baggy clothing), altitude air density, and 2D relative wind.
            float athleticCrouch = Mathf.Clamp01(Mathf.Max(Mathf.Abs(motor.Edge) * 0.85f,
                                                           Mathf.InverseLerp(0.01f, 0.10f, motor.LegCompression))
                                                 + Mathf.InverseLerp(8f, 22f, speed) * 0.45f);
            float cda = SkiPhysics.StanceCdA(s, motor.Tuck, athleticCrouch, motor.BrakeAmount,
                                             airborne: false, grabbing: false, clothingDrag);
            motor.CurrentCdA = cda;
            float effectiveDrag = SkiPhysics.EffectiveDragCoeff(s, cda, airDensity) * kindOfSki;
            float physicalDrag = SkiPhysics.PhysicalDragCoeff(cda, airDensity, s.riderMass);
            var localWind = new Vector2(Vector3.Dot(motor.Wind, right), Vector3.Dot(motor.Wind, forward));
            local = SkiPhysics.ApplyAeroDrag(local, localWind, effectiveDrag, physicalDrag, dt);

            // The shove comes while the stroke is seen to drive; deep snow reduces poling purchase.
            float pushScale = SkiPhysics.PowderPushScale(sink.Depth, powder);
            if (!motor.Stroker.Herringbone) local.y += s.pushAccel * pushScale * power * motor.Stroker.Thrust * dt;
            // Deep flat powder: the bog (sink drag, doubled friction, plough) outweighed a whole
            // poling stroke, so W did nothing at all. Real skiers still shuffle and pole on at a
            // slow walk, breaking trail, so W always makes at least that much headway.
            float deepSnow = Mathf.Clamp01(powder) * Mathf.Clamp01(sink.Depth / 0.25f);
            if (deepSnow > 0.05f && motor.Stroker.Active && !motor.Stroker.Herringbone && power > 0.05f)
            {
                float shuffle = SkiPhysics.PowderShuffleSpeed(sink.Depth) * Mathf.Clamp01(power);
                if (local.y < shuffle) local.y = Mathf.MoveTowards(local.y, shuffle, 1.8f * deepSnow * dt);
            }
            if (wingRun) local.y += 1.6f * dt;

            if (herringbone)
            {
                // Tips apart, inside edges dug in, one small step at a time: the edges hold
                // against the slope, so nothing slides back between steps.
                local.y = Mathf.MoveTowards(local.y, climbPace * Mathf.Lerp(1f, 0.65f, surf), 4f * dt);
                local.x = Mathf.MoveTowards(local.x, 0f, 12f * dt);
                body.AddForce(-Vector3.ProjectOnPlane(Physics.gravity, normal), ForceMode.Acceleration);
            }

            var finalVelocity = right * local.x + forward * local.y + Vector3.Project(velocity, normal);
            body.linearVelocity = finalVelocity;
            prevSnowVelocity = finalVelocity;
            prevSnowPosition = pos;

            if (herringbone || motor.WingOpen) jumpBuffer = 0f;
            if (input.JumpPressed || jumpBuffer > 0f)
            {
                jumpBuffer = 0f;
                // With the wing open on a downhill pitch and enough speed, a hop lifts off into glide.
                if (motor.WingOpen && speed > RiderMotor.TakeOffSpeed && forward.y < -0.12f) motor.Jump(Mathf.Max(s.jumpSpeed, 3.8f));
                else if (s.jumpSpeed > 0f)
                    motor.Jump(SkiPhysics.JumpPopSpeed(s, Mathf.Max(velocity.y, alongGround.y), motor.LegCompression, motor.Tuck) * Mathf.Lerp(1f, 0.84f, surf));
            }
        }

        /// <summary>In the air: spin with steer, flip with Shift + W/S, grab with Q.</summary>
        void TickAir(RiderMotor motor, RiderInput input, float dt)
        {
            wasOnSnow = false;
            lastAirTime = Time.fixedTime;
            supportLoad = 1f;
            carveLoad = 0f;
            reboundWindow = 0f;
            landingSettle = 0f;
            powderTurnLoad = 0f;
            sink.Step(0f, PowderSink.MaxSink, false, dt);
            motor.SinkDepth = sink.Depth;
            motor.SinkVelocity = sink.Velocity;

            if (motor.Wingsuit)
            {
                jumpBuffer = 0f;
                // The suit: A and D bank it into a turn, W dives (faster, steeper), S flares
                // (slower, flatter, for a moment even climbing on the speed it had).
                motor.Herringbone = false;
                motor.FlipRate = 0f;
                motor.Tuck = 0f;
                motor.Grabbing = false;
                motor.Edge = Mathf.MoveTowards(motor.Edge, input.Steer, 5.5f * dt);
                motor.Throttle = Mathf.MoveTowards(motor.Throttle, input.Throttle, 8f * dt);
                float bank = motor.FlightBank, bankRate = motor.FlightBankRate;
                WingsuitPhysics.Roll(ref bank, ref bankRate, motor.Edge * WingsuitPhysics.MostBank, dt);
                motor.FlightBank = bank; motor.FlightBankRate = bankRate;
                var before = motor.Body.linearVelocity;
                var wind = motor.Wind;
                var after = WingsuitPhysics.Step(before, wind, motor.Throttle, bank, dt);
                float pull = Mathf.Max(0f, -motor.Throttle);
                after = WingsuitPhysics.Nose(after, motor.Throttle, dt, wind);
                // Near the snow a pull spreads the whole suit to land on; high up it is a zoom that keeps its speed.
                var here = motor.transform.position;
                float above = here.y - SnowSurface.HeightAt(here.x, here.z);
                after = WingsuitPhysics.Brake(after, pull * Mathf.Lerp(1f, 0.12f, Mathf.InverseLerp(25f, 70f, above)), dt, wind);
                after = WingsuitPhysics.Turn(after, bank, dt, wind, pull);
                // Rocket wing: Shift lights the motor on the back while it has fuel.
                motor.Rocketing = input.Sprint && motor.RocketFuel > 0f;
                if (motor.Rocketing)
                {
                    after += WingsuitPhysics.Rocket(after, dt, wind);
                    motor.RocketFuel = Mathf.Max(0f, motor.RocketFuel - dt);
                }
                motor.Body.linearVelocity = after;
                // The suit flies itself (gravity is in the step above): cancel the engine's own.
                motor.Body.AddForce(-Physics.gravity, ForceMode.Acceleration);
                var airAfter = after - wind;
                var flat = new Vector2(airAfter.x, airAfter.z);
                if (flat.sqrMagnitude <= 1f) flat = new Vector2(after.x, after.z);
                if (flat.sqrMagnitude > 1f)
                {
                    float heading = Mathf.Atan2(flat.x, flat.y) * Mathf.Rad2Deg;
                    motor.YawRate = Mathf.DeltaAngle(motor.Heading, heading) / Mathf.Max(dt, 1e-4f);
                    motor.Heading = heading;
                }
                motor.Tricks.Right(300f * dt);
                return;
            }

            if (motor.WingOpen)
            {
                jumpBuffer = 0f;
                motor.Herringbone = false;
                motor.FlipRate = 0f;
                // Flying: lean into turns with A and D; W lets the wing dive, S flares it.
                // The weight shift and toggle bank the wing, and the bank is what turns it.
                motor.Edge = Mathf.MoveTowards(motor.Edge, input.Steer, 5f * dt);
                motor.Throttle = Mathf.MoveTowards(motor.Throttle, input.Throttle, 4.5f * dt);
                var before = motor.Body.linearVelocity;
                var wind = motor.Wind;
                var airBefore = before - wind;
                float airSpeed = new Vector2(airBefore.x, airBefore.z).magnitude;
                float bank = motor.FlightBank, bankRate = motor.FlightBankRate;
                float pitch = motor.FlightPitch, pitchRate = motor.FlightPitchRate;
                motor.YawRate = GlidePhysics.TurnRateFor(bank, airSpeed);
                motor.Heading += motor.YawRate * dt;
                motor.Tuck = 0f;
                motor.Tricks.Right(220f * dt);      // the wing pulls the rider upright under it
                var heading = Quaternion.Euler(0f, motor.Heading, 0f) * Vector3.forward;
                var after = GlidePhysics.Step(before, wind, heading, motor.Throttle, dt, bank);
                var airAfter = after - wind;
                float alongAcceleration = (new Vector2(airAfter.x, airAfter.z).magnitude - airSpeed) / Mathf.Max(dt, 1e-4f);
                GlidePhysics.Swing(ref bank, ref bankRate, motor.Edge * GlidePhysics.MostBank, ref pitch, ref pitchRate, alongAcceleration, dt);
                motor.FlightBank = bank; motor.FlightBankRate = bankRate;
                motor.FlightPitch = pitch; motor.FlightPitchRate = pitchRate;
                motor.Body.linearVelocity = after;
                motor.Body.AddForce(-Physics.gravity, ForceMode.Acceleration);     // the wing carries the weight
                return;
            }

            motor.Edge = Mathf.MoveTowards(motor.Edge, 0f, s.edgeReleaseRate * dt);
            // Only just off a crest or lip: the jump still goes, keeping full pop on a rising lip.
            if (input.JumpPressed && s.jumpSpeed > 0f)
            {
                if (motor.JustLeftSnow)
                {
                    jumpBuffer = 0f;
                    float vy = motor.Body.linearVelocity.y;
                    float pop = SkiPhysics.JumpPopSpeed(s, Mathf.Max(0f, vy), motor.LegCompression, motor.Tuck);
                    motor.Jump(pop * (vy > 0.4f ? 0.96f : 0.85f));
                }
                else if (motor.Body.linearVelocity.y < -0.5f || (!motor.Jumped && motor.Body.linearVelocity.y < 0f))
                {
                    jumpBuffer = 0.11f;
                }
            }
            else if (jumpBuffer > 0f)
            {
                jumpBuffer = Mathf.Max(0f, jumpBuffer - dt);
            }

            motor.Herringbone = false;
            bool flipping = input.Sprint && input.Throttle != 0f && motor.LaunchSpeed >= RiderMotor.TrickRunUp;
            motor.FlipRate = flipping ? input.Throttle * s.flipRate : 0f;
            motor.Tuck = Mathf.MoveTowards(motor.Tuck, !flipping && input.GrabStyle < GrabKind.Eagle && input.Throttle > 0f ? 1f : 0f, s.tuckRate * dt);

            // A spin takes a moment to get going and to stop: the body has angular momentum.
            motor.YawRate = Mathf.MoveTowards(motor.YawRate, input.Steer * SkiPhysics.AirTurnRate(s, motor.Jumped), SkiPhysics.AirSpinEase * dt);
            float spin = motor.YawRate * dt;
            motor.Heading += spin;
            motor.Tricks.AddSpin(spin);

            if (flipping) motor.Tricks.AddFlip(input.Throttle * s.flipRate * dt);
            else motor.Tricks.SettleFlip(90f * dt);

            motor.Grabbing = input.Grab;
            if (input.Grab) motor.Tricks.AddGrab(dt);

            motor.SampleAtmosphere(out float airAlt, out float airTemp, out float airFlat, out float airCloth);
            float airRho = SkiPhysics.AirDensity(airAlt);
            float airCda = SkiPhysics.StanceCdA(s, motor.Tuck, 0f, 0f, airborne: true, grabbing: motor.Grabbing, airCloth);
            motor.AltitudeM = airAlt;
            motor.AirTempC = airTemp;
            motor.FlatLight = airFlat;
            motor.AirDensity = airRho;
            motor.CurrentCdA = airCda;
            motor.EdgeSkid = 0f;
            motor.BumpShock = 0f;

            var air = motor.Body.linearVelocity - motor.Wind;
            float drag = SkiPhysics.PhysicalDragCoeff(airCda, airRho, s.riderMass);
            motor.Body.AddForce(-air * (air.magnitude * drag), ForceMode.Acceleration);
        }
    }
}
