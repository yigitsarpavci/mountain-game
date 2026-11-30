using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Heli-skiing, start to finish: the rotor winds up, the helicopter lifts off straight,
    /// leans into its flight, flares and settles into a hover over a far shoulder, you step
    /// out with your skis on, and it peels away home.
    /// </summary>
    [DefaultExecutionOrder(-6)]
    public class HeliSki : MonoBehaviour
    {
        const float Cruise = 26f, Hover = 2.2f, SpoolTime = 3.2f, StepTime = 1.5f;

        public RiderMotor rider;
        public FollowCamera view;
        public Transform craft, mainRotor, tailRotor;
        public Renderer rotorBlur;
        public Light beacon;
        public Material snowMaterial;

        enum State { Parked, Spooling, Out, SteppingOut, Home }

        State state;
        LiftPath path;
        float travelled, speed, power = 0.1f, spin, timer, shownSpeed, yaw, roll, pitch;
        Vector3 stepFrom, stepTo, parkedAt;
        Quaternion parkedFacing;
        AudioSource sound;
        ParticleSystem wash;
        float washDue;

        public bool Flying => state is State.Spooling or State.Out or State.SteppingOut;
        public float RotorPower => power;
        public string Prompt => state switch
        {
            State.Spooling => "Pervane hızlanıyor...  •  Z veya F: hemen var",
            State.Out => "Shift: hızlandır  •  fare: etrafa bak  •  Z veya F: hemen var",
            _ => ""
        };

        /// <summary>Up from the pad, over high, and down to the landing spot.</summary>
        /// <param name="bulge">How far to one side of the straight line it swings out, m (positive = right).</param>
        /// <param name="height">How far above the higher end it cruises, m.</param>
        public static LiftPath Route(Vector3 pad, Vector3 drop, float bulge = 0f, float height = 70f)
        {
            const int steps = 140;
            var points = new Vector3[steps + 1];
            float cruise = Mathf.Max(pad.y, drop.y) + height;
            var aside = Vector3.Cross(Vector3.up, new Vector3(drop.x - pad.x, 0f, drop.z - pad.z)).normalized;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                // Climb away steeply, cruise above the ridges, settle down at the end.
                float along = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.08f, 0.92f, t));
                var flat = Vector3.Lerp(pad, drop, along);
                // Both ends are the same whatever way it goes round.
                float round = Mathf.Sin(along * Mathf.PI);
                flat += aside * (bulge * round * round);
                float lift = Mathf.SmoothStep(0f, 1f, t / 0.26f), settle = Mathf.SmoothStep(0f, 1f, (t - 0.74f) / 0.26f);
                float y = Mathf.Lerp(Mathf.Lerp(pad.y, cruise, lift), drop.y, settle);
                float clearance = Mathf.Lerp(0.3f, 14f, Mathf.SmoothStep(0f, 1f, Mathf.Min(t, 1f - t) / 0.12f));
                y = Mathf.Max(y, MountainShape.Height(flat.x, flat.z) + clearance);
                points[i] = new Vector3(flat.x, y, flat.z);
            }
            return new LiftPath(points);
        }

        public static (Vector3 pad, Vector3 drop) Ends() =>
            (MountainShape.OnSnow(MountainShape.Map.Helipad) + Vector3.up * 0.42f,
             MountainShape.OnSnow(MountainShape.Map.HeliDrop) + Vector3.up * Hover);

        void Start()
        {
            var (pad, drop) = Ends();
            path = Route(pad, drop);
            yaw = Heading(drop - pad);
            parkedAt = pad;
            parkedFacing = Quaternion.Euler(0f, yaw, 0f);
            craft.SetPositionAndRotation(pad, parkedFacing);

            // Rotor sound: low noise chopped by the blades, with a turbine whine over it.
            // Crossfaded tail into start so the 1-second loop has no audible click.
            const int len = 22050, fade = 1100;
            var raw = new float[len + fade];
            var random = new System.Random(9);
            float low = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                low += ((float)random.NextDouble() * 2f - 1f - low) * 0.07f;
                float chop = Mathf.Pow(Mathf.Abs(Mathf.Sin(i / (float)len * Mathf.PI * 18f)), 4f);
                raw[i] = low * (0.5f + 3f * chop) + Mathf.Sin(i / (float)len * 2f * Mathf.PI * 620f) * 0.018f;
            }
            var data = new float[len];
            for (int i = 0; i < len; i++) data[i] = raw[i];
            for (int i = 0; i < fade; i++)
            {
                float t = i / (float)fade;
                data[i] = Mathf.Lerp(raw[len + i], data[i], t);
            }
            var clip = AudioClip.Create("Rotor", data.Length, 1, len, false);
            clip.SetData(data, 0);
            sound = craft.gameObject.AddComponent<AudioSource>();
            sound.clip = clip;
            sound.loop = true;
            sound.spatialBlend = 0.85f;
            sound.minDistance = 10f;
            sound.maxDistance = 220f;
            sound.volume = 0f;
            sound.Play();
            wash = ParticleFactory.Create("Rotor Wash", transform, snowMaterial, 900, 0.12f, ParticleSystemSimulationSpace.World);
        }

        /// <summary>No two flights go the same way: wide to one side or the other, higher or lower.</summary>
        LiftPath AnotherWay()
        {
            var (pad, drop) = Ends();
            return Route(pad, drop, Random.Range(25f, 110f) * (Random.value < 0.5f ? -1f : 1f), Random.Range(58f, 96f));
        }

        static float Heading(Vector3 direction) => Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;

        public void Board()
        {
            if (state != State.Parked || rider.Crashed || rider.IsDriving || rider.Carried) return;
            state = State.Spooling;
            path = AnotherWay();
            timer = travelled = speed = 0f;
            rider.BeginCarry(LiftKind.Gondola);
            view.FirstPerson = false;
            view.LookAhead();
            view.Orbit(62f, 6f);
        }

        /// <summary>Straight to the landing spot.</summary>
        void SkipToDrop()
        {
            travelled = path.Length;
            var at = path.PointAt(travelled);
            craft.position = at;
            rider.CarryTo(at, yaw, Vector3.zero);
            power = 1f;
            BeginStepOut();
        }

        void BeginStepOut()
        {
            state = State.SteppingOut;
            timer = 0f;
            var map = MountainShape.Map;
            var spot = MountainShape.OnSnow(map.HeliDrop + new Vector2(3.4f, 0f));
            stepFrom = path.PointAt(path.Length);
            stepTo = spot + Vector3.up * 0.15f;
        }

        void Finish()
        {
            rider.EndCarry();
            var down = MountainShape.Normal(stepTo.x, stepTo.z);
            rider.PlaceAt(stepTo, Heading(down));
            rider.PutOnSkis();
            view.LookAhead();
            state = State.Home;
            // And home by another way again: both start from where it hovers now.
            path = AnotherWay();
            travelled = path.Length;
        }

        void FixedUpdate()
        {
            if (!Flying) return;
            if (!rider.Carried) { state = State.Home; return; }        // left by pressing R
            float dt = Time.fixedDeltaTime;

            if (state == State.Spooling)
            {
                timer += dt;
                rider.CarryTo(path.PointAt(0f), yaw, Vector3.zero);
                if (timer >= SpoolTime) state = State.Out;
                return;
            }
            if (state == State.SteppingOut)
            {
                // A hop down from the skid onto the snow.
                timer += dt;
                float u = Mathf.SmoothStep(0f, 1f, timer / StepTime);
                var at = Vector3.Lerp(stepFrom, stepTo, u) + Vector3.up * (Mathf.Sin(u * Mathf.PI) * 0.5f);
                rider.CarryTo(at, Heading(stepTo - stepFrom), (stepTo - stepFrom) / StepTime);
                if (timer >= StepTime) Finish();
                return;
            }

            // Gather speed gently, and shed it in good time before the hover.
            float ahead = Mathf.Min(2.5f + travelled * 0.22f, 2.5f + Mathf.Max(0f, path.Length - travelled) * 0.2f);
            float target = Mathf.Min(Cruise, ahead) * (LiftInput.Hurry() ? 3f : 1f);
            speed = Mathf.MoveTowards(speed, target, 6f * dt);
            travelled += speed * dt;
            if (travelled >= path.Length) { BeginStepOut(); return; }
            var tangent = path.DirectionAt(travelled);
            rider.CarryTo(path.PointAt(travelled), yaw, tangent * speed);
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if ((state is State.Spooling or State.Out) && (LiftInput.TeleportPressed() || LiftInput.BoardPressed()) && (travelled > 4f || timer > 0.5f))
                SkipToDrop();

            if (state == State.Home)
            {
                // Climbs a little first, then heads home.
                speed = Mathf.MoveTowards(speed, Cruise * 1.35f, 7f * dt);
                travelled -= speed * dt;
                if (travelled <= 0f)
                {
                    travelled = speed = 0f;
                    state = State.Parked;
                }
            }

            float wantedPower = state == State.Parked ? 0.1f : 1f;
            power = Mathf.MoveTowards(power, wantedPower, dt / (wantedPower > power ? SpoolTime : 5f));
            spin = Mathf.Repeat(spin + dt * 2100f * power * power, 360f);
            mainRotor.localRotation = Quaternion.Euler(0f, spin, 0f);
            tailRotor.localRotation = Quaternion.Euler(spin * 1.9f, 0f, 0f);
            if (rotorBlur)
            {
                rotorBlur.enabled = power > 0.55f;
                rotorBlur.transform.localRotation = Quaternion.Euler(0f, spin * 0.13f, 0f);
            }
            if (beacon) beacon.enabled = state != State.Parked && Mathf.Repeat(Time.time * 1.1f, 1f) < 0.12f;
            sound.volume = Mathf.MoveTowards(sound.volume, state == State.Parked ? 0f : 0.35f + 0.5f * power, dt);
            // The blades slap harder and the note shifts when it banks, climbs or flares.
            float load = state == State.Parked ? 0f : Mathf.Clamp01(Mathf.Abs(roll) / 24f + Mathf.Abs(pitch) / 20f);
            sound.pitch = 0.55f + 0.45f * power - 0.05f * load
                          + (Mathf.PerlinNoise(Time.time * 2.3f, 6.6f) - 0.5f) * 0.05f * power;
            if (state != State.Parked) sound.volume = Mathf.Clamp01(sound.volume + (load - 0.3f) * 0.15f * dt);

            MoveCraft(dt);
            Downwash(dt);
        }

        void MoveCraft(float dt)
        {
            if (state == State.Parked)
            {
                craft.SetPositionAndRotation(parkedAt, Quaternion.Slerp(craft.rotation, parkedFacing, dt));
                yaw = craft.eulerAngles.y;
                return;
            }
            var at = (state is State.Spooling or State.Out) && rider.Carried ? rider.transform.position : path.PointAt(travelled);
            float wantedYaw = yaw, wantedRoll = 0f, wantedPitch = 0f;
            if (state is State.Out or State.Home)
            {
                var direction = Vector3.ProjectOnPlane(path.DirectionAt(travelled) * (state == State.Home ? -1f : 1f), Vector3.up);
                if (direction.sqrMagnitude > 0.02f) wantedYaw = Heading(direction);
                // Banks into a turn; noses down to speed up and rears back to slow.
                float swing = Mathf.DeltaAngle(yaw, wantedYaw);
                wantedRoll = Mathf.Clamp(-swing * 0.8f, -24f, 24f) * Mathf.InverseLerp(3f, 14f, speed);
                float gaining = (speed - shownSpeed) / Mathf.Max(dt, 1e-4f);
                wantedPitch = Mathf.Clamp(speed * 0.34f + gaining * 1.6f, -12f, 15f);
            }
            else wantedPitch = Mathf.Sin(Time.time * 1.7f) * 0.7f;
            shownSpeed = speed;
            yaw = Mathf.MoveTowardsAngle(yaw, wantedYaw, 55f * dt);
            roll = Mathf.Lerp(roll, wantedRoll, 1f - Mathf.Exp(-2.2f * dt));
            pitch = Mathf.Lerp(pitch, wantedPitch, 1f - Mathf.Exp(-1.8f * dt));
            // In the hover it never holds quite still.
            var sway = new Vector3(Mathf.PerlinNoise(Time.time * 0.9f, 0f) - 0.5f, Mathf.PerlinNoise(0f, Time.time * 1.1f) - 0.5f, 0f)
                       * (0.18f * Mathf.InverseLerp(8f, 0f, speed) * (state == State.Spooling ? 0f : power));
            var hover = state == State.SteppingOut ? path.PointAt(path.Length) : at;
            // Rough air knocks it about, the more the harder it blows.
            float buffet = state == State.Spooling ? 0f : (0.7f + Mathf.Min(Breeze.Wind.magnitude, 15f) * 0.22f) * power;
            var knock = Quaternion.Euler((Mathf.PerlinNoise(Time.time * 1.3f, 9.1f) - 0.5f) * 2f * buffet,
                                         (Mathf.PerlinNoise(2.7f, Time.time * 0.8f) - 0.5f) * 2.4f * buffet,
                                         (Mathf.PerlinNoise(Time.time * 1.6f, 15.8f) - 0.5f) * 3f * buffet);
            craft.SetPositionAndRotation(hover + sway, Quaternion.Euler(pitch, yaw, roll) * knock);
        }

        /// <summary>Near the ground the rotor throws the snow out in a ring.</summary>
        void Downwash(float dt)
        {
            if (state == State.Parked || power < 0.35f) return;
            var below = craft.position;
            float ground = MountainShape.Height(below.x, below.z);
            float near = Mathf.InverseLerp(16f, 2f, below.y - ground) * power
                         * (0.65f + 0.7f * Mathf.PerlinNoise(Time.time * 3.1f, 4.4f));       // the cloud comes in billows
            for (washDue += dt * 420f * near; washDue >= 1f; washDue -= 1f)
            {
                var ring = Random.insideUnitCircle.normalized;
                float radius = Random.Range(2.2f, 5.5f);
                var from = new Vector3(below.x + ring.x * radius, 0f, below.z + ring.y * radius);
                from.y = MountainShape.Height(from.x, from.z) + 0.15f;
                wash.Emit(new ParticleSystem.EmitParams
                {
                    position = from,
                    velocity = new Vector3(ring.x, 0f, ring.y) * Random.Range(5f, 13f) + Vector3.up * Random.Range(0.4f, 3.2f)
                               + Breeze.Wind * 0.4f,
                    startSize = Random.Range(0.12f, 0.55f),
                    startLifetime = Random.Range(0.5f, 1.3f),
                    startColor = new Color(1f, 1f, 1f, Random.Range(0.18f, 0.5f))
                }, 1);
            }
        }
    }
}
