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
        const float Cruise = 26f, Hover = 0.65f, SpoolTime = 2.8f;
        const float StepInTime = 0.85f, SitTime = 0.55f;
        const float StandUpTime = 0.35f, StepOutTime = 0.85f, WalkAwayTime = 1.75f, GearUpTime = 0.4f;

        public RiderMotor rider;
        public FollowCamera view;
        public Transform craft, mainRotor, tailRotor;
        public Renderer rotorBlur;
        public Light beacon;
        public Material snowMaterial;

        enum State { Parked, Boarding, Spooling, Out, Disembark, Home }

        State state;
        LiftPath path;
        sbyte seatSide;
        double ownDepartTime, departTime;
        /// <summary>Playing together: this player's own seat across the cabin.</summary>
        Vector3 Seat(Quaternion facing) => facing * new Vector3(0.45f * seatSide, 0f, 0f);
        float travelled, speed, power = 0.1f, spin, timer, gaining, yaw, roll, pitch, homeHold;
        float doorSide = 1f, walkToDoorTime = 1f, downHeading;
        Vector3 boardStart, doorOut, cabinIn, clearSpot, parkedAt;
        Quaternion parkedFacing;
        Voice3D noise;
        ParticleSystem wash;
        float washDue;

        static HeliSki current;
        /// <summary>The helicopter on this map, if it has one.</summary>
        public static HeliSki Current
        {
            get
            {
                if (current) return current;
                // Looked for once per scene: on a map without one it is not searched for again and again.
                var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                if (searchedIn != scene) { searchedIn = scene; current = FindAnyObjectByType<HeliSki>(); }
                return current;
            }
        }
        static UnityEngine.SceneManagement.Scene searchedIn;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            current = null;
            searchedIn = default;
        }

        void OnEnable() => current = this;
        void OnDisable() { if (current == this) current = null; }

        public bool Flying => state is State.Boarding or State.Spooling or State.Out or State.Disembark;
        public byte Stage => state switch { State.Boarding => 1, State.Spooling => 2, State.Out => 3, State.Disembark => 4, _ => 0 };
        public sbyte SeatSide => seatSide;
        public float Travelled => travelled;
        public double DepartAt => departTime;
        public float RotorPower => power;
        public string Prompt => state switch
        {
            State.Boarding or State.Spooling => ControlHints.HeliSpooling,
            State.Out => ControlHints.HeliFlight,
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

            noise = Voice3D.Make("Rotor Noise", craft, new Vector3(0f, 2f, 0f), SoundBank.Get("rotor"), 110f, true, true);
            wash = ParticleFactory.Create("Rotor Wash", transform, snowMaterial, 900, 0.12f, ParticleSystemSimulationSpace.World);
        }

        /// <summary>No two flights go the same way: wide to one side or the other, higher or lower.</summary>
        public int Seed { get; private set; }

        LiftPath AnotherWay(int? seed = null)
        {
            var (pad, drop) = Ends();
            // Playing together, flights that set off in the same minute fly the same way.
            // A friend already setting off from the pad hands over their way: we fly the same.
            if (seed.HasValue) Seed = seed.Value;
            var chance = new System.Random(Seed);
            float Between(float a, float b) => Mathf.Lerp(a, b, (float)chance.NextDouble());
            return Route(pad, drop, Between(25f, 110f) * (chance.NextDouble() < 0.5 ? -1f : 1f), Between(58f, 96f));
        }

        static float Heading(Vector3 direction) => Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;

        /// <summary>A friend currently boarding or spooling up on the pad, if any (lowest id first).</summary>
        RemoteRider FindPadFriend()
        {
            if (!NetSession.Online || !NetSession.Instance) return null;
            RemoteRider found = null;
            foreach (var other in NetSession.Instance.Others.Values)
            {
                if (!other.Figure) continue;
                var s = other.Newest;
                if (!s.Heli || s.HeliSeed == 0 || s.HeliStage is not (1 or 2)) continue;
                if ((s.HeliAt - parkedAt).sqrMagnitude > 16f) continue;
                if (found == null || other.Id < found.Id) found = other;
            }
            return found;
        }

        /// <summary>Picks a cabin seat (-1 left, 1 right, 0 middle) not already taken by a friend on the same flight.</summary>
        sbyte ChooseSeat(int seed)
        {
            sbyte preferred = (sbyte)Party.Side(Party.Slot);
            if (!NetSession.Online || !NetSession.Instance || seed == 0) return preferred;
            bool leftTaken = false, rightTaken = false, midTaken = false;
            foreach (var other in NetSession.Instance.Others.Values)
            {
                if (!other.Figure) continue;
                var s = other.Newest;
                if (!s.Heli || s.HeliSeed != seed || s.HeliStage is not (1 or 2 or 3)) continue;
                if (s.HeliSeat < 0) leftTaken = true;
                else if (s.HeliSeat > 0) rightTaken = true;
                else midTaken = true;
            }
            bool Free(sbyte side) => side < 0 ? !leftTaken : side > 0 ? !rightTaken : !midTaken;
            if (Free(preferred)) return preferred;
            if (preferred != 0 && Free((sbyte)-preferred)) return (sbyte)-preferred;
            if (!leftTaken) return -1;
            if (!rightTaken) return 1;
            if (!midTaken) return 0;
            return preferred;
        }

        /// <summary>The highest rotor power of any friend boarding or spooling on the pad while our craft sits parked.</summary>
        float PadFriendPower()
        {
            if (!NetSession.Online || !NetSession.Instance) return 0f;
            float best = 0f;
            foreach (var other in NetSession.Instance.Others.Values)
            {
                if (!other.Figure) continue;
                var s = other.Newest;
                if (!s.Heli || s.HeliSeed == 0 || s.HeliStage is not (1 or 2)) continue;
                if ((s.HeliAt - parkedAt).sqrMagnitude > 16f) continue;
                if (other.Last.HeliPower > best) best = other.Last.HeliPower;
            }
            return best;
        }

        /// <summary>When two friends board on the same frame with different seeds, adopt the lower-id friend's flight.</summary>
        void SyncPadSeed(double now)
        {
            var friend = FindPadFriend();
            if (friend == null || friend.Id >= NetSession.LocalId) return;
            var s = friend.Newest;
            if (s.HeliSeed == 0 || s.HeliSeed == Seed) return;
            path = AnotherWay(s.HeliSeed);
            if (s.HeliSeat == seatSide)
            {
                seatSide = ChooseSeat(Seed);
                cabinIn = parkedAt + Vector3.up * 0.05f + Seat(parkedFacing);
            }
            if (now >= 0d && s.HeliDepart > 0d && (departTime <= 0d || s.HeliDepart > departTime))
                departTime = ownDepartTime > 0d ? System.Math.Min(s.HeliDepart, ownDepartTime + 8d) : s.HeliDepart;
        }

        /// <summary>Keeps our pad departure time in step with friends boarding or waiting on the same flight.</summary>
        void SyncPadDeparture(double now)
        {
            double target = ownDepartTime;
            if (NetSession.Online && NetSession.Instance && Seed != 0)
            {
                foreach (var other in NetSession.Instance.Others.Values)
                {
                    if (!other.Figure) continue;
                    var s = other.Newest;
                    if (!s.Heli || s.HeliSeed != Seed || s.HeliStage is not (1 or 2) || s.HeliDepart <= 0d) continue;
                    // Wait for a friend finishing boarding, bounded so nobody can stall takeoff forever.
                    if (s.HeliDepart > target) target = System.Math.Min(s.HeliDepart, ownDepartTime + 8d);
                }
            }
            departTime = target;
        }

        /// <summary>Whether a friend on our flight has just lifted off from the pad.</summary>
        bool FriendLiftedOff()
        {
            if (!NetSession.Online || !NetSession.Instance || Seed == 0) return false;
            foreach (var other in NetSession.Instance.Others.Values)
            {
                if (!other.Figure) continue;
                var s = other.Newest;
                if (s.Heli && s.HeliSeed == Seed && s.HeliStage == 3 && s.HeliProgress < 25f) return true;
            }
            return false;
        }

        /// <summary>Whether a friend is currently flying alongside us in the same helicopter.</summary>
        bool HasFlightMate()
        {
            if (!NetSession.Online || !NetSession.Instance || Seed == 0 || !craft) return false;
            foreach (var other in NetSession.Instance.Others.Values)
            {
                if (!other.Figure) continue;
                var s = other.Newest;
                if (s.Heli && s.HeliSeed == Seed && s.HeliStage == 3 && (s.HeliAt - craft.position).sqrMagnitude < 40f * 40f)
                    return true;
            }
            return false;
        }

        /// <summary>Whether a friend from the same flight is still stepping out at the drop spot.</summary>
        bool HasDisembarkMate()
        {
            if (!NetSession.Online || !NetSession.Instance || Seed == 0 || !craft) return false;
            foreach (var other in NetSession.Instance.Others.Values)
            {
                if (!other.Figure) continue;
                var s = other.Newest;
                if (s.Heli && s.HeliSeed == Seed && s.HeliStage == 4 && (s.HeliAt - craft.position).sqrMagnitude < 16f)
                    return true;
            }
            return false;
        }

        /// <summary>Live distance travelled of the lowest-id moving friend on the same flight (if lower than ours).</summary>
        bool TryFlightLeaderProgress(out float leaderProgress)
        {
            leaderProgress = 0f;
            if (!NetSession.Online || !NetSession.Instance || Seed == 0) return false;
            ulong best = NetSession.LocalId;
            RemoteRider leader = null;
            foreach (var other in NetSession.Instance.Others.Values)
            {
                if (other.Id >= best || !other.Figure) continue;
                var s = other.Newest;
                if (!s.Heli || s.HeliSeed != Seed || s.HeliStage != 3 || s.Velocity.sqrMagnitude < 0.25f) continue;
                best = other.Id;
                leader = other;
            }
            if (leader == null) return false;
            float age = Mathf.Clamp(Time.unscaledTime - leader.HeardAt, 0f, 0.25f);
            float leaderSpeed = leader.Newest.Velocity.magnitude;
            leaderProgress = leader.Newest.HeliProgress + age * (leaderSpeed > 0.5f ? leaderSpeed : speed);
            return true;
        }

        /// <summary>Advances flight progress slightly if we entered State.Out just after the shared departure time.</summary>
        void CatchUpDeparture(double now)
        {
            float late = Mathf.Clamp((float)(now - departTime), 0f, 1.5f);
            const float step = 0.02f;
            while (late > step && travelled < path.Length)
            {
                float ahead = Mathf.Min(2.5f + travelled * 0.22f, 2.5f + Mathf.Max(0f, path.Length - travelled) * 0.2f);
                speed = Mathf.MoveTowards(speed, Mathf.Min(Cruise, ahead), 6f * step);
                travelled += speed * step;
                late -= step;
            }
        }

        public void Board()
        {
            if (state != State.Parked || !rider || !craft || rider.Crashed || rider.IsDriving || rider.Carried || rider.Sitting) return;
            state = State.Boarding;
            homeHold = 0f;
            var friend = FindPadFriend();
            int chosenSeed = friend != null ? friend.Newest.HeliSeed : Random.Range(1, int.MaxValue);
            seatSide = ChooseSeat(chosenSeed);
            path = AnotherWay(chosenSeed);
            timer = travelled = speed = 0f;

            // Choose the open side door nearest the player so they never walk through the hull.
            var right = parkedFacing * Vector3.right;
            doorSide = Vector3.Dot(rider.Body.position - parkedAt, right) >= 0f ? 1f : -1f;
            boardStart = rider.Body.position;
            doorOut = parkedAt + parkedFacing * new Vector3(doorSide * 1.65f, 0f, 0.05f);
            doorOut.y = MountainShape.Height(doorOut.x, doorOut.z);
            cabinIn = parkedAt + Vector3.up * 0.05f + Seat(parkedFacing);
            bool hurryBoard = friend != null && friend.Newest.HeliStage == 2;
            walkToDoorTime = hurryBoard
                ? Mathf.Clamp(Vector3.Distance(boardStart, doorOut) / 2.6f, 0.4f, 1.3f)
                : Mathf.Clamp(Vector3.Distance(boardStart, doorOut) / 1.9f, 0.45f, 1.8f);

            double now = LiftLine.SharedTime;
            if (now >= 0d)
            {
                double boardLength = walkToDoorTime + StepInTime + SitTime;
                if (friend != null && friend.Newest.HeliDepart > 0d)
                {
                    ownDepartTime = now + boardLength + 0.5d;
                    departTime = System.Math.Max(friend.Newest.HeliDepart, ownDepartTime);
                }
                else ownDepartTime = departTime = now + boardLength + SpoolTime;
            }
            else ownDepartTime = departTime = 0d;

            rider.BeginCarry(LiftKind.Gondola);
            rider.SetBoarding(true, false);
            if (view)
            {
                view.FirstPerson = false;
                view.LookAhead();
                view.Orbit(doorSide * 58f, 6f);
            }
        }

        /// <summary>Straight to the landing spot.</summary>
        void SkipToDrop()
        {
            if (!rider || !craft) return;
            travelled = path.Length;
            var at = path.PointAt(travelled);
            craft.position = at;
            rider.SetBoarding(false, false);
            rider.CarryTo(at + Vector3.up * 0.05f + Seat(Quaternion.Euler(0f, yaw, 0f)), yaw, Vector3.zero);
            power = 1f;
            BeginDisembark();
        }

        void BeginDisembark()
        {
            state = State.Disembark;
            timer = 0f;
            departTime = ownDepartTime = 0d;
            var dropCraft = path.PointAt(path.Length);
            var dropFacing = Quaternion.Euler(0f, yaw, 0f);
            var right = dropFacing * Vector3.right;
            var down = MountainShape.Normal(dropCraft.x, dropCraft.z);
            down.y = 0f;
            if (down.sqrMagnitude < 1e-4f) down = right;
            downHeading = Heading(down);
            // Exit through the open side door facing downhill, never through the nose or tail.
            doorSide = Vector3.Dot(down, right) >= 0f ? 1f : -1f;
            cabinIn = dropCraft + Vector3.up * 0.05f + Seat(dropFacing);
            doorOut = dropCraft + dropFacing * new Vector3(doorSide * 1.75f, 0f, 0.05f);
            doorOut.y = MountainShape.Height(doorOut.x, doorOut.z);
            clearSpot = dropCraft + dropFacing * new Vector3(doorSide * 5.2f, 0f, 0.2f + Party.Beside(1.2f));
            clearSpot.y = MountainShape.Height(clearSpot.x, clearSpot.z);
        }

        void Finish()
        {
            if (!rider) return;
            rider.SetBoarding(false, false);
            rider.EndCarry();
            rider.PlaceAt(clearSpot + Vector3.up * 0.04f, downHeading);
            if (rider.Kind != MoveKind.Snowboard) rider.PutOnSkis();
            if (view) view.LookAhead();
            state = State.Home;
            departTime = ownDepartTime = 0d;
            if (HasDisembarkMate())
            {
                // Hold the hover briefly while a friend from the same cabin finishes stepping out.
                homeHold = 4f;
                speed = 0f;
                travelled = path.Length;
            }
            else
            {
                homeHold = 0f;
                // And home by another way again: both start from where it hovers now.
                path = AnotherWay(Random.Range(1, int.MaxValue));
                travelled = path.Length;
            }
        }

        void FixedUpdate()
        {
            if (!Flying) return;
            if (!rider || !rider.Carried)
            {
                if (state == State.Disembark) travelled = path.Length;
                state = State.Home;
                homeHold = 0f;
                departTime = ownDepartTime = 0d;
                return;        // left by pressing R or a station key
            }
            float dt = Time.fixedDeltaTime;

            if (state == State.Boarding)
            {
                SyncPadSeed(LiftLine.SharedTime);
                if (LiftLine.SharedTime >= 0d && departTime > 0d) SyncPadDeparture(LiftLine.SharedTime);
                TickBoarding(dt);
                return;
            }
            if (state == State.Spooling)
            {
                timer += dt;
                rider.CarryTo(path.PointAt(0f) + Vector3.up * 0.05f + Seat(Quaternion.Euler(0f, yaw, 0f)), yaw, Vector3.zero);
                double now = LiftLine.SharedTime;
                SyncPadSeed(now);
                if (now >= 0d && departTime > 0d)
                {
                    SyncPadDeparture(now);
                    if (now >= departTime || (timer >= 0.25f && FriendLiftedOff()))
                    {
                        state = State.Out;
                        CatchUpDeparture(now);
                    }
                }
                else if (timer >= SpoolTime) state = State.Out;
                return;
            }
            if (state == State.Disembark)
            {
                TickDisembark(dt);
                return;
            }

            // Gather speed gently, and shed it in good time before the hover.
            float ahead = Mathf.Min(2.5f + travelled * 0.22f, 2.5f + Mathf.Max(0f, path.Length - travelled) * 0.2f);
            bool menuBusy = GameMenu.IsOpen || MapView.IsOpen || PrototypeHud.HelpOpen;
            float target = Mathf.Min(Cruise, ahead) * (!HasFlightMate() && !menuBusy && LiftInput.Hurry() ? 3f : 1f);
            float before = speed;
            speed = Mathf.MoveTowards(speed, target, 6f * dt);
            // Measured here, where speed changes; in LateUpdate it would be zero one frame and a spike the next.
            gaining = (speed - before) / dt;
            travelled += speed * dt;
            if (TryFlightLeaderProgress(out float leaderProgress) && Mathf.Abs(leaderProgress - travelled) < 35f)
                travelled = Mathf.Clamp(travelled + Mathf.Clamp(leaderProgress - travelled, -8f, 8f) * Mathf.Min(1f, 3f * dt), 0f, path.Length);
            if (travelled >= path.Length) { BeginDisembark(); return; }
            var tangent = path.DirectionAt(travelled);
            rider.CarryTo(path.PointAt(travelled) + Vector3.up * 0.05f + Seat(Quaternion.Euler(0f, yaw, 0f)), yaw, tangent * speed);
        }

        void TickBoarding(float dt)
        {
            timer += dt;
            var inwardDir = parkedFacing * new Vector3(-doorSide, 0f, 0f);
            float inwardHeading = Heading(inwardDir);
            if (timer < walkToDoorTime)
            {
                float u = Mathf.SmoothStep(0f, 1f, timer / walkToDoorTime);
                var pos = Vector3.Lerp(boardStart, doorOut, u);
                pos.y = MountainShape.Height(pos.x, pos.z);
                var walkWay = doorOut - boardStart;
                walkWay.y = 0f;
                float walkHeading = walkWay.sqrMagnitude > 0.04f ? Heading(walkWay) : inwardHeading;
                float heading = Mathf.LerpAngle(walkHeading, inwardHeading, Mathf.InverseLerp(0.65f, 1f, u));
                rider.SetBoarding(true, false);
                rider.CarryTo(pos, heading, (pos - rider.Body.position) / dt);
                return;
            }

            float stepT = timer - walkToDoorTime;
            if (stepT < StepInTime)
            {
                float u = Mathf.SmoothStep(0f, 1f, stepT / StepInTime);
                var pos = Vector3.Lerp(doorOut, cabinIn, u);
                pos.y = Mathf.Lerp(doorOut.y, cabinIn.y, u) + Mathf.Sin(u * Mathf.PI) * 0.16f;
                float heading = Mathf.LerpAngle(inwardHeading, yaw, Mathf.InverseLerp(0.45f, 1f, u));
                // Stow gear and begin sitting as the rider enters the cabin so skis never clip the roof.
                rider.SetBoarding(true, u > 0.65f);
                rider.CarryTo(pos, heading, (pos - rider.Body.position) / dt);
                return;
            }

            float sitT = stepT - StepInTime;
            rider.SetBoarding(true, true);
            rider.CarryTo(cabinIn, yaw, Vector3.zero);
            if (sitT >= SitTime)
            {
                rider.SetBoarding(false, false);
                state = State.Spooling;
                timer = 0f;
            }
        }

        void TickDisembark(float dt)
        {
            timer += dt;
            var outDir = Quaternion.Euler(0f, yaw, 0f) * new Vector3(doorSide, 0f, 0f);
            float outHeading = Heading(outDir);

            if (timer < StandUpTime)
            {
                float u = Mathf.SmoothStep(0f, 1f, timer / StandUpTime);
                float heading = Mathf.LerpAngle(yaw, outHeading, u);
                rider.SetBoarding(true, true);
                rider.CarryTo(cabinIn, heading, Vector3.zero);
                return;
            }

            float stepT = timer - StandUpTime;
            if (stepT < StepOutTime)
            {
                float u = Mathf.SmoothStep(0f, 1f, stepT / StepOutTime);
                var pos = Vector3.Lerp(cabinIn, doorOut, u);
                pos.y = Mathf.Lerp(cabinIn.y, doorOut.y, u) + Mathf.Sin(u * Mathf.PI) * 0.14f;
                // Stand up and un-stow skis right as the rider clears the doorway.
                rider.SetBoarding(true, u < 0.2f);
                rider.CarryTo(pos, outHeading, (pos - rider.Body.position) / dt);
                return;
            }

            float walkT = stepT - StepOutTime;
            if (walkT < WalkAwayTime)
            {
                float u = Mathf.SmoothStep(0f, 1f, walkT / WalkAwayTime);
                var pos = Vector3.Lerp(doorOut, clearSpot, u);
                pos.y = MountainShape.Height(pos.x, pos.z);
                float heading = Mathf.LerpAngle(outHeading, downHeading, Mathf.InverseLerp(0.7f, 1f, u));
                rider.SetBoarding(true, false);
                rider.CarryTo(pos, heading, (pos - rider.Body.position) / dt);
                return;
            }

            float gearT = walkT - WalkAwayTime;
            rider.SetBoarding(true, false);
            rider.CarryTo(clearSpot, downHeading, Vector3.zero);
            if (gearT >= GearUpTime) Finish();
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            bool menuBusy = GameMenu.IsOpen || GameMenu.ClosedFrame == Time.frameCount || MapView.IsOpen || PrototypeHud.HelpOpen;
            if (!menuBusy && (state is State.Boarding or State.Spooling or State.Out) && (LiftInput.TeleportPressed() || LiftInput.BoardPressed()) && (travelled > 4f || timer > 0.5f))
                SkipToDrop();

            if (state == State.Home)
            {
                if (homeHold > 0f)
                {
                    homeHold -= dt;
                    speed = gaining = 0f;
                    if (homeHold <= 0f || !HasDisembarkMate())
                    {
                        homeHold = 0f;
                        // And home by another way again: both start from where it hovers now.
                        path = AnotherWay(Random.Range(1, int.MaxValue));
                        travelled = path.Length;
                    }
                }
                else
                {
                    // Climbs a little first, then heads home.
                    float before = speed;
                    speed = Mathf.MoveTowards(speed, Cruise * 1.35f, 7f * dt);
                    gaining = (speed - before) / Mathf.Max(dt, 1e-4f);
                    travelled -= speed * dt;
                    if (travelled <= 0f)
                    {
                        travelled = speed = 0f;
                        Seed = 0;
                        state = State.Parked;
                    }
                }
            }

            float friendPower = state == State.Parked ? PadFriendPower() : 0f;
            bool active = state != State.Parked || friendPower > 0.15f;
            float wantedPower = state == State.Parked ? Mathf.Max(0.1f, friendPower) : state == State.Boarding ? 0.35f : 1f;
            power = Mathf.MoveTowards(power, wantedPower, dt / (wantedPower > power ? SpoolTime : 5f));
            spin = Mathf.Repeat(spin + dt * 2100f * power * power, 360f);
            if (mainRotor) mainRotor.localRotation = Quaternion.Euler(0f, spin, 0f);
            if (tailRotor) tailRotor.localRotation = Quaternion.Euler(spin * 1.9f, 0f, 0f);
            if (rotorBlur)
            {
                rotorBlur.enabled = power > 0.55f;
                rotorBlur.transform.localRotation = Quaternion.Euler(0f, spin * 0.13f, 0f);
            }
            if (beacon) beacon.enabled = active && Mathf.Repeat(Time.time * 1.1f, 1f) < 0.12f;
            if (noise)
            {
                noise.level = Mathf.MoveTowards(noise.level, !active ? 0f : 0.3f + 0.6f * power, dt);
                // The blades slap harder and the note shifts when it banks, climbs or flares.
                float load = !active ? 0f : Mathf.Clamp01(Mathf.Abs(roll) / 24f + Mathf.Abs(pitch) / 20f);
                noise.Pitch = 0.5f + 0.5f * power - 0.04f * load + (Mathf.PerlinNoise(Time.time * 2.3f, 6.6f) - 0.5f) * 0.03f * power;
                if (active) noise.level = Mathf.Clamp01(noise.level + (load - 0.3f) * 0.15f * dt);
            }

            MoveCraft(dt);
            Downwash(dt, active);
        }

        void MoveCraft(float dt)
        {
            if (!craft) return;
            if (state is State.Parked or State.Boarding)
            {
                craft.SetPositionAndRotation(parkedAt, Quaternion.Slerp(craft.rotation, parkedFacing, 1f - Mathf.Exp(-4f * dt)));
                yaw = craft.eulerAngles.y;
                roll = pitch = 0f;
                return;
            }
            var at = (state is State.Spooling or State.Out) && rider && rider.Carried
                ? rider.transform.position - Vector3.up * 0.05f - Seat(Quaternion.Euler(0f, yaw, 0f)) : path.PointAt(travelled);
            float wantedYaw = yaw, wantedRoll = 0f, wantedPitch = 0f;
            if (state == State.Out || (state == State.Home && homeHold <= 0f))
            {
                var direction = Vector3.ProjectOnPlane(path.DirectionAt(travelled) * (state == State.Home ? -1f : 1f), Vector3.up);
                if (direction.sqrMagnitude > 0.02f) wantedYaw = Heading(direction);
                // Banks into a turn; noses down to speed up and rears back to slow.
                float swing = Mathf.DeltaAngle(yaw, wantedYaw);
                wantedRoll = Mathf.Clamp(-swing * 0.8f, -24f, 24f) * Mathf.InverseLerp(3f, 14f, speed);
                wantedPitch = Mathf.Clamp(speed * 0.34f + gaining * 1.6f, -12f, 15f);
            }
            else wantedPitch = Mathf.Sin(Time.time * 1.7f) * 0.7f;
            yaw = Mathf.MoveTowardsAngle(yaw, wantedYaw, 55f * dt);
            roll = Mathf.Lerp(roll, wantedRoll, 1f - Mathf.Exp(-2.2f * dt));
            pitch = Mathf.Lerp(pitch, wantedPitch, 1f - Mathf.Exp(-1.8f * dt));
            // Hold extra steady while the passenger steps through the doorway.
            bool steadyDoor = (state == State.Disembark && timer < StandUpTime + StepOutTime) || (state == State.Home && homeHold > 0f);
            float swayScale = state == State.Spooling ? 0f : steadyDoor ? 0.04f : 0.18f;
            var sway = new Vector3(Mathf.PerlinNoise(Time.time * 0.9f, 0f) - 0.5f, Mathf.PerlinNoise(0f, Time.time * 1.1f) - 0.5f, 0f)
                       * (swayScale * Mathf.InverseLerp(8f, 0f, speed) * power);
            var hover = state == State.Disembark ? path.PointAt(path.Length) : at;
            // Rough air knocks it about, the more the harder it blows.
            float buffet = state == State.Spooling ? 0f : (steadyDoor ? 0.25f : 1f) * (0.7f + Mathf.Min(Breeze.Wind.magnitude, 15f) * 0.22f) * power;
            var knock = Quaternion.Euler((Mathf.PerlinNoise(Time.time * 1.3f, 9.1f) - 0.5f) * 2f * buffet,
                                         (Mathf.PerlinNoise(2.7f, Time.time * 0.8f) - 0.5f) * 2.4f * buffet,
                                         (Mathf.PerlinNoise(Time.time * 1.6f, 15.8f) - 0.5f) * 3f * buffet);
            craft.SetPositionAndRotation(hover + sway, Quaternion.Euler(pitch, yaw, roll) * knock);
        }

        /// <summary>Near the ground the rotor throws the snow out in a swirling ring.</summary>
        void Downwash(float dt, bool active)
        {
            if (!active || power < 0.22f || !wash || !craft) return;
            var below = craft.position;
            float ground = MountainShape.Height(below.x, below.z);
            float thrust = power * power;
            float near = Mathf.InverseLerp(16f, 1.5f, below.y - ground) * thrust
                         * (0.65f + 0.7f * Mathf.PerlinNoise(Time.time * 3.1f, 4.4f));       // the cloud comes in billows
            int count = SnowSprayPhysics.ConsumePending(ref washDue, 420f * near, dt, 48);
            for (int i = 0; i < count; i++)
            {
                var ring = Random.insideUnitCircle.normalized;
                float radius = Random.Range(2.2f, 5.5f);
                var from = new Vector3(below.x + ring.x * radius, 0f, below.z + ring.y * radius);
                from.y = MountainShape.Height(from.x, from.z) + 0.15f;
                var swirl = new Vector3(-ring.y, 0f, ring.x) * (2.4f * thrust);
                wash.Emit(new ParticleSystem.EmitParams
                {
                    position = from,
                    velocity = new Vector3(ring.x, 0f, ring.y) * Random.Range(5f, 13f) + swirl + Vector3.up * Random.Range(0.4f, 3.2f)
                               + Breeze.Wind * 0.4f,
                    startSize = Random.Range(0.12f, 0.55f),
                    startLifetime = Random.Range(0.5f, 1.3f),
                    startColor = new Color(1f, 1f, 1f, Random.Range(0.18f, 0.5f))
                }, 1);
            }
        }
    }
}
