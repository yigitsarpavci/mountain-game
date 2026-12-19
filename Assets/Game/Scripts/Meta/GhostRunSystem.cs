using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Mountain
{
    /// <summary>One sampled rider frame along a recorded run (10 Hz, compact value type).</summary>
    [Serializable]
    public struct GhostSample
    {
        public float t;
        public float x, y, z;
        public float heading;
        public float edge;
        public float tuck;
        public byte airborne;

        public Vector3 Position => new(x, y, z);

        public static GhostSample Lerp(in GhostSample a, in GhostSample b, float u) => new()
        {
            t = Mathf.Lerp(a.t, b.t, u),
            x = Mathf.Lerp(a.x, b.x, u),
            y = Mathf.Lerp(a.y, b.y, u),
            z = Mathf.Lerp(a.z, b.z, u),
            heading = Mathf.LerpAngle(a.heading, b.heading, u),
            edge = Mathf.Lerp(a.edge, b.edge, u),
            tuck = Mathf.Lerp(a.tuck, b.tuck, u),
            airborne = u < 0.5f ? a.airborne : b.airborne
        };
    }

    /// <summary>
    /// Open, versioned JSON format for a recorded best run / ghost replay (Ideas #12, #29, #30).
    /// Saved offline in persistentDataPath/Ghosts/ so runs are portable and shareable between players.
    /// </summary>
    [Serializable]
    public class GhostRunData
    {
        public int formatVersion = 1;
        public string mapId = "";
        public string courseName = "";
        public float totalSeconds;
        public int missedGates;
        public bool board;              // ridden on a snowboard (absent in older files: skis)
        public GhostSample[] samples = Array.Empty<GhostSample>();

        public bool Valid => samples != null && samples.Length >= 2 && totalSeconds > 0f;

        public string ToJson() => JsonUtility.ToJson(this, false);

        public static bool TryFromJson(string json, out GhostRunData data)
        {
            data = null;
            if (string.IsNullOrEmpty(json)) return false;
            try
            {
                data = JsonUtility.FromJson<GhostRunData>(json);
                return data != null && data.Valid;
            }
            catch (ArgumentException)
            {
                data = null;
                return false;
            }
        }

        /// <summary>Interpolates the ghost state at playback time <paramref name="time"/> using binary search.</summary>
        public GhostSample SampleAt(float time)
        {
            if (samples == null || samples.Length == 0) return default;
            if (samples.Length == 1 || time <= samples[0].t) return samples[0];
            int last = samples.Length - 1;
            if (time >= samples[last].t) return samples[last];

            int lo = 0, hi = last;
            while (lo + 1 < hi)
            {
                int mid = (lo + hi) >> 1;
                if (samples[mid].t <= time) lo = mid;
                else hi = mid;
            }
            float span = samples[hi].t - samples[lo].t;
            float u = span > 1e-5f ? Mathf.Clamp01((time - samples[lo].t) / span) : 0f;
            return GhostSample.Lerp(samples[lo], samples[hi], u);
        }

        /// <summary>
        /// The same, but on a smooth curve through the samples: ten a second joined by straight lines turn at every
        /// one, which shows as a twitch at speed. Also gives how fast it is going (m/s).
        /// </summary>
        public GhostSample SmoothAt(float time, out Vector3 velocity)
        {
            velocity = Vector3.zero;
            var plain = SampleAt(time);
            int n = samples == null ? 0 : samples.Length;
            if (n < 2) return plain;
            int lo = 0, hi = n - 1;
            time = Mathf.Clamp(time, samples[0].t, samples[hi].t);
            while (lo + 1 < hi)
            {
                int mid = (lo + hi) >> 1;
                if (samples[mid].t <= time) lo = mid; else hi = mid;
            }
            float span = samples[hi].t - samples[lo].t;
            if (span <= 1e-4f) return plain;
            float u = (time - samples[lo].t) / span, u2 = u * u, u3 = u2 * u;
            var a = samples[lo].Position; var b = samples[hi].Position;
            if ((b - a).sqrMagnitude > 400f) return plain;                    // a jump in the recording is not a path
            Vector3 va = RateAt(lo), vb = RateAt(hi);
            var at = (2f * u3 - 3f * u2 + 1f) * a + (u3 - 2f * u2 + u) * span * va + (3f * u2 - 2f * u3) * b + (u3 - u2) * span * vb;
            plain.x = at.x; plain.y = at.y; plain.z = at.z;
            velocity = Vector3.Lerp(va, vb, u);
            float ha = TurnAt(lo), hb = TurnAt(hi), turn = Mathf.DeltaAngle(samples[lo].heading, samples[hi].heading);
            plain.heading = samples[lo].heading + (u3 - 2f * u2 + u) * span * ha + (3f * u2 - 2f * u3) * turn + (u3 - u2) * span * hb;
            float eased = u2 * (3f - 2f * u);
            plain.edge = Mathf.Lerp(samples[lo].edge, samples[hi].edge, eased);
            plain.tuck = Mathf.Lerp(samples[lo].tuck, samples[hi].tuck, eased);
            return plain;
        }

        Vector3 RateAt(int i)
        {
            int a = Mathf.Max(0, i - 1), b = Mathf.Min(samples.Length - 1, i + 1);
            return (samples[b].Position - samples[a].Position) / Mathf.Max(1e-3f, samples[b].t - samples[a].t);
        }

        float TurnAt(int i)
        {
            int a = Mathf.Max(0, i - 1), b = Mathf.Min(samples.Length - 1, i + 1);
            return Mathf.DeltaAngle(samples[a].heading, samples[b].heading) / Mathf.Max(1e-3f, samples[b].t - samples[a].t);
        }

        /// <summary>
        /// Estimates the ghost's elapsed time when passing nearest to <paramref name="worldPos"/>,
        /// allowing live split delta calculation (negative = player ahead of ghost).
        /// </summary>
        public float EstimateTimeAtPosition(Vector3 worldPos, int hintIndex, out int bestIndex)
        {
            bestIndex = 0;
            if (samples == null || samples.Length == 0) return 0f;
            int n = samples.Length;
            int start = Mathf.Clamp(hintIndex - 12, 0, n - 1);
            int end = Mathf.Clamp(hintIndex + 40, 0, n - 1);
            if (hintIndex < 0) { start = 0; end = n - 1; }

            float bestSqr = float.MaxValue;
            int best = start;
            for (int i = start; i <= end; i++)
            {
                float dx = samples[i].x - worldPos.x;
                float dz = samples[i].z - worldPos.z;
                float d = dx * dx + dz * dz;
                if (d < bestSqr) { bestSqr = d; best = i; }
            }
            bestIndex = best;
            return samples[best].t;
        }
    }

    /// <summary>Pure zero-allocation sample recorder (10 Hz, capped at 2 minutes).</summary>
    public sealed class GhostRecorder
    {
        public const float SampleInterval = 0.1f;
        public const int MaxSamples = 1200;

        readonly GhostSample[] buffer = new GhostSample[MaxSamples];
        int count;
        float elapsed;
        float nextSampleAt;

        public bool Recording { get; private set; }
        public int Count => count;
        public float Elapsed => elapsed;

        public void Begin(Vector3 pos, float heading, float edge, float tuck, bool airborne)
        {
            count = 0;
            elapsed = 0f;
            nextSampleAt = SampleInterval;
            Recording = true;
            Push(0f, pos, heading, edge, tuck, airborne);
        }

        public void Step(float dt, Vector3 pos, float heading, float edge, float tuck, bool airborne)
        {
            if (!Recording || dt <= 0f) return;
            elapsed += dt;
            if (elapsed < nextSampleAt || count >= MaxSamples) return;
            while (nextSampleAt <= elapsed && count < MaxSamples)
                nextSampleAt += SampleInterval;
            Push(elapsed, pos, heading, edge, tuck, airborne);
        }

        public GhostRunData Finish(string mapId, string courseName, float totalSeconds, int missedGates,
                                   Vector3 endPos, float heading, float edge, float tuck, bool airborne)
        {
            if (Recording && count < MaxSamples && (count == 0 || elapsed - buffer[count - 1].t > 0.02f))
                Push(Mathf.Max(elapsed, totalSeconds > 0f ? totalSeconds : elapsed), endPos, heading, edge, tuck, airborne);
            Recording = false;
            if (count < 2) return null;
            var copy = new GhostSample[count];
            Array.Copy(buffer, copy, count);
            return new GhostRunData
            {
                formatVersion = 1,
                mapId = mapId ?? "",
                courseName = courseName ?? "",
                totalSeconds = totalSeconds > 0f ? totalSeconds : elapsed,
                missedGates = missedGates,
                samples = copy
            };
        }

        public void Cancel()
        {
            Recording = false;
            count = 0;
        }

        void Push(float t, Vector3 pos, float heading, float edge, float tuck, bool airborne)
        {
            if (count >= MaxSamples) return;
            buffer[count++] = new GhostSample
            {
                t = t,
                x = pos.x,
                y = pos.y,
                z = pos.z,
                heading = heading,
                edge = edge,
                tuck = tuck,
                airborne = airborne ? (byte)1 : (byte)0
            };
        }
    }

    /// <summary>
    /// Records best race runs and free-run replays, persists them as portable JSON files under
    /// persistentDataPath/Ghosts/, and draws the run again as a translucent skier, the same live figure the people
    /// on the mountain are, with two fading ski lines behind it and a live split delta.
    /// Toggle ghost visibility / free-run replay with F6.
    /// </summary>
    public class GhostRunSystem : MonoBehaviour
    {
        const string EnabledPrefKey = "mountain.ghost.enabled";
        const string FreeRunName = "__freerun__";

        public static GhostRunSystem Instance { get; private set; }
        public static bool GhostEnabled
        {
            get => PlayerPrefs.GetInt(EnabledPrefKey, 1) != 0;
            set { PlayerPrefs.SetInt(EnabledPrefKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>True when a ghost is actively racing or replaying on the slope.</summary>
        public static bool Playing => Instance && Instance.playing && Instance.activeGhost != null;
        /// <summary>Live split delta in seconds (negative = player ahead of ghost, positive = behind).</summary>
        public static float LiveSplitDelta { get; private set; }
        public static bool HasLiveSplit { get; private set; }
        public static string ActiveGhostLabel { get; private set; } = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            LiveSplitDelta = 0f;
            HasLiveSplit = false;
            ActiveGhostLabel = "";
        }

        readonly GhostRecorder raceRecorder = new();
        readonly GhostRecorder freeRecorder = new();
        readonly Dictionary<string, GhostRunData> cache = new();

        RiderMotor rider;
        GhostRunData activeGhost;
        GhostRunData lastFreeRun;
        bool playing;
        bool playingRaceGhost;
        float playTime;
        int splitHintIndex = -1;

        Transform ghostRoot;
        Puppet figure;
        readonly TrailRenderer[] lines = new TrailRenderer[2];
        Material ghostMat, lineMat;
        float stroke, flown;
        bool freeBoard;

        void Awake()
        {
            Instance = this;
        }

        void OnEnable()
        {
            RaceCourses.CourseStarted += OnRaceStarted;
            RaceCourses.CourseFinished += OnRaceFinished;
            RaceCourses.CourseStopped += OnRaceStopped;
        }

        void OnDisable()
        {
            RaceCourses.CourseStarted -= OnRaceStarted;
            RaceCourses.CourseFinished -= OnRaceFinished;
            RaceCourses.CourseStopped -= OnRaceStopped;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (ghostMat) Destroy(ghostMat);
            if (lineMat) Destroy(lineMat);
            if (ghostRoot) Destroy(ghostRoot.gameObject);
        }

        float findRiderAt;   // a missing rider is looked for now and then, not every frame

        void Start()
        {
            rider = FindAnyObjectByType<RiderMotor>();
            BuildGhostVisual();
            SetGhostVisible(false);
        }

        void Update()
        {
            if (!rider)
            {
                if (Time.unscaledTime < findRiderAt) return;
                findRiderAt = Time.unscaledTime + 0.5f;
                rider = FindAnyObjectByType<RiderMotor>();
                if (!rider) return;
            }

            // F6: toggle ghost visibility, or start a free-run replay from the current/session run.
            if (!GameMenu.IsOpen && !GameMenu.PhotoModeActive && !MapView.IsOpen
                && !PrototypeHud.HelpOpen && !InteractionSystem.MenuOpen && !RadialWheel.Busy)
            {
                var kb = Keyboard.current;
                if (kb != null && kb.f6Key.wasPressedThisFrame)
                    HandleToggleKey();
            }

            if (Time.timeScale <= 0f) return;
            float dt = Time.deltaTime;
            var pos = rider.transform.position;
            bool airborne = !rider.Grounded;

            if (raceRecorder.Recording)
                raceRecorder.Step(dt, pos, rider.Heading, rider.Edge, rider.Tuck, airborne);

            StepFreeRunRecording(dt, pos, airborne);
            StepPlayback(dt, pos);
        }

        void HandleToggleKey()
        {
            if (RaceCourses.Live)
            {
                GhostEnabled = !GhostEnabled;
                if (!GhostEnabled) { SetGhostVisible(false); HasLiveSplit = false; }
                else if (activeGhost != null) { playing = true; SetGhostVisible(true); }
                UiToast.Show(
                    GhostEnabled
                        ? GameSettings.T("Hayalet yarışçı: açık", "Ghost skier: on")
                        : GameSettings.T("Hayalet yarışçı: kapalı", "Ghost skier: off"),
                    ToastKind.Info, 2.2f);
                return;
            }

            if (playing && !playingRaceGhost)
            {
                StopPlayback();
                UiToast.Show(GameSettings.T("Tekrar kapandı", "Replay stopped"), ToastKind.Info, 2.0f);
                return;
            }

            // Capture current free-run recording if active and long enough, else load saved free-run.
            if (freeRecorder.Recording && freeRecorder.Count >= 12)
            {
                var finished = freeRecorder.Finish(CurrentMapKey(), FreeRunName, freeRecorder.Elapsed, 0,
                    rider.transform.position, rider.Heading, rider.Edge, rider.Tuck, !rider.Grounded);
                if (finished != null && finished.Valid)
                {
                    finished.board = rider.Kind == MoveKind.Snowboard;
                    lastFreeRun = finished;
                    SaveToDisk(finished);
                }
            }

            var toPlay = lastFreeRun ?? LoadFromDisk(CurrentMapKey(), FreeRunName);
            if (toPlay != null && toPlay.Valid)
            {
                StartPlayback(toPlay, isRace: false, GameSettings.T("Son İniş Tekrarı", "Last Run Replay"));
                UiToast.Show(GameSettings.T("Son iniş oynuyor  •  F6: durdur", "Last run playing  •  F6: stop"), ToastKind.Success, 2.8f);
            }
            else
            {
                GhostEnabled = !GhostEnabled;
                UiToast.Show(
                    GhostEnabled
                        ? GameSettings.T("Hayalet açık", "Ghost on")
                        : GameSettings.T("Hayalet kapalı", "Ghost off"),
                    ToastKind.Info, 2.4f);
            }
        }

        void StepFreeRunRecording(float dt, Vector3 pos, bool airborne)
        {
            bool skiing = !rider.Carried && !rider.Crashed && rider.IsSliding;
            if (!freeRecorder.Recording)
            {
                if (skiing && rider.SpeedKmh > 14f)
                { freeBoard = rider.Kind == MoveKind.Snowboard; freeRecorder.Begin(pos, rider.Heading, rider.Edge, rider.Tuck, airborne); }
                return;
            }

            if (rider.Crashed || rider.Carried || !rider.IsSliding)
            {
                if (freeRecorder.Count >= 15)
                {
                    var captured = freeRecorder.Finish(CurrentMapKey(), FreeRunName, freeRecorder.Elapsed, 0,
                        pos, rider.Heading, rider.Edge, rider.Tuck, airborne);
                    if (captured != null && captured.Valid)
                    {
                        captured.board = freeBoard;
                        lastFreeRun = captured;
                        SaveToDisk(captured);
                    }
                }
                else freeRecorder.Cancel();
                return;
            }

            freeRecorder.Step(dt, pos, rider.Heading, rider.Edge, rider.Tuck, airborne);
        }

        /// <summary>Starts recording a fresh free-run segment (e.g., when warping to a session marker).</summary>
        public void RestartFreeRecording()
        {
            freeRecorder.Cancel();
            if (lastFreeRun != null && lastFreeRun.Valid && GhostEnabled && !RaceCourses.Live)
            {
                // If the saved free-run began near this marker, auto-race against it!
                if (rider && Vector3.Distance(rider.transform.position, lastFreeRun.samples[0].Position) < 12f)
                    StartPlayback(lastFreeRun, isRace: false, GameSettings.T("Son Hayalet", "Last Ghost"));
            }
        }

        void OnRaceStarted(CourseDef course)
        {
            if (!rider) return;
            raceRecorder.Begin(rider.transform.position, rider.Heading, rider.Edge, rider.Tuck, !rider.Grounded);

            var best = GetBestGhost(CurrentMapKey(), course.Name);
            if (best != null && best.Valid && GhostEnabled)
                StartPlayback(best, isRace: true, course.Name);
            else
                StopPlayback();
        }

        void OnRaceFinished(CourseDef course, CourseRun run, bool isNewRecord)
        {
            if (!rider) { raceRecorder.Cancel(); StopPlayback(); return; }
            var recorded = raceRecorder.Finish(
                CurrentMapKey(), course.Name, run.Total, run.Missed,
                rider.transform.position, rider.Heading, rider.Edge, rider.Tuck, !rider.Grounded);

            if (recorded != null && recorded.Valid && (isNewRecord || GetBestGhost(CurrentMapKey(), course.Name) == null))
            {
                recorded.board = rider.Kind == MoveKind.Snowboard;
                string key = CacheKey(recorded.mapId, recorded.courseName);
                cache[key] = recorded;
                SaveToDisk(recorded);
            }
            StopPlayback();
        }

        void OnRaceStopped()
        {
            raceRecorder.Cancel();
            if (playingRaceGhost) StopPlayback();
        }

        void StartPlayback(GhostRunData ghost, bool isRace, string label)
        {
            activeGhost = ghost;
            playing = true;
            playingRaceGhost = isRace;
            playTime = 0f;
            splitHintIndex = 0;
            ActiveGhostLabel = label ?? "";
            HasLiveSplit = isRace;
            LiveSplitDelta = 0f;
            SetGhostVisible(true);
            flown = stroke = 0f;
            ApplyGhostPose(0f, 0f);
            if (figure) { figure.Snap(); ApplyGhostPose(0f, 0f); }
            foreach (var line in lines) if (line) line.Clear();
        }

        public void StopPlayback()
        {
            playing = false;
            playingRaceGhost = false;
            activeGhost = null;
            HasLiveSplit = false;
            LiveSplitDelta = 0f;
            ActiveGhostLabel = "";
            SetGhostVisible(false);
        }

        void StepPlayback(float dt, Vector3 riderPos)
        {
            if (!playing || activeGhost == null) return;
            if (!GhostEnabled)
            {
                SetGhostVisible(false);
                HasLiveSplit = false;
                return;
            }

            playTime += dt;
            if (playTime > activeGhost.totalSeconds + 0.5f)
            {
                if (!playingRaceGhost) StopPlayback();
                else SetGhostVisible(false);
                return;
            }

            ApplyGhostPose(playTime, dt);

            if (playingRaceGhost && RaceCourses.Live)
            {
                float ghostTimeHere = activeGhost.EstimateTimeAtPosition(riderPos, splitHintIndex, out splitHintIndex);
                LiveSplitDelta = RaceCourses.ActiveElapsed - ghostTimeHere;
                HasLiveSplit = true;
            }
            else
            {
                HasLiveSplit = false;
            }
        }

        void ApplyGhostPose(float time, float dt)
        {
            if (!ghostRoot || activeGhost == null) return;
            var s = activeGhost.SmoothAt(time, out var velocity);
            bool air = s.airborne != 0;
            var up = air ? Vector3.up : MountainShape.Normal(s.x, s.z);
            var way = Vector3.ProjectOnPlane(Quaternion.Euler(0f, s.heading, 0f) * Vector3.forward, up);
            var turned = Quaternion.LookRotation(way.sqrMagnitude > 1e-5f ? way : Vector3.forward, up);
            ghostRoot.SetPositionAndRotation(s.Position, dt > 0f ? Quaternion.Slerp(ghostRoot.rotation, turned, 1f - Mathf.Exp(-14f * dt)) : turned);
            foreach (var line in lines) if (line) line.emitting = !air;
            if (!figure) return;
            float speed = velocity.magnitude;
            flown = air ? flown + dt : 0f;
            bool pushing = !activeGhost.board && !air && speed is > 0.4f and < 3.2f && time < activeGhost.totalSeconds - 1f;
            if (pushing) stroke = Mathf.Repeat(stroke + dt * 0.9f, 1f);
            var pose = new PoseInput
            {
                Skiing = true,
                Board = activeGhost.board,
                Edge = Mathf.Clamp(s.edge, -1f, 1f),
                Lean = Mathf.Clamp(s.edge, -1f, 1f) * 38f * Mathf.Clamp01(speed / 7f),
                CarveL = s.edge * 0.75f,
                CarveR = s.edge * 0.75f,
                Tuck = Mathf.Clamp01(s.tuck),
                Air = flown > 0.08f ? 1f : 0f,
                Push = pushing ? 1f : 0f,
                PushPhase = stroke,
                Speed = Mathf.InverseLerp(2f, 22f, speed)
            };
            figure.Pose(pose, activeGhost.board ? MoveKind.Snowboard : MoveKind.Ski, dt, 11f);
        }

        void SetGhostVisible(bool on)
        {
            if (ghostRoot) ghostRoot.gameObject.SetActive(on);
        }

        static readonly Color GhostColour = new(0.36f, 0.8f, 1f, 1f);

        void BuildGhostVisual()
        {
            ghostRoot = new GameObject("Ghost Skier").transform;
            ghostRoot.SetParent(transform, false);
            ghostMat = new Material(Shader.Find("Mountain/Ghost") ?? Shader.Find("Sprites/Default")) { name = "Ghost Skier" };
            ghostMat.SetColor("_BaseColor", GhostColour);

            // The same figure as the people on the mountain, so it stands, turns and jumps as they do.
            var crowd = FindAnyObjectByType<NpcCrowd>(FindObjectsInactive.Include);
            if (crowd && crowd.template)
            {
                figure = crowd.MakePuppet(ghostRoot, 0);
                figure.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                foreach (var drawn in figure.GetComponentsInChildren<Renderer>(true))
                {
                    var same = new Material[drawn.sharedMaterials.Length];
                    for (int i = 0; i < same.Length; i++) same[i] = ghostMat;
                    drawn.sharedMaterials = same;
                    drawn.shadowCastingMode = ShadowCastingMode.Off;
                    drawn.receiveShadows = false;
                }
            }

            lineMat = new Material(Shader.Find("Mountain/GroundArrow") ?? Shader.Find("Sprites/Default")) { name = "Ghost Lines" };
            for (int i = 0; i < 2; i++)
            {
                var at = new GameObject(i == 0 ? "Line L" : "Line R").transform;
                at.SetParent(ghostRoot, false);
                at.localPosition = new Vector3(i == 0 ? -0.15f : 0.15f, 0.05f, -0.7f);
                at.localRotation = Quaternion.Euler(-90f, 0f, 0f);       // flat on the snow
                var line = lines[i] = at.gameObject.AddComponent<TrailRenderer>();
                line.alignment = LineAlignment.TransformZ;
                line.time = 1.6f;
                line.minVertexDistance = 0.35f;
                line.startWidth = line.endWidth = 0.07f;
                line.startColor = new Color(GhostColour.r, GhostColour.g, GhostColour.b, 0.5f);
                line.endColor = new Color(GhostColour.r, GhostColour.g, GhostColour.b, 0f);
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.sharedMaterial = lineMat;
            }
        }

        // ---------- Portable Offline Storage (persistentDataPath/Ghosts/) ----------

        public static string CurrentMapKey() => MountainShape.Map != null ? MountainShape.Map.Id.ToString() : "Zirve";
        static string CacheKey(string mapId, string courseName) => $"{mapId}__{courseName}";

        public static string GhostFilePath(string mapId, string courseName)
        {
            string dir = Path.Combine(Application.persistentDataPath, "Ghosts");
            string safe = Sanitize(mapId + "_" + courseName);
            return Path.Combine(dir, safe + ".json");
        }

        public static string Sanitize(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "run";
            char[] chars = raw.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-')) chars[i] = '_';
            }
            return new string(chars);
        }

        public GhostRunData GetBestGhost(string mapId, string courseName)
        {
            string key = CacheKey(mapId, courseName);
            if (cache.TryGetValue(key, out var found)) return found;
            var loaded = LoadFromDisk(mapId, courseName);
            cache[key] = loaded;
            return loaded;
        }

        public static bool SaveToDisk(GhostRunData data)
        {
            if (data == null || !data.Valid) return false;
            try
            {
                string path = GhostFilePath(data.mapId, data.courseName);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, data.ToJson());
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static GhostRunData LoadFromDisk(string mapId, string courseName)
        {
            try
            {
                string path = GhostFilePath(mapId, courseName);
                if (!File.Exists(path)) return null;
                return GhostRunData.TryFromJson(File.ReadAllText(path), out var data) ? data : null;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
