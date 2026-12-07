using UnityEngine;

namespace Mountain
{
    public class SkiMode : ILocomotionMode
    {
        readonly SkiSettings s;
        float backTime, wobbleClock, jumpBuffer;
        float landingSettle, carveLoad, reboundWindow, supportLoad = 1f;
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
            if (motor.Grounded || !motor.WingOpen)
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

            float now = Time.fixedTime;
            bool gap = !wasOnSnow || (now - lastSnowTime) > dt * 2.5f || (pos - prevSnowPosition).sqrMagnitude > 16f;
            if (gap)
            {
                bool freshLanding = !wasOnSnow && motor.LastLandingImpact > 2.2f && (now - lastAirTime) <= dt * 2.5f;
                landingSettle = freshLanding ? Mathf.InverseLerp(2.2f, 9f, motor.LastLandingImpact) : 0f;
                motor.LastLandingImpact = 0f;
                supportLoad = 1f;
                carveLoad = 0f;
                reboundWindow = 0f;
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
            }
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
                               Vector3.Dot(alongGround, motor.ForwardOn(normal)), s.pushMaxSpeed, rise, Kind == MoveKind.Ski, dt);
            bool herringbone = motor.Stroker.HerringboneDrive;
            float climbPace = herringbone ? Uphill.HerringboneSpeed(Mathf.Clamp(rise, Uphill.HerringboneFrom, Uphill.HerringboneLimit)) : 0f;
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

            // What the snow is like here: corduroy, ice, untracked or heavy afternoon slush.
            float powder = MountainShape.Powder(pos.x, pos.z);
            float groomed = MountainShape.Grooming(pos.x, pos.z).y;
            float slope = Mathf.Acos(Mathf.Clamp01(normal.y)) * Mathf.Rad2Deg;
            var snow = SnowConditions.At(groomed, powder, slope, motor.SnowHardness);
            motor.Snow = snow;

            wobbleClock += dt;
            // Linked S-turn rebound: flex stored in a clean carve briskly unweights the edge switch.
            bool carving = Kind != MoveKind.Sled && !motor.Braking && !herringbone && !motor.WingOpen;
            float cleanCarve = carving
                ? Mathf.InverseLerp(0.32f, 0.75f, Mathf.Abs(motor.Edge))
                  * Mathf.InverseLerp(7f, 16f, speed)
                  * (1f - Mathf.InverseLerp(s.carveSlip, s.skidSlip, motor.SlipSpeed))
                : 0f;
            carveLoad = Mathf.MoveTowards(carveLoad, cleanCarve, (cleanCarve > carveLoad ? 2.6f : 3.4f) * dt);
            bool switchingEdge = carving && input.Steer * motor.Edge < -0.05f;
            if (switchingEdge && carveLoad > 0.2f) reboundWindow = Mathf.Max(reboundWindow, 0.18f * carveLoad);
            else reboundWindow = Mathf.Max(0f, reboundWindow - dt);

            // Crisper edge initiation at low/slalom speeds while staying weighted and smooth at high speed.
            float engageRate = s.edgeEngageRate * Mathf.Lerp(1.22f, 1f, Mathf.InverseLerp(4f, 16f, speed))
                               * Mathf.Lerp(1f, 0.78f, powder)
                               * Mathf.Lerp(1f, 0.72f, landingSettle)
                               * (reboundWindow > 0f ? 1.18f : 1f);
            float releaseRate = s.edgeReleaseRate * (switchingEdge ? 1f + 0.38f * carveLoad : 1f);
            motor.Edge = SkiPhysics.UpdateEdge(motor.Edge, input.Steer, engageRate, releaseRate, dt);
            float wobble = !motor.Braking && !herringbone && !motor.WingOpen
                ? SkiPhysics.SpeedWobble(speed, motor.Edge, wobbleClock, snow.Ice)
                  * (Kind == MoveKind.Ski ? 1f : 0.6f) * (1f - landingSettle)
                : 0f;
            motor.YawRate = motor.Edge * SkiPhysics.GroundTurnRate(s, speed, motor.Braking)
                            * (1f - s.tuckTurnPenalty * motor.Tuck)
                            // On ice the edges hold a wider arc at speed; in soft snow they wash out.
                            * Mathf.Lerp(1f, snow.Grip, Mathf.InverseLerp(4f, 15f, speed))
                            + wobble;
            motor.Heading += motor.YawRate * dt;

