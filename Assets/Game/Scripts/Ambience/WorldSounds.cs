using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Mountain
{
    /// <summary>
    /// Everything about the mountain that you can hear: lift stations and their cables, other
    /// skiers going by, boots, talk, the bar, fires, flags and horses left standing. A handful
    /// of voices are moved to whatever of each kind is nearest.
    /// </summary>
    public class WorldSounds : MonoBehaviour
    {
        // Strengths at 1 m, dB: roughly what each makes in real life.
        const float StationNoise = 87f, CableNoise = 73f, TowerNoise = 80f, SkiNoise = 79f, BootNoise = 64f,
                    TalkNoise = 68f, TableNoise = 70f, BarNoise = 77f, FireNoise = 62f, FlagNoise = 67f,
                    ChildNoise = 78f, HorseNoise = 73f;

        const int Skiers = 8, Walkers = 6, Talkers = 4, Flags = 2;

        class Cable
        {
            public LiftLine line;
            public Voice3D rope, passing;
            public int carrier = -1;
            public float nearestWas;
        }

        readonly List<Cable> cables = new();
        readonly List<NpcCrowd.Heard> heard = new();
        readonly List<Transform> wantedScratch = new();
        Vector3 sortFrom;
        System.Comparison<NpcCrowd.Heard> byDistance;
        readonly Voice3D[] skiers = new Voice3D[Skiers], boots = new Voice3D[Walkers], talk = new Voice3D[Talkers], flags = new Voice3D[Flags];
        readonly Transform[] skiing = new Transform[Skiers], walking = new Transform[Walkers];
        readonly float[] skiSpeed = new float[Skiers];
        readonly int[] stepWas = new int[Walkers];
        readonly List<(Voice3D voice, float due)> horses = new();
        NpcCrowd crowd;
        FlagFlutter cloths;
        Transform ear;
        float sortDue, childDue = 20f;
        Voice3D child;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Watch()
        {
            SceneManager.sceneLoaded -= Add;
            SceneManager.sceneLoaded += Add;
        }

        static void Add(Scene scene, LoadSceneMode mode)
        {
            if (!FindAnyObjectByType<RiderMotor>() || FindAnyObjectByType<WorldSounds>()) return;
            SceneManager.MoveGameObjectToScene(new GameObject("World Sounds", typeof(WorldSounds)), scene);
        }

        Voice3D Make(string name, string clip, float decibels, bool loop = true, Transform at = null, Vector3 local = default) =>
            Voice3D.Make(name, at ? at : transform, local, clip == null ? null : SoundBank.Get(clip), decibels, loop, true);

        void Start()
        {
            crowd = FindAnyObjectByType<NpcCrowd>();
            cloths = FindAnyObjectByType<FlagFlutter>();
            foreach (var line in FindObjectsByType<LiftLine>()) Lift(line);

            foreach (var place in FindObjectsByType<Interactable>())
                if (place.kind == PlaceKind.Bar && !IndoorArea.At(place.transform.position))
                    Make("Bar Talk", "crowd-restaurant", BarNoise, true, place.transform, new Vector3(0f, 1.4f, 0f)).level = 0.8f;

            foreach (var light in FindObjectsByType<Light>(FindObjectsInactive.Include))
                if (light.name == "Fire Light")
                    Make("Crackle", "fire", FireNoise, true, light.transform).level = 1f;

            foreach (var horse in FindObjectsByType<HorseVisual>())
                if (!horse.motor)
                    horses.Add((Make("Horse Breath", null, HorseNoise, false, horse.transform, new Vector3(0f, 1.6f, 0.9f)), Random.Range(4f, 20f)));

            for (int i = 0; i < Skiers; i++) skiers[i] = Make("Passing Skis", i % 2 == 0 ? "ski-glide" : "ski-glide2", SkiNoise);
            for (int i = 0; i < Walkers; i++) boots[i] = Make("Their Boots", null, BootNoise, false);
            for (int i = 0; i < Talkers; i++) talk[i] = Make("Talk", "crowd-outside", TalkNoise);
            for (int i = 0; i < Flags; i++) flags[i] = Make("Flag Cloth", "flag", FlagNoise);
            child = Make("Child", null, ChildNoise, false);
        }

        void Lift(LiftLine line)
        {
            if (line.Loop == null) return;
            bool surface = line.Kind != LiftKind.Chair && line.Kind != LiftKind.Gondola;
            foreach (float at in new[] { line.Loop.BoardUp, line.Loop.BoardDown })
            {
                var drive = Make(line.Title + " Station", "lift-station", surface ? StationNoise - 5f : StationNoise);
                drive.transform.position = line.Loop.Path.PointAt(at);
                drive.level = 0.85f;
                drive.Pitch = line.Kind == LiftKind.Gondola ? 0.9f : surface ? 1.12f : 1f;
            }
            var cable = new Cable { line = line, rope = Make(line.Title + " Cable", "lift-creak", CableNoise),
                                    passing = Make(line.Title + " Carrier", null, TowerNoise, false) };
            cables.Add(cable);
        }

        /// <summary>The point on a path nearest to somewhere, as a distance along it.</summary>
        static float Nearest(LiftPath path, Vector3 to, out Vector3 point)
        {
            var points = path.Points;
            float best = float.MaxValue, along = 0f, run = 0f;
            point = points[0];
            for (int i = 1; i < points.Count; i++)
            {
                var a = points[i - 1];
                var ab = points[i] - a;
                float length = ab.magnitude;
                float t = Mathf.Clamp01(Vector3.Dot(to - a, ab) / Mathf.Max(1e-4f, length * length));
                float d = (a + ab * t - to).sqrMagnitude;
                if (d < best) { best = d; point = a + ab * t; along = run + length * t; }
                run += length;
            }
            return along;
        }

        void Update()
        {
            if (!ear)
            {
                var listener = FindAnyObjectByType<AudioListener>();
                if (!listener) return;
                ear = listener.transform;
            }
            var at = ear.position;
            sortDue -= Time.deltaTime;
            bool sort = sortDue <= 0f;
            if (sort)
            {
                sortDue = 0.25f;
                Share(at);
            }
            Others(Time.deltaTime);

            foreach (var cable in cables)
            {
                if (!sort) continue;
                Nearest(cable.line.Loop.Path, at, out var point);
                cable.rope.transform.position = point;
                cable.rope.level = 0.9f;
                // A chair or cabin passing close rattles and clunks as it goes.
                var carriers = cable.line.carriers;
                int near = -1;
                float best = 14f * 14f;
                for (int i = 0; i < carriers.Length; i++)
                {
                    float d = (carriers[i].position - at).sqrMagnitude;
                    if (d < best) { best = d; near = i; }
                }
                if (near >= 0 && near != cable.carrier)
                {
                    cable.passing.transform.position = carriers[near].position;
                    cable.passing.Once(SoundBank.Get("lift-tower"), 0.9f, Random.Range(0.9f, 1.1f));
                }
                cable.carrier = near;
            }

            float wind = Breeze.Wind.magnitude;
            for (int i = 0; i < Flags; i++)
            {
                if (flags[i].level <= 0f) continue;
                flags[i].level = Mathf.Lerp(0.2f, 1f, Mathf.InverseLerp(0.5f, 12f, wind));
                flags[i].Pitch = 0.9f + 0.02f * Mathf.Min(10f, wind);
            }

            for (int i = 0; i < horses.Count; i++)
            {
                var (voice, due) = horses[i];
                due -= Time.deltaTime;
                if (due <= 0f)
                {
                    due = Random.Range(9f, 30f);
                    float pick = Random.value;
                    voice.Once(SoundBank.Get(pick < 0.55f ? "horse-breath" : pick < 0.9f ? "horse-snort" : "horse-neigh"),
                               Random.Range(0.6f, 1f), Random.Range(0.93f, 1.07f));
                }
                horses[i] = (voice, due);
            }
        }

        /// <summary>Hands the voices round to the nearest skiers, walkers, talkers and flags.</summary>
        void Share(Vector3 at)
        {
            heard.Clear();
            if (crowd) crowd.Listen(at, 70f, heard);
            sortFrom = at;
            byDistance ??= (a, b) => (a.body.position - sortFrom).sqrMagnitude.CompareTo((b.body.position - sortFrom).sqrMagnitude);
            heard.Sort(byDistance);

            Hand(skiing, NpcCrowd.Doing.Skiing);
            Hand(walking, NpcCrowd.Doing.Walking);
            for (int i = 0; i < Skiers; i++)
                if (skiing[i]) skiSpeed[i] = Of(skiing[i]).speed;

            // One voice for each knot of people talking, not one for each of them.
            int used = 0;
            foreach (var person in heard)
            {
                if (used >= Talkers) break;
                if (person.doing != NpcCrowd.Doing.Talking && person.doing != NpcCrowd.Doing.Sitting) continue;
                var place = person.body.position + Vector3.up * 1.5f;
                bool covered = false;
                for (int k = 0; k < used; k++) covered |= (talk[k].transform.position - place).sqrMagnitude < 36f;
                if (covered) continue;
                var voice = talk[used++];
                bool seated = person.doing == NpcCrowd.Doing.Sitting;
                voice.Clip = SoundBank.Get(seated ? "crowd-bar" : "crowd-outside");
                voice.Strength(seated ? TableNoise : TalkNoise);
                voice.transform.position = place;
                voice.level = 0.75f;
            }
            for (int k = used; k < Talkers; k++) talk[k].level = 0f;

            childDue -= 0.25f;
            if (childDue <= 0f && used > 0)
            {
                childDue = Random.Range(45f, 110f);
                child.transform.position = talk[Random.Range(0, used)].transform.position;
                child.Once(SoundBank.Get("kids-laugh"), 0.7f, Random.Range(0.95f, 1.08f));
            }

            if (!cloths) return;
            int first = -1, second = -1;
            float a = 60f * 60f, b = 60f * 60f;
            var all = cloths.Cloths;
            if (all == null) return;
            for (int i = 0; i < all.Count; i++)
            {
                if (!all[i]) continue;
                float d = (all[i].position - at).sqrMagnitude;
                if (d < a) { b = a; second = first; a = d; first = i; }
                else if (d < b) { b = d; second = i; }
            }
            for (int i = 0; i < Flags; i++)
            {
                int pick = i == 0 ? first : second;
                if (pick < 0) { flags[i].level = 0f; continue; }
                flags[i].transform.position = all[pick].position;
                flags[i].level = 0.5f;
            }
        }

        NpcCrowd.Heard Of(Transform body)
        {
            foreach (var person in heard)
                if (person.body == body) return person;
            return default;
        }

        /// <summary>Those who have a voice keep it while they are among the nearest; the rest are shared out.</summary>
        void Hand(Transform[] slots, NpcCrowd.Doing doing)
        {
            var wanted = wantedScratch;      // reused: this runs four times a second
            wanted.Clear();
            foreach (var person in heard)
                if (person.doing == doing && wanted.Count < slots.Length) wanted.Add(person.body);
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] && !wanted.Remove(slots[i])) slots[i] = null;
            for (int i = 0; i < slots.Length && wanted.Count > 0; i++)
                if (!slots[i])
                {
                    slots[i] = wanted[0];
                    wanted.RemoveAt(0);
                    if (doing == NpcCrowd.Doing.Walking) stepWas[i] = int.MinValue;
                }
        }

        void Others(float dt)
        {
            for (int i = 0; i < Skiers; i++)
            {
                var body = skiing[i];
                if (!body) { skiers[i].level = 0f; continue; }
                skiers[i].transform.position = body.position;
                float pace = Mathf.InverseLerp(0.5f, 13f, skiSpeed[i]);
                // Each turn swells and fades.
                skiers[i].level = pace * (0.6f + 0.55f * Mathf.PerlinNoise(Time.time * 1.6f, i * 7.3f));
                skiers[i].Pitch = 0.88f + 0.32f * pace;
            }
            for (int i = 0; i < Walkers; i++)
            {
                var body = walking[i];
                if (!body || !crowd) continue;
                int step = crowd.StepOf(body);
                if (step == stepWas[i]) continue;
                bool first = stepWas[i] == int.MinValue;
                stepWas[i] = step;
                if (first) continue;
                boots[i].transform.position = body.position;
                boots[i].Once(SoundBank.Any(IndoorArea.At(body.position) ? "step-wood" : "step-snow"),
                              Random.Range(0.55f, 0.85f), Random.Range(0.9f, 1.1f));
            }
        }
    }
}
