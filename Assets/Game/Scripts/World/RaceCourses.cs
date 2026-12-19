using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Mountain
{
    /// <summary>
    /// Keeps time on the map's race courses: watches the rider, starts a run when they go
    /// through a start, counts the gates and keeps each course's best time.
    /// </summary>
    public class RaceCourses : MonoBehaviour
    {
        public const int MaxStandingRows = 6;

        /// <summary>Pre-formatted row read by PrototypeHud without per-frame allocations.</summary>
        public struct StandingView
        {
            public ulong Id;
            public bool IsLocal;
            public RacerStatus Status;
            public int Rank;
            public string RankText;
            public string NameText;
            public string TimeText;
        }

        struct StandingCache
        {
            public ulong Id;
            public int NamesVersion;
            public GameSettings.Language Lang;
            public string Name;
            public RacerStatus TimeStatus;
            public CachedText<int> TimeKey;
        }

        static readonly string[] RankLabels = { "", "1.", "2.", "3.", "4.", "5.", "6." };
        static readonly List<RaceStandingRow> standingBuffer = new(NetSession.MaxPlayers);
        static readonly StandingView[] standingViews = new StandingView[MaxStandingRows];
        static readonly StandingCache[] standingCaches = new StandingCache[MaxStandingRows];

        public RiderMotor rider;

        Gate[][] gates;
        RaceRivals rivals;
        CourseRun[] runs;
        int active = -1;
        Vector2 last;
        bool known;
        int shown = -1;
        int lastStandingsStamp = -1;
        string sceneName;

        /// <summary>What the HUD shows: the course under way or just finished, else null.</summary>
        public static string Title { get; private set; }
        public static string Line { get; private set; }
        public static float ShownUntil { get; private set; }
        public static bool Live { get; private set; }
        /// <summary>Rows in the active multiplayer heat (0 when racing alone).</summary>
        public static int StandingCount { get; private set; }
        /// <summary>Read-only active course state for Meta systems (ghost, next-gate beacon, challenges).</summary>
        public static int ActiveCourseIndex { get; private set; } = -1;
        public static float ActiveElapsed { get; private set; }
        public static bool HasActiveNextGate { get; private set; }
        public static Gate ActiveNextGate { get; private set; }
        /// <summary>All gates of the running course and the number of the next one, for showing the way.</summary>
        public static Gate[] ActiveGates { get; private set; }
        public static int ActiveNextIndex { get; private set; } = -1;
        public static event System.Action<CourseDef> CourseStarted;
        public static event System.Action<CourseDef, CourseRun, bool> CourseFinished;
        public static event System.Action CourseStopped;

        public static StandingView StandingAt(int index) => standingViews[index];

        public static string BestKey(string course) => $"mountain.race.{MountainShape.Map.Id}.{course}";
        public static float Best(string course) => PlayerPrefs.GetFloat(BestKey(course), 0f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Title = null;
            Line = null;
            ShownUntil = 0f;
            Live = false;
            StandingCount = 0;
            ActiveCourseIndex = -1;
            ActiveElapsed = 0f;
            HasActiveNextGate = false;
            ActiveNextGate = default;
            CourseStarted = null;
            CourseFinished = null;
            CourseStopped = null;
            standingBuffer.Clear();
            System.Array.Clear(standingCaches, 0, standingCaches.Length);
        }

        void Start()
        {
            sceneName = SceneManager.GetActiveScene().name;
            var courses = MountainShape.Map.Courses;
            gates = new Gate[courses.Length][];
            runs = new CourseRun[courses.Length];
            for (int i = 0; i < courses.Length; i++)
            {
                gates[i] = RaceGates.For(courses[i], MountainShape.Pistes[courses[i].Piste]);
                runs[i] = new CourseRun(gates[i]);
            }
            if (!rider) rider = FindAnyObjectByType<RiderMotor>();
            rivals = new GameObject("Race Rivals").AddComponent<RaceRivals>();
            rivals.Set(rider, gates);
        }

        void OnEnable() => NetSession.PeerHere += FriendRace.ResendActive;

        void OnDisable()
        {
            NetSession.PeerHere -= FriendRace.ResendActive;
            if (active >= 0)
            {
                if (runs != null && active < runs.Length) runs[active].Cancel();
                FriendRace.LocalAbandoned();
                active = -1;
                ActiveCourseIndex = -1;
                ActiveElapsed = 0f;
                HasActiveNextGate = false;
                CourseStopped?.Invoke();
            }
            Live = false;
            Title = null;
            StandingCount = 0;
        }

        void Update()
        {
            if (!rider || runs == null) return;
            var at = new Vector2(rider.transform.position.x, rider.transform.position.z);
            float dt = Time.deltaTime;
            bool racing = !rider.Carried && (rider.Kind == MoveKind.Ski || rider.Kind == MoveKind.Snowboard);
            // A teleport or a respawn is no part of a run.
            if (!known || (at - last).sqrMagnitude > 25f * 25f || !racing)
            {
                if (active >= 0 && known) Stop(GameSettings.T("Yarışı bıraktın", "Race abandoned"));
                last = at;
                known = racing;
                RefreshFriendRace();
                return;
            }

            if (active < 0)
            {
                for (int i = 0; i < runs.Length; i++)
                    if (runs[i].Step(last, at, dt) == CourseRun.Outcome.Started)
                    {
                        active = i;
                        ActiveCourseIndex = i;
                        ActiveElapsed = 0f;
                        UpdateActiveGateState();
                        FriendRace.LocalStarted(sceneName, i);
                        if (rivals) rivals.Started(i);
                        CourseStarted?.Invoke(MountainShape.Map.Courses[i]);
                        break;
                    }
            }
            else
            {
                var run = runs[active];
                switch (run.Step(last, at, dt))
                {
                    case CourseRun.Outcome.GateMissed:
                        FriendRace.LocalMissed(run.Missed);
                        break;
                    case CourseRun.Outcome.Finished: Finish(); break;
                    case CourseRun.Outcome.Abandoned: Stop(GameSettings.T("Parkurdan çıktın", "Left the course")); break;
                }
                if (active >= 0)
                {
                    ActiveElapsed = runs[active].Elapsed;
                    UpdateActiveGateState();
                }
            }
            last = at;
            Show();
            RefreshFriendRace();
        }

        void Show()
        {
            if (active < 0) return;
            var course = MountainShape.Map.Courses[active];
            var run = runs[active];
            ShownUntil = Time.time + 1f;
            // Written out only when what it says changes: a tenth of a second, a gate.
            int stamp = Mathf.FloorToInt(run.Elapsed * 10f) * 1000 + run.Next * 10 + Mathf.Min(run.Missed, 9);
            if (Live && stamp == shown) return;
            shown = stamp;
            Live = true;
            Title = SignTranslations.Localize(course.Name);
            string missed = run.Missed > 0 ? GameSettings.T($"  •  +{run.Missed * CourseRun.MissPenalty:0} sn ceza", $"  •  +{run.Missed * CourseRun.MissPenalty:0} s penalty") : "";
            Line = GameSettings.T($"{Clock(run.Elapsed)}  •  Kapı {Mathf.Min(run.Next, run.Gates + 1) - 1}/{run.Gates}{missed}", $"{Clock(run.Elapsed)}  •  Gate {Mathf.Min(run.Next, run.Gates + 1) - 1}/{run.Gates}{missed}");
        }

        void Finish()
        {
            var course = MountainShape.Map.Courses[active];
            var run = runs[active];
            float total = run.Total, best = Best(course.Name);
            bool record = best <= 0f || total < best;
            if (record) { PlayerPrefs.SetFloat(BestKey(course.Name), total); PlayerPrefs.Save(); }
            Title = SignTranslations.Localize(course.Name);
            Line = record ? GameSettings.T($"Bitiş {Clock(total)}  •  YENİ REKOR", $"Finish {Clock(total)}  •  NEW RECORD") + (best > 0f ? GameSettings.T($" ({Clock(best - total)} daha hızlı)", $" ({Clock(best - total)} faster)") : "")
                          : GameSettings.T($"Bitiş {Clock(total)}  •  En iyi {Clock(best)}", $"Finish {Clock(total)}  •  Best {Clock(best)}");
            if (RaceRivals.Racing)
            {
                int place = rivals.PlaceOf(total), of = rivals.Count + 1;
                Line = GameSettings.T($"{place}. oldun  •  {Clock(total)}", $"{Ordinal(place)} of {of}  •  {Clock(total)}")
                       + (record ? GameSettings.T("  •  YENİ REKOR", "  •  NEW RECORD") : GameSettings.T($"  •  En iyi {Clock(best)}", $"  •  Best {Clock(best)}"));
            }
            if (rivals) rivals.Ended(true);
            if (run.Missed > 0) Line += GameSettings.T($"  •  {run.Missed} kapı cezası", $"  •  {run.Missed} gate penalties");
            FriendRace.LocalFinished(run.Missed, total);
            ShownUntil = Time.time + (FriendRace.HasRunningFriends() || RaceRivals.Racing ? FriendRace.ResultLinger : 6f);
            Live = false;
            active = -1;
            ActiveCourseIndex = -1;
            ActiveElapsed = 0f;
            HasActiveNextGate = false;
            lastStandingsStamp = -1;
            CourseFinished?.Invoke(course, run, record);
        }

        void Stop(string why)
        {
            if (active >= 0) runs[active].Cancel();
            FriendRace.LocalAbandoned();
            if (rivals) rivals.Ended(false);
            Title = active >= 0 ? MountainShape.Map.Courses[active].Name : Title;
            Line = why;
            ShownUntil = Time.time + 3f;
            Live = false;
            active = -1;
            ActiveCourseIndex = -1;
            ActiveElapsed = 0f;
            HasActiveNextGate = false;
            StandingCount = 0;
            lastStandingsStamp = -1;
            CourseStopped?.Invoke();
        }

        void UpdateActiveGateState()
        {
            if (active < 0 || gates == null || active >= gates.Length || runs == null)
            {
                HasActiveNextGate = false;
                return;
            }
            int next = runs[active].Next;
            var courseGates = gates[active];
            if (next >= 0 && next < courseGates.Length)
            {
                ActiveNextGate = courseGates[next];
                ActiveGates = courseGates;
                ActiveNextIndex = next;
                HasActiveNextGate = true;
            }
            else
            {
                HasActiveNextGate = false;
            }
        }

        void RefreshFriendRace()
        {
            if (RaceRivals.Racing && Title != null && (active >= 0 || ShownUntil > Time.time)) { RankWithRivals(); return; }
            if (!NetSession.Online || Title == null)
            {
                StandingCount = 0;
                return;
            }
            bool friendRacing = FriendRace.HasRunningFriends();
            if (active < 0 && ShownUntil <= Time.time && !friendRacing)
            {
                StandingCount = 0;
                return;
            }
            if (friendRacing && ShownUntil < Time.time + FriendRace.ResultLinger)
                ShownUntil = Time.time + FriendRace.ResultLinger;

            long tenth = (long)System.Math.Floor(FriendRace.ClockNow * 10.0);
            int stamp = unchecked((int)(tenth * 397L) ^ FriendRace.Version * 31 ^ NetSession.NamesVersion * 7 ^ (int)GameSettings.Lang);
            if (stamp == lastStandingsStamp) return;
            lastStandingsStamp = stamp;

            FriendRace.Prune();
            float localLive = active >= 0 ? runs[active].Total : -1f;
            int total = FriendRace.FillStandings(localLive, standingBuffer);
            int count = Mathf.Min(total, MaxStandingRows);
            StandingCount = count;

            int namesVersion = NetSession.NamesVersion;
            var lang = GameSettings.Lang;
            for (int i = 0; i < count; i++)
            {
                var row = standingBuffer[i];
                ref var cache = ref standingCaches[i];
                if (cache.Name == null || cache.Id != row.Id || cache.NamesVersion != namesVersion || cache.Lang != lang)
                {
                    cache.Id = row.Id;
                    cache.NamesVersion = namesVersion;
                    cache.Lang = lang;
                    cache.Name = NetSession.NameOf(row.Id);
                    cache.TimeKey.Text = null;
                }

                string timeText;
                if (row.Status == RacerStatus.Abandoned)
                {
                    if (cache.TimeStatus != RacerStatus.Abandoned || cache.TimeKey.Stale((int)lang))
                    {
                        cache.TimeStatus = RacerStatus.Abandoned;
                        cache.TimeKey.Text = GameSettings.T("Bıraktı", "DNF");
                    }
                    timeText = cache.TimeKey.Text;
                }
                else if (row.Status == RacerStatus.Finished)
                {
                    int hundredths = Mathf.RoundToInt(Mathf.Max(0f, row.TimeSeconds) * 100f);
                    if (cache.TimeStatus != RacerStatus.Finished || cache.TimeKey.Stale(hundredths))
                    {
                        cache.TimeStatus = RacerStatus.Finished;
                        cache.TimeKey.Text = Clock(row.TimeSeconds);
                    }
                    timeText = cache.TimeKey.Text;
                }
                else
                {
                    int tenths = Mathf.FloorToInt(Mathf.Max(0f, row.TimeSeconds) * 10f);
                    if (cache.TimeStatus != RacerStatus.Racing || cache.TimeKey.Stale(tenths))
                    {
                        cache.TimeStatus = RacerStatus.Racing;
                        timeText = ClockTenth(tenths);
                        cache.TimeKey.Text = timeText;
                    }
                    else timeText = cache.TimeKey.Text;
                }

                standingViews[i] = new StandingView
                {
                    Id = row.Id,
                    IsLocal = row.IsLocal,
                    Status = row.Status,
                    Rank = row.Rank,
                    RankText = row.Rank > 0 && row.Rank < RankLabels.Length ? RankLabels[row.Rank] : "",
                    NameText = cache.Name,
                    TimeText = timeText
                };
            }
        }

        // ----- the list with the rivals in it -----
        struct Placed
        {
            public ulong Id;
            public string Name;
            public bool Local, Done, Out;
            public float Time, Along;
        }

        static readonly List<Placed> placed = new(MaxStandingRows + 4);
        static readonly System.Comparison<Placed> InOrder = (a, b) =>
        {
            int A(in Placed p) => p.Done ? 0 : p.Out ? 2 : 1;
            int order = A(a).CompareTo(A(b));
            return order != 0 ? order : a.Done ? a.Time.CompareTo(b.Time) : b.Along.CompareTo(a.Along);
        };
        readonly Dictionary<ulong, int> friendHints = new();
        float localTotal;
        const ulong RivalIds = 1000;

        /// <summary>English places: 1st, 2nd, 3rd, 4th.</summary>
        public static string Ordinal(int place) => place + (place switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

        /// <summary>You, the friends in your heat and the rivals: first those who are down, by time, then the rest by who leads.</summary>
        void RankWithRivals()
        {
            int stamp = unchecked(Mathf.FloorToInt(Time.time * 5f) * 31 ^ (active >= 0 ? 1 : 0) ^ (int)GameSettings.Lang << 20);
            if (stamp == lastStandingsStamp) return;
            lastStandingsStamp = stamp;
            placed.Clear();
            if (active >= 0) localTotal = runs[active].Total;
            float mine = rivals.RiderAlong, pace = Mathf.Max(6f, rider.Body.linearVelocity.magnitude);
            placed.Add(new Placed { Id = NetSession.LocalId, Local = true, Name = NetSession.Online ? NetSession.OwnName : GameSettings.T("Sen", "You"),
                                    Done = active < 0, Time = localTotal, Along = mine });
            for (int i = 0; i < rivals.Count; i++)
            {
                var row = rivals.RowAt(i);
                placed.Add(new Placed { Id = RivalIds + (ulong)i, Name = row.Name, Done = row.Finished, Time = row.Time, Along = row.Along });
            }
            if (NetSession.Online)
            {
                FriendRace.Prune();
                FriendRace.FillStandings(active >= 0 ? localTotal : -1f, standingBuffer);
                foreach (var row in standingBuffer)
                {
                    if (row.IsLocal) continue;
                    float along = 0f;
                    if (NetSession.Instance.Others.TryGetValue(row.Id, out var friend) && friend.Figure)
                    {
                        friendHints.TryGetValue(row.Id, out int hint);
                        along = rivals.AlongOf(friend.Figure.transform.position, ref hint);
                        friendHints[row.Id] = hint;
                    }
                    placed.Add(new Placed { Id = row.Id, Name = NetSession.NameOf(row.Id), Done = row.Status == RacerStatus.Finished,
                                            Out = row.Status == RacerStatus.Abandoned, Time = row.TimeSeconds, Along = along });
                }
            }
            placed.Sort(InOrder);
            StandingCount = Mathf.Min(placed.Count, MaxStandingRows);
            for (int i = 0; i < StandingCount; i++)
            {
                var p = placed[i];
                // Those on the hill show how far ahead or behind you they are, in seconds.
                string time = p.Out ? GameSettings.T("Bıraktı", "DNF") : p.Done ? Clock(p.Time) : p.Local ? ClockTenth(Mathf.FloorToInt(p.Time * 10f))
                            : active < 0 ? "" : Gap((mine - p.Along) / pace);
                standingViews[i] = new StandingView
                {
                    Id = p.Id, IsLocal = p.Local, Status = p.Out ? RacerStatus.Abandoned : p.Done ? RacerStatus.Finished : RacerStatus.Racing,
                    Rank = p.Out ? 0 : i + 1, RankText = p.Out ? "" : RankLabels[i + 1], NameText = p.Name, TimeText = time
                };
            }
        }

        /// <summary>Seconds behind you (+) or ahead of you (-), to a tenth.</summary>
        static string Gap(float seconds) => (seconds < 0f ? "-" : "+") + Mathf.Min(99f, Mathf.Abs(seconds)).ToString("0.0");

        static string ClockTenth(int tenths)
        {
            int minutes = tenths / 600;
            float rest = (tenths - minutes * 600) * 0.1f;
            return $"{minutes}:{rest:00.0}";
        }

        public static string Clock(float seconds)
        {
            // Rounded to the hundredth first, so 59.996 s reads 1:00.00 and never 0:60.00.
            int hundredths = Mathf.RoundToInt(Mathf.Max(0f, seconds) * 100f);
            int minutes = hundredths / 6000;
            float rest = (hundredths - minutes * 6000) / 100f;
            return $"{minutes}:{rest:00.00}";
        }
    }
}
