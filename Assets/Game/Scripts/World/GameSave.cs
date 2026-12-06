using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Mountain
{
    /// <summary>
    /// Where you were when you left: for each mountain your place and which way you faced, the
    /// points, the time of day and the weather. (Money, character and clothes keep themselves.)
    /// </summary>
    public static class GameSave
    {
        [Serializable]
        public struct Spot
        {
            public bool placed;             // a position worth going back to was taken
            public Vector3 position;
            public float heading;
            public int score, time, weather;
        }

        const string Prefix = "mountain.save.", LastKey = "mountain.save.last";

        public static string Write(in Spot spot) => JsonUtility.ToJson(spot);

        public static bool TryRead(string text, out Spot spot)
        {
            spot = default;
            if (string.IsNullOrEmpty(text)) return false;
            try { spot = JsonUtility.FromJson<Spot>(text); }
            catch (ArgumentException) { return false; }
            return true;
        }

        public static string LastMap => PlayerPrefs.GetString(LastKey, "");

        public static bool Load(string map, out Spot spot) => TryRead(PlayerPrefs.GetString(Prefix + map, ""), out spot);

        public static void Store(string map, in Spot spot)
        {
            PlayerPrefs.SetString(Prefix + map, Write(spot));
            PlayerPrefs.SetString(LastKey, map);
        }

        public static void Forget(string map) => PlayerPrefs.DeleteKey(Prefix + map);

        /// <summary>
        /// Whether a saved place can still be stood on: finite, on the map, and neither under the
        /// snow nor up in the air (the mountain may have been rebuilt since).
        /// </summary>
        public static bool Sound(Vector3 at, float ground)
        {
            if (float.IsNaN(at.x + at.y + at.z) || float.IsInfinity(at.x + at.y + at.z)) return false;
            return at.y > ground - 0.6f && at.y < ground + 2.5f;
        }
    }

    /// <summary>Puts you back where you were, and keeps note as you play.</summary>
    public class SaveKeeper : MonoBehaviour
    {
        const float Every = 4f;

        RiderMotor rider;
        EnvironmentController surroundings;
        GameSave.Spot spot;
        string map;
        float due = Every;
        int frames;
        bool restored;
        static bool resumed;             // the mountain you were last on has been opened

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => resumed = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Watch()
        {
            SceneManager.sceneLoaded -= Add;
            SceneManager.sceneLoaded += Add;
        }

        static void Add(Scene scene, LoadSceneMode mode)
        {
            if (!FindAnyObjectByType<RiderMotor>() || FindAnyObjectByType<SaveKeeper>()) return;
            SceneManager.MoveGameObjectToScene(new GameObject("Save Keeper", typeof(SaveKeeper)), scene);
        }

        void Start()
        {
            rider = FindAnyObjectByType<RiderMotor>();
            surroundings = FindAnyObjectByType<EnvironmentController>();
            map = gameObject.scene.name;
            // The game opens on the mountain you left it on.
            if (resumed) return;
            resumed = true;
            string last = GameSave.LastMap;
            if (Application.isEditor || NetSession.Online || last == "" || last == map || !Application.CanStreamedLevelBeLoaded(last)) return;
            rider = null;
            SceneManager.LoadScene(last);
        }

        /// <summary>A guest in someone else's game leaves their own save alone.</summary>
        static bool Guest => NetSession.Online && NetSession.Slot > 0;

        void Update()
        {
            if (!rider) return;
            // A few frames in, once everyone has found their own starting places.
            if (!restored)
            {
                if (++frames < 3) return;
                Restore();
                restored = true;
                return;
            }
            due -= Time.unscaledDeltaTime;
            if (due > 0f) return;
            due = Every;
            Note();
        }

        void Restore()
        {
            if (Guest || GameMenu.SkipStartMenu) return;
            // Each mountain keeps its own score: one not yet saved starts from nothing.
            if (!GameSave.Load(map, out spot)) { rider.RestoreScore(0); return; }
            if (surroundings)
            {
                surroundings.Set((TimeOfDay)Mathf.Clamp(spot.time, 0, 3), (Weather)Mathf.Clamp(spot.weather, 0, 4));
            }
            rider.RestoreScore(spot.score);
            if (!spot.placed || float.IsNaN(spot.heading) || float.IsInfinity(spot.heading)) return;
            // A place the map has since been shrunk away from is no place to be put back.
            var flat = new Vector2(spot.position.x, spot.position.z);
            if ((MountainShape.Map.Inside(flat) - flat).sqrMagnitude > 1f) return;
            var from = spot.position + Vector3.up * 1.2f;
            float ground = Physics.Raycast(from, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore)
                           && hit.rigidbody != rider.Body ? hit.point.y : MountainShape.Height(spot.position.x, spot.position.z);
            if (GameSave.Sound(spot.position, ground)) rider.PlaceAt(spot.position + Vector3.up * 0.1f, spot.heading);
        }

        void Note()
        {
            if (!restored || !rider || Guest || GameMenu.SkipStartMenu) return;
            spot.score = rider.Score;
            if (surroundings)
            {
                spot.time = (int)surroundings.time;
                spot.weather = (int)surroundings.weather;
            }
            // Only somewhere you could be set down again: on your own feet, on the ground.
            if (rider.Grounded && !rider.Crashed && !rider.Carried && !rider.Sitting && !rider.IsDriving)
            {
                spot.placed = true;
                spot.position = rider.Body.position;
                spot.heading = rider.Heading;
            }
            GameSave.Store(map, spot);
        }

        void OnApplicationPause(bool paused) { if (paused) Keep(); }
        void OnApplicationQuit() => Keep();
        void OnDisable() => Keep();

        void Keep()
        {
            if (!rider || !rider.Body) return;
            Note();
            PlayerPrefs.Save();
        }

        /// <summary>Starts over on this mountain: at the top, with no points.</summary>
        public static void StartAfresh()
        {
            var keeper = FindAnyObjectByType<SaveKeeper>();
            var motor = FindAnyObjectByType<RiderMotor>();
            if (motor)
            {
                motor.ResetScore();
                motor.TravelTo(0);
            }
            if (!keeper) return;
            GameSave.Forget(keeper.map);
            keeper.spot = default;
        }
    }
}
