using Unity.Jobs;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain
{
    /// <summary>
    /// Other people on the mountain. They ski and board the runs, stroll about the village,
    /// stop to chat in little groups and sit around. They are scenery: no colliders, so you
    /// pass straight through them, and there is nothing to say to them. They themselves go
    /// round the world's solid things (see ObstacleMap). Each is a single pre-posed mesh,
    /// swapped between poses, so a crowd costs very little.
    /// </summary>
    public partial class NpcCrowd : MonoBehaviour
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
            public Look tuck, plough, stand, standRelaxed, talk, drink, sit, sitDrink, chairSit, chairOpen, drag, platter, rope;
        }

        // How far off people are still drawn, and how near they must be to cast shadows, m.
        const float SkierSeen = 420f, AfootSeen = 260f;
        /// <summary>Within this squared range of the viewer skiers stand on the real snow collider; farther out the cheap formula does.</summary>
        const float RealSnowRange = 160f * 160f;
        static float GroundNear(Vector2 at, float rangeSq) => rangeSq < RealSnowRange ? SnowSurface.HeightAt(at.x, at.y) : MountainShape.Height(at.x, at.y);
        // People's shadows: out to where one is still plain to see (at 32 m they came and went
        // in plain view, from a lift or the helicopter above all), let go a little further out.
        const float ShadowWithin = 70f, ShadowLetGo = 78f;
        // Beyond these a skier no longer looks out for obstacles, or only every few frames.
        const float SteerWithin = 420f, SteerOftenWithin = 120f;
        // Skiers further off than this (past where any is drawn) are moved only every few frames.
        const float CoarseBeyond = 470f;
        const int CoarseEvery = 4;
        // A mountainside away nobody could tell: fewer looks still.
        const float CoarserBeyond = 1000f;
        const int CoarserEvery = 16;
        // Nobody starts off within these of where the player does, m.
        const float StartClearAfoot = 6f, StartClearSkiing = 30f;
        // How much room each needs to get by something, m.
        const float SkierRadius = 0.45f, WalkerRadius = 0.35f, GroupRadius = 1.15f;
        // How near a lift's gate counts as in its queue, m; how long someone is held back near
        // it before stepping round whoever stands there, s; how fast they shuffle out to the
        // loading line, m/s.
        const float QueueReach = 2.5f, BlockedWait = 8f, BoardPace = 1.6f;
        // The fastest anyone of the crowd skis, m/s (about 60 km/h): quick, but not racing.
        const float FastestSkier = 16.5f;

        /// <summary>Where people wait for each lift at its foot, flat on the map, and whose gate it is.</summary>
        readonly List<Vector2> liftGates = new();
        readonly List<LiftLine> gateLines = new();

        public Wardrobe[] wardrobes;
        public Puppet template;                         // the figure live people are copied from
        public Material[] jackets, trousers, trims;     // one of each per wardrobe colour

        /// <summary>A live figure in one of the crowd's colours.</summary>
        public Puppet MakePuppet(Transform parent, int colour)
        {
            // The same as the frozen wardrobes: figure by colour % 2, clothes by colour / 2.
            int w = Mathf.Abs(colour);
            int c = (w / 2) % jackets.Length;
            return Puppet.Make(template, parent, w % 2, jackets[c], trousers[c], trims[c]);
        }
        public Transform viewer;
        public Transform[] seats;           // places where someone sits
        public int skiersPerRun = 3, villagers = 24, groups = 4;
        [Range(0f, 0.5f)] public float liftShare = 0.38f;      // how many carriers have someone on

        /// <summary>People riding the lifts.</summary>
        public int OnLifts { get; private set; }

        enum Role { Skier, Walker, Chatter, Sitter, Towed, LiftRider }

        class Person
        {
            public Role role;
            public Transform body;
            public MeshFilter filter;
            public MeshRenderer renderer;
            public Wardrobe clothes;
            public Look current;
            public float timer, phase, scale;
            public int slot;                // their place in the list of positions they are part of
            public float style;             // how hard they lean into things
            public Vector2 at;              // where they are, flat on the map
            // skiing
            public int piste;
            public bool boarder;
            public float distance, speed, cruise, swing, width, turnPhase, turn, rest, side;
            public float drift, advance;        // how fast they really go to the side, and down the run
            public bool stopping, bending;      // pulling up; taking another line than the one they wanted
            // The baked pose shown from a way off: which turn pose, how long it has been held,
            // and whether they are tucked or ploughing (each held a little past where it begins).
            public float course, courseRate;    // which way they go, radians right of straight down, and how fast that changes
            public Vector2 way;         // the way they really went, eased: their skis point along it
            public float sideSpeed;     // m/s across the run, eased so that nobody changes direction in one frame
            public int poseIndex = -1;
            public float poseHeld;
            public bool tucked, wedged;
            public int pull, across;            // the side they pull up on, and which way they stand across
            public int colour;
            public Live live;           // the live figure standing in for them while near, or null
            public bool carries;        // walks about with skis on their back
            public float dodge, stuck;           // the line taken round something, and how long boxed in
            public float free, sight;            // how far that line is clear, and how far they looked
            public bool away;                    // between runs: not on the mountain for the moment
            // 0 a nervous beginner (slow, wide skidded traverses, many stops), 1 an expert
            // (fast, round carved turns, quiet upper body). Picked once, so each keeps a character.
            public float skill = 0.5f;
            public float steep;                  // how steep the snow under them was at the last look, 0 flat
            // walking
            public Vector3 target, velocity;
            public float walked, pause, headway, patience;
            public float gait;                  // how fast their legs are going: the ground they really cover
            public int hand;                    // hand: which side they are passing something on
            public int seed;                     // for the moments at which they do things
            public Quaternion home;              // which way someone chatting stands
            // what they are about (see NpcCrowd.Life)
            public Errand errand;
            public Haunt place;
            public bool arrived;
            public float errandLeft, sat;        // sat: 0 on their feet, 1 settled on a seat
            public Emote holding;                // food or a drink they are carrying about
            public Vector3? cupRest;             // sitting at a table: where their cup stands on it
            public float holdLeft, greeted, waving;
            public Person leader, friend, follower;     // walking beside; skiing after
            public float reaching, waited, lingered;    // skiing: getting to the edge, since waiting, at the foot
            public bool leaving;                 // skating off to the lift at the foot of the run
            public Vector2 exit;
            // boarding a lift at the foot of the run (see NpcCrowd.Boarding)
            public LiftLine exitLine;            // the lift whose gate they make for, or null
            public int boardCarrier = -1;        // the carrier they are stepping out to take
            public float queued, seatJitter, boardBy;   // held near the gate; where on the seat; time to get on in
            public Vector2 boardSpot;            // where on the loading line they stand
            // snow tracks
            public Vector3 lastTrackPos;         // where the last ski/board mark ended (world)
            public CrowdTracks.Line lineL, lineR;
            public bool trackOn;                 // a line is being laid; off after a jump, hide or respawn
            public int lastStep;
            public LiftKind liftKind;
            public LiftLine liftLine;
            public int carrier;
            public bool wasHidden;
        }

        ObstacleMap obstacles;
        FootprintTrail npcTracks;           // boot prints
        CrowdTracks skiLines;               // grooves of skis and boards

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
        public const int LiveFigures = 22;
        const float FineWithin = 13f;           // m: nearer than this the small parts are drawn
        const float ComeAlive = 42f, FadeBack = 50f;
        const float LiftComeAlive = 32f, LiftFadeBack = 40f;

        class Live
        {
            public Puppet figure;
            public Person person;
            public bool fresh;              // just given to someone: pose at once
            public int wears = -1;          // which of the crowd's outfits it has on
            public int every = 1;           // posed every so many frames: less often further off
            public float waited;            // time since last posed, s
        }

        readonly List<Live> lives = new();
        readonly List<(float range, Person person)> nearest = new();
        readonly HashSet<Person> chosen = new();
        static readonly System.Comparison<(float range, Person person)> Nearer = (a, b) => a.range.CompareTo(b.range);
        float sortDue;

        // Where everyone is, for keeping their distance. The player comes first in both lists;
        // then those on skis (with how they are moving), or those walking and standing about;
        // grounded online friends are appended dynamically in Watch().
        readonly PointGrid sliding = new(), afoot = new(), goals = new();
        readonly List<Vector2> motion = new();
        int baseSliding, baseAfoot, walkerOffset;
        Vector2 playerAt;
        bool playerKnown;
        Camera view;
        Sight sight;
        System.Func<Vector2> streetSample;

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

        Vector3 sight3, looking;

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
                scale = Range(0.92f, 1.07f),            // nobody is quite the same height
                style = Range(0.7f, 1.15f),
                seed = people.Count * 13 + 5
            };
            float build = person.scale * Range(0.95f, 1.05f);       // or the same build
            go.transform.localScale = new Vector3(build, person.scale, build);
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

        VillageSite town;         // the village whose street is alive: the one nearest to the player
        MapDefinition builtFor;   // the map these skiers' piste indices belong to

        void Start()
        {
            builtFor = MountainShape.Map;
            town = builtFor.SiteNear(viewer ? Flat(viewer.position) : builtFor.Village);
            random = new System.Random(41 + (int)MountainShape.Map.Id);
            streetSample = () => Flat(StreetPoint());
            var effects = FindAnyObjectByType<SkiEffects>();
            if (effects && effects.trackMaterial)
            {
                npcTracks = new FootprintTrail("Bot Tracks", effects.trackMaterial, 1600, autoFlush: false);
                skiLines = new CrowdTracks("Bot Ski Lines", effects.trackMaterial);
            }

            obstacles = NpcSurvey.Gather();
            var home = MountainShape.Map.Spawn;
            var player = viewer ? Flat(viewer.position) : home;
            sliding.Add(player);
            motion.Add(Vector2.zero);
            afoot.Add(player);

            for (int i = 0; i < MountainShape.Pistes.Length; i++)
            {
                var piste = MountainShape.Pistes[i];
                if (piste.Grade == Grade.Road) continue;
                for (int k = 0; k < skiersPerRun; k++)
                {
                    var p = Spawn(Role.Skier);
                    p.piste = i;
                    p.boarder = random.NextDouble() < 0.3;
                    // Spread down the run. Many runs meet at the top, so each also looks out
                    // for the skiers on the others, and none starts beside the player.
                    float distance = piste.Length * (k + Range(0.1f, 0.9f)) / skiersPerRun;
                    for (int attempt = 0; attempt < 40; attempt++)
                    {
                        var tried = piste.PointAt(distance);
                        if (distance > 25f && NpcSpacing.Clear(tried, sliding, NpcSpacing.RestartGap)
                            && (tried - home).sqrMagnitude > StartClearSkiing * StartClearSkiing
                            && (tried - player).sqrMagnitude > StartClearSkiing * StartClearSkiing
                            && obstacles.Free(tried, 1f)) break;
                        distance = Range(25f, piste.Length - 30f);
                    }
                    p.distance = distance;
                    // Most are middling; few are true beginners or experts.
                    p.skill = (Range(0f, 1f) + Range(0f, 1f)) * 0.5f;
                    p.cruise = Mathf.Lerp(4.5f, 11.5f, p.skill) * Range(0.88f, 1.12f) * (piste.Grade == Grade.Black ? 0.72f : 1f);
                    p.speed = p.cruise;
                    p.turnPhase = Range(0f, 6.28f);
                    // Metres per radian of the weave: experts link longer, rounder turns.
                    p.swing = Mathf.Lerp(10f, 22f, p.skill) * Range(0.85f, 1.2f);
                    // Beginners sweep wide across the run; experts keep nearer the fall line.
                    p.width = Mathf.Min(piste.HalfWidth - 5f, Mathf.Lerp(Range(6f, 11f), Range(3f, 8f), p.skill));
                    p.style = Mathf.Lerp(0.72f, 1.15f, p.skill) * Range(0.92f, 1.08f);
                    p.timer = Range(20f, 120f) * RestEvery(p);     // until they next stop for a breather
                    // Some ski with a friend, following their line and stopping where they stop.
                    var before = people.Count > 1 ? people[people.Count - 2] : null;
                    if (k % 2 == 1 && before != null && before.role == Role.Skier && before.piste == i && random.NextDouble() < 0.75)
                    {
                        float behind = Mathf.Max(25f, before.distance - Range(7f, 13f));
                        var tried = piste.PointAt(behind);
                        if (NpcSpacing.Clear(tried, sliding, NpcSpacing.RestartGap) && obstacles.Free(tried, 1f))
                        {
                            distance = p.distance = behind;
                            p.friend = before;
                            before.follower = p;
                            p.cruise = before.cruise * 1.08f;
                            p.swing = before.swing;
                            // Friends ski much alike, though never quite the same.
                            p.skill = Mathf.Clamp01(before.skill + Range(-0.08f, 0.08f));
                            p.style = before.style * Range(0.95f, 1.05f);
                        }
                    }
                    p.slot = sliding.Count;
                    sliding.Add(piste.PointAt(distance));
                    motion.Add(Vector2.zero);
                    // Put where they belong at once: nobody waits at the middle of the world.
                    Place(p);
                }
            }
            baseSliding = sliding.Count;

            // Those already sitting come first: others must go round them.
            if (seats != null)
            foreach (var seat in seats)
            {
                var p = Spawn(Role.Sitter);
                p.body.SetPositionAndRotation(seat.position, seat.rotation);
                // At a café table their cup stands on it in front of them and is lifted from there.
                var onTable = seat.position + seat.forward * 0.5f;
                if (Physics.Raycast(onTable + Vector3.up * 1.5f, Vector3.down, out var top, 1.2f, ~0, QueryTriggerInteraction.Ignore)
                    && top.collider.name == "Table")
                    p.cupRest = new Vector3(onTable.x, seat.position.y + 0.775f + 0.053f, onTable.z) + seat.right * (p.seed % 2 == 0 ? 0.1f : -0.1f);
                p.at = Flat(seat.position);
                var hips = seat.position - seat.forward * 0.1f;
                obstacles.Add(Footprint.Circle(Flat(hips), 0.4f));
            }

            // Little groups standing talking, facing each other, each on open ground, in every village.
            var here = town;
            for (int g = 0; g < groups * builtFor.Sites.Length; g++)
            {
                town = builtFor.Sites[g % builtFor.Sites.Length];
                var middle = NpcSpacing.Spread(streetSample, obstacles, GroupRadius + 0.15f, afoot.Points, GroupRadius + 1.4f,
                                               keepAway: home, keepRadius: StartClearAfoot);
                var centre = SnowSurface.OnSnow(middle);
                int members = 2 + g % 2;
                float first = Range(0f, 360f);
                for (int i = 0; i < members; i++)
                {
                    var p = Spawn(Role.Chatter);
                    float angle = first + i * 360f / members + Range(-14f, 14f);
                    var at = centre + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * Range(0.68f, 0.88f);
                    at.y = SnowSurface.HeightAt(at.x, at.z);
                    var toward = centre - at;
                    toward.y = 0f;
                    p.body.SetPositionAndRotation(at, Quaternion.LookRotation(toward) * Quaternion.Euler(0f, Range(-18f, 18f), 0f));
                    p.at = Flat(at);
                    p.home = p.body.rotation;
                    p.slot = afoot.Count;
                    afoot.Add(p.at);
                    Wear(p, p.clothes.stand);
                }
                obstacles.Add(Footprint.Circle(middle, GroupRadius));
            }

            town = here;
            // Walkers set off from different places and head for their own destinations.
            walkerOffset = afoot.Count;
            for (int i = 0; i < villagers; i++)
            {
                var p = Spawn(Role.Walker);
                p.at = NpcSpacing.Spread(streetSample, obstacles, WalkerRadius + 0.2f, afoot.Points, NpcSpacing.WalkerGap * 2f,
                                         keepAway: home, keepRadius: StartClearAfoot);
                p.slot = afoot.Count;
                afoot.Add(p.at);
                goals.Add(p.at);
            }
            baseAfoot = afoot.Count;
            foreach (var p in people)
            {
                if (p.role != Role.Walker) continue;
                NewDestination(p);
                var way = p.target - SnowSurface.OnSnow(p.at);
                way.y = 0f;
                var facing = way.sqrMagnitude > 0.01f ? Quaternion.LookRotation(way) : Quaternion.Euler(0f, Range(0f, 360f), 0f);
                p.body.SetPositionAndRotation(SnowSurface.OnSnow(p.at), facing);
                p.cruise = Range(0.65f, 1.4f);
                p.pause = random.NextDouble() < 0.2 ? Range(2f, 10f) : 0f;
                // No two are at the same point of their stride.
                p.walked = Range(0f, 1f);
                p.lastStep = Mathf.FloorToInt(p.walked * 2f);
                Wear(p, p.clothes.stand);
            }

            FindHaunts();
            // Some are out together, two by two.
            Person previous = null;
            int walker = 0;
            foreach (var p in people)
            {
                if (p.role != Role.Walker) continue;
                if (walker++ % 4 == 1 && previous != null && (p.at - previous.at).sqrMagnitude < 30f * 30f)
                {
                    p.leader = previous;
                    p.pause = 0f;
                    p.carries = previous.carries;
                }
                previous = p;
            }
            FillLifts();
        }

        /// <summary>Stands a skier on their run at once, facing down it.</summary>
        void Place(Person p)
        {
            var piste = MountainShape.Pistes[p.piste];
            p.drift = p.advance = 0f;
            p.across = 0;
            p.stopping = p.bending = false;
            p.free = p.sight = 0f;               // look again at once
            p.at = NpcSpacing.OnRun(piste, p.distance, p.side);
            sliding[p.slot] = p.at;
            var d = NpcSpacing.Downhill(piste, p.distance);
            var normal = MountainShape.Normal(p.at.x, p.at.y, 1f);
            p.body.SetPositionAndRotation(SnowSurface.OnSnow(p.at),
                Quaternion.LookRotation(Vector3.ProjectOnPlane(new Vector3(d.x, 0f, d.y), normal), normal));
            var set = p.boarder ? p.clothes.board : p.clothes.ski;
            Wear(p, set[random.Next(2, set.Length - 2)]);
        }

        static Vector2 Flat(Vector3 v) => new(v.x, v.z);

        /// <summary>
        /// Which way a skier means to go just now, in radians right of straight down, and how many metres of going one radian
        /// of the weave takes. Experts round smoothly from arc to arc; beginners cross the slope a while between turns.
        /// </summary>
        static float Course(Person p, float glide, out float perRadian)
        {
            float radius = Mathf.Max(p.swing * (p.boarder ? 0.95f : 0.8f), p.speed * p.speed / Mathf.Lerp(2.6f, 4.4f, p.skill));
            float uneven = 0.75f + 0.5f * Mathf.PerlinNoise(p.phase, p.distance * 0.02f);
            float swing = Mathf.Lerp(1.05f, 0.72f, p.skill) * (0.7f + 0.6f * Mathf.PerlinNoise(p.distance * 0.013f, p.phase + 3f));
            // Not so wide that the run could not hold it.
            swing = Mathf.Min(swing, Mathf.Sqrt(p.width / (0.8f * radius))) * (1f - 0.8f * glide);
            perRadian = Mathf.Max(6f, radius * Mathf.Max(swing, 0.45f) * uneven * 1.15f);
            float s = Mathf.Sin(p.turnPhase);
            float held = s * (1.35f - 0.35f * s * s);       // longer out at the sides, quicker through the middle
            return swing * Mathf.Lerp(held, s, p.skill * 1.4f);
        }

        /// <summary>How much of a snowplough a skier still uses at low speed, 0..1 (only the least able).</summary>
        static float Ploughs(Person p) => Mathf.InverseLerp(0.3f, 0.1f, p.skill);

        /// <summary>Beginners stop for a breather more often, and for longer, than experts.</summary>
        static float RestEvery(Person p) => Mathf.Lerp(0.6f, 1.3f, p.skill);
        static float RestFor(Person p) => Mathf.Lerp(1.4f, 0.8f, p.skill);

        /// <summary>The player has gone over to the other village: the people in the street are there now.</summary>
        void MoveTown(VillageSite to)
        {
            town = to;
            FindHaunts();
            foreach (var p in people)
            {
                if (p.role != Role.Walker) continue;
                DropErrand(p);
                p.holding = Emote.None;
                p.holdLeft = 0f;
                p.velocity = Vector3.zero;
                p.gait = 0f;
                p.at = NpcSpacing.Spread(streetSample, obstacles, WalkerRadius + 0.2f, afoot.Points, NpcSpacing.WalkerGap * 2f, self: p.slot);
                afoot[p.slot] = p.at;
                p.body.position = SnowSurface.OnSnow(p.at);
            }
            foreach (var p in people)
                if (p.role == Role.Walker) { NewDestination(p); p.pause = Range(0f, 4f); }
        }

        void NewDestination(Person p)
        {
            if (p.errand != Errand.None) DropErrand(p);
            // Somewhere open that no one else is making for or standing about at.
            int mine = p.slot - walkerOffset;     // walkers start at walkerOffset in "afoot"
            var goal = NpcSpacing.Spread(streetSample, obstacles, WalkerRadius + 0.3f, goals.Points, 1.8f, self: mine);
            goals[mine] = goal;
            p.target = SnowSurface.OnSnow(goal);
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
                // Skiers done with a run queue here, outside the fence, as the player does.
                liftGates.Add(Flat(LiftSystem.Gate(line, false)));
                gateLines.Add(line);
                bool previous = false;
                for (int i = 0; i < line.carriers.Length; i++)
                {
                    bool take = !previous && random.NextDouble() < liftShare * 1.6f && i != line.carriers.Length - 1;
                    previous = take;
                    if (!take) continue;
                    bool towed = LiftLayout.OnSnowAllTheWay(kind);
                    var group = PassengerGroup(line, i, towed);
                    int count = towed ? (kind == LiftKind.TBar && random.NextDouble() < 0.4 ? 2 : 1) : random.Next(1, 4);
                    for (int k = 0; k < count; k++)
                        AddPassenger(line, i, group.transform, count, k, random.Next(wardrobes.Length), float.NaN);
                    line.Occupy(i, group);       // the lift sees to how far off they are drawn
                }
            }
        }

        /// <summary>What holds a carrier's passengers: the carrier itself, or for a drag lift a group the lift moves.</summary>
        GameObject PassengerGroup(LiftLine line, int carrier, bool towed)
        {
            var group = new GameObject("Passengers");
            group.transform.SetParent(towed ? transform : line.carriers[carrier], false);
            // A towed pair is out of sight until the lift has put them on its track.
            if (towed) group.SetActive(false);
            return group;
        }

        /// <summary>
        /// Puts the k-th of some passengers on a carrier, in one of the crowd's colours. "Jitter"
        /// (-1..1) places someone alone along the seat; NaN picks it at random.
        /// </summary>
        Person AddPassenger(LiftLine line, int carrier, Transform group, int count, int k, int colour, float jitter)
        {
            var kind = line.Kind;
            bool towed = LiftLayout.OnSnowAllTheWay(kind);
            var clothes = wardrobes[colour];
            // On a chair the skis stay on the feet; in a cabin they are off.
            bool chair = kind == LiftKind.Chair;
            // Until the bar is down their hands are in their laps, not holding it.
            var open = chair && clothes.chairOpen?.mesh ? clothes.chairOpen : null;
            Look look;
            if (kind == LiftKind.RopeTow)
                look = clothes.rope?.mesh ? clothes.rope : clothes.ski[3];
            else if (kind == LiftKind.Platter)
                look = clothes.platter?.mesh ? clothes.platter : clothes.drag?.mesh ? clothes.drag : clothes.ski[3];
            else if (towed)
                look = clothes.drag?.mesh ? clothes.drag : clothes.ski[3];
            else
                look = chair ? open ?? clothes.chairSit : clothes.sit;
            var person = new GameObject("Passenger");
            person.transform.SetParent(group, false);
            float x = kind is LiftKind.RopeTow or LiftKind.Platter
                    ? 0f : NpcSteering.SeatPlace(kind, count, k, float.IsNaN(jitter) ? Range(-1f, 1f) : jitter);
            // Hanging below the grip: on the chair's seat, or on the cabin's rear bench.
            float drop = towed ? 0f : -LiftLayout.DropFor(kind);
            float scale = Range(0.93f, 1.05f);
            person.transform.localPosition = new Vector3(x, drop, 0f);      // the pose itself sits them back on the seat
            person.transform.localScale = Vector3.one * scale;
            person.transform.localRotation = Quaternion.Euler(0f, towed ? Range(-2f, 2f) : Range(-4f, 4f), 0f);
            var filter = person.AddComponent<MeshFilter>();
            var renderer = person.AddComponent<MeshRenderer>();
            filter.sharedMesh = look.mesh;
            renderer.sharedMaterials = look.materials;
            if (open != null)
                chairRiders.Add(new ChairRider { line = line, carrier = carrier, filter = filter, renderer = renderer, clothes = clothes });
            var seated = new Person
            {
                role = towed ? Role.Towed : Role.LiftRider,
                colour = colour,
                liftKind = kind,
                liftLine = towed ? null : line,
                carrier = towed ? 0 : carrier,
                side = x,
                body = person.transform,
                filter = filter,
                renderer = renderer,
                clothes = clothes,
                current = look,
                phase = Range(0f, 100f),
                scale = scale,
                style = Range(0.75f, 1.1f),
                seed = people.Count * 13 + 5
            };
            if (towed) seated.target = new Vector3(1e6f, 0f, 1e6f);
            people.Add(seated);
            OnLifts++;
            return seated;
        }

        /// <summary>Hands go to the safety bar and boots to its rail only while it is down.</summary>
        void FollowBars()
        {
            // Hundreds ride; each is looked at every eighth frame, far sooner than a bar comes down.
            for (int i = Time.frameCount % 8; i < chairRiders.Count; i += 8)
            {
                var rider = chairRiders[i];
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
            var flat = town.ToWorld(VillagePlan.Of(town).Stroll(Range(0f, 1f), Range(0f, 1f), Range(0f, 1f)));
            var at = new Vector3(flat.x, 0f, flat.y);
            at.y = SnowSurface.HeightAt(at.x, at.z);
            return at;
        }

        /// <summary>
        /// Gives the live figures to whoever is nearest, a few times a second; and lets only
        /// those near by cast shadows.
        /// </summary>
        Vector3 sharedFrom = Vector3.one * 1e6f;

        void ShareOutFigures(Vector3 eye)
        {
            bool figures = template && jackets != null;
            nearest.Clear();
            foreach (var p in people)
            {
                if (p.role == Role.Towed)
                {
                    if (!p.body.gameObject.activeInHierarchy) continue;
                    float towedRange = (p.body.position - eye).sqrMagnitude;
                    float towedReach = p.live != null ? FadeBack : ComeAlive;
                    if (figures && towedRange < towedReach * towedReach)
                        nearest.Add((p.live != null ? towedRange * 0.8f : towedRange, p));
                    continue;
                }
                if (p.role == Role.LiftRider)
                {
                    if (!p.body.gameObject.activeInHierarchy) continue;
                    float liftRange = (p.body.position - eye).sqrMagnitude;
                    float liftReach = p.live != null ? LiftFadeBack : LiftComeAlive;
                    if (figures && liftRange < liftReach * liftReach)
                        nearest.Add((p.live != null ? liftRange * 0.85f : liftRange * 1.35f, p));
                    continue;
                }
                float range = (p.body.position - eye).sqrMagnitude;
                float shadowReach = p.renderer.shadowCastingMode == ShadowCastingMode.On ? ShadowLetGo : ShadowWithin;
                var shadows = range < shadowReach * shadowReach ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (p.renderer.shadowCastingMode != shadows) p.renderer.shadowCastingMode = shadows;
                if (p.away) continue;
                float reach = p.live != null ? FadeBack : ComeAlive;
                // Those who have one keep it unless someone is a good deal nearer.
                if (figures && range < reach * reach) nearest.Add((p.live != null ? range * 0.8f : range, p));
            }
            if (!figures) return;
            nearest.Sort(Nearer);
            int wanted = Mathf.Min(nearest.Count, LiveFigures), dressed = 0;
            bool cut = (eye - sharedFrom).sqrMagnitude > 60f * 60f;
            sharedFrom = eye;
            if (!cut && wanted < LiveFigures && lives.Count < LiveFigures)
            {
                // Quiet moments are for getting the rest of the figures ready.
                var ready = new Live { figure = MakePuppet(transform, lives.Count) };
                ready.figure.gameObject.SetActive(false);
                lives.Add(ready);
                dressed++;
            }
            chosen.Clear();
            for (int i = 0; i < wanted; i++) chosen.Add(nearest[i].person);
            foreach (var live in lives)
                if (live.person != null && !chosen.Contains(live.person)) Release(live);
            for (int i = 0; i < wanted; i++)
            {
                var person = nearest[i].person;
                if (person.live != null) continue;
                int w = Mathf.Abs(person.colour);
                int c = (w / 2) % jackets.Length;
                int wears = w % 2 + c * 2;
                // Someone standing by in the same clothes is ready at once; dressing one takes tens of milliseconds.
                Live live = null;
                foreach (var spare in lives)
                    if (spare.person == null && (live == null || spare.wears == wears)) live = spare;
                if (live == null || live.wears != wears)
                {
                    // One at a time, so that coming up to a crowd does not stop the picture; all together after a cut.
                    if (!cut && dressed > 0) { sortDue = 0.04f; continue; }
                    dressed++;
                }
                if (live == null)
                {
                    if (lives.Count >= LiveFigures) break;
                    live = new Live { figure = MakePuppet(transform, person.colour) };
                    lives.Add(live);
                }
                if (live.wears != wears) live.figure.Dress(w % 2, jackets[c], trousers[c], trims[c]);
                live.wears = wears;
                live.figure.gameObject.SetActive(true);
                live.figure.transform.SetParent(person.body, false);
                live.figure.Snap();
                live.person = person;
                live.fresh = true;
                live.waited = 0f;
                person.live = live;
                person.renderer.forceRenderingOff = true;
            }
        }

        /// <summary>
        /// How often a live figure is posed anew: every frame close to, less often further off
        /// or behind you. It still moves every frame; only its limbs wait.
        /// </summary>
        public static int PoseEvery(float range, bool behind) =>
            behind && range > 6f ? 3 : range < 28f ? 1 : range < 55f ? 2 : 3;     // was 6 / 18 / 32 m: limbs visibly stepped at 30 fps

        void Release(Live live)
        {
            live.person.renderer.forceRenderingOff = false;
            live.person.live = null;
            live.person = null;
            live.figure.transform.SetParent(transform, false);
            live.figure.gameObject.SetActive(false);
        }

        /// <summary>
        /// How far into a drink they are (see EmoteInfo.Raise), or -1 between drinks. Each
        /// takes theirs when it suits them, not by the clock.
        /// </summary>
        static float Sipping(Person p, float clock)
        {
            float since = Rhythm.Since(clock, p.seed, 10f + p.seed % 7, 4.2f, out _);
            return since >= 0f && since < 4.2f ? since : -1f;
        }

        /// <summary>Whether the arm is up in the still picture of someone drinking.</summary>
        static bool CupRaised(Person p, float clock)
        {
            float sip = Sipping(p, clock);
            return sip >= 1.1f && sip < 3.1f;
        }

        /// <summary>
        /// The easy ways of standing, changed at moments of their own: true for one, false
        /// for the other.
        /// </summary>
        static bool AtEase(Person p, float clock)
        {
            float since = Rhythm.Since(clock, p.seed + 3, 8f, 5f, out int index);
            return (Rhythm.Hash(since < 0f ? index - 1 : index, p.seed) < 0.5f);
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
                    bool resting = (p.stopping || p.stuck > 0f) && p.speed < 1.5f;
                    // Small corrections all the time, on top of the turns.
                    float busy = Mathf.Clamp01(p.speed / 8f);
                    float turn = Mathf.Clamp(p.turn + (Mathf.PerlinNoise(clock * 1.7f, p.phase) - 0.5f) * 0.16f * busy, -1f, 1f);
                    pose.Skiing = true;
                    pose.Board = p.boarder;
                    // Some carve hard, some only lean a little.
                    pose.Edge = Mathf.Clamp(turn * p.style, -1f, 1f);
                    pose.Lean = pose.Edge * 38f;
                    pose.CarveL = pose.CarveR = pose.Edge * 0.75f;
                    pose.Tuck = !p.boarder && Mathf.Abs(p.turn) < 0.12f && p.speed > p.cruise * 0.98f ? 0.8f
                              : 0.1f + 0.12f * Mathf.PerlinNoise(clock * 0.9f, 3.3f) * busy;
                    pose.Brake = resting && !p.boarder ? Mathf.InverseLerp(1.5f, 0.3f, p.speed) * 0.7f : 0f;
                    // Poling only to get going: not while pulling up, nor held where they are.
                    pose.Push = !p.stopping && p.speed < 2.5f && p.advance > 0.3f && !p.boarder ? 1f : 0f;
                    pose.PushPhase = Mathf.Repeat(clock * 0.9f, 1f);
                    if (p.leaving) { pose.Push = p.speed > 0.3f ? 1f : 0f; pose.Tuck = 0.1f; pose.Brake = 0f; }
                    else if (resting && p.speed < 0.4f)
                    {
                        // Stopped: they look back up the hill for the others, see to their gear.
                        if (!Notice(p, ref pose, dt, true)) pose.Gesture = Fidget(p, clock, OnSkis, 0.65f, out pose.Act);
                        if (pose.Look == 0f) pose.Look = (Mathf.PerlinNoise(clock * 0.2f, p.phase + 8f) - 0.5f) * 130f;
                    }
                    else
                    {
                        // Under way, the good keep their eyes down the hill while the skis swing
                        // beneath them; beginners stare where the skis point.
                        if (p.speed > 1.2f)
                        {
                            float across = Mathf.Atan(Mathf.Clamp(p.drift / p.speed, -1.5f, 1.5f)) * Mathf.Rad2Deg;
                            pose.Look = Mathf.Clamp(-across * Mathf.Lerp(0.1f, 0.65f, p.skill), -55f, 55f);
                        }
                        // Someone passing close catches their eye.
                        Notice(p, ref pose, dt, false);
                        // The least able wedge their skis at a crawl.
                        if (!p.boarder && pose.Push == 0f && !resting)
                            pose.Brake = Mathf.Max(pose.Brake, Ploughs(p) * 0.6f * Mathf.InverseLerp(5f, 2f, p.speed));
                    }
                    ease = 7f;
                    break;
                }
                case Role.Walker:
                {
                    float speed = p.gait;
                    pose.Walk = Mathf.InverseLerp(0.15f, 1f, speed) * 0.95f;
                    // The same step as the still figures take, so nothing jumps on changing over.
                    pose.WalkPhase = Mathf.Repeat(p.walked, 1f) * Mathf.PI * 2f;
                    // Everyone walks a little differently (fixed per person, from their random phase).
                    pose.Style = Mathf.PerlinNoise(p.phase * 3.7f, 0.5f) * 2f - 1f;
                    if (speed < 0.15f)
                        pose.Edge = (Mathf.PerlinNoise(clock * 0.25f, p.phase) - 0.5f) * 0.5f;      // shifting their weight
                    if (p.holding != Emote.None)
                    {
                        float sip = Sipping(p, clock);
                        pose.Hold = 1f;
                        pose.Sip = sip < 0f ? 0f : EmoteInfo.Raise(sip);
                        pose.Eating = p.holding == Emote.Food;
                        prop = p.holding;
                    }
                    if (p.sat > 0f)
                    {
                        pose.Sit = Mathf.SmoothStep(0f, 1f, p.sat);
                        pose.Walk = 0f;
                        ease = 7f;
                    }
                    if (p.carries && prop == Emote.None && p.sat <= 0f) carry = MoveKind.Ski;
                    bool free = prop == Emote.None && carry == MoveKind.Walk;
                    bool waving = Notice(p, ref pose, dt, free);
                    if (!waving && free && speed < 0.15f)
                    {
                        var among = p.sat > 0.9f ? Sitting : p.arrived && p.errand == Errand.Browse ? Looking : p.arrived ? Waiting : Loitering;
                        pose.Gesture = Fidget(p, clock, among, 0.6f, out pose.Act);
                    }
                    // Window-shopping, the eyes go along the goods.
                    if (p.arrived && p.errand == Errand.Browse) pose.Look = Mathf.Sin(clock * 0.7f) * 34f;
                    // Two walking together turn their heads to each other as they talk.
                    else if (p.leader != null && Mathf.PerlinNoise(clock * 0.3f, p.phase) > 0.4f)
                        pose.Look = p.seed % 2 == 0 ? -48f : 48f;
                    else if (pose.Look == 0f && p.sat <= 0f && !p.arrived)
                    {
                        // Out strolling, eyes wander: a glance at a window or a passer-by, or a
                        // proper look round while they stand a moment.
                        var off = p.target - p.body.position;
                        off.y = 0f;
                        float stood = p.leader == null && p.errand == Errand.None && off.sqrMagnitude > 9f ? Hesitation(p, clock) : 0f;
                        pose.Look = stood > 0.05f ? (Mathf.PerlinNoise(clock * 0.4f, p.phase + 13f) - 0.5f) * 150f * stood
                                  : speed > 0.15f ? Glance(p, clock) : 0f;
                    }
                    break;
                }
                case Role.Chatter:
                {
                    float beat = Mathf.PerlinNoise(clock * 0.32f, p.phase);
                    pose.Edge = (Mathf.PerlinNoise(clock * 0.2f, p.phase + 4f) - 0.5f) * 0.55f;
                    // Heads turn from one of the others to another.
                    pose.Look = (Mathf.PerlinNoise(p.phase + 11f, clock * 0.28f) - 0.5f) * 60f;
                    if (beat > 0.52f)
                    {
                        // Talking with their hands, some with great sweeps and some barely.
                        pose.Hold = (0.55f + 0.3f * Mathf.PerlinNoise(clock * 1.6f, p.phase)) * p.style;
                        pose.Sip = (0.12f + 0.3f * Mathf.PerlinNoise(clock * 2.3f, p.phase + 7.7f)) * p.style;
                    }
                    else if (!Notice(p, ref pose, dt, true)) pose.Gesture = Fidget(p, clock, Talking, 0.55f, out pose.Act);
                    ease = 6f;
                    break;
                }
                case Role.Towed:
                {
                    kind = MoveKind.Ski;
                    pose.Skiing = true;
                    bool rope = p.liftKind == LiftKind.RopeTow;
                    pose.Drag = rope ? 0f : 1f;
                    pose.Platter = p.liftKind == LiftKind.Platter;
                    pose.DragSide = p.liftKind == LiftKind.TBar
                        ? (p.side > 0.15f ? 1f : p.side < -0.15f ? -1f : 0f)
                        : 0f;
                    pose.Rope = rope ? 1f : 0f;
                    // Subtle balance shifts and glances while gliding uphill.
                    pose.Edge = (Mathf.PerlinNoise(clock * 0.55f, p.phase) - 0.5f) * 0.14f;
                    pose.Look = (Mathf.PerlinNoise(p.phase + 7f, clock * 0.22f) - 0.5f) * 36f;
                    // Stand upright against the uphill slope, with gentle bobbing over bumps.
                    var atPos = p.body.position;
                    var flatFwd = new Vector3(p.body.forward.x, 0f, p.body.forward.z);
                    if (flatFwd.sqrMagnitude > 1e-4f)
                    {
                        flatFwd.Normalize();
                        var snowUp = MountainShape.Normal(atPos.x, atPos.z, 1f);
                        if (!rope)
                            pose.Uphill = Mathf.Asin(Mathf.Clamp(-Vector3.Dot(snowUp, flatFwd), 0f, 0.5f)) * Mathf.Rad2Deg;
                        const float lookAhead = 1.1f;
                        var ahead = atPos + flatFwd * lookAhead;
                        float level = atPos.y - (snowUp.x * flatFwd.x + snowUp.z * flatFwd.z) / Mathf.Max(0.3f, snowUp.y) * lookAhead;
                        float relief = MountainShape.Height(ahead.x, ahead.z) - level;
                        float bob = (Mathf.PerlinNoise(clock * 1.4f, p.phase + 2.3f) - 0.5f) * 0.03f;
                        pose.Compress = Mathf.Clamp(RiderPoser.Anticipate(relief) * 0.45f + bob, -0.02f, 0.06f);
                    }
                    ease = 8f;
                    break;
                }
                case Role.LiftRider:
                {
                    bool chair = p.liftKind == LiftKind.Chair;
                    kind = chair ? MoveKind.Ski : MoveKind.Walk;
                    pose.Skiing = chair;
                    pose.Sit = 1f;
                    pose.Chair = chair;
                    pose.Bar = chair && p.liftLine ? p.liftLine.BarLowered(p.carrier) : 0f;
                    // Looking out over the mountain and chatting with a seatmate.
                    pose.Look = (Mathf.PerlinNoise(p.phase + 5f, clock * 0.21f) - 0.5f) * 56f;
                    ease = 7f;
                    break;
                }
                default:
                {
                    pose.Sit = 1f;
                    pose.Look = (Mathf.PerlinNoise(p.phase, clock * 0.19f) - 0.5f) * 46f;
                    float beat = Sipping(p, clock);
                    // Their own cup all along: on the table in front of them, lifted from it and put
                    // back; on a bench or by the fire, kept in the hand. It never comes out of nowhere.
                    prop = Emote.HotDrink;
                    if (beat >= 0f)
                    {
                        pose.Hold = 1f;
                        pose.Sip = EmoteInfo.Raise(beat);
                    }
                    else if (p.cupRest == null) pose.Hold = 1f;
                    else if (!Notice(p, ref pose, dt, true)) pose.Gesture = Fidget(p, clock, Sitting, 0.4f, out pose.Act);
                    break;
                }
            }
            p.live.figure.Hold(carry, true, prop);
            p.live.figure.RestProp(p.role == Role.Sitter ? p.cupRest : null);
            p.live.figure.Pose(pose, kind, dt, ease);
        }

        void LateUpdate()
        {
            SettleBlends();
            if (!viewer) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            for (int i = 0; i < lives.Count; i++)
            {
                var live = lives[i];
                if (live.person == null || !live.person.body.gameObject.activeInHierarchy) continue;
                live.waited += dt;
                // Their turns are staggered, so the work is spread over the frames.
                if (!live.fresh && (Time.frameCount + i) % live.every != 0) continue;
                var off = live.person.body.position - sight3;
                float range = off.magnitude;
                bool behind = Vector3.Dot(off, looking) < -0.2f * range;
                live.every = PoseEvery(range, behind);
                live.figure.SetShadows(range < ShadowWithin);
                live.figure.SetFine(range < FineWithin);
                Animate(live.person, live.fresh ? dt : live.waited);
                live.fresh = false;
                live.waited = 0f;
            }
        }

        void OnDestroy()
        {
            npcTracks?.Destroy();
            skiLines?.Destroy();
            DropBlends();
        }

        /// <summary>Where you are looking from and which way, and where your own figure is.</summary>
        void Watch(float dt)
        {
            if (!view) view = Camera.main;
            sight3 = view ? view.transform.position : viewer.position;
            looking = view ? view.transform.forward : Vector3.zero;
            sight = new Sight(Flat(sight3), Flat(looking));

            // The player is someone to keep clear of too, unless up in the air or on a lift.
            var at = viewer.position;
            bool down = Mathf.Abs(at.y - MountainShape.Height(at.x, at.z)) < 2.5f;
            var place = down ? Flat(at) : NpcSpacing.Nowhere;
            var moved = down && playerKnown && dt > 1e-4f ? (place - playerAt) / dt : Vector2.zero;
            motion[0] = Vector2.ClampMagnitude(moved, 30f);
            sliding[0] = afoot[0] = playerAt = place;
            playerKnown = down;
            if (builtFor.SiteNear(Flat(at)) is var near && near != town) MoveTown(near);

            // Friends on the snow are steered around just like the local player.
            if (sliding.Count > baseSliding)
            {
                sliding.RemoveRange(baseSliding, sliding.Count - baseSliding);
                motion.RemoveRange(baseSliding, motion.Count - baseSliding);
            }
            if (afoot.Count > baseAfoot) afoot.RemoveRange(baseAfoot, afoot.Count - baseAfoot);
            if (NetSession.Online && NetSession.Instance)
            {
                foreach (var other in NetSession.Instance.Others.Values)
                {
                    if (!other.Figure) continue;
                    var otherAt = other.Figure.transform.position;
                    if (Mathf.Abs(otherAt.y - MountainShape.Height(otherAt.x, otherAt.z)) >= 2.5f) continue;
                    var flat = Flat(otherAt);
                    sliding.Add(flat);
                    afoot.Add(flat);
                    var vel = other.Last.Velocity;
                    motion.Add(Vector2.ClampMagnitude(new Vector2(vel.x, vel.z), 30f));
                }
            }
        }

        void Update()
        {
            // Editor tests can switch the static map while a scene plays: these piste indices then point
            // into another map's runs. Sit still until the map is ours again instead of throwing every frame.
            if (builtFor != null && !ReferenceEquals(MountainShape.Map, builtFor)) return;
            if (!viewer) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            var eye = viewer.position;
            Watch(dt);
            FollowBars();
            FollowRides(dt);
            sortDue -= dt;
            if (sortDue <= 0f)
            {
                sortDue = 0.3f;
                ShareOutFigures(eye);
            }
            // By index: someone getting on a lift adds their seated self to the list as it is gone through.
            for (int i = 0; i < people.Count; i++)
            {
                var p = people[i];
                if (p.role == Role.Skier)
                {
                    // Too far off to be drawn: they ski on, a few frames at a stride.
                    float off = (p.body.position - eye).sqrMagnitude;
                    if (off > CoarseBeyond * CoarseBeyond)
                    {
                        int every = off > CoarserBeyond * CoarserBeyond ? CoarserEvery : CoarseEvery;
                        if ((Time.frameCount + p.slot) % every == 0) Ski(p, Mathf.Min(dt * every, 0.3f), eye);
                    }
                    else Ski(p, dt, eye);
                    continue;
                }
                if (p.role == Role.Towed) { TowedTrack(p, eye); continue; }
                if (p.role == Role.LiftRider) continue;
                bool seen = (p.body.position - eye).sqrMagnitude < AfootSeen * AfootSeen;
                if (p.renderer.enabled != seen) p.renderer.enabled = seen;
                if (!seen) continue;
                float clock = Time.time + p.phase;
                if (p.role == Role.Walker) Stroll(p, dt, eye, clock);
                else if (p.role == Role.Chatter)
                {
                    // They take turns to talk; the others stand easy.
                    float beat = Mathf.PerlinNoise(clock * 0.32f, p.phase);
                    bool gesture = beat > 0.58f;       // held for as long as they have the word, never flicking
                    Wear(p, gesture ? p.clothes.talk : beat < 0.4f ? p.clothes.standRelaxed : p.clothes.stand);
                    // Never rooted: they turn a little from one to another, and away again.
                    p.body.rotation = p.home * Quaternion.Euler(0f, (Mathf.PerlinNoise(clock * 0.11f, p.phase + 2f) - 0.5f) * 34f, 0f);
                }
                else
                {
                    // Sitting, now and then raising a drink.
                    Wear(p, CupRaised(p, clock) ? p.clothes.sitDrink : p.clothes.sit);
                }
            }
            npcTracks?.Flush();
            skiLines?.Flush();
            JobHandle.ScheduleBatchedJobs();
        }

        /// <summary>Stamps twin ski tracks behind nearby NPCs gliding up drag lifts.</summary>
        void TowedTrack(Person p, Vector3 eye)
        {
            if (skiLines == null || !p.body.gameObject.activeInHierarchy)
            {
                p.target = new Vector3(1e6f, 0f, 1e6f);
                p.trackOn = false;
                return;
            }
            var pos = p.body.position;
            if ((pos - eye).sqrMagnitude >= 140f * 140f) { p.trackOn = false; return; }
            SkiMarks(p, pos, MountainShape.Normal(pos.x, pos.z, 1f), false);
        }

        /// <summary>Takes a skier off the mountain, when nobody would see them go.</summary>
        void Leave(Person p)
        {
            if (p.boardCarrier >= 0) StopBoarding(p);
            if (p.live != null) Release(p.live);
            p.away = true;
            p.rest = Range(0.5f, 7f);           // how long before they are back: all differently
            p.renderer.enabled = false;
            sliding[p.slot] = NpcSpacing.Nowhere;
            motion[p.slot] = Vector2.zero;
        }

        /// <summary>Brings one back near the top, once there is clear snow that nobody is watching.</summary>
        void ComeBack(Person p, float dt)
        {
            p.rest -= dt;
            if (p.rest > 0f) return;
            var piste = MountainShape.Pistes[p.piste];
            float distance = NpcSpacing.RestartDistance(piste, Range(25f, 60f), piste.Length * 0.4f, 9f, obstacles,
                                                        sliding, p.slot, NpcSpacing.RestartGap, sight);
            // With the top in view they join lower down.
            if (distance < 0f)
                distance = NpcSpacing.RestartDistance(piste, piste.Length * Range(0.4f, 0.5f), piste.Length * 0.8f, 17f, obstacles,
                                                      sliding, p.slot, NpcSpacing.RestartGap, sight);
            if (distance < 0f) { p.rest = Range(0.8f, 1.6f); return; }
            p.away = false;
            p.distance = distance;
            p.trackOn = false;
            p.side = p.dodge = p.stuck = p.turn = p.rest = p.course = p.courseRate = p.sideSpeed = 0f;
            p.way = Vector2.zero;
            p.poseIndex = -1;
            p.poseHeld = 0f;
            p.tucked = p.wedged = false;
            p.hand = 0;
            p.queued = 0f;
            p.exitLine = null;
            p.speed = p.cruise * Range(0.4f, 0.8f);
            p.turnPhase = Range(0f, 6.28f);
            p.timer = Range(45f, 130f) * RestEvery(p);
            p.leaving = false;
            p.reaching = p.lingered = 0f;
            Place(p);
        }

        void Ski(Person p, float dt, Vector3 eye)
        {
            if (p.away) { ComeBack(p, dt); return; }
            var piste = MountainShape.Pistes[p.piste];
            float bottom = piste.Length - 8f;
            bool done = p.distance >= bottom - 20f;       // room enough to pull up in

            // At the foot they stand a moment, then skate off to the lift and are away up it.
            if (p.leaving) { SkateOff(p, dt, eye); return; }
            // Now and then someone pulls right over to the side for a breather, then sets off again.
            // Not all on one line: some tuck right in at the edge, some stop a little out from it.
            float verge = Mathf.Max(2f, piste.HalfWidth - 2.8f - 1.8f * Rhythm.Hash(p.seed, 57));
            bool there = p.rest > 0f && (Mathf.Abs(p.side - p.pull * verge) < 2.2f || p.reaching > 7f);
            p.timer -= p.rest > 0f && !there ? 0f : dt;      // a rest begins once they are at the side
            p.reaching = p.rest > 0f && !there ? p.reaching + dt : p.rest > 0f ? p.reaching : 0f;
            if (p.timer <= 0f)
            {
                if (p.rest > 0f) { p.rest = 0f; p.timer = Range(45f, 130f) * RestEvery(p); }
                else { p.rest = Range(5f, 15f) * RestFor(p); p.timer = p.rest; }
            }
            // Friends: the one behind pulls in beside the one who has stopped; the one in front
            // waits when the other has dropped well back.
            var friend = p.friend;
            if (friend != null && !friend.away && friend.rest > 0f && friend.speed < 2f)
            {
                float ahead = friend.distance - p.distance;
                if (ahead > -2f && ahead < 16f) { p.rest = p.timer = Mathf.Max(p.timer > 0f && p.rest > 0f ? p.timer : 0f, 1f); p.pull = friend.pull; }
            }
            var follower = p.follower;
            p.waited -= dt;
            if (follower != null && !follower.away)
            {
                float lag = p.distance - follower.distance;
                if (lag > 38f && lag < 150f && p.rest <= 0f && p.waited <= 0f && !done) { p.rest = p.timer = 14f; p.waited = 45f; }
                else if (lag < 9f && lag > -9f && p.rest > 0f) p.timer = Mathf.Min(p.timer, 5f);
            }
            // At the bottom they pull up, and are gone as soon as nobody would see it.
            if (done && !sight.Notices(p.at)) { Leave(p); return; }
            if (done && p.speed < 0.4f)
            {
                p.lingered += dt;
                if (p.lingered > 3f + p.seed % 6 && StartSkatingOff(p)) return;
            }
            bool resting = p.rest > 0f || done;
            // The side to pull up on is the nearer one, chosen as they start to.
            if (resting && !p.stopping) p.pull = p.side >= 0f ? 1 : -1;
            // Still on their way across to it, they keep sliding.
            bool crossing = resting && !done && Mathf.Abs(p.side - p.pull * verge) >= 2.2f && p.reaching <= 7f;
            p.stopping = resting && !crossing;
            // Speed drifts with the terrain and the mood, and takes time to change.
            float wanted = crossing ? p.cruise * 0.6f : resting ? 0f : p.cruise * (0.75f + 0.5f * Mathf.PerlinNoise(Time.time * 0.09f + p.phase, 1.7f));
            // Stretches where a good skier lets the skis run almost straight before turning again.
            float glide = p.skill > 0.55f
                        ? Mathf.InverseLerp(0.6f, 0.74f, Mathf.PerlinNoise(p.distance * 0.005f, p.phase + 21f)) * Mathf.InverseLerp(0.55f, 0.8f, p.skill)
                        : 0f;
            if (!resting)
            {
                // Quicker through the fall line than across it, and a little quicker still when gliding.
                wanted *= Mathf.Lerp(0.93f + 0.14f * Mathf.Abs(Mathf.Sin(p.turnPhase)), 1.12f, glide);
                // On the steeps the good let it run and the timid hold back.
                wanted *= 1f + Mathf.InverseLerp(0.02f, 0.14f, p.steep) * (p.skill - 0.4f) * 0.45f;
                // All those together could make a racer of anyone: nobody here skis like one.
                wanted = Mathf.Min(wanted, FastestSkier);
            }
            // Beginners get going slowly; anyone pulling up digs in harder.
            float rate = p.stopping ? Mathf.Lerp(3.5f, 4.5f, p.skill) : Mathf.Lerp(1.1f, 2.2f, p.skill);
            // Firm at first, gentle at the end, so nobody reaches a speed (or a stop) with a jolt.
            rate = Mathf.Min(rate, 0.5f + Mathf.Abs(wanted - p.speed) * 1.5f);
            p.speed = Mathf.MoveTowards(p.speed, wanted, rate * dt);

            // Others get room: off to one side, and no running into the back of anyone.
            NpcSpacing.Yield(p.at, NpcSpacing.Downhill(piste, p.distance), Mathf.Clamp(p.speed * 1.5f, 5f, 16f),
                             sliding, motion, p.slot, out float shift, out float limit);
            if (p.speed > limit) p.speed = Mathf.MoveTowards(p.speed, limit, 9f * dt);

            float dx = p.at.x - eye.x, dz = p.at.y - eye.z, range = dx * dx + dz * dz;
            float onward = p.stuck <= 0f ? p.speed * dt : 0f;
            float distance = Mathf.Min(p.distance + onward, Mathf.Max(p.distance, bottom));

            // Linked arcs. The skis go where they point, and the way they point swings from side to side no faster than an
            // arc of a radius they can hold at this speed; the ones who know how make longer, flatter ones.
            float lead = Mathf.Clamp(p.speed * 1.3f, 5f, 15f);
            float course = Course(p, glide, out float wander);
            p.turnPhase += onward / wander;
            // Only its sine is used: kept to one turn round so that hours of skiing lose no precision.
            p.turnPhase = Mathf.Repeat(p.turnPhase, Mathf.PI * 2f);
            // Drawn gently back toward their own line, more as the edge of the run comes near.
            float stray = p.side / Mathf.Max(6f, p.width * 2f);
            float wantedSide = resting ? p.pull * verge
                                       : Mathf.Clamp(p.side + Mathf.Tan(Mathf.Clamp(course - stray * 0.45f, -1.2f, 1.2f)) * lead, 2.5f - piste.HalfWidth, piste.HalfWidth - 2.5f);
            if (Mathf.Abs(shift) > 0.01f)
            {
                float apart = p.side + shift;
                wantedSide = shift > 0f ? Mathf.Max(wantedSide, apart) : Mathf.Min(wantedSide, apart);
                wantedSide = Mathf.Clamp(wantedSide, 2f - piste.HalfWidth, piste.HalfWidth - 2f);
            }
            float previous = p.side;
            // Looking ahead, they leave that line early enough to pass whatever stands on it.
            // Far off, they look less often, or not at all.
            if (range > SteerWithin * SteerWithin)
            {
                p.dodge = wantedSide;
                p.bending = false;
                p.free = p.sight = 100f;
            }
            else if (p.sight <= 0f || range < SteerOftenWithin * SteerOftenWithin || (Time.frameCount + p.slot) % 6 == 0)
            {
                p.sight = Mathf.Clamp(p.speed * 1.8f, 5f, 18f);
                p.dodge = NpcSteering.PassSide(obstacles, piste, p.distance, p.side, wantedSide, p.dodge,
                                               p.speed, p.sight, SkierRadius, out p.free);
                p.bending = p.dodge != wantedSide;
            }
            // Between looks, one whose way was clear follows their line as it moves on. Making
            // for where it was at the last look would take them there in jerks.
            else if (!p.bending) p.dodge = wantedSide;
            // With no clear way through they check their speed, which also lets them turn harder.
            if (p.free < p.sight)
            {
                float cap = p.free <= 0.3f ? 0f : p.free < 1.2f ? p.free * 0.5f : 1f + p.free * 0.5f;
                p.speed = Mathf.MoveTowards(p.speed, Mathf.Min(p.speed, cap), 7f * dt);
            }
            if (p.free < 1.2f && !done)
            {
                p.stuck += dt;
                // Boxed in for good: they go, as soon as that would not be seen, and start again.
                if (p.stuck > 2.5f && !sight.Notices(p.at)) { Leave(p); return; }
            }
            else p.stuck = 0f;
            float side = p.side;
            if (p.free <= 0.3f) p.sideSpeed = p.courseRate = 0f;
            else if (p.bending && p.free < 3.5f || p.speed < 1.2f)
                // At a crawl, or right before something, they step or skid round it.
                side = Mathf.SmoothDamp(p.side, p.dodge, ref p.sideSpeed, 0.2f, NpcSteering.CrabSpeed(p.speed, p.stopping), Mathf.Max(dt, 1e-4f));
            else
            {
                float aim = Mathf.Clamp(Mathf.Atan2(p.dodge - p.side, p.bending ? Mathf.Min(lead, 7f) : lead), -1.15f, 1.15f);
                p.course = NpcSteering.Carve(p.course, aim, ref p.courseRate, p.speed, p.skill, p.bending, dt);
                p.sideSpeed = Mathf.Sin(p.course) * p.speed;
                side = p.side + p.sideSpeed * dt;
                distance = Mathf.Min(p.distance + Mathf.Cos(p.course) * onward, Mathf.Max(p.distance, bottom));
            }
            // Whatever would take them into someone's room is not done.
            if (!NpcSpacing.Glide(piste, p.distance, p.side, ref distance, ref side, sliding, p.slot))
                p.speed = Mathf.MoveTowards(p.speed, 0f, 10f * dt);
            float gone = distance - p.distance;
            var left = p.at;
            p.distance = distance;
            p.side = side;
            if (dt > 1e-4f)
            {
                // Their skis answer to how they have been going, not to each frame's nudge.
                float follow = 1f - Mathf.Exp(-6f * dt);
                p.drift = Mathf.Lerp(p.drift, (p.side - previous) / dt, follow);
                p.advance = Mathf.Lerp(p.advance, gone / dt, follow);
            }

            var d = NpcSpacing.Downhill(piste, p.distance);
            var at = NpcSpacing.OnRun(piste, p.distance, p.side);
            p.at = sliding[p.slot] = at;
            motion[p.slot] = dt > 1e-4f ? d * (gone / dt) : Vector2.zero;
            // Stopped skiers stand across the slope so as not to slide.
            var heading = NpcSteering.SkiHeading(d, p.speed, p.drift, ref p.across);
            if (p.speed < 1.2f) { p.way = heading; p.course = Mathf.Atan2(p.drift, Mathf.Max(0.5f, p.advance)); }
            else if (dt > 1e-4f)
            {
                // Runs bend too: the skis follow the line over the snow, not only the turn within the run.
                var gone2 = at - left;
                if (gone2.sqrMagnitude > 1e-6f) p.way = Vector2.Lerp(p.way, gone2.normalized, 1f - Mathf.Exp(-8f * dt));
                if (p.way.sqrMagnitude > 0.01f) heading = Vector2.Lerp(heading, p.way.normalized, Mathf.InverseLerp(1.2f, 2.5f, p.speed)).normalized;
            }
            var position = new Vector3(at.x, GroundNear(at, range), at.y);
            p.renderer.enabled = range < SkierSeen * SkierSeen;
            if (!p.renderer.enabled)
            {
                // Too far to be drawn: only kept in the right place; snap rotation when back in view.
                p.wasHidden = true;
                p.trackOn = false;
                p.body.position = position;
                return;
            }
            var normal = MountainShape.Normal(at.x, at.y, 1f);
            var forward = Vector3.ProjectOnPlane(new Vector3(heading.x, 0f, heading.y), normal);

            p.steep = 1f - normal.y;
            // As much on edge as the arc asks for at this speed; beginners ride flatter skis.
            float sharpness = resting && p.speed < 2f || p.stuck > 0f ? 0f
                            : Mathf.Clamp(p.courseRate * p.speed / Mathf.Lerp(3.6f, 4.6f, p.skill), -1f, 1f) * Mathf.Lerp(0.6f, 1f, p.skill * 1.5f);
            p.turn = Mathf.Lerp(p.turn, sharpness, 1f - Mathf.Exp(-5f * dt));
            var rotation = (forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward, normal) : p.body.rotation)
                           * Quaternion.Euler(0f, 0f, -p.turn * 9f * p.style);
            if (p.wasHidden)
            {
                p.wasHidden = false;
                p.body.SetPositionAndRotation(position, rotation);
            }
            else p.body.SetPositionAndRotation(position, Quaternion.Slerp(p.body.rotation, rotation, 1f - Mathf.Exp(-9f * dt)));

            var set = p.boarder ? p.clothes.board : p.clothes.ski;
            float edge = Mathf.Clamp(p.turn * p.style, -1f, 1f);
            bool halted = (resting || p.stuck > 0f) && p.speed < 0.5f;
            // A real beginner snowploughs along at low speed rather than standing on parallel skis.
            // Each of these is held a little past where it begins, or they flick in and out of it.
            p.wedged = !p.boarder && Ploughs(p) > 0.5f && !p.leaving && p.speed < (p.wedged ? 4.6f : 4f);
            p.tucked = !p.boarder && (p.tucked ? Mathf.Abs(p.turn) < 0.2f && p.speed > p.cruise * 0.92f
                                               : Mathf.Abs(p.turn) < 0.1f && p.speed > p.cruise * 0.98f);
            // The turn poses are a handful of fixed shapes: going one step at a time, and staying
            // in each for a moment, a turn rolls through them instead of jumping edge to edge.
            p.poseHeld += dt;
            float wantedPose = (edge * 0.5f + 0.5f) * (set.Length - 1);
            if (p.poseIndex < 0 || p.poseIndex >= set.Length) p.poseIndex = Mathf.Clamp(Mathf.RoundToInt(wantedPose), 0, set.Length - 1);
            else if (Mathf.Abs(wantedPose - p.poseIndex) > 0.7f && p.poseHeld > 0.16f)
                p.poseIndex += wantedPose > p.poseIndex ? 1 : -1;
            Look look = halted || p.wedged ? (p.boarder ? set[set.Length / 2] : p.clothes.plough)
                      : p.tucked ? p.clothes.tuck
                      : set[p.poseIndex];
            bool steady = halted || p.wedged || p.tucked;
            Between(wantedPose, set.Length, false, out int poseA, out int poseB, out float poseMix);
            if (!WearBetween(p, steady ? look : set[poseA], steady ? look : set[poseB], steady ? 0f : poseMix, 7f, range, dt))
            {
                if (look != p.current) p.poseHeld = 0f;
                Wear(p, look);
            }

            // Leave twin ski tracks or a snowboard carve mark behind nearby skiing bots.
            if (skiLines != null && range < 140f * 140f) SkiMarks(p, position, normal, p.boarder);
            else p.trackOn = false;
        }

        /// <summary>Carries on the groove of a board, or of each ski, to where this person is now.</summary>
        void SkiMarks(Person p, Vector3 position, Vector3 normal, bool board)
        {
            if (!p.trackOn) { p.trackOn = true; p.lineL.on = p.lineR.on = false; p.lastTrackPos = position; }
            var way = Vector3.ProjectOnPlane(position - p.lastTrackPos, normal);
            if (way.sqrMagnitude < 0.05f * 0.05f) return;
            p.lastTrackPos = position;
            if (board) { skiLines.Add(ref p.lineL, position, normal, 0.11f); return; }
            var right = Vector3.Cross(normal, way).normalized * (0.17f * p.scale);
            skiLines.Add(ref p.lineL, position - right, normal, 0.05f);
            skiLines.Add(ref p.lineR, position + right, normal, 0.05f);
        }

        /// <summary>Heads off from the foot of a run to the nearest lift's gate, if one is close.</summary>
        bool StartSkatingOff(Person p)
        {
            // Without lifts in the scene, make for the stations themselves.
            if (liftGates.Count == 0)
                foreach (var lift in MountainShape.Lifts) { liftGates.Add(lift.Bottom); gateLines.Add(null); }
            float best = 90f * 90f;
            bool found = false;
            for (int i = 0; i < liftGates.Count; i++)
            {
                float d = (liftGates[i] - p.at).sqrMagnitude;
                if (d < best) { best = d; p.exit = liftGates[i]; p.exitLine = gateLines[i]; found = true; }
            }
            p.boardCarrier = -1;
            p.queued = 0f;
            if (!found) return false;
            p.leaving = true;
            p.stopping = false;
            p.reaching = 0f;
            p.rest = 0f;
            return true;
        }

        void SkateOff(Person p, float dt, Vector3 eye)
        {
            if (p.boardCarrier >= 0) { Boarding(p, dt, eye); return; }
            var to = p.exit - p.at;
            float left = to.magnitude;
            p.reaching += dt;
            bool queued = left < QueueReach;
            // Standing still near the gate: in the queue, or held back by whoever stands at it.
            if (left < QueueReach + 4f && p.speed < 0.3f) p.queued += dt;
            // At the front they step out for the next free carrier and ride it up. Kept back a
            // while by someone standing at the gate who is not going (the player, say), they
            // step round them.
            if ((queued || p.queued > BlockedWait) && TryBoard(p)) { Boarding(p, dt, eye); return; }
            // Where that cannot be (no lift here, none free), they are away up the lift once
            // nobody would see them vanish; on the way, the same once they have been going a
            // while. Nobody waits for ever, and not long with the player in the way.
            bool blocked = PlayerNear(MountainShape.OnSnow(p.exit), QueueReach + 2f);
            if (p.reaching > (blocked ? 25f : 45f) || ((queued || p.reaching > 8f) && !sight.Notices(p.at))) { Leave(p); return; }
            var way = left > 1e-3f ? NpcSteering.Around(obstacles, p.at, to / left, 3f, SkierRadius, ref p.hand) : Flat(p.body.forward);
            var facing = Flat(p.body.forward).normalized;
            if (facing == Vector2.zero) facing = way;
            float speed = Mathf.Max(0.5f, p.speed);
            NpcSteering.Gait(ref facing, ref speed, way, 2.4f, 120f, 1.2f, dt);
            var from = p.at;
            var next = obstacles.PushOut(p.at + facing * (speed * dt), SkierRadius * 0.85f);
            // Whoever is ahead holds the next one back, so a queue forms behind the gate rather
            // than a heap on it.
            if (queued || NpcSpacing.Crowds(from, next, sliding, p.slot, NpcSpacing.SkierGap))
            {
                next = from;
                speed = 0f;
            }
            p.speed = p.advance = speed;
            p.at = sliding[p.slot] = next;
            motion[p.slot] = dt > 1e-4f ? (p.at - from) / dt : Vector2.zero;
            var position = SnowSurface.OnSnow(p.at);
            p.renderer.enabled = (position - eye).sqrMagnitude < SkierSeen * SkierSeen;
            var normal = MountainShape.Normal(p.at.x, p.at.y, 1f);
            var skateForward = Vector3.ProjectOnPlane(new Vector3(facing.x, 0f, facing.y), normal);
            var rotation = skateForward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(skateForward, normal) : p.body.rotation;
            p.body.SetPositionAndRotation(position, Quaternion.Slerp(p.body.rotation, rotation, 1f - Mathf.Exp(-9f * dt)));
            p.turn = 0f;
            var set = p.boarder ? p.clothes.board : p.clothes.ski;
            Wear(p, set[set.Length / 2]);
        }

        /// <summary>Moves a walker toward where a step would take them, keeping everyone's room.</summary>
        Vector3 Step(Person p, Vector2 to, float dt)
        {
            var from = p.at;
            // Pressed on by someone, they give way no faster than a quick side step.
            float most = Mathf.Max(Vector2.Distance(from, to), 2.5f * dt);
            var end = NpcSpacing.KeepApart(obstacles, from, to, afoot, p.slot, NpcSpacing.WalkerGap, WalkerRadius * 0.85f, most);
            p.at = afoot[p.slot] = end;
            var position = SnowSurface.OnSnow(end);
            p.body.position = position;
            return position;
        }

        void Stroll(Person p, float dt, Vector3 eye, float clock)
        {
            if (p.holdLeft > 0f && (p.holdLeft -= dt) <= 0f) p.holding = Emote.None;
            if (p.arrived) { Attend(p, dt, clock); return; }
            if (p.leader != null)
            {
                KeepBeside(p);
                var apart = p.target - p.body.position;
                apart.y = 0f;
                if (p.pause <= 0f && apart.magnitude < 0.45f && p.leader.gait < 0.2f) p.pause = 0.4f;
                else if (apart.magnitude > 1.2f) p.pause = 0f;
            }
            if (p.pause > 0f)
            {
                p.pause -= dt;
                p.velocity = Vector3.zero;
                // Standing, they still step aside for whoever comes too close, turning toward their step.
                var stood = p.at;
                if (!NpcSpacing.Clear(p.at, afoot, NpcSpacing.WalkerGap, p.slot)) Step(p, p.at, dt);
                var moved = p.at - stood;
                float stepSpeed = dt > 1e-4f ? moved.magnitude / dt : 0f;
                if (stepSpeed > 0.15f)
                {
                    var turnTo = Quaternion.LookRotation(new Vector3(moved.x, 0f, moved.y));
                    p.body.rotation = Quaternion.RotateTowards(p.body.rotation, turnTo, 240f * dt);
                    if (Legs(p, stood, dt, moved.normalized)) { TakeStep(p, eye, dt); return; }
                }
                else p.gait = Mathf.MoveTowards(p.gait, 0f, 12f * dt);
                Wear(p, p.holding != Emote.None ? (CupRaised(p, clock) ? p.clothes.drink : p.clothes.standRelaxed)
                        : AtEase(p, clock) ? p.clothes.stand : p.clothes.standRelaxed);
                if (p.leader != null)
                {
                    // Turned to the one they are with.
                    var with = p.leader.body.position - p.body.position;
                    with.y = 0f;
                    if (with.sqrMagnitude > 0.04f)
                        p.body.rotation = Quaternion.RotateTowards(p.body.rotation, Quaternion.LookRotation(with), 140f * dt);
                    return;
                }
                // Looking about: now and then they turn to see something else.
                float turned = Rhythm.Since(clock, p.seed + 8, 5.5f, 1.3f, out int look);
                if (turned >= 0f && turned < 1.3f && Rhythm.Hash(look, p.seed + 9) < 0.6f)
                    p.body.rotation *= Quaternion.Euler(0f, (Rhythm.Hash(p.seed, look) - 0.5f) * 90f * dt, 0f);
                return;
            }

            var to = p.target - p.body.position;
            to.y = 0f;
            float left = to.magnitude;
            // Now and then someone out strolling slows to a stand for a few seconds and looks about.
            float hesitate = p.leader == null && p.errand == Errand.None && left > 3f ? Hesitation(p, clock) : 0f;
            // Anyone getting nowhere for a while thinks of somewhere else to go (not while choosing to stand).
            p.patience += dt * (1f - hesitate);
            if (left < p.headway - 0.5f) { p.headway = left; p.patience = 0f; }
            if (p.patience > (p.errand != Errand.None ? 9f : 6f))
            {
                NewDestination(p);
                p.gait = Mathf.MoveTowards(p.gait, 0f, 10f * dt);
                return;
            }
            if (p.errand != Errand.None)
            {
                if (left < 0.4f) { Arrive(p); return; }
            }
            else if (p.leader != null)
            {
                if (left < 0.3f) { p.gait = Mathf.MoveTowards(p.gait, 0f, 10f * dt); Wear(p, p.clothes.stand); return; }
            }
            else if (left < 0.9f)
            {
                NewDestination(p);
                if (random.NextDouble() < 0.5 && TakeErrand(p)) return;
                if (random.NextDouble() < 0.4)
                {
                    p.pause = Range(2.5f, 12f);
                    p.velocity = Vector3.zero;
                    p.gait = 0f;
                    Wear(p, p.clothes.stand);
                }
                return;
            }

            var direction = to.normalized;
            // They ease into their stride and turn gradually, drifting a little as they go.
            var drift = Quaternion.Euler(0f, (Mathf.PerlinNoise(clock * 0.21f, p.phase) - 0.5f) * 36f, 0f);
            var meant = drift * direction;
            // They pass others (including the player in afoot[0]) with room to spare, each keeping to their own right.
            var round = NpcSpacing.Avoid(p.at, Flat(meant), afoot, p.slot, 2.4f, out float slow);
            // Then they find the way round whatever is just ahead.
            var clear = NpcSteering.Around(obstacles, p.at, round, Mathf.Min(1.7f, left), WalkerRadius, ref p.hand);
            // Nobody keeps quite the same pace all the way, and they ease slightly when nearing a stop.
            float approach = Mathf.Lerp(0.55f, 1f, Mathf.InverseLerp(0.9f, 1.8f, left));
            float pace = p.cruise * slow * approach * (0.85f + 0.3f * Mathf.PerlinNoise(clock * 0.13f, p.phase + 9f));
            // Food or a drink in hand, or skis on the shoulder, slows anyone down a little.
            if (p.holding != Emote.None) pace *= 0.86f;
            else if (p.carries) pace *= 0.92f;
            pace *= 1f - 0.95f * hesitate;
            // Beside someone, they match them, and hurry a little when they have fallen behind.
            if (p.leader != null) pace = slow * Mathf.Min(1.7f, p.leader.gait + Mathf.Max(0f, left - 0.25f) * 0.8f);
            var facing = Flat(p.body.forward).normalized;
            if (facing == Vector2.zero) facing = clear;
            float speed = p.velocity.magnitude;
            bool pressed = p.hand != 0 || slow < 1f;
            // Close in on a spot they are making for, they turn the more sharply, so as not to circle it.
            float swerve = left < 1.2f && (p.errand != Errand.None || p.leader != null) ? 330f : pressed ? 240f : 180f;
            NpcSteering.Gait(ref facing, ref speed, clear, pace, swerve, pressed ? 3.5f : 1.6f, dt);
            p.body.rotation = Quaternion.LookRotation(new Vector3(facing.x, 0f, facing.y));
            p.velocity = new Vector3(facing.x, 0f, facing.y) * speed;
            var stepped = p.at + facing * (speed * dt);
            // And whatever their stride would carry them into stops them.
            var held = obstacles.PushOut(stepped, WalkerRadius * 0.85f);
            var from = p.at;
            Step(p, held, dt);
            // Held back by something or someone, their legs go only as fast as they really get on.
            if (Legs(p, from, dt, facing)) TakeStep(p, eye, dt);
            else Wear(p, p.clothes.stand);
        }

        /// <summary>
        /// Sets their legs going as fast as they really move along their facing,
        /// and says whether that is enough to be stepping rather than standing.
        /// </summary>
        static bool Legs(Person p, Vector2 from, float dt, Vector2 facing)
        {
            if (dt > 1e-4f)
            {
                var delta = p.at - from;
                float total = delta.magnitude / dt;
                float onward = Mathf.Max(0f, Vector2.Dot(delta, facing)) / dt;
                float targetGait = Mathf.Lerp(onward, total, 0.25f);
                p.gait = Mathf.MoveTowards(p.gait, targetGait, 8f * dt);
            }
            return p.gait > 0.15f;
        }

        /// <summary>A walking figure's next picture, and the prints it leaves.</summary>
        void TakeStep(Person p, Vector3 eye, float dt)
        {
            // The legs follow the exact ground distance covered by the puppet stride, so feet do not slide.
            float walkAmount = Mathf.InverseLerp(0.15f, 1f, p.gait) * 0.95f;
            float cycle = RiderPoser.WalkCycleDistance(walkAmount, 0f) * p.scale;
            p.walked += p.gait * dt / cycle;
            var frames = p.clothes.walk;
            Between(Mathf.Repeat(p.walked, 1f) * frames.Length, frames.Length, true, out int stepA, out int stepB, out float stepMix);
            float walkRange = (p.body.position - sight3).sqrMagnitude;
            if (!WearBetween(p, frames[stepA], frames[stepB], stepMix, 24f, walkRange, dt))
                Wear(p, frames[(int)(Mathf.Repeat(p.walked, 1f) * frames.Length) % frames.Length]);

            // Stamp alternating left/right boot prints at actual touchdown phase for nearby walking bots.
            int stepIndex = TrackGeometry.WalkStepIndex(p.walked, out int footSide);
            if (stepIndex != p.lastStep)
            {
                p.lastStep = stepIndex;
                var next = p.body.position;
                if (npcTracks != null && (next - eye).sqrMagnitude < 95f * 95f && !IndoorArea.At(next))
                {
                    var norm = MountainShape.Normal(next.x, next.z, 1f);
                    var dir = p.body.forward;
                    var foot = next + Vector3.Cross(norm, dir).normalized * (footSide * 0.14f * p.scale);
                    foot.y = SnowSurface.HeightAt(foot.x, foot.z);
                    npcTracks.Stamp(foot, dir, norm, 1f, 1f);
                }
            }
        }
    }
}
