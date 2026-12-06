using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Keeps time on the map's race courses: watches the rider, starts a run when they go
    /// through a start, counts the gates and keeps each course's best time.
    /// </summary>
    public class RaceCourses : MonoBehaviour
    {
        public RiderMotor rider;

        Gate[][] gates;
        CourseRun[] runs;
        int active = -1;
        Vector2 last;
        bool known;
        int shown = -1;

        /// <summary>What the HUD shows: the course under way or just finished, else null.</summary>
        public static string Title { get; private set; }
        public static string Line { get; private set; }
        public static float ShownUntil { get; private set; }
        public static bool Live { get; private set; }

        public static string BestKey(string course) => $"mountain.race.{MountainShape.Map.Id}.{course}";
        public static float Best(string course) => PlayerPrefs.GetFloat(BestKey(course), 0f);

        void Start()
        {
            var courses = MountainShape.Map.Courses;
            gates = new Gate[courses.Length][];
            runs = new CourseRun[courses.Length];
            for (int i = 0; i < courses.Length; i++)
            {
                gates[i] = RaceGates.For(courses[i], MountainShape.Pistes[courses[i].Piste]);
                runs[i] = new CourseRun(gates[i]);
            }
            if (!rider) rider = FindAnyObjectByType<RiderMotor>();
        }

        void OnDisable() { Live = false; Title = null; }

        void Update()
        {
            if (!rider || runs == null) return;
            var at = new Vector2(rider.transform.position.x, rider.transform.position.z);
            float dt = Time.deltaTime;
            bool racing = !rider.Carried && (rider.Kind == MoveKind.Ski || rider.Kind == MoveKind.Snowboard);
            // A teleport or a respawn is no part of a run.
            if (!known || (at - last).sqrMagnitude > 25f * 25f || !racing)
            {
                if (active >= 0 && known) Stop("Yarış bırakıldı");
                last = at;
                known = racing;
                return;
            }

            if (active < 0)
            {
                for (int i = 0; i < runs.Length; i++)
                    if (runs[i].Step(last, at, dt) == CourseRun.Outcome.Started) { active = i; break; }
            }
            else
            {
                var run = runs[active];
                switch (run.Step(last, at, dt))
                {
                    case CourseRun.Outcome.Finished: Finish(); break;
                    case CourseRun.Outcome.Abandoned: Stop("Parkurdan çıkıldı"); break;
                }
            }
            last = at;
            Show();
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
            Title = course.Name;
            string missed = run.Missed > 0 ? $"   {run.Missed} kapı kaçtı (+{run.Missed * CourseRun.MissPenalty:0} sn)" : "";
            Line = $"{Clock(run.Elapsed)}   Kapı {Mathf.Min(run.Next, run.Gates + 1) - 1}/{run.Gates}{missed}";
        }

        void Finish()
        {
            var course = MountainShape.Map.Courses[active];
            var run = runs[active];
            float total = run.Total, best = Best(course.Name);
            bool record = best <= 0f || total < best;
            if (record) { PlayerPrefs.SetFloat(BestKey(course.Name), total); PlayerPrefs.Save(); }
            Title = course.Name;
            Line = record ? $"Bitiş {Clock(total)}  •  YENİ REKOR" + (best > 0f ? $" ({Clock(best - total)} daha hızlı)" : "")
                          : $"Bitiş {Clock(total)}  •  En iyi {Clock(best)}";
            if (run.Missed > 0) Line += $"  •  {run.Missed} kapı cezası";
            ShownUntil = Time.time + 6f;
            Live = false;
            active = -1;
        }

        void Stop(string why)
        {
            if (active >= 0) runs[active].Cancel();
            Title = active >= 0 ? MountainShape.Map.Courses[active].Name : Title;
            Line = why;
            ShownUntil = Time.time + 3f;
            Live = false;
            active = -1;
        }

        public static string Clock(float seconds)
        {
            // Rounded to the hundredth first, so 59.996 s reads 1:00.00 and never 60.00 sn.
            int hundredths = Mathf.RoundToInt(Mathf.Max(0f, seconds) * 100f);
            int minutes = hundredths / 6000;
            float rest = (hundredths - minutes * 6000) / 100f;
            return minutes > 0 ? $"{minutes}:{rest:00.00}" : $"{rest:0.00} sn";
        }
    }
}
