using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The others in a race: they wait at the start when you come near one, set off as you do, ski the gates
    /// at paces a little above and below your own best, and pull up below the finish.
    /// Their runs are worked out once (RivalLine), so a race costs four figures and nothing more.
    /// </summary>
    public class RaceRivals : MonoBehaviour
    {
        public const int Most = 4;
        const float ShowWithin = 110f, HideBeyond = 150f;
        static readonly string[] Names = { "Mira", "Kaya", "Lena", "Deniz" };
        static readonly float[] Lanes = { -3.2f, 3.2f, -6.4f, 6.4f };
        static readonly float[] Delays = { 0f, 0.3f, 0.65f, 1f };
        // Against your best time once you have one; until then against what a good racer would need.
        static readonly float[] OfBest = { 0.975f, 1.02f, 1.08f, 1.17f }, OfGood = { 1.06f, 1.14f, 1.24f, 1.36f };

        class Rival
        {
            public Transform root;
            public Puppet figure;
            public RivalLine line;
            public float clock, stroke, aside, asideSpeed;
        }

        public static RaceRivals Instance { get; private set; }

        readonly List<Rival> rivals = new();
        Gate[][] gates;
        RiderMotor rider;
        NpcCrowd crowd;
        int course = -1, drawn = -1, hint;
        bool going, timed;              // they have pushed off; the rider's clock runs
        float since, ended = -1f;       // s since the rider crossed the start; since the rider's own race ended
        float waited;                   // s since they went without the rider following

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        /// <summary>True while there is somebody to be ahead of or behind.</summary>
        public static bool Racing => Instance && Instance.timed && Instance.rivals.Count > 0;

        public void Set(RiderMotor who, Gate[][] courses)
        {
            Instance = this;
            rider = who;
            gates = courses;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var r in rivals) if (r.root) Destroy(r.root.gameObject);
        }

        /// <summary>The rider's clock has started on this course.</summary>
        public void Started(int which)
        {
            if (which != course) Line(which);
            timed = true;
            since = 0f;
            ended = -1f;
            hint = 0;
            if (!going) Go();
        }

        /// <summary>The rider has finished or given up.</summary>
        public void Ended(bool finished)
        {
            ended = 0f;
            if (!finished) timed = false;
        }

        /// <summary>Everybody's time from the moment the rider's clock started, in the order of the list.</summary>
        float FinalTime(Rival r) => since + (r.line.FinishAt - r.clock);

        /// <summary>The rider's place with this total, counting those still on their way who will beat it.</summary>
        public int PlaceOf(float total)
        {
            int place = 1;
            foreach (var r in rivals) if (FinalTime(r) < total) place++;
            return place;
        }

        public int Count => rivals.Count;

        public struct Row
        {
            public string Name;
            public bool Finished;
            public float Time;          // s, once finished
            public float Along;         // m down the course
        }

        public Row RowAt(int i)
        {
            var r = rivals[i];
            return new Row { Name = Names[i], Finished = r.clock >= r.line.FinishAt, Time = FinalTime(r), Along = r.line.AlongAt(r.clock) };
        }

        /// <summary>How far down the same course someone is, for putting them among the rivals.</summary>
        public float AlongOf(Vector3 place, ref int from) => rivals.Count > 0 ? rivals[0].line.AlongOf(place, ref from) : 0f;
        public float RiderAlong => rider ? AlongOf(rider.transform.position, ref hint) : 0f;

        /// <summary>Works out everybody's run down a course and stands them at its start.</summary>
        void Line(int which)
        {
            course = which;
            going = timed = false;
            ended = -1f;
            var def = MountainShape.Map.Courses[which];
            float best = RaceCourses.Best(def.Name);
            // With friends about there are fewer of them, so that the list still holds everyone.
            int friends = NetSession.Online && NetSession.Instance ? NetSession.Instance.Others.Count : 0;
            int count = Mathf.Clamp(RaceCourses.MaxStandingRows - 1 - friends, 0, Most);
            float good = RivalLine.Make(gates[which], def.Kind, 0f, 1f, 0f, 1, MountainShape.Height).Time;
            while (rivals.Count > count)
            {
                if (rivals[^1].root) Destroy(rivals[^1].root.gameObject);
                rivals.RemoveAt(rivals.Count - 1);
            }
            while (rivals.Count < count) rivals.Add(new Rival());
            for (int i = 0; i < rivals.Count; i++)
            {
                var r = rivals[i];
                float wanted = best > 0f ? best * OfBest[i] : good * OfGood[i];
                // Never quicker than a very good racer could be, however fast the rider's best is.
                wanted = Mathf.Max(wanted, good * 0.86f);
                r.line = RivalLine.Make(gates[which], def.Kind, Lanes[i], 1f, wanted, which * 31 + i * 7 + 3, MountainShape.Height);
                r.clock = 0f;
                r.aside = r.asideSpeed = r.stroke = 0f;
                if (r.figure) r.figure.Snap();
            }
            drawn = -1;
        }

        void Go()
        {
            going = true;
            waited = 0f;
            for (int i = 0; i < rivals.Count; i++) rivals[i].clock = -Delays[i];
        }

        void Stand()
        {
            going = timed = false;
            ended = -1f;
            foreach (var r in rivals) { r.clock = 0f; if (r.figure) r.figure.Snap(); }
        }

        void Away()
        {
            course = -1;
            going = timed = false;
            foreach (var r in rivals) if (r.root) r.root.gameObject.SetActive(false);
        }

        void Update()
        {
            if (!rider || gates == null) return;
            var place = rider.transform.position;
            var at = new Vector2(place.x, place.z);
            float dt = Time.deltaTime;
            if (timed) since += dt;

            if (!going)
            {
                int near = NearestStart(at, out float distance);
                if (course >= 0 && (near != course || distance > HideBeyond)) Away();
                if (near >= 0 && distance < ShowWithin && near != course) Line(near);
                if (course < 0) return;
                if (Coming(at)) Go();
            }
            else
            {
                for (int i = 0; i < rivals.Count; i++) rivals[i].clock += dt;
                if (!timed && ended < 0f)
                {
                    // They went and the rider thought better of it: back to the start once out of the way.
                    waited += dt;
                    if (waited > 12f) Stand();
                }
                if (ended >= 0f)
                {
                    ended += dt;
                    bool allDown = true;
                    foreach (var r in rivals) allDown &= r.clock > r.line.FinishAt + 4f;
                    float toFinish = (at - gates[course][^1].Centre).magnitude;
                    if (ended > 12f && (allDown && toFinish > 60f || ended > 45f || toFinish > 220f)) { Away(); return; }
                }
            }
            Draw(place, dt);
        }

        int NearestStart(Vector2 at, out float distance)
        {
            int found = -1;
            distance = float.MaxValue;
            for (int i = 0; i < gates.Length; i++)
            {
                float d = (gates[i][0].Centre - at).magnitude;
                if (d < distance) { distance = d; found = i; }
            }
            return found;
        }

        /// <summary>The rider will be over the start line about when the rivals would, if they went now.</summary>
        bool Coming(Vector2 at)
        {
            if (rivals.Count == 0 || (rider.Kind != MoveKind.Ski && rider.Kind != MoveKind.Snowboard)) return false;
            var start = gates[course][0];
            float left = -Vector2.Dot(at - start.Centre, start.Forward);
            if (left < 0f || Mathf.Abs(Vector2.Dot(at - start.Centre, start.Right)) > start.HalfWidth + 4f) return false;
            var v = rider.Body.linearVelocity;
            float speed = Vector2.Dot(new Vector2(v.x, v.z), start.Forward);
            return speed > 1.2f && left / speed <= rivals[0].line.StartAt;
        }

        // ---------- the figures ----------
        void Draw(Vector3 riderAt, float dt)
        {
            var cam = Camera.main;
            var eye = cam ? cam.transform.position : riderAt;
            bool made = false;
            for (int i = 0; i < rivals.Count; i++)
            {
                var r = rivals[i];
                if (!r.figure)
                {
                    // One figure a frame: making four at once would show as a hitch.
                    if (made) continue;
                    made = true;
                    if (!Make(r, i)) return;
                }
                float time = Mathf.Max(0f, r.clock);
                var sample = r.line.Run.SmoothAt(time, out var velocity);
                bool still = !going || r.clock <= 0f || time >= r.line.Run.totalSeconds;
                float speed = still ? 0f : velocity.magnitude;
                var ahead = Quaternion.Euler(0f, sample.heading, 0f);
                KeepClear(r, i, sample.Position, ahead, riderAt, dt);
                var at = sample.Position + ahead * Vector3.right * r.aside;

                float far = (at - eye).sqrMagnitude;
                bool show = far < 420f * 420f;
                if (r.root.gameObject.activeSelf != show) r.root.gameObject.SetActive(show);
                if (!show) continue;
                at.y = far < 130f * 130f ? SnowSurface.HeightAt(at.x, at.z) : MountainShape.Height(at.x, at.z);
                var up = MountainShape.Normal(at.x, at.z);
                // Moving over to pass somebody, the skis point where they go.
                float yaw = sample.heading + Mathf.Atan2(r.asideSpeed, Mathf.Max(3f, speed)) * Mathf.Rad2Deg;
                var way = Vector3.ProjectOnPlane(Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, up);
                var turned = Quaternion.LookRotation(way, up);
                bool first = drawn != course;
                r.root.SetPositionAndRotation(at, first ? turned : Quaternion.Slerp(r.root.rotation, turned, 1f - Mathf.Exp(-14f * dt)));
                r.figure.SetShadows(far < 70f * 70f);
                r.figure.SetFine(far < 22f * 22f);

                bool pushing = !still && speed is > 0.3f and < 6.5f && time < r.line.FinishAt;
                if (pushing) r.stroke = Mathf.Repeat(r.stroke + dt * 1.1f, 1f);
                float fast = Mathf.Clamp01(speed / 7f);
                bool pulling = time > r.line.FinishAt && !still;
                var pose = new PoseInput
                {
                    Skiing = true,
                    Edge = sample.edge,
                    Lean = sample.edge * 40f * fast,
                    CarveL = sample.edge * 0.8f, CarveR = sample.edge * 0.8f,
                    Tuck = pulling || still ? 0f : Mathf.Clamp01(sample.tuck),
                    Brake = pulling ? Mathf.InverseLerp(9f, 2f, speed) * 0.7f : 0f,
                    Push = pushing ? 1f : 0f,
                    PushPhase = r.stroke,
                    Speed = Mathf.InverseLerp(2f, 22f, speed),
                    Still = still ? 1f : 0f,
                    // At the start they look down the course, and at whoever lines up beside them.
                    Look = !going ? Mathf.Sin(Time.time * 0.5f + i * 2.1f) * 32f : 0f
                };
                r.figure.Pose(pose, MoveKind.Ski, dt, first ? 1000f : 11f);
            }
            if (!made) drawn = course;
        }

        bool Make(Rival r, int i)
        {
            if (!crowd) crowd = FindAnyObjectByType<NpcCrowd>(FindObjectsInactive.Include);
            if (!crowd || !crowd.template) return false;
            r.root = new GameObject("Rival " + Names[i]).transform;
            r.root.SetParent(transform, false);
            r.figure = crowd.MakePuppet(r.root, i * 3 + 1);
            r.figure.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            return true;
        }

        /// <summary>Shifts a rival over so that nobody skis through the rider or through each other.</summary>
        void KeepClear(Rival r, int index, Vector3 at, Quaternion ahead, Vector3 riderAt, float dt)
        {
            float wanted = 0f;
            void Avoid(Vector3 other, float room)
            {
                var gap = Quaternion.Inverse(ahead) * (other - at);
                if (Mathf.Abs(gap.z) > 4.5f || Mathf.Abs(gap.y) > 4f) return;
                float side = r.aside - gap.x;       // how far right of them this one is
                if (Mathf.Abs(side) >= room && Mathf.Abs(gap.x) >= room) return;
                float over = gap.x + (side >= 0f ? room : -room);
                if (Mathf.Abs(over) > Mathf.Abs(wanted)) wanted = over;
            }
            Avoid(riderAt, 1.5f);
            for (int i = 0; i < index; i++) if (rivals[i].root && rivals[i].root.gameObject.activeSelf) Avoid(rivals[i].root.position, 1.2f);
            float before = r.aside;
            r.aside = Mathf.MoveTowards(r.aside, Mathf.Clamp(wanted, -3f, 3f), (Mathf.Abs(wanted) > 0.01f ? 3.4f : 1.1f) * dt);
            float now = dt > 1e-4f ? (r.aside - before) / dt : 0f;
            r.asideSpeed = Mathf.Lerp(r.asideSpeed, now, 1f - Mathf.Exp(-8f * dt));
        }
    }
}
