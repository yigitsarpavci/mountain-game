using System;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Zero-allocation runtime watcher that feeds RunChallenges and LiftPassProgression
    /// from RiderMotor, LiftSystem and RaceCourses without modifying physics or core player scripts.
    /// </summary>
    public class RunChallengeRunner : MonoBehaviour
    {
        const float CommitInterval = 1.5f;
        // A run counts as discovered once you have actually skied some of it: standing at a lift exit,
        // in the village or on a run's edge while waiting used to "discover" runs you never rode.
        public const float PisteDiscoverMetres = 60f, PisteDiscoverMinSpeed = 2.5f, PisteDiscoverWeight = 0.9f;

        RiderMotor rider;
        LiftSystem lifts;
        Vector3 lastPos;
        bool hasPos;
        int lastAwards;
        int lastScore;
        int currentPiste = -1;
        float onPisteTimer;
        bool wasCarried;
        float commitDue = CommitInterval;
        int cachedDayKey;

        void OnEnable()
        {
            RaceCourses.CourseFinished += OnRaceFinished;
            cachedDayKey = DailyConditions.DayKeyFor(DateTime.Now.Date);
        }

        void OnDisable()
        {
            RaceCourses.CourseFinished -= OnRaceFinished;
        }

        float findRiderAt, findLiftsAt;   // a missing object is looked for now and then, not every frame

        void Start()
        {
            rider = FindAnyObjectByType<RiderMotor>();
            lifts = FindAnyObjectByType<LiftSystem>();
        }

        void Update()
        {
            if (Time.timeScale <= 0f) return;
            if (!rider)
            {
                if (Time.unscaledTime < findRiderAt) return;
                findRiderAt = Time.unscaledTime + 0.5f;
                rider = FindAnyObjectByType<RiderMotor>();
                if (!rider) return;
            }
            if (!lifts && Time.unscaledTime >= findLiftsAt)
            {
                findLiftsAt = Time.unscaledTime + 1f;
                lifts = FindAnyObjectByType<LiftSystem>();
            }

            float dt = Time.deltaTime;
            var pos = rider.transform.position;
            if (!hasPos)
            {
                lastPos = pos;
                lastScore = rider.Score;
                lastAwards = rider.Awards;
                wasCarried = rider.Carried;
                hasPos = true;
                return;
            }

            if (rider.Score < lastScore)
            {
                RunChallenges.ResetLiveRun();
                lastScore = rider.Score;
                lastAwards = rider.Awards;
                lastPos = pos;
                return;
            }

            int newlyAwarded = 0;
            if (rider.Score > lastScore && rider.Awards != lastAwards)
                newlyAwarded = rider.Score - lastScore;
            lastScore = rider.Score;
            lastAwards = rider.Awards;

            var step = pos - lastPos;
            lastPos = pos;
            bool teleported = step.sqrMagnitude > 400f;

            // Detect lift discovery when boarding a lift.
            if (rider.Carried && !wasCarried)
                RecordNearestLift();
            wasCarried = rider.Carried;

            if (teleported || rider.Carried) return;

            var map = MountainShape.Map;
            int piste = MountainShape.PisteAt(pos.x, pos.z, out float onPiste);
            bool onGroomed = piste >= 0 && onPiste >= PisteDiscoverWeight
                             && MountainShape.VillageGround(pos.x, pos.z) < 0.2f
                             && step.magnitude >= PisteDiscoverMinSpeed * dt;

            // Piste discovery: 60 m actually skied inside the run (not its edge, not the village).
            if (onGroomed && map != null && piste < map.Pistes.Length)
            {
                if (piste == currentPiste)
                {
                    onPisteTimer += step.magnitude;     // metres skied on this run
                    if (onPisteTimer >= PisteDiscoverMetres)
                        LiftPassProgression.DiscoverPiste(map.Id, piste, map.Pistes[piste].Name, notify: true);
                }
                else
                {
                    currentPiste = piste;
                    onPisteTimer = 0f;
                }
            }
            else if (piste != currentPiste)     // a slow turn or a stop on the same run keeps the count
            {
                currentPiste = -1;
                onPisteTimer = 0f;
            }

            float planarDist = new Vector2(step.x, step.z).magnitude;
            float descent = step.y < 0f && rider.IsSliding ? -step.y : 0f;
            bool inDeepPowder = rider.IsSliding && rider.Grounded && rider.SinkDepth > 0.08f;
            bool airborne = !rider.Grounded && rider.IsSliding && !rider.WingOpen && !rider.Wingsuit;

            var snap = RunChallenges.Live;
            RunChallenges.StepLive(
                ref snap, dt,
                rider.IsSliding ? rider.SpeedKmh : 0f,
                descent,
                rider.IsSliding ? planarDist : 0f,
                onGroomed && rider.IsSliding,
                inDeepPowder,
                rider.Grinding,
                airborne,
                rider.Crashed,
                newlyAwarded);
            RunChallenges.SetLiveSnapshot(snap);

            commitDue -= dt;
            if (commitDue <= 0f)
            {
                commitDue = CommitInterval;
                if (map != null)
                {
                    RunChallenges.CommitSnapshot(map.Id, cachedDayKey, notify: true);
                    LiftPassProgression.CheckTierUpgrade(map, notify: true);
                }
            }
        }

        void RecordNearestLift()
        {
            var map = MountainShape.Map;
            if (map == null || map.Lifts == null || !rider) return;
            var pos2 = new Vector2(rider.transform.position.x, rider.transform.position.z);
            int best = -1;
            float bestSqr = 80f * 80f;
            for (int i = 0; i < map.Lifts.Length; i++)
            {
                float dBot = (map.Lifts[i].Bottom - pos2).sqrMagnitude;
                float dTop = (map.Lifts[i].Top - pos2).sqrMagnitude;
                float d = Mathf.Min(dBot, dTop);
                if (d < bestSqr) { bestSqr = d; best = i; }
            }
            if (best >= 0)
                LiftPassProgression.RecordLiftRide(map.Id, best, map.Lifts[best].Name, notify: true);
        }

        void OnRaceFinished(CourseDef course, CourseRun run, bool isNewRecord)
        {
            var map = MountainShape.Map;
            if (map == null) return;
            RunChallenges.RecordRaceFinish(run.Total, run.Missed, map.Id, cachedDayKey);
            LiftPassProgression.CheckTierUpgrade(map, notify: true);
        }
    }
}
