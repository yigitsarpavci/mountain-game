using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Mountain
{
    /// <summary>
    /// Adds real-world resort life to every lift station at runtime:
    /// - Enhanced chairlift footrest pads and yellow safety bar bumper strips
    /// - RFID ski-pass ticket gates with animated turnstile arms, flashing LEDs and scan beeps
    /// - Zig-zag queue mazes (GPU-instanced posts + guide ropes)
    /// - Lift operator booths and high-vis lift attendants at bottom & top stations
    /// - Audio cues for safety bar latch, top-unload emergency stops (klaxon) and restarts (chime)
    /// </summary>
    public class LiftStationDetails : MonoBehaviour
    {
        const float AttendantSeen = 220f;
        const float GateScanRadius = 1.65f;
        const float GateScanCooldown = 4.0f;

        class TicketGate
        {
            public LiftLine line;
            public bool fromTop;
            public Vector3 position;
            public Transform armL, armR;
            public MeshRenderer ledL, ledR;
            public float openTimer;
            public float playerCooldown;
        }

        class Attendant
        {
            public LiftLine line;
            public bool atTop;
            public Transform root;
            public ResortFigures.Figure figure;
            public Vector3 homeForward;
            public float phase;
        }

        readonly List<TicketGate> gates = new();
        readonly List<Attendant> attendants = new();
        readonly Dictionary<LiftLine, TicketGate> bottomGateByLine = new();

        MapDefinition builtFor;
        RiderMotor rider;
        Camera cachedCam;
        InstancedPropBatcher batcher;
        Voice3D gateVoice, stationVoice, barVoice;
        Material ledIdle, ledScan, ledStop;

        static LiftStationDetails instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Watch()
        {
            instance = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!FindAnyObjectByType<LiftSystem>() || FindAnyObjectByType<LiftStationDetails>()) return;
            var go = new GameObject("Lift Station Details", typeof(LiftStationDetails));
            SceneManager.MoveGameObjectToScene(go, scene);
        }

        /// <summary>Called when an NPC steps through a lift's gate to trigger the RFID scan beep & arm open.</summary>
        public static void NotifyNpcGateScan(LiftLine line)
        {
            if (!instance || !line) return;
            if (instance.bottomGateByLine.TryGetValue(line, out var gate))
                instance.TriggerGate(gate, false);
        }

        void OnEnable()
        {
            instance = this;
            LiftSystem.OnGateScanned += HandlePlayerGateScanned;
            LiftLine.OnStopStateChanged += HandleStopChanged;
            LiftLine.OnPlayerBarToggled += HandleBarToggled;
        }

        void OnDisable()
        {
            if (instance == this) instance = null;
            LiftSystem.OnGateScanned -= HandlePlayerGateScanned;
            LiftLine.OnStopStateChanged -= HandleStopChanged;
            LiftLine.OnPlayerBarToggled -= HandleBarToggled;
        }

        void Start()
        {
            builtFor = MountainShape.Map;
            rider = FindAnyObjectByType<RiderMotor>();

            batcher = gameObject.AddComponent<InstancedPropBatcher>();
            batcher.BindMap(builtFor);

            gateVoice = Voice3D.Make("Ticket Gate Beep", transform, Vector3.zero, null, 74f, loop: false, ambience: true);
            stationVoice = Voice3D.Make("Station Klaxon", transform, Vector3.zero, null, 88f, loop: false, ambience: true);
            barVoice = Voice3D.Make("Bar Latch", transform, Vector3.zero, null, 76f, loop: false, ambience: false);

            ledIdle = ResortProps.Lamp("GateLedIdle", new Color(0.12f, 0.72f, 0.25f), new Color(0.25f, 1.5f, 0.45f));
            ledScan = ResortProps.Lamp("GateLedScan", new Color(0.3f, 1.0f, 0.45f), new Color(0.6f, 3.0f, 0.9f));
            ledStop = ResortProps.Lamp("GateLedStop", new Color(0.95f, 0.12f, 0.1f), new Color(2.8f, 0.2f, 0.15f));

            var lines = FindObjectsByType<LiftLine>(FindObjectsInactive.Exclude);
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (!line || line.Loop == null) continue;
                EnhanceChairFootrests(line);
                BuildStationDetails(line);
            }
            batcher.Bake(140f);
            foreach (Transform part in transform)
                if (part.name.StartsWith("TicketGate_") || part.name.StartsWith("LiftBooth_")) DistanceCuller.AddLate(part, 300f);
        }

        /// <summary>
        /// Adds clearly visible individual ski footrest pads and a yellow safety bumper strip
        /// to every chairlift's hinged Bar, so bar up/down + footrests read clearly in 1st & 3rd person.
        /// </summary>
        static void EnhanceChairFootrests(LiftLine line)
        {
            if (line.Kind != LiftKind.Chair || line.carriers == null) return;
            var rubber = ResortProps.Surface("FootrestRubber", new Color(0.10f, 0.11f, 0.12f), 0.15f);
            var yellowPad = ResortProps.Surface("BarSafetyYellow", new Color(0.92f, 0.72f, 0.08f), 0.35f);
            float feet = -LiftLayout.ChairDrop;
            float seat = feet + 0.45f;
            var pivot = new Vector3(0f, seat + 1.1f, -0.5f);
            var barPos = new Vector3(0f, seat + 0.34f, 0.24f) - pivot;
            var footPos = new Vector3(0f, feet + RiderPoser.FootrestTop - 0.025f, RiderPoser.FootrestForward) - pivot;

            for (int i = 0; i < line.carriers.Length; i++)
            {
                var carrier = line.carriers[i];
                if (!carrier) continue;
                var bar = carrier.Find("Bar");
                if (!bar || bar.Find("FootrestPads")) continue;
                var holder = new GameObject("FootrestPads").transform;
                holder.SetParent(bar, false);
                line.AddDetail(i, holder);

                // Yellow cushioned safety bumper grip bar along the lap rail
                ResortProps.Part(holder, PrimitiveType.Cube, yellowPad,
                                 barPos + new Vector3(0f, 0.025f, 0.015f), new Vector3(1.9f, 0.032f, 0.042f),
                                 shadows: ShadowCastingMode.Off);

                // Individual contoured ski footrest prongs (4 seats across the chair)
                float[] xs = { -0.82f, -0.28f, 0.28f, 0.82f };
                for (int k = 0; k < xs.Length; k++)
                {
                    ResortProps.Part(holder, PrimitiveType.Cube, rubber,
                                     footPos + new Vector3(xs[k], 0.028f, 0.02f), new Vector3(0.28f, 0.028f, 0.13f),
                                     shadows: ShadowCastingMode.Off);
                }
            }
        }

        void BuildStationDetails(LiftLine line)
        {
            var loop = line.Loop;
            bool hanging = !LiftLayout.OnSnowAllTheWay(line.Kind);

            // 1. RFID Ticket Gate at bottom boarding point (and top boarding point for Gondola)
            var bottomGate = BuildTicketGate(line, false);
            if (bottomGate != null)
            {
                gates.Add(bottomGate);
                bottomGateByLine[line] = bottomGate;
            }
            if (line.Kind == LiftKind.Gondola)
            {
                var topGate = BuildTicketGate(line, true);
                if (topGate != null) gates.Add(topGate);
            }

            // 2. Queue maze outside bottom boarding gate for hanging lifts (gondolas & chairlifts)
            if (hanging)
                BuildQueueMaze(line);

            // 3. Lift attendants & compact operator booths (bottom for all lifts, top for hanging lifts)
            BuildAttendantStation(line, false);
            if (hanging)
                BuildAttendantStation(line, true);
        }

        TicketGate BuildTicketGate(LiftLine line, bool fromTop)
        {
            var loop = line.Loop;
            float d = fromTop ? loop.BoardDown : loop.BoardUp;
            var onCable = loop.Path.PointAt(d);
            var gatePos = LiftSystem.Gate(loop, fromTop);
            var into = Vector3.ProjectOnPlane(onCable - gatePos, Vector3.up);
            if (into.sqrMagnitude < 1e-4f) into = Vector3.forward;
            into.Normalize();

            var root = new GameObject($"TicketGate_{line.Title}_{(fromTop ? "Top" : "Bot")}").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(gatePos, Quaternion.LookRotation(into, Vector3.up));

            var metal = ResortProps.Surface("GateSteel", new Color(0.22f, 0.26f, 0.32f), 0.55f, 0.4f);
            var dark = ResortProps.Surface("GateDark", new Color(0.08f, 0.09f, 0.11f), 0.3f);
            var orange = ResortProps.Surface("GateOrange", new Color(0.92f, 0.42f, 0.06f), 0.35f);
            var white = ResortProps.Surface("GateWhite", new Color(0.92f, 0.94f, 0.96f), 0.2f);
            var readerBlue = ResortProps.Lamp("GateRfidBlue", new Color(0.14f, 0.52f, 0.92f), new Color(0.25f, 1.2f, 2.2f));

            // Twin RFID kiosks flanking the 1.25 m boarding lane
            Transform armL = null, armR = null;
            MeshRenderer ledL = null, ledR = null;
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * 0.68f;
                // Pedestal body
                ResortProps.Part(root, PrimitiveType.Cube, metal, new Vector3(x, 0.58f, 0f), new Vector3(0.22f, 1.16f, 0.72f), shadows: ShadowCastingMode.Off);
                // Top reader cap + glowing RFID antenna pad
                ResortProps.Part(root, PrimitiveType.Cube, dark, new Vector3(x, 1.18f, 0.02f), new Vector3(0.24f, 0.08f, 0.74f), shadows: ShadowCastingMode.Off);
                ResortProps.Part(root, PrimitiveType.Cube, readerBlue, new Vector3(x - side * 0.115f, 0.95f, -0.15f), new Vector3(0.02f, 0.22f, 0.22f), shadows: ShadowCastingMode.Off);
                // Status LED bar on top
                var led = ResortProps.Part(root, PrimitiveType.Cube, ledIdle, new Vector3(x, 1.24f, -0.22f), new Vector3(0.18f, 0.06f, 0.14f), shadows: ShadowCastingMode.Off);
                var ledMr = led.GetComponent<MeshRenderer>();
                if (side < 0) ledL = ledMr; else ledR = ledMr;

                // Pivoting barrier arm that swings forward to open when scanned
                var pivot = new GameObject("GateArm").transform;
                pivot.SetParent(root, false);
                pivot.localPosition = new Vector3(x - side * 0.11f, 0.86f, 0.16f);
                ResortProps.Part(pivot, PrimitiveType.Cube, orange, new Vector3(-side * 0.26f, 0f, 0f), new Vector3(0.52f, 0.055f, 0.055f), shadows: ShadowCastingMode.Off);
                ResortProps.Part(pivot, PrimitiveType.Cube, white, new Vector3(-side * 0.36f, 0f, 0f), new Vector3(0.14f, 0.058f, 0.058f), shadows: ShadowCastingMode.Off);
                if (side < 0) armL = pivot; else armR = pivot;
            }

            // Overhead compact "SKIPASS" arch on gondolas and major chairlifts
            if (line.Kind is LiftKind.Gondola or LiftKind.Chair)
            {
                foreach (int side in new[] { -1, 1 })
                    ResortProps.Part(root, PrimitiveType.Cylinder, metal, new Vector3(side * 0.68f, 1.78f, 0.18f), new Vector3(0.07f, 0.65f, 0.07f), shadows: ShadowCastingMode.Off);
                ResortProps.Part(root, PrimitiveType.Cube, dark, new Vector3(0f, 2.42f, 0.18f), new Vector3(1.56f, 0.28f, 0.08f), shadows: ShadowCastingMode.Off);
                ResortProps.SignLabel(root, "SKIPASS", new Vector3(0f, 2.42f, 0.13f), 0f, 0.2f, new Color(0.95f, 0.82f, 0.25f));
                ResortProps.SignLabel(root, "SKIPASS", new Vector3(0f, 2.42f, 0.23f), 180f, 0.2f, new Color(0.95f, 0.82f, 0.25f));
            }

            return new TicketGate
            {
                line = line,
                fromTop = fromTop,
                position = gatePos,
                armL = armL,
                armR = armR,
                ledL = ledL,
                ledR = ledR
            };
        }

        /// <summary>
        /// Builds a realistic zig-zag queue maze (corral lanes) right behind the boarding ticket gate
        /// using GPU-instanced posts and taut lane ropes.
        /// </summary>
        void BuildQueueMaze(LiftLine line)
        {
            var loop = line.Loop;
            var onCable = loop.Path.PointAt(loop.BoardUp);
            var gatePos = LiftSystem.Gate(loop, false);
            var into = Vector3.ProjectOnPlane(onCable - gatePos, Vector3.up);
            if (into.sqrMagnitude < 1e-4f) return;
            into.Normalize();
            var back = -into;
            var right = Vector3.Cross(Vector3.up, into).normalized;

            var postMat = ResortProps.Surface("MazePost", new Color(0.14f, 0.38f, 0.78f), 0.35f);
            var capMat = ResortProps.Surface("MazeCap", new Color(0.95f, 0.48f, 0.06f), 0.35f);
            var ropeMat = ResortProps.Surface("MazeRope", new Color(0.95f, 0.42f, 0.06f), 0.15f);
            var cyl = ResortProps.PrimitiveMesh(PrimitiveType.Cylinder);
            var cube = ResortProps.PrimitiveMesh(PrimitiveType.Cube);

            // 3 parallel switchback lane fences stepping outward behind the ticket gate
            float[] backOffsets = { 1.4f, 3.3f, 5.2f };
            float halfLen = line.Kind == LiftKind.Gondola ? 4.4f : 3.4f;

            for (int row = 0; row < backOffsets.Length; row++)
            {
                // Alternate gap side so skiers snake through the zig-zag corridor
                float startX = row == 0 ? -halfLen : (row % 2 == 1 ? -halfLen + 1.4f : -halfLen);
                float endX = row == 0 ? halfLen : (row % 2 == 1 ? halfLen : halfLen - 1.4f);
                int segs = 4;
                Vector3 prevTop = Vector3.zero;
                bool hasPrev = false;

                for (int s = 0; s <= segs; s++)
                {
                    float u = s / (float)segs;
                    float x = Mathf.Lerp(startX, endX, u);
                    // Leave a clean 1.4 m opening right in front of the ticket gate on row 0
                    if (row == 0 && Mathf.Abs(x) < 0.85f) { hasPrev = false; continue; }

                    var p = gatePos + back * backOffsets[row] + right * x;
                    p.y = SnowSurface.HeightAt(p.x, p.z);

                    // Instanced blue pole + orange top cap
                    var postM = Matrix4x4.TRS(p + Vector3.up * 0.56f, Quaternion.identity, new Vector3(0.065f, 0.58f, 0.065f));
                    var capM = Matrix4x4.TRS(p + Vector3.up * 1.15f, Quaternion.identity, new Vector3(0.08f, 0.06f, 0.08f));
                    batcher.Add(cyl, postMat, postM, 260f, ShadowCastingMode.Off);
                    batcher.Add(cyl, capMat, capM, 260f, ShadowCastingMode.Off);

                    var topPt = p + Vector3.up * 0.92f;
                    if (hasPrev)
                    {
                        var mid = (prevTop + topPt) * 0.5f;
                        var diff = topPt - prevTop;
                        float len = diff.magnitude;
                        if (len > 0.1f)
                        {
                            var rot = Quaternion.LookRotation(diff.normalized);
                            // Upper and lower taut barrier tapes
                            batcher.Add(cube, ropeMat, Matrix4x4.TRS(mid, rot, new Vector3(0.03f, 0.07f, len)), 240f, ShadowCastingMode.Off);
                            batcher.Add(cube, ropeMat, Matrix4x4.TRS(mid + Vector3.down * 0.42f, rot, new Vector3(0.024f, 0.045f, len)), 240f, ShadowCastingMode.Off);
                        }
                    }
                    prevTop = topPt;
                    hasPrev = true;
                }
            }
        }

        /// <summary>
        /// Places a compact lift operator booth (with warm night glass + red e-stop console)
        /// and a high-vis uniformed lift attendant watching the loading/unloading zone.
        /// </summary>
        void BuildAttendantStation(LiftLine line, bool atTop)
        {
            var loop = line.Loop;
            float d = atTop ? loop.LeaveUp : loop.BoardUp;
            var onCable = loop.Path.PointAt(d);
            var forward = loop.HeadingAt(d);
            var right = Vector3.Cross(Vector3.up, forward).normalized;
            var gateSide = LiftSystem.Gate(loop, false) - loop.Path.PointAt(loop.BoardUp);
            float sideSign = Vector3.Dot(gateSide, right) >= 0f ? 1f : -1f;

            // Stand cleanly beside the station, clear of the carrier sweep and boarding line
            var basePos = onCable + right * (sideSign * (LiftLayout.OnSnowAllTheWay(line.Kind) ? 3.2f : 4.6f))
                        + forward * (atTop ? 2.4f : -2.6f);
            basePos.y = SnowSurface.HeightAt(basePos.x, basePos.z);

            var lookAtCable = Vector3.ProjectOnPlane(onCable - basePos, Vector3.up);
            if (lookAtCable.sqrMagnitude < 1e-4f) lookAtCable = -right * sideSign;
            lookAtCable.Normalize();

            // 1) Compact timber/glass Lift Operator Booth slightly behind the attendant
            var boothPos = basePos - lookAtCable * 1.9f;
            boothPos.y = SnowSurface.HeightAt(boothPos.x, boothPos.z);
            BuildOperatorBooth(boothPos, lookAtCable, line.Title, atTop);

            // 2) Emergency stop pedestal right beside the attendant
            var stopPostPos = basePos + Vector3.Cross(Vector3.up, lookAtCable) * 0.68f;
            stopPostPos.y = SnowSurface.HeightAt(stopPostPos.x, stopPostPos.z);
            var postRoot = new GameObject("StopPanel").transform;
            postRoot.SetParent(transform, false);
            postRoot.SetPositionAndRotation(stopPostPos, Quaternion.LookRotation(lookAtCable));
            var steel = ResortProps.Surface("AttSteel", new Color(0.24f, 0.27f, 0.31f), 0.45f);
            var yellowBox = ResortProps.Surface("AttYellowBox", new Color(0.92f, 0.72f, 0.08f), 0.3f);
            ResortProps.Part(postRoot, PrimitiveType.Cylinder, steel, new Vector3(0f, 0.52f, 0f), new Vector3(0.08f, 0.52f, 0.08f), shadows: ShadowCastingMode.Off);
            ResortProps.Part(postRoot, PrimitiveType.Cube, yellowBox, new Vector3(0f, 1.06f, 0f), new Vector3(0.24f, 0.24f, 0.16f), shadows: ShadowCastingMode.Off);
            ResortProps.Part(postRoot, PrimitiveType.Sphere, ledStop, new Vector3(0f, 1.12f, 0.08f), Vector3.one * 0.09f, shadows: ShadowCastingMode.Off);

            // 3) Uniformed Lift Attendant figure (lightweight articulated parts: head + arms animate smoothly)
            var att = BuildAttendantFigure(basePos, lookAtCable, line, atTop);
            attendants.Add(att);
        }

        void BuildOperatorBooth(Vector3 at, Vector3 facing, string liftTitle, bool atTop)
        {
            var booth = new GameObject($"LiftBooth_{liftTitle}_{(atTop ? "Top" : "Bot")}").transform;
            booth.SetParent(transform, false);
            booth.SetPositionAndRotation(at, Quaternion.LookRotation(facing, Vector3.up));

            var wood = ResortProps.Surface("BoothWood", new Color(0.36f, 0.22f, 0.12f), 0.15f);
            var trim = ResortProps.Surface("BoothTrim", new Color(0.14f, 0.22f, 0.36f), 0.3f);
            var snow = ResortProps.Surface("BoothSnow", new Color(0.88f, 0.91f, 0.96f), 0.1f);
            var glass = ResortProps.Lamp("BoothGlass", new Color(0.22f, 0.32f, 0.42f), new Color(0.75f, 0.42f, 0.17f));
            if (glass.HasProperty("_Glass")) glass.SetFloat("_Glass", 1f);      // a lit room behind a pane, not a lamp

            var cube = ResortProps.PrimitiveMesh(PrimitiveType.Cube);
            var cylinder = ResortProps.PrimitiveMesh(PrimitiveType.Cylinder);
            var iron = ResortProps.Surface("BoothIron", new Color(0.10f, 0.11f, 0.12f), 0.4f, 0.5f);
            const float seen = 190f;
            void Bit(Mesh mesh, Material material, Vector3 pos, Vector3 size, Quaternion? turn = null) =>
                batcher.Add(mesh, material, booth.localToWorldMatrix * Matrix4x4.TRS(pos, turn ?? Quaternion.identity, size), seen);

            // A boarded hut: the body, overlapping boards round it, framed panes and a pitched roof under snow.
            ResortProps.Part(booth, PrimitiveType.Cube, wood, new Vector3(0f, 0.55f, 0f), new Vector3(1.74f, 1.1f, 1.54f), shadows: ShadowCastingMode.On);
            ResortProps.Part(booth, PrimitiveType.Cube, glass, new Vector3(0f, 1.55f, 0f), new Vector3(1.66f, 0.95f, 1.46f), shadows: ShadowCastingMode.Off);
            for (int i = 0; i < 6; i++)
            {
                float y = 0.16f + i * 0.175f;
                foreach (float s in new[] { -1f, 1f })
                {
                    Bit(cube, wood, new Vector3(0f, y, s * 0.785f), new Vector3(1.8f, 0.165f, 0.035f), Quaternion.Euler(s * 5f, 0f, 0f));
                    Bit(cube, wood, new Vector3(s * 0.885f, y, 0f), new Vector3(0.035f, 0.165f, 1.6f), Quaternion.Euler(0f, 0f, s * -5f));
                }
            }
            Bit(cube, iron, new Vector3(0f, 0.03f, 0f), new Vector3(1.95f, 0.14f, 1.75f));
            foreach (float sx in new[] { -0.87f, 0.87f })
            foreach (float sz in new[] { -0.77f, 0.77f })
                Bit(cube, trim, new Vector3(sx, 1.1f, sz), new Vector3(0.11f, 2.12f, 0.11f));
            foreach (float s in new[] { -1f, 1f })
            {
                Bit(cube, trim, new Vector3(0f, 1.12f, s * 0.79f), new Vector3(1.86f, 0.07f, 0.16f));       // sills
                Bit(cube, trim, new Vector3(s * 0.89f, 1.12f, 0f), new Vector3(0.16f, 0.07f, 1.66f));
                Bit(cube, trim, new Vector3(0f, 2.05f, s * 0.77f), new Vector3(1.74f, 0.12f, 0.09f));
                Bit(cube, trim, new Vector3(s * 0.87f, 2.05f, 0f), new Vector3(0.09f, 0.12f, 1.54f));
                Bit(cube, trim, new Vector3(0f, 1.58f, s * 0.745f), new Vector3(0.05f, 0.9f, 0.04f));       // glazing bars
                Bit(cube, trim, new Vector3(s * 0.845f, 1.58f, 0f), new Vector3(0.04f, 0.9f, 0.05f));

                // Two roof slopes with their snow, meeting at the ridge, and boards closing the gables.
                var slope = Quaternion.Euler(0f, 0f, s * -27f);
                ResortProps.Part(booth, PrimitiveType.Cube, trim, new Vector3(s * 0.56f, 2.35f, 0f), new Vector3(1.32f, 0.07f, 2.1f), slope, ShadowCastingMode.On);
                Bit(cube, snow, new Vector3(s * 0.53f, 2.45f, 0f), new Vector3(1.16f, 0.12f, 1.96f), slope);
                Bit(cylinder, snow, new Vector3(s * 1.03f, 2.185f, 0f), new Vector3(0.13f, 0.98f, 0.13f), Quaternion.Euler(90f, 0f, 0f));
                for (int i = 0; i < 4; i++)
                    Bit(cube, wood, new Vector3(0f, 2.14f + i * 0.1f, s * 0.77f), new Vector3(1.66f - i * 0.42f, 0.1f, 0.05f));
            }
            Bit(cylinder, snow, new Vector3(0f, 2.68f, 0f), new Vector3(0.24f, 0.98f, 0.24f), Quaternion.Euler(90f, 0f, 0f));
            // A stove pipe, and the door at the back with its handle.
            Bit(cylinder, iron, new Vector3(0.45f, 2.75f, -0.4f), new Vector3(0.11f, 0.32f, 0.11f));
            Bit(cylinder, iron, new Vector3(0.45f, 3.1f, -0.4f), new Vector3(0.2f, 0.025f, 0.2f));
            Bit(cube, trim, new Vector3(-0.35f, 1f, -0.815f), new Vector3(0.74f, 1.9f, 0.03f));
            Bit(cylinder, iron, new Vector3(-0.08f, 1.02f, -0.85f), new Vector3(0.035f, 0.07f, 0.035f));
        }

        Attendant BuildAttendantFigure(Vector3 at, Vector3 facing, LiftLine line, bool atTop)
        {
            // The crowd's own figure (yellow hi-vis jacket, navy trousers = wardrobe clothes 3), posed live when near.
            var figure = ResortFigures.Make(transform, $"LiftAttendant_{line.Title}_{(atTop ? "Top" : "Bot")}", 6);
            var root = figure.root;
            root.SetPositionAndRotation(at, Quaternion.LookRotation(facing, Vector3.up));

            // Snow shovel stays a simple prop in the left hand while the figure is live.
            var steel = ResortProps.Surface("LiftieShovel", new Color(0.65f, 0.68f, 0.72f), 0.5f, 0.4f);
            var hiVis = ResortProps.Surface("LiftieHiVis", new Color(0.92f, 0.86f, 0.10f), 0.25f);
            var shovel = new GameObject("Shovel").transform;
            shovel.localPosition = new Vector3(0f, -0.05f, 0.05f);
            ResortProps.Part(shovel, PrimitiveType.Cylinder, steel, new Vector3(0f, 0.15f, 0f), new Vector3(0.03f, 0.68f, 0.03f), shadows: ShadowCastingMode.Off);
            ResortProps.Part(shovel, PrimitiveType.Cube, hiVis, new Vector3(0f, -0.52f, 0f), new Vector3(0.32f, 0.26f, 0.04f), shadows: ShadowCastingMode.Off);
            figure.AddExtra(shovel, ResortFigures.Socket.LeftHand);

            return new Attendant
            {
                line = line,
                atTop = atTop,
                root = root,
                figure = figure,
                homeForward = facing,
                phase = (line.lift * 1.73f) + (atTop ? 3.1f : 0f)
            };
        }

        void HandlePlayerGateScanned(LiftLine line, bool fromTop)
        {
            for (int i = 0; i < gates.Count; i++)
            {
                var g = gates[i];
                if (g.line == line && g.fromTop == fromTop)
                {
                    TriggerGate(g, true);
                    break;
                }
            }
        }

        void HandleStopChanged(LiftLine line, bool stopped)
        {
            if (!line || !stationVoice) return;
            var eye = cachedCam ? cachedCam.transform.position : (rider ? rider.transform.position : Vector3.zero);
            var topPos = LiftLayout.TopStation(line.lift);
            var botPos = LiftLayout.BottomStation(line.lift);
            var nearest = (topPos - eye).sqrMagnitude < (botPos - eye).sqrMagnitude ? topPos : botPos;
            if ((nearest - eye).sqrMagnitude > 220f * 220f) return;
            stationVoice.transform.position = nearest + Vector3.up * 3f;
            stationVoice.Once(stopped ? ResortAudioKit.LiftStopHorn() : ResortAudioKit.LiftStartChime(), 0.9f, 1f);
        }

        void HandleBarToggled(LiftLine line, bool lowered)
        {
            if (!barVoice || !rider) return;
            barVoice.transform.position = rider.transform.position + Vector3.up * 1.2f;
            barVoice.Once(ResortAudioKit.BarLatch(), 0.85f, lowered ? 0.92f : 1.08f);
        }

        void TriggerGate(TicketGate gate, bool isPlayer)
        {
            gate.openTimer = 2.5f;
            if (isPlayer) gate.playerCooldown = GateScanCooldown;
            var eye = cachedCam ? cachedCam.transform.position : (rider ? rider.transform.position : Vector3.zero);
            if (gateVoice && (gate.position - eye).sqrMagnitude < 45f * 45f)
            {
                gateVoice.transform.position = gate.position + Vector3.up * 1.15f;
                gateVoice.Once(ResortAudioKit.GateBeep(), isPlayer ? 0.95f : 0.65f, isPlayer ? 1f : Random.Range(0.96f, 1.04f));
            }
        }

        float nextAmbientStopCheck = 65f;

        void Update()
        {
            if (builtFor != null && !ReferenceEquals(MountainShape.Map, builtFor)) return;
            if (!cachedCam) cachedCam = Camera.main;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float now = Time.time;
            Vector3 eye = cachedCam ? cachedCam.transform.position : (rider ? rider.transform.position : Vector3.zero);
            Vector3 playerPos = rider ? rider.transform.position : eye;

            // 1. Update RFID Ticket Gates (proximity scan + smooth turnstile arm swing + LED colour)
            for (int i = 0; i < gates.Count; i++)
            {
                var g = gates[i];
                if (g.playerCooldown > 0f) g.playerCooldown -= dt;
                if (rider && g.playerCooldown <= 0f && !rider.Carried)
                {
                    float dx = playerPos.x - g.position.x, dz = playerPos.z - g.position.z;
                    if (dx * dx + dz * dz < GateScanRadius * GateScanRadius && Mathf.Abs(playerPos.y - g.position.y) < 2.5f)
                        TriggerGate(g, true);
                }

                if (g.openTimer > 0f) g.openTimer = Mathf.Max(0f, g.openTimer - dt);
                bool open = g.openTimer > 0f;
                bool stopped = g.line && g.line.EmergencyStopped;

                float targetYaw = open ? 82f : 0f;
                if (g.armL)
                {
                    var rot = Quaternion.Euler(0f, -targetYaw, 0f);
                    if (g.armL.localRotation != rot) g.armL.localRotation = Quaternion.RotateTowards(g.armL.localRotation, rot, 340f * dt);
                }
                if (g.armR)
                {
                    var rot = Quaternion.Euler(0f, targetYaw, 0f);
                    if (g.armR.localRotation != rot) g.armR.localRotation = Quaternion.RotateTowards(g.armR.localRotation, rot, 340f * dt);
                }

                var wantedLed = stopped ? ledStop : open ? ledScan : ledIdle;
                if (g.ledL && g.ledL.sharedMaterial != wantedLed) g.ledL.sharedMaterial = wantedLed;
                if (g.ledR && g.ledR.sharedMaterial != wantedLed) g.ledR.sharedMaterial = wantedLed;
            }

            // 2. Update Lift Attendants (distance cull + head tracking + wave/stop gestures)
            float attCullSq = AttendantSeen * AttendantSeen * DistanceCuller.DetailScale * DistanceCuller.DetailScale;
            for (int i = 0; i < attendants.Count; i++)
            {
                var a = attendants[i];
                if (!a.root) continue;
                float distSq = (a.root.position - eye).sqrMagnitude;
                if (distSq > attCullSq) { a.figure.Hide(); continue; }

                bool stopped = a.line && a.line.EmergencyStopped;
                // Head tracks player if nearby, otherwise gently scans the loading line
                float headYaw = Mathf.Sin(now * 0.7f + a.phase) * 26f;
                if (rider && distSq < 20f * 20f)
                {
                    var toPlayer = Vector3.ProjectOnPlane(playerPos - a.root.position, Vector3.up);
                    if (toPlayer.sqrMagnitude > 0.25f)
                        headYaw = Mathf.Clamp(Vector3.SignedAngle(a.homeForward, toPlayer.normalized, Vector3.up), -65f, 65f);
                }
                var pose = new PoseInput { Look = headYaw };
                // Holds up a warning palm during an emergency stop, waves approaching riders forward, else rests hands on hips
                if (stopped) { pose.Gesture = Gesture.Wave; pose.Act = 1f; }
                else if (distSq < 16f * 16f) { pose.Gesture = Gesture.Wave; pose.Act = 0.55f + 0.45f * Mathf.Sin(now * 2.2f + a.phase); }
                else { pose.Gesture = Gesture.Hips; pose.Act = 1f; }
                a.figure.Tick(distSq, attCullSq, pose, MoveKind.Walk, dt, ResortFigures.Far.Stand);
            }

            // 3. Occasional realistic top-ramp stumble stop on a nearby active chairlift
            if (!NetSession.Online)
            {
                nextAmbientStopCheck -= dt;
                if (nextAmbientStopCheck <= 0f)
                {
                    nextAmbientStopCheck = Random.Range(85f, 145f);
                    for (int i = 0; i < gates.Count; i++)
                    {
                        var l = gates[i].line;
                        if (!l || l.Kind != LiftKind.Chair || l.Rate > 1.05f) continue;
                        var top = LiftLayout.TopStation(l.lift);
                        if ((top - eye).sqrMagnitude < 130f * 130f)
                        {
                            l.TriggerTopStop(4.8f);
                            break;
                        }
                    }
                }
            }
        }
    }
}