            // On a board whichever way we slide is the front: sliding backwards for a moment
            // turns the whole rider round to face the way of travel instead of riding switch.
            if (Kind == MoveKind.Snowboard && speed > 3f
                && Vector3.Dot(alongGround / speed, Quaternion.Euler(0f, motor.Heading, 0f) * Vector3.forward) < -0.6f)
            {
                backTime += dt;
                if (backTime > 0.3f)
                {
                    motor.Heading += 180f;
                    motor.Edge = -motor.Edge;
                    backTime = 0f;
                }
            }
            else backTime = 0f;

            var forward = motor.ForwardOn(normal);
            var right = Vector3.Cross(normal, forward);
            var local = new Vector2(Vector3.Dot(alongGround, right), Vector3.Dot(alongGround, forward));
            motor.SlipSpeed = Mathf.Abs(local.x);

            // Flat skis can drift a little sideways; set on edge, they bite (skis lock slightly harder onto groomed snow).
            float loadScale = Kind != MoveKind.Sled
                ? Mathf.Lerp(0.86f, 1.14f, Mathf.InverseLerp(0.65f, 1.35f, supportLoad))
                : 1f;
            float hardpackLock = Kind == MoveKind.Ski && !motor.Braking ? Mathf.Lerp(1f, 1.08f, groomed * Mathf.Abs(motor.Edge)) : 1f;
            float bite = (motor.Braking ? s.brakeGrip : s.edgeGrip * SkiPhysics.EdgeBite(motor.Edge) * hardpackLock * loadScale) * snow.Grip;
            local = SkiPhysics.ApplyEdgeGrip(local, bite,
                                             motor.Braking ? 0f : SkiPhysics.SlipRetention(s, local.x, motor.Edge, speed), dt);

            // A wide snowboard planes earlier and floats more cleanly in deep powder than narrow skis.
            float floatSpeed = Kind == MoveKind.Snowboard ? speed * 1.18f : speed;
            float powderFloat = SkiPhysics.PowderFloat(floatSpeed, powder);
            float normalAccel = Mathf.Abs(Vector3.Dot(Physics.gravity, normal)) * loadScale * (1f - 0.14f * powderFloat);
            float extraDecel = SkiPhysics.BrakeDeceleration(s, motor.BrakeAmount, speed)
                               + (motor.Braking ? 0f : SkiPhysics.SkidDeceleration(s, motor.SlipSpeed, motor.Edge, speed));
            local.y = SkiPhysics.ApplyResistance(local.y,
                                                 s.snowFriction * motor.SnowFrictionScale * snow.Friction * SkiPhysics.PowderDragScale(floatSpeed, powder),
                                                 normalAccel,
                                                 Mathf.Lerp(s.dragUpright, s.dragTuck, motor.Tuck),
                                                 extraDecel, dt);

            local.y = SnowConditions.Plough(local.y, snow.Plough * SkiPhysics.PowderPloughScale(floatSpeed, powder), dt);

            // The drag above is still air: into a headwind it is more, with the wind behind less.
            float airDrag = Mathf.Lerp(s.dragUpright, s.dragTuck, motor.Tuck);
            float relative = local.y - Vector3.Dot(motor.Wind, forward);
            local.y -= airDrag * (relative * Mathf.Abs(relative) - local.y * Mathf.Abs(local.y)) * dt;

            // The shove comes while the stroke is seen to drive, not all the time it lasts.
            if (!motor.Stroker.Herringbone) local.y += s.pushAccel * power * motor.Stroker.Thrust * dt;
            if (wingRun) local.y += 1.6f * dt;

