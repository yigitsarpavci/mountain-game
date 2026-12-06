using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Lifetime statistics kept across sessions (PlayerPrefs): money earned and spent, points,
    /// time and distance per sport, top speed, longest and highest jump, falls, lift rides,
    /// metres skied down. It only watches the rider, so no game code has to report to it.
    /// </summary>
    public class PlayerStats : MonoBehaviour
    {
        const string Prefix = "mountain.stats.";
        static readonly MoveKind[] Kinds = (MoveKind[])System.Enum.GetValues(typeof(MoveKind));

        // ----- stored values -----
        public static float TopSpeedKmh { get => Get("topSpeed"); private set => Set("topSpeed", value); }
        public static float LongestJump { get => Get("longestJump"); private set => Set("longestJump", value); }
        public static float LongestAir { get => Get("longestAir"); private set => Set("longestAir", value); }
        public static float Descent { get => Get("descent"); private set => Set("descent", value); }
        public static int Falls { get => (int)Get("falls"); private set => Set("falls", value); }
        public static int LiftRides { get => (int)Get("lifts"); private set => Set("lifts", value); }
        public static int Jumps { get => (int)Get("jumps"); private set => Set("jumps", value); }
        public static int Earned { get => (int)Get("earned"); private set => Set("earned", value); }
        public static int SpentCoins { get => (int)Get("spent"); private set => Set("spent", value); }
        public static int PointsTotal { get => (int)Get("points"); private set => Set("points", value); }
        public static int BestRunPoints { get => (int)Get("bestPoints"); private set => Set("bestPoints", value); }
        public static float PlayTime { get => Get("playTime"); private set => Set("playTime", value); }
        public static float TimeIn(MoveKind kind) => Get(TimeKeys[(int)kind]);
        public static float DistanceIn(MoveKind kind) => Get(DistanceKeys[(int)kind]);

        // Names are put together once: several are asked for every frame.
        static readonly string[] TimeKeys = Named("time."), DistanceKeys = Named("distance.");
        static readonly System.Collections.Generic.Dictionary<string, string> full = new();

        static string[] Named(string what)
        {
            int count = 0;
            foreach (MoveKind kind in System.Enum.GetValues(typeof(MoveKind))) count = Mathf.Max(count, (int)kind + 1);
            var names = new string[count];
            for (int i = 0; i < count; i++) names[i] = what + (MoveKind)i;
            return names;
        }

        static string Full(string key)
        {
            if (!full.TryGetValue(key, out var name)) full[key] = name = Prefix + key;
            return name;
        }

        static float Get(string key) => PlayerPrefs.GetFloat(Full(key), 0f);
        static void Set(string key, float value) { PlayerPrefs.SetFloat(Full(key), value); dirty = true; }
        static void Add(string key, float amount) => Set(key, Get(key) + amount);
        static bool dirty;

        /// <summary>Clears every statistic.</summary>
        public static void ResetAll()
        {
            foreach (var key in new[] { "topSpeed", "longestJump", "longestAir", "descent", "falls", "lifts", "jumps",
                                        "earned", "spent", "points", "bestPoints", "playTime" })
                PlayerPrefs.DeleteKey(Prefix + key);
            foreach (var kind in Kinds)
            {
                PlayerPrefs.DeleteKey(Prefix + "time." + kind);
                PlayerPrefs.DeleteKey(Prefix + "distance." + kind);
            }
            PlayerPrefs.Save();
        }

        // ----- watching -----
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<PlayerStats>()) return;
            var go = new GameObject("Player Stats") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            go.AddComponent<PlayerStats>();
        }

        RiderMotor rider;
        Vector3 lastPosition, takeOff;
        bool wasGrounded = true, wasCrashed, wasCarried, known;
        int lastCoins = -1, lastScore, lastAwards;
        float saveDue, findDue;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (Time.timeScale <= 0f) return;            // paused menus do not count as play
            if (!rider)
            {
                findDue -= dt;
                if (findDue > 0f) return;
                findDue = 1f;
                rider = FindAnyObjectByType<RiderMotor>();
                known = false;
                if (!rider) return;
            }

            var pos = rider.transform.position;
            if (!known)
            {
                lastPosition = takeOff = pos;
                wasGrounded = rider.Grounded;
                wasCrashed = rider.Crashed;
                wasCarried = rider.Carried;
                lastScore = rider.Score;
                lastAwards = rider.Awards;
                known = true;
            }

            PlayTime += Time.deltaTime;
            Money();
            Points();

            var step = pos - lastPosition;
            lastPosition = pos;
            bool teleported = step.sqrMagnitude > 400f;   // respawn, map travel, heli drop
            if (!rider.Carried && !teleported)
            {
                var kind = rider.Kind;
                Add(TimeKeys[(int)kind], Time.deltaTime);
                Add(DistanceKeys[(int)kind], new Vector2(step.x, step.z).magnitude);
                if (step.y < 0f && kind != MoveKind.Walk) Descent += -step.y;
                // Only riding speed counts: a teleport or a fall can spike the body's velocity for a frame.
                if (!rider.Crashed && rider.Grounded && kind != MoveKind.Walk && rider.SpeedKmh > TopSpeedKmh
                    && step.magnitude / Mathf.Max(Time.deltaTime, 1e-4f) * 3.6f < rider.SpeedKmh * 1.5f + 10f)
                    TopSpeedKmh = Mathf.Min(rider.SpeedKmh, 200f);
            }

            // Jumps: from leaving the snow to touching it again, a real jump only.
            if (wasGrounded && !rider.Grounded) takeOff = pos;
            if (!wasGrounded && rider.Grounded && !teleported && !rider.Carried)
            {
                float air = rider.LastAirTime;
                if (air > 0.35f)
                {
                    Jumps++;
                    float length = new Vector2(pos.x - takeOff.x, pos.z - takeOff.z).magnitude;
                    if (!rider.Crashed && length > LongestJump && length < 500f) LongestJump = length;
                    if (air > LongestAir && air < 60f) LongestAir = air;
                }
            }
            wasGrounded = rider.Grounded;

            if (rider.Crashed && !wasCrashed) Falls++;
            wasCrashed = rider.Crashed;
            if (rider.Carried && !wasCarried) LiftRides++;
            wasCarried = rider.Carried;

            saveDue -= dt;
            if (saveDue <= 0f) { saveDue = 10f; Flush(); }
        }

        void Money()
        {
            int coins = Wallet.Coins;
            if (lastCoins >= 0)
            {
                int change = coins - lastCoins;
                if (change > 0) Earned += change;
                else if (change < 0) SpentCoins += -change;
            }
            lastCoins = coins;
        }

        void Points()
        {
            int score = rider.Score;
            // Only points won on the snow: a saved score put back is not earned again.
            if (score > lastScore && rider.Awards != lastAwards) PointsTotal += score - lastScore;
            lastAwards = rider.Awards;
            if (score > BestRunPoints) BestRunPoints = score;
            lastScore = score;
        }

        static void Flush()
        {
            if (!dirty) return;
            dirty = false;
            PlayerPrefs.Save();
        }

        void OnApplicationPause(bool paused) { if (paused) Flush(); }
        void OnApplicationQuit() => Flush();
        void OnDestroy() => Flush();
    }
}
