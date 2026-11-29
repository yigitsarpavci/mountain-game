using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Other people on the mountain. They ski and board the runs, stroll about the village,
    /// stop to chat in little groups and sit around. They are scenery: no colliders, so you
    /// pass straight through them, and there is nothing to say to them. They themselves go
    /// round the world's solid things (see ObstacleMap). Each is a single pre-posed mesh,
    /// swapped between poses, so a crowd costs very little.
    /// </summary>
    public class NpcCrowd : MonoBehaviour
    {
        [System.Serializable]
        public class Look
        {
            public Mesh mesh;
            public Material[] materials;
        }

        [System.Serializable]
        public class Wardrobe
        {
            // Poses for one colour of clothes. Turns go from hard left to hard right.
            public Look[] ski, board, walk;
            public Look tuck, plough, stand, standRelaxed, talk, drink, sit, sitDrink, chairSit, chairOpen;
        }

        const float SeeWithin = 650f, MoveWithin = 800f, StrideLength = 1.45f;
        // How much room each needs to get by something, m.
        const float SkierRadius = 0.45f, WalkerRadius = 0.35f, GroupRadius = 1.15f;

        public Wardrobe[] wardrobes;
        public Puppet template;                         // the figure live people are copied from
        public Material[] jackets, trousers, trims;     // one of each per wardrobe colour

        /// <summary>A live figure in one of the crowd's colours.</summary>
        public Puppet MakePuppet(Transform parent, int colour)
        {
            int c = ((colour % jackets.Length) + jackets.Length) % jackets.Length;
            return Puppet.Make(template, parent, c % 2, jackets[c], trousers[c], trims[c]);
        }
        public Transform viewer;
        public Transform[] seats;           // places where someone sits
        public int skiersPerRun = 3, villagers = 24, groups = 4;
        [Range(0f, 0.5f)] public float liftShare = 0.38f;      // how many carriers have someone on

        /// <summary>People riding the lifts.</summary>
        public int OnLifts { get; private set; }

        enum Role { Skier, Walker, Chatter, Sitter }

        class Person
        {
            public Role role;
            public Transform body;
            public MeshFilter filter;
            public MeshRenderer renderer;
            public Wardrobe clothes;
            public Look current;
            public float timer, phase, scale;
            // skiing
            public int piste;
            public bool boarder;
            public float distance, speed, cruise, swing, width, turnPhase, turn, rest, side;
            public int colour;
            public Live live;           // the live figure standing in for them while near, or null
            public bool carries;        // walks about with skis on their back
            public float dodge, stuck;           // the line taken round something, and how long boxed in
            // walking
            public Vector3 target, velocity;
            public float walked, pause, step, headway, patience;
            public int pauseStyle, hand;         // hand: which side they are passing something on
            // snow tracks
            public float lastTrackDist;
            public int lastStep;
        }

        ObstacleMap obstacles;
        FootprintTrail npcTracks;

        /// <summary>Someone on a chair, whose pose follows its safety bar.</summary>
        class ChairRider
        {
            public LiftLine line;
            public int carrier;
            public MeshFilter filter;
            public MeshRenderer renderer;
            public Wardrobe clothes;
            public bool barDown;
        }

        readonly List<ChairRider> chairRiders = new();

        /// <summary>How many of the nearest people are posed live, and how near they must be.</summary>
        public const int LiveFigures = 16;
        const float ComeAlive = 42f, FadeBack = 50f;

        class Live
        {
            public Puppet figure;
            public Person person;
        }

        readonly List<Live> lives = new();
        readonly List<(float range, Person person)> nearest = new();
        float sortDue;

        /// <summary>People being posed live right now.</summary>
        public int Alive
        {
            get
            {
                int count = 0;
                foreach (var live in lives)
                    if (live.person != null) count++;
                return count;
            }
        }

        readonly List<Person> people = new();
        System.Random random;

        public int Count => people.Count;

        float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

        Person Spawn(Role role)
        {
            var go = new GameObject(role.ToString());
            go.transform.SetParent(transform, false);
            int colour = random.Next(wardrobes.Length);
            var person = new Person
            {
                role = role,
                colour = colour,
                carries = random.NextDouble() < 0.25,
                body = go.transform,
                filter = go.AddComponent<MeshFilter>(),
                renderer = go.AddComponent<MeshRenderer>(),
                clothes = wardrobes[colour],
                phase = Range(0f, 100f),
                scale = Range(0.93f, 1.07f)             // nobody is quite the same height
            };
            go.transform.localScale = Vector3.one * person.scale;
            people.Add(person);
            return person;
        }

        static void Wear(Person p, Look look)
        {
            if (p.current == look) return;
            p.current = look;
            p.filter.sharedMesh = look.mesh;
            p.renderer.sharedMaterials = look.materials;
        }

        void Start()
        {
            random = new System.Random(41 + (int)MountainShape.Map.Id);
            var effects = FindAnyObjectByType<SkiEffects>();
            if (effects && effects.trackMaterial)
                npcTracks = new FootprintTrail("Bot Tracks", effects.trackMaterial, 2200, autoFlush: false);

            for (int i = 0; i < MountainShape.Pistes.Length; i++)
            {
                var piste = MountainShape.Pistes[i];
                if (piste.Grade == Grade.Road) continue;
                for (int k = 0; k < skiersPerRun; k++)
                {
                    var p = Spawn(Role.Skier);
                    p.piste = i;
                    p.boarder = random.NextDouble() < 0.3;
                    p.distance = piste.Length * (k + Range(0.1f, 0.9f)) / skiersPerRun;
                    p.cruise = Range(4.5f, 11.5f) * (piste.Grade == Grade.Black ? 0.72f : 1f);
                    p.speed = p.cruise;
                    p.turnPhase = Range(0f, 6.28f);
                    p.swing = Range(11f, 26f);             // metres per radian of the weave
                    p.width = Mathf.Min(piste.HalfWidth - 5f, Range(3f, 11f));
                    p.timer = Range(8f, 60f);              // until they next stop for a breather
                }
            }

            obstacles = NpcSurvey.Gather();

            // Those already sitting come first: others must go round them.
            foreach (var seat in seats)
            {
                var p = Spawn(Role.Sitter);
                p.body.SetPositionAndRotation(seat.position, seat.rotation);
                var hips = seat.position - seat.forward * 0.1f;
                obstacles.Add(Footprint.Circle(Flat(hips), 0.4f));
            }

            // Little groups standing talking, facing each other, each on open ground.
            for (int g = 0; g < groups; g++)
            {
                var centre = ClearStreetPoint(GroupRadius + 0.15f);
                int members = 2 + g % 2;
                for (int i = 0; i < members; i++)
                {
                    var p = Spawn(Role.Chatter);
                    float angle = i * 360f / members + Range(-25f, 25f);
                    var at = centre + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * Range(0.62f, 0.85f);
                    at.y = MountainShape.Height(at.x, at.z);
                    var toward = centre - at;
                    toward.y = 0f;
                    p.body.SetPositionAndRotation(at, Quaternion.LookRotation(toward) * Quaternion.Euler(0f, Range(-18f, 18f), 0f));
                }
                obstacles.Add(Footprint.Circle(Flat(centre), GroupRadius));
            }

            // Walkers set off from different places and head for their own destinations.
            for (int i = 0; i < villagers; i++)
            {
                var p = Spawn(Role.Walker);
                p.body.position = ClearStreetPoint(WalkerRadius + 0.2f);
                NewDestination(p);
                p.cruise = Range(0.75f, 1.3f);
                p.pause = i % 5 == 0 ? Range(2f, 10f) : 0f;
            }

            FillLifts();
        }

        static Vector2 Flat(Vector3 v) => new(v.x, v.z);

        /// <summary>A spot along the street with nothing within some distance of it.</summary>
        Vector3 ClearStreetPoint(float room)
        {
            var at = StreetPoint();
            for (int attempt = 0; attempt < 60 && !obstacles.Free(Flat(at), room); attempt++) at = StreetPoint();
            if (obstacles.Free(Flat(at), room)) return at;
            var moved = obstacles.PushOut(Flat(at), room);
            return MountainShape.OnSnow(moved);
        }

        void NewDestination(Person p)
        {
            p.target = ClearStreetPoint(WalkerRadius + 0.3f);
            p.headway = float.MaxValue;
            p.patience = 0f;
            p.hand = 0;
        }

        /// <summary>
        /// Seats people on some of every lift's carriers: never two carriers in a row, so a
        /// free one is always close behind.
        /// </summary>
        void FillLifts()
        {
            foreach (var line in FindObjectsByType<LiftLine>(FindObjectsInactive.Exclude))
            {
                var kind = MountainShape.Lifts[line.lift].Kind;
                if (kind == LiftKind.RopeTow) continue;
                bool previous = false;
                for (int i = 0; i < line.carriers.Length; i++)
                {
                    bool take = !previous && random.NextDouble() < liftShare * 1.6f && i != line.carriers.Length - 1;
                    previous = take;
                    if (!take) continue;
                    bool towed = LiftLayout.OnSnowAllTheWay(kind);
                    var group = new GameObject("Passengers");
                    group.transform.SetParent(towed ? transform : line.carriers[i], false);
                    int count = towed ? (kind == LiftKind.TBar && random.NextDouble() < 0.4 ? 2 : 1) : random.Next(1, 4);
                    for (int k = 0; k < count; k++)
                    {
                        var clothes = wardrobes[random.Next(wardrobes.Length)];
                        // On a chair the skis stay on the feet; in a cabin they are off.
                        bool chair = kind == LiftKind.Chair;
                        // Until the bar is down their hands are in their laps, not holding it.
                        var open = chair && clothes.chairOpen?.mesh ? clothes.chairOpen : null;
                        var look = towed ? clothes.ski[3] : chair ? open ?? clothes.chairSit : clothes.sit;
                        var person = new GameObject("Passenger");
                        person.transform.SetParent(group.transform, false);
                        float x = NpcSteering.SeatPlace(kind, count, k, Range(-1f, 1f));
                        // Hanging below the grip: on the chair's seat, or on the cabin's rear bench.
                        float drop = towed ? 0f : -LiftLayout.DropFor(kind);
                        person.transform.localPosition = new Vector3(x, drop, 0f);      // the pose itself sits them back on the seat
                        person.transform.localScale = Vector3.one * Range(0.93f, 1.05f);
                        var filter = person.AddComponent<MeshFilter>();
                        var renderer = person.AddComponent<MeshRenderer>();
                        filter.sharedMesh = look.mesh;
                        renderer.sharedMaterials = look.materials;
                        if (open != null)
                            chairRiders.Add(new ChairRider { line = line, carrier = i, filter = filter, renderer = renderer, clothes = clothes });
                        OnLifts++;
                    }
                    line.Occupy(i, group);
                }
            }
        }

        /// <summary>Hands go to the safety bar and boots to its rail only while it is down.</summary>
        void FollowBars()
        {
            foreach (var rider in chairRiders)
            {
                bool down = rider.line.BarLowered(rider.carrier) > 0.75f;
                if (down == rider.barDown) continue;
                rider.barDown = down;
                var look = down ? rider.clothes.chairSit : rider.clothes.chairOpen;
                rider.filter.sharedMesh = look.mesh;
                rider.renderer.sharedMaterials = look.materials;
            }
        }

        /// <summary>A spot along the village street, mostly toward its sides where people stroll.</summary>
        Vector3 StreetPoint()
        {
            var map = MountainShape.Map;
            var turn = Quaternion.Euler(0f, map.VillageYaw, 0f);
            float lane = random.NextDouble() < 0.7 ? Range(2.5f, 8.2f) * (random.NextDouble() < 0.5 ? -1f : 1f) : Range(-2.5f, 2.5f);
            var local = new Vector3(lane, 0f, Range(-44f, 46f));
            var at = new Vector3(map.Village.x, 0f, map.Village.y) + turn * local;
            at.y = MountainShape.Height(at.x, at.z);
            return at;
        }

        /// <summary>Gives the live figures to whoever is nearest, a few times a second.</summary>
        void ShareOutFigures(Vector3 eye)
        {
            if (!template || jackets == null) return;
            nearest.Clear();
            foreach (var p in people)
            {
                float range = (p.body.position - eye).sqrMagnitude;
                float reach = p.live != null ? FadeBack : ComeAlive;
                // Those who have one keep it unless someone is a good deal nearer.
                if (range < reach * reach) nearest.Add((p.live != null ? range * 0.8f : range, p));
            }
            nearest.Sort((a, b) => a.range.CompareTo(b.range));
            int wanted = Mathf.Min(nearest.Count, LiveFigures);
            var chosen = new HashSet<Person>();
            for (int i = 0; i < wanted; i++) chosen.Add(nearest[i].person);
            foreach (var live in lives)
                if (live.person != null && !chosen.Contains(live.person)) Release(live);
            for (int i = 0; i < wanted; i++)
            {
                var person = nearest[i].person;
                if (person.live != null) continue;
                var live = lives.Find(l => l.person == null);
                if (live == null)
                {
                    if (lives.Count >= LiveFigures) break;
                    live = new Live { figure = MakePuppet(transform, person.colour) };
                    lives.Add(live);
                }
                int c = person.colour % jackets.Length;
                live.figure.Dress(c % 2, jackets[c], trousers[c], trims[c]);
                live.figure.gameObject.SetActive(true);
                live.figure.transform.SetParent(person.body, false);
                live.figure.Snap();
                live.person = person;
                person.live = live;
                person.renderer.forceRenderingOff = true;
            }
        }

        void Release(Live live)
        {
            live.person.renderer.forceRenderingOff = false;
            live.person.live = null;
            live.person = null;
            live.figure.transform.SetParent(transform, false);
            live.figure.gameObject.SetActive(false);
        }

        /// <summary>What a person's body is doing this instant.</summary>
        void Animate(Person p, float dt)
        {
            float clock = Time.time + p.phase;
            var pose = new PoseInput();
            var kind = MoveKind.Walk;
            var carry = MoveKind.Walk;
            var prop = Emote.None;
            float ease = 9f;
            switch (p.role)
            {
                case Role.Skier:
                {
                    kind = p.boarder ? MoveKind.Snowboard : MoveKind.Ski;
                    bool resting = p.rest > 0f && p.speed < 1.5f;
                    // Small corrections all the time, on top of the turns.
                    float busy = Mathf.Clamp01(p.speed / 8f);
                    float turn = Mathf.Clamp(p.turn + (Mathf.PerlinNoise(clock * 1.7f, p.phase) - 0.5f) * 0.16f * busy, -1f, 1f);
                    pose.Skiing = true;
                    pose.Board = p.boarder;
                    pose.Edge = turn;
                    pose.Lean = turn * 38f;
                    pose.CarveL = pose.CarveR = turn * 0.75f;
                    pose.Tuck = !p.boarder && Mathf.Abs(turn) < 0.15f && p.speed > p.cruise * 0.98f ? 0.8f
                              : 0.1f + 0.12f * Mathf.PerlinNoise(clock * 0.9f, 3.3f) * busy;
                    pose.Brake = resting && !p.boarder ? 0.7f : 0f;
                    pose.Push = !resting && p.speed < 2.5f && !p.boarder ? 1f : 0f;
                    pose.PushPhase = Mathf.Repeat(clock * 0.9f, 1f);
                    ease = 7f;
                    break;
                }
                case Role.Walker:
                {
                    float speed = p.velocity.magnitude;
                    p.step = Puppet.Stride(p.step, speed * dt / p.scale);
                    pose.Walk = Mathf.InverseLerp(0.1f, 1f, speed) * 0.95f;
                    pose.WalkPhase = p.step;
                    if (speed < 0.1f)
                    {
                        pose.Edge = (Mathf.PerlinNoise(clock * 0.25f, p.phase) - 0.5f) * 0.5f;      // shifting their weight
                        if (p.pauseStyle == 1)
                        {
                            pose.Hold = 1f;
                            pose.Sip = EmoteInfo.Raise(clock % 4.2f);
                            prop = Emote.HotDrink;
                        }
                    }
                    if (p.carries && prop == Emote.None) carry = MoveKind.Ski;
                    break;
                }
                case Role.Chatter:
                {
                    float beat = Mathf.PerlinNoise(clock * 0.32f, p.phase);
                    pose.Edge = (Mathf.PerlinNoise(clock * 0.2f, p.phase + 4f) - 0.5f) * 0.55f;
                    if (beat > 0.52f)
                    {
                        // Talking with their hands.
                        pose.Hold = 0.55f + 0.3f * Mathf.PerlinNoise(clock * 1.6f, 1.2f);
                        pose.Sip = 0.12f + 0.3f * Mathf.PerlinNoise(clock * 2.3f, 7.7f);
                    }
                    ease = 6f;
                    break;
                }
                default:
                {
                    pose.Sit = 1f;
                    float beat = clock % (9f + p.phase % 6f);
                    if (beat < 4.2f)
                    {
                        pose.Hold = 1f;
                        pose.Sip = EmoteInfo.Raise(beat);
                        prop = Emote.HotDrink;
                    }
                    break;
                }
            }
            p.live.figure.Hold(carry, true, prop);
            p.live.figure.Pose(pose, kind, dt, ease);
        }

        void LateUpdate()
        {
            if (!viewer) return;
            float dt = Time.deltaTime;
            foreach (var live in lives)
                if (live.person != null) Animate(live.person, dt);
        }

        void OnDestroy() => npcTracks?.Destroy();

        void Update()
        {
            if (!viewer) return;
            float dt = Time.deltaTime;
            var eye = viewer.position;
            FollowBars();
            sortDue -= dt;
            if (sortDue <= 0f)
            {
                sortDue = 0.3f;
                ShareOutFigures(eye);
            }
            foreach (var p in people)
            {
                if (p.role == Role.Skier) { Ski(p, dt, eye); continue; }
                bool seen = (p.body.position - eye).sqrMagnitude < SeeWithin * SeeWithin;
                p.renderer.enabled = seen;
                if (!seen) continue;
                float clock = Time.time + p.phase;
                if (p.role == Role.Walker) Stroll(p, dt, eye, clock);
                else if (p.role == Role.Chatter)
                {
                    // They take turns to talk; the others stand easy.
                    float beat = Mathf.PerlinNoise(clock * 0.32f, p.phase);
                    bool gesture = beat > 0.56f && Mathf.Repeat(clock * 1.3f, 1f) < 0.62f;
                    Wear(p, gesture ? p.clothes.talk : beat < 0.4f ? p.clothes.standRelaxed : p.clothes.stand);
                }
                else
                {
                    // Sitting, now and then raising a drink.
                    Wear(p, Mathf.Repeat(clock, 9f + p.phase % 6f) < 1.7f ? p.clothes.sitDrink : p.clothes.sit);
                }
            }
            npcTracks?.Flush();
        }

        void Ski(Person p, float dt, Vector3 eye)
        {
            var piste = MountainShape.Pistes[p.piste];

            // Now and then someone pulls over for a rest, then sets off again.
            p.timer -= dt;
            if (p.timer <= 0f)
            {
                if (p.rest > 0f) { p.rest = 0f; p.timer = Range(25f, 80f); }
                else { p.rest = Range(3f, 9f); p.timer = p.rest; }
            }
            bool resting = p.rest > 0f;
            // Speed drifts with the terrain and the mood, and takes time to change.
            float wanted = resting ? 0f : p.cruise * (0.75f + 0.5f * Mathf.PerlinNoise(Time.time * 0.09f + p.phase, 1.7f));
            p.speed = Mathf.MoveTowards(p.speed, wanted, (resting ? 3.5f : 1.6f) * dt);
            if (p.stuck <= 0f) p.distance += p.speed * dt;
            if (p.distance > piste.Length - 8f) p.distance = 6f;       // back to the top

            var centre = piste.PointAt(p.distance);
            float dx = centre.x - eye.x, dz = centre.y - eye.z, range = dx * dx + dz * dz;
            p.renderer.enabled = range < SeeWithin * SeeWithin;
            if (range > MoveWithin * MoveWithin) return;

            // Linked turns of uneven size: a weave whose width and rhythm wander.
            p.turnPhase += p.speed * dt / p.swing * (0.8f + 0.4f * Mathf.PerlinNoise(p.phase, p.distance * 0.02f));
            float reach = p.width * (0.5f + 0.8f * Mathf.PerlinNoise(p.distance * 0.013f, p.phase + 3f));
            float wantedSide = resting ? Mathf.Sign(Mathf.Sin(p.turnPhase) + 0.01f) * Mathf.Min(piste.HalfWidth - 3f, p.width + 5f)
                                       : Mathf.Sin(p.turnPhase) * reach;
            float previous = p.side;
            // Looking ahead, they leave that line early enough to pass whatever stands on it.
            float sight = Mathf.Clamp(p.speed * 1.8f, 5f, 18f);
            p.dodge = NpcSteering.PassSide(obstacles, piste, p.distance, p.side, wantedSide, p.dodge,
                                           p.speed, sight, SkierRadius, out float free);
            // With no clear way through they check their speed, which also lets them turn harder.
            if (free < sight) p.speed = Mathf.MoveTowards(p.speed, Mathf.Min(p.speed, 1f + free * 0.5f), 7f * dt);
            if (free < 1.2f)
            {
                p.stuck += dt;
                if (p.stuck > 2.5f)
                {
                    // Boxed in for good: they start again, higher up or a little further on.
                    p.distance = p.distance > 40f ? 6f : p.distance + 25f;
                    p.side = p.dodge = 0f;
                    p.stuck = 0f;
                }
            }
            else p.stuck = 0f;
            if (free > 0.3f) p.side = Mathf.MoveTowards(p.side, p.dodge, NpcSteering.SideSpeed(p.speed) * dt);
            float slope = p.speed > 0.4f ? (p.side - previous) / Mathf.Max(1e-4f, p.speed * dt) : 0f;

            var d = piste.DirectionAt(p.distance);
            var across = new Vector2(d.y, -d.x);
            var at = centre + across * p.side;
            var heading = (d + across * slope).normalized;
            // Stopped skiers stand across the slope so as not to slide.
            if (p.speed < 1.2f) heading = Vector2.Lerp(across * Mathf.Sign(p.side + 0.01f), heading, p.speed / 1.2f).normalized;
            var position = new Vector3(at.x, MountainShape.Height(at.x, at.y), at.y);
            var normal = MountainShape.Normal(at.x, at.y, 1f);
            var forward = Vector3.ProjectOnPlane(new Vector3(heading.x, 0f, heading.y), normal);

            float sharpness = resting ? 0f : -Mathf.Sin(p.turnPhase) * Mathf.Clamp01(p.speed / 6f);
            p.turn = Mathf.Lerp(p.turn, sharpness, 1f - Mathf.Exp(-5f * dt));
            var rotation = Quaternion.LookRotation(forward, normal) * Quaternion.Euler(0f, 0f, -p.turn * 9f);
            p.body.SetPositionAndRotation(position, Quaternion.Slerp(p.body.rotation, rotation, 1f - Mathf.Exp(-9f * dt)));

            var set = p.boarder ? p.clothes.board : p.clothes.ski;
            Look look = resting && p.speed < 0.5f ? (p.boarder ? set[set.Length / 2] : p.clothes.plough)
                      : !p.boarder && Mathf.Abs(p.turn) < 0.12f && p.speed > p.cruise * 0.98f ? p.clothes.tuck
                      : set[Mathf.Clamp(Mathf.RoundToInt((p.turn * 0.5f + 0.5f) * (set.Length - 1)), 0, set.Length - 1)];
            Wear(p, look);

            // Leave twin ski tracks or a snowboard carve mark behind nearby skiing bots.
            if (npcTracks != null && range < 140f * 140f && p.speed > 1.2f && Mathf.Abs(p.distance - p.lastTrackDist) >= 0.72f)
            {
                p.lastTrackDist = p.distance;
                if (p.boarder)
                {
                    npcTracks.Stamp(position, forward, normal, 1.45f, 3.3f);
                }
                else
                {
                    var right = Vector3.Cross(normal, forward).normalized * (0.17f * p.scale);
                    npcTracks.Stamp(position - right, forward, normal, 0.58f, 3.1f);
                    npcTracks.Stamp(position + right, forward, normal, 0.58f, 3.1f);
                }
            }
        }

        void Stroll(Person p, float dt, Vector3 eye, float clock)
        {
            if (p.pause > 0f)
            {
                p.pause -= dt;
                p.velocity = Vector3.zero;
                Wear(p, p.pauseStyle == 1 ? (Mathf.Repeat(clock, 6f) < 1.8f ? p.clothes.drink : p.clothes.standRelaxed)
                        : Mathf.Repeat(clock, 7f) < 3.5f ? p.clothes.stand : p.clothes.standRelaxed);
                return;
            }

            var to = p.target - p.body.position;
            to.y = 0f;
            float left = to.magnitude;
            // Anyone getting nowhere for a while thinks of somewhere else to go.
            p.patience += dt;
            if (left < p.headway - 0.5f) { p.headway = left; p.patience = 0f; }
            if (p.patience > 7f)
            {
                NewDestination(p);
                return;
            }
            if (left < 0.9f)
            {
                NewDestination(p);
                if (random.NextDouble() < 0.4)
                {
                    p.pause = Range(2.5f, 12f);
                    p.pauseStyle = random.Next(3);
                }
                return;
            }

            var direction = to.normalized;
            // Step round the player, as anyone would, though nothing would stop them.
            var away = p.body.position - eye;
            away.y = 0f;
            float close = away.magnitude;
            if (close < 1.8f && close > 0.01f) direction = (direction + away.normalized * ((1.8f - close) * 1.3f)).normalized;

            // They ease into their stride and turn gradually, drifting a little as they go.
            var drift = Quaternion.Euler(0f, (Mathf.PerlinNoise(clock * 0.21f, p.phase) - 0.5f) * 36f, 0f);
            var meant = drift * direction;
            // Then they find the way round whatever is just ahead.
            var from = Flat(p.body.position);
            var clear = NpcSteering.Around(obstacles, from, Flat(meant), Mathf.Min(1.7f, left), WalkerRadius, ref p.hand);
            var desired = new Vector3(clear.x, 0f, clear.y) * p.cruise;
            p.velocity = Vector3.MoveTowards(p.velocity, desired, (p.hand != 0 ? 3.5f : 1.6f) * dt);
            var next = p.body.position + p.velocity * dt;
            // And whatever their stride would carry them into stops them.
            var stepped = Flat(next);
            var held = obstacles.PushOut(stepped, WalkerRadius * 0.85f);
            var shove = new Vector3(held.x - stepped.x, 0f, held.y - stepped.y);
            if (shove.sqrMagnitude > 1e-8f)
            {
                next += shove;
                var out_ = shove.normalized;
                p.velocity -= out_ * Mathf.Min(0f, Vector3.Dot(p.velocity, out_));
            }
            next.y = MountainShape.Height(next.x, next.z);
            p.body.position = next;
            if (p.velocity.sqrMagnitude > 0.04f)
                p.body.rotation = Quaternion.RotateTowards(p.body.rotation, Quaternion.LookRotation(p.velocity), 160f * dt);

            // The legs follow the distance covered, so feet do not skate.
            p.walked += p.velocity.magnitude * dt / (StrideLength * p.scale);
            var frames = p.clothes.walk;
            Wear(p, frames[(int)(Mathf.Repeat(p.walked, 1f) * frames.Length) % frames.Length]);

            // Stamp alternating left/right boot prints into the snow for nearby walking bots.
            int stepIndex = Mathf.FloorToInt(p.walked * 2f);
            if (stepIndex != p.lastStep)
            {
                p.lastStep = stepIndex;
                if (npcTracks != null && (next - eye).sqrMagnitude < 95f * 95f && p.velocity.sqrMagnitude > 0.09f)
                {
                    var norm = MountainShape.Normal(next.x, next.z, 1f);
                    var dir = p.velocity.normalized;
                    var side = Vector3.Cross(norm, dir).normalized * ((stepIndex & 1) == 0 ? -0.14f : 0.14f) * p.scale;
                    npcTracks.Stamp(next + side, dir, norm, 1f, 1f);
                }
            }
        }
    }
}