            if (herringbone)
            {
                // Tips apart, inside edges dug in, one small step at a time: the edges hold
                // against the slope, so nothing slides back between steps.
                local.y = Mathf.MoveTowards(local.y, climbPace, 4f * dt);
                local.x = Mathf.MoveTowards(local.x, 0f, 12f * dt);
                body.AddForce(-Vector3.ProjectOnPlane(Physics.gravity, normal), ForceMode.Acceleration);
            }

            var finalVelocity = right * local.x + forward * local.y + Vector3.Project(velocity, normal);
            body.linearVelocity = finalVelocity;
            prevSnowVelocity = finalVelocity;
            prevSnowPosition = pos;

            // A strong wind pushes the rider around a little from the side (along the skis the drag has it).
            body.AddForce(right * (Vector3.Dot(motor.Wind, right) * 0.035f), ForceMode.Acceleration);

            if (herringbone || motor.WingOpen) jumpBuffer = 0f;
            if (input.JumpPressed || jumpBuffer > 0f)
            {
                jumpBuffer = 0f;
                // With the wing open on a downhill pitch and enough speed, a hop lifts off into glide.
                if (motor.WingOpen && speed > RiderMotor.TakeOffSpeed && forward.y < -0.12f) motor.Jump(Mathf.Max(s.jumpSpeed, 3.8f));
                else if (s.jumpSpeed > 0f)
                    motor.Jump(SkiPhysics.JumpPopSpeed(s, Mathf.Max(velocity.y, alongGround.y), motor.LegCompression, motor.Tuck));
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

            if (motor.Wingsuit)
            {
                jumpBuffer = 0f;
                // The suit: A and D bank it into a turn, W dives (faster, steeper), S flares
                // (slower, flatter, for a moment even climbing on the speed it had).
                motor.Herringbone = false;
                motor.FlipRate = 0f;
                motor.Tuck = 0f;
                motor.Grabbing = false;
                motor.Edge = Mathf.MoveTowards(motor.Edge, input.Steer, 7f * dt);
                motor.Throttle = Mathf.MoveTowards(motor.Throttle, input.Throttle, 3.5f * dt);
                float bank = Mathf.MoveTowards(motor.FlightBank, motor.Edge * WingsuitPhysics.MostBank, 150f * dt);
                motor.FlightBank = bank;
                var before = motor.Body.linearVelocity;
                var wind = motor.Wind;
                var after = WingsuitPhysics.Step(before, wind, motor.Throttle, bank, dt);
                after = WingsuitPhysics.Brake(after, Mathf.Max(0f, -motor.Throttle), dt, wind);
                after = WingsuitPhysics.Turn(after, bank, dt, wind);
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
            motor.Tuck = Mathf.MoveTowards(motor.Tuck, !flipping && input.Throttle > 0f ? 1f : 0f, s.tuckRate * dt);

            // A spin takes a moment to get going and to stop: the body has angular momentum.
            motor.YawRate = Mathf.MoveTowards(motor.YawRate, input.Steer * SkiPhysics.AirTurnRate(s, motor.Jumped), SkiPhysics.AirSpinEase * dt);
            float spin = motor.YawRate * dt;
            motor.Heading += spin;
            motor.Tricks.AddSpin(spin);

            if (flipping) motor.Tricks.AddFlip(input.Throttle * s.flipRate * dt);
            else motor.Tricks.SettleFlip(90f * dt);

            motor.Grabbing = input.Grab;
            if (input.Grab) motor.Tricks.AddGrab(dt);

            var air = motor.Body.linearVelocity - motor.Wind;
            float drag = Mathf.Lerp(s.dragUpright, s.dragTuck, motor.Tuck) * 0.5f;
            motor.Body.AddForce(-air * (air.magnitude * drag), ForceMode.Acceleration);
        }
    }
}
