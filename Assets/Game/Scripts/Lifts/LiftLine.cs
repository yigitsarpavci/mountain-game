using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain
{
    /// <summary>One lift in the scene: runs its rope and moves every carrier round the loop.</summary>
    [DefaultExecutionOrder(-8)]
    public class LiftLine : MonoBehaviour
    {
        public int lift;                    // index into the map's lifts
        public Transform[] carriers;        // cabins, chairs, bars or rope grips, evenly spaced in time

        // How far off passengers are drawn, and how near they must be to cast shadows, m.
        const float ShowPeopleWithin = 300f, PassengerShadowsWithin = 30f;

        float clock;
        GameObject[] people;        // other passengers, by carrier (null = empty)
        Renderer[][] peopleDrawn;
        bool[] peopleShadows;
        int ridden = -1;
        Transform passenger;

        public const float BarRaised = -74f;    // degrees: the safety bar swung up over the head
        const float DoorTravel = 0.82f, DoorOut = 0.07f;

        Transform[] bars;
        Transform[][] doors;        // per cabin: left front, left back, right front, right back
        Vector3[][] doorHomes;
        float[] doorOpen, barAngle;
        int gateSide;               // which side of a cabin faces the waiting passengers, -1 or 1
        float[] swaying;            // how freely each carrier swings: 0 held still, 1 hanging free

        public LiftLoop Loop { get; private set; }
        public LiftKind Kind { get; private set; }
        public string Title => MountainShape.Lifts[lift].Name;
        /// <summary>How much faster than normal the lift is running.</summary>
        public float Rate { get; set; } = 1f;

        void Awake()
        {
            Kind = MountainShape.Lifts[lift].Kind;
            Loop = new LiftLoop(lift);
        }

        void Start()
        {
            bars = new Transform[carriers.Length];
            doors = new Transform[carriers.Length][];
            doorHomes = new Vector3[carriers.Length][];
            doorOpen = new float[carriers.Length];
            barAngle = new float[carriers.Length];
            swaying = new float[carriers.Length];
            for (int i = 0; i < carriers.Length; i++)
            {
                bars[i] = carriers[i].Find("Bar");
                barAngle[i] = BarRaised;
                if (Kind != LiftKind.Gondola) continue;
                doors[i] = new Transform[4];
                doorHomes[i] = new Vector3[4];
                for (int k = 0; k < 4; k++)
                {
                    doors[i][k] = carriers[i].Find("Door" + k);
                    if (doors[i][k]) doorHomes[i][k] = doors[i][k].localPosition;
                }
            }
            var on = Loop.Path.PointAt(Loop.BoardUp);
            var right = Vector3.Cross(Vector3.up, Loop.HeadingAt(Loop.BoardUp));
            gateSide = Vector3.Dot(LiftSystem.Gate(Loop, false) - on, right) >= 0f ? 1 : -1;
        }

        /// <summary>0 with a chair's bar up, 1 with it down.</summary>
        public float BarLowered(int carrier) => barAngle == null ? 0f : 1f - barAngle[carrier] / BarRaised;

        static bool NearPlace(float distance, float place, float length, float before, float after)
        {
            float past = Mathf.Repeat(distance - place + length * 0.5f, length) - length * 0.5f;
            return past > -before && past < after;
        }

        /// <summary>Whether a carrier is somewhere people get on or off (give or take some metres).</summary>
        public static bool AtPlatform(LiftLoop loop, float distance, float before, float after)
        {
            float len = loop.Path.Length;
            return NearPlace(distance, loop.BoardUp, len, before, after)
                || NearPlace(distance, loop.LeaveUp, len, before, after)
                || NearPlace(distance, loop.BoardDown, len, before, after)
                || NearPlace(distance, loop.LeaveDown, len, before, after);
        }

        /// <summary>The bar comes down only on an occupied chair that is well clear of the stations.</summary>
        public static bool BarDown(LiftLoop loop, float distance, bool occupied) =>
            occupied && loop.FromStation(distance) > LiftLoop.BoardingAt + 4f;

        Camera cachedCam;

        void MoveParts(int i, float distance)
        {
            if (bars[i])
            {
                float wanted = BarDown(Loop, distance, i == ridden || Taken(i)) ? 0f : BarRaised;
                float next = Mathf.MoveTowards(barAngle[i], wanted, 110f * Time.deltaTime * Mathf.Max(1f, Rate));
                if (!Mathf.Approximately(next, barAngle[i]))
                {
                    barAngle[i] = next;
                    bars[i].localRotation = Quaternion.Euler(next, 0f, 0f);
                }
            }
            if (doors[i] == null) return;
            float open = AtPlatform(Loop, distance, 3f, 5f) ? 1f : 0f;
            float nextOpen = Mathf.MoveTowards(doorOpen[i], open, 2.2f * Time.deltaTime * Mathf.Max(1f, Rate));
            if (Mathf.Approximately(nextOpen, doorOpen[i])) return;
            doorOpen[i] = nextOpen;
            float slide = Mathf.SmoothStep(0f, 1f, nextOpen);
            for (int k = 0; k < 4; k++)
            {
                if (!doors[i][k]) continue;
                int side = k < 2 ? -1 : 1;
                if (side != gateSide) continue;
                float along = k % 2 == 0 ? 1f : -1f;      // the two halves part in the middle
                doors[i][k].localPosition = doorHomes[i][k] + new Vector3(side * DoorOut, 0f, along * DoorTravel) * slide;
            }
        }

        /// <summary>
        /// Chairs and cabins swing on their grips in the wind, each in its own time. At the
        /// platforms rails hold them still, and the one you ride in does not swing.
        /// </summary>
        Quaternion Hang(int i, float distance, Vector3 at, Quaternion rotation, float now, Vector3 eye)
        {
            if ((at - eye).sqrMagnitude > ShowPeopleWithin * ShowPeopleWithin) return rotation;
            float free = i == ridden ? 0f : Mathf.InverseLerp(LiftLoop.BoardingAt + 2f, LiftLoop.BoardingAt + 14f,
                                                               Loop.FromStation(distance));
            swaying[i] = Mathf.MoveTowards(swaying[i], free, 1.2f * Time.deltaTime);
            if (swaying[i] <= 0f) return rotation;
            var wind = Breeze.Wind;
            var swing = Breeze.Swing(now, i + lift * 211, Vector3.Dot(wind, rotation * Vector3.right), wind.magnitude,
                                     Kind == LiftKind.Gondola ? 1.5f : Taken(i) ? 1.25f : 1f) * swaying[i];
            return rotation * Quaternion.Euler(swing.x, 0f, swing.y);
        }

        /// <summary>How far round the loop a carrier is.</summary>
        public float DistanceOf(int carrier, float atClock) =>
            Loop.DistanceAtTime(atClock + carrier * Loop.Period / carriers.Length);

        public float Clock => clock;

        /// <summary>Whether someone else already sits on a carrier.</summary>
        public bool Taken(int carrier) => people != null && people[carrier];

        /// <summary>Puts other people on a carrier. They are scenery on it, nothing more.</summary>
        public void Occupy(int carrier, GameObject passengers)
        {
            people ??= new GameObject[carriers.Length];
            people[carrier] = passengers;
            peopleDrawn ??= new Renderer[carriers.Length][];
            peopleShadows ??= new bool[carriers.Length];
            peopleDrawn[carrier] = passengers ? passengers.GetComponentsInChildren<Renderer>(true) : null;
            peopleShadows[carrier] = false;
            if (passengers) CastShadows(carrier, false);
        }

        void CastShadows(int carrier, bool on)
        {
            foreach (var drawn in peopleDrawn[carrier])
                if (drawn) drawn.shadowCastingMode = on ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }

        void FixedUpdate() => clock += Time.fixedDeltaTime * Rate;

        /// <summary>Which carrier passes a point during the physics step now beginning, or -1.</summary>
        public int Arriving(float distance, float dt)
        {
            float due = Loop.TimeAtDistance(distance);
            for (int i = 0; i < carriers.Length; i++)
            {
                if (Taken(i)) continue;
                float offset = i * Loop.Period / carriers.Length;
                float until = Mathf.Repeat(due - clock - offset, Loop.Period);
                if (until <= dt * Rate) return i;
            }
            return -1;
        }

        /// <summary>The world place of a passenger's feet on a carrier at a distance round the loop.</summary>
        public Vector3 SeatAt(float distance) => Loop.Path.PointAt(distance) + Vector3.down * LiftLayout.DropFor(Kind);

        /// <summary>Seconds until the next carrier reaches a point.</summary>
        public float SecondsUntil(float distance)
        {
            float due = Loop.TimeAtDistance(distance), best = float.MaxValue;
            for (int i = 0; i < carriers.Length; i++)
                if (!Taken(i)) best = Mathf.Min(best, Mathf.Repeat(due - clock - i * Loop.Period / carriers.Length, Loop.Period));
            return best / Rate;
        }

        void ShowPassengers(int carrier, float distance, Vector3 at, Quaternion rotation, bool drag, Vector3 eye)
        {
            if (!Taken(carrier)) return;
            var passengers = people[carrier];
            // People ride up. Only the closed gondola brings anyone down.
            // On from half-way round the bottom wheel, so a taken one is seen to arrive taken.
            bool aboard = Kind == LiftKind.Gondola || distance < Loop.LeaveUp + 1f || distance > Loop.Path.Length - Loop.ArcLength * 0.5f;
            float range = (at - eye).sqrMagnitude;
            bool show = aboard && range < ShowPeopleWithin * ShowPeopleWithin;
            if (passengers.activeSelf != show) passengers.SetActive(show);
            bool shadows = range < PassengerShadowsWithin * PassengerShadowsWithin;
            if (shadows != peopleShadows[carrier]) CastShadows(carrier, peopleShadows[carrier] = shadows);
            if (!show || !drag) return;
            // Towed riders stay on the snow however the rope sags.
            var ground = new Vector3(at.x, MountainShape.Height(at.x, at.z), at.z);
            passengers.transform.SetPositionAndRotation(ground, rotation);
        }

        /// <summary>While someone rides, their carrier is drawn round them so the two can't shake apart.</summary>
        public void SetPassenger(int carrier, Transform rider)
        {
            ridden = carrier;
            passenger = rider;
        }

        void LateUpdate()
        {
            // Between physics steps, carry on smoothly from the last one.
            float now = clock + (Time.time - Time.fixedTime - Time.fixedDeltaTime) * Rate;
            bool drag = LiftLayout.OnSnowAllTheWay(Kind);
            if (!cachedCam) cachedCam = Camera.main;
            var eye = cachedCam ? cachedCam.transform.position : Vector3.zero;
            for (int i = 0; i < carriers.Length; i++)
            {
                float d = DistanceOf(i, now);
                var at = Loop.Path.PointAt(d);
                var rotation = Quaternion.LookRotation(Loop.HeadingAt(d));
                if (i == ridden && passenger && Kind != LiftKind.RopeTow)      // a rope stays where it is
                {
                    float drop = LiftLayout.DropFor(Kind);
                    var hung = passenger.position + Vector3.up * drop;
                    at = drag ? new Vector3(passenger.position.x, hung.y, passenger.position.z)
                              : Vector3.Lerp(at, hung, 1f);
                }
                carriers[i].SetPositionAndRotation(at, drag ? rotation : Hang(i, d, at, rotation, now, eye));
                MoveParts(i, d);
                ShowPassengers(i, d, at, rotation, drag, eye);

                // An empty drag bar is wound up out of the way; only a ridden one hangs low.
                if (drag && Kind != LiftKind.RopeTow && carriers[i].childCount > 0)
                {
                    var hanger = carriers[i].GetChild(0);
                    float wanted = i == ridden || Taken(i) ? 1f : 0.45f;      // down for whoever is being towed
                    var scale = hanger.localScale;
                    float nextY = Mathf.MoveTowards(scale.y, wanted, Time.deltaTime * 1.5f);
                    if (!Mathf.Approximately(nextY, scale.y))
                    {
                        scale.y = nextY;
                        hanger.localScale = scale;
                    }
                }
            }
        }
    }
}
