using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Mountain
{
    /// <summary>
    /// Authentic alpine wayfinding & safety signage built at runtime with GPU instancing and LOD text culling:
    /// - Numbered colour-coded European piste markers along every run
    /// - Junction Trail Map boards with shared resort piste map, 3D "You Are Here" pin, run numbers/colours & distance/time
    /// - Distance/time markers along runs
    /// - Dynamic 5-level Avalanche Danger boards beside the gondola stations (bottom & top)
    /// - Closed-run hazard ropes with striped poles, pennants and "PİST KAPALI" signs
    /// </summary>
    public class TrailSignage : MonoBehaviour
    {
        const float LabelSeen = 82f;
        const float BoardSeen = 280f;

        struct CulledLabel
        {
            public Vector3 position;
            public MeshRenderer renderer;
            public bool hidden;
        }

        class AvalancheBoard
        {
            public Vector3 position;
            public TextMesh statusText;
            public Transform pointer;
            public MeshRenderer beacon;
            public Renderer[] renderers;
            public bool hidden;
        }

        readonly List<CulledLabel> labels = new();
        readonly List<AvalancheBoard> avalancheBoards = new();
        readonly List<Vector2> placedBoards = new();

        MapDefinition builtFor;
        EnvironmentController env;
        Camera cachedCam;
        InstancedPropBatcher batcher;
        Texture2D mapTexture;
        Material mapMaterial, beaconOn, beaconOff;
        Weather lastWeather = (Weather)(-1);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Watch()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!FindAnyObjectByType<RiderMotor>() || FindAnyObjectByType<TrailSignage>()) return;
            var go = new GameObject("Trail Signage & Safety", typeof(TrailSignage));
            SceneManager.MoveGameObjectToScene(go, scene);
        }

        void Start()
        {
            builtFor = MountainShape.Map;
            env = FindAnyObjectByType<EnvironmentController>();

            batcher = gameObject.AddComponent<InstancedPropBatcher>();
            batcher.BindMap(builtFor);

            beaconOn = ResortProps.Lamp("AvBeaconOn", new Color(1f, 0.55f, 0.05f), new Color(3.8f, 1.5f, 0.1f));
            beaconOff = ResortProps.Surface("AvBeaconOff", new Color(0.42f, 0.25f, 0.08f), 0.35f);

            mapTexture = BuildTrailMapTexture();
            mapMaterial = ResortProps.Textured("TrailMapBoard", mapTexture, 0.12f);

            var fences = LiftFence.All();
            BuildNumberedPisteMarkers(fences);
            BuildJunctionTrailMaps(fences);
            BuildDistanceTimeMarkers(fences);
            BuildAvalancheSignsByGondola(fences);
            BuildClosedRunRopes(fences);

            batcher.Bake(150f);
            foreach (Transform sign in transform)
                if (sign.name.StartsWith("DistTime_") || sign.name.StartsWith("ClosedSign_")) DistanceCuller.AddLate(sign, 260f);
            RefreshAvalancheBoards(env ? env.weather : Weather.Clear);
            GameSettings.Changed += OnLanguage;
        }

        void OnLanguage() => RefreshAvalancheBoards(lastWeather);

        void OnDestroy()
        {
            GameSettings.Changed -= OnLanguage;
            if (mapTexture) Destroy(mapTexture);
            if (mapMaterial) Destroy(mapMaterial);
        }

        /// <summary>
        /// Renders the resort trail map once per map (cached) using MapData.Paint32: alpine
        /// hillshade relief, contours, treeline, all pistes in grade colours and lift lines.
        /// </summary>
        Texture2D BuildTrailMapTexture()
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "ResortTrailMap",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = MapData.Paint32(size, size);
            var borderCol = new Color32(36, 48, 72, 255);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                if (x < 4 || x >= size - 4 || y < 4 || y >= size - 4)
                    px[y * size + x] = borderCol;
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>
        /// Places European numbered circular piste markers along every run using GPU instancing
        /// for poles/discs and distance-culled number labels.
        /// </summary>
        void BuildNumberedPisteMarkers(List<Vector2[]> fences)
        {
            var cyl = ResortProps.PrimitiveMesh(PrimitiveType.Cylinder);
            var ringWhite = ResortProps.Surface("PisteMarkerRing", new Color(0.95f, 0.96f, 0.98f), 0.2f);
            var poleDark = ResortProps.Surface("PisteMarkerPole", new Color(0.16f, 0.18f, 0.22f), 0.35f);

            var pistes = MountainShape.Pistes;
            for (int p = 0; p < pistes.Length; p++)
            {
                var run = pistes[p];
                if (run.Length < 80f) continue;
                string num = ResortCatalog.RunNumber(p);
                var discMat = ResortProps.Surface("PisteDisc_" + run.Grade, ResortCatalog.GradeColor(run.Grade), 0.25f);
                var topTipMat = run.Grade == Grade.Black
                    ? ResortProps.Surface("PisteTipYellow", new Color(0.95f, 0.80f, 0.08f), 0.25f)
                    : discMat;

                float spacing = run.Grade == Grade.Road ? 115f : 90f;
                int idx = 0;
                for (float s = 45f; s < run.Length - 35f; s += spacing, idx++)
                {
                    var dir = run.DirectionAt(s);
                    int side = (idx % 2 == 0) ? 1 : -1;
                    var across = new Vector2(dir.y, -dir.x) * side;
                    var at2D = run.PointAt(s) + across * (run.HalfWidthAt(s) + 0.95f);
                    if (LiftFence.Fenced(fences, at2D, 2.2f) || PisteLighting.NearLift(at2D, 4.5f)) continue;

                    var foot = SnowSurface.OnSnow(at2D);
                    // Pole + colour tip + circular European disc facing uphill (toward approaching skiers)
                    var faceRot = Quaternion.LookRotation(new Vector3(-dir.x, 0f, -dir.y), Vector3.up);
                    var discRot = faceRot * Quaternion.Euler(90f, 0f, 0f);

                    batcher.Add(cyl, poleDark, Matrix4x4.TRS(foot + Vector3.up * 1.15f, Quaternion.identity, new Vector3(0.065f, 1.25f, 0.065f)), 320f);
                    batcher.Add(cyl, topTipMat, Matrix4x4.TRS(foot + Vector3.up * 2.25f, Quaternion.identity, new Vector3(0.08f, 0.18f, 0.08f)), 320f);
                    // White border disc + inner grade-coloured number disc
                    batcher.Add(cyl, ringWhite, Matrix4x4.TRS(foot + Vector3.up * 1.92f, discRot, new Vector3(0.48f, 0.018f, 0.48f)), 320f);
                    batcher.Add(cyl, discMat, Matrix4x4.TRS(foot + Vector3.up * 1.92f, discRot, new Vector3(0.41f, 0.024f, 0.41f)), 320f);

                    // Crisp distance-culled run number on both faces of the disc
                    var labelRoot = new GameObject("Num").transform;
                    labelRoot.SetParent(transform, false);
                    labelRoot.SetPositionAndRotation(foot + Vector3.up * 1.92f, faceRot);
                    var tmFront = ResortProps.SignLabel(labelRoot, num, new Vector3(0f, 0f, -0.028f), 0f, num.Length > 1 ? 0.22f : 0.27f, Color.white);
                    var mrFront = tmFront.GetComponent<MeshRenderer>();
                    if (mrFront) labels.Add(new CulledLabel { position = foot, renderer = mrFront });
                }
            }
        }

        /// <summary>
        /// Places timber-roofed alpine Trail Map Boards at major piste junctions showing:
        /// - Resort trail map with exact "You Are Here" red pin
        /// - Branching run numbers with colour-coded discs
        /// - Distance & estimated ski time to the downhill hub
        /// </summary>
        void BuildJunctionTrailMaps(List<Vector2[]> fences)
        {
            var pistes = MountainShape.Pistes;
            var junctions = ResortCatalog.FindJunctions(pistes, minSpacing: 75f, maxCount: 12);

            for (int i = 0; i < junctions.Count; i++)
            {
                var j = junctions[i];
                var runA = pistes[j.PisteA];
                var runB = pistes[j.PisteB];
                var dir = runA.DirectionAt(j.AlongA);
                var across = new Vector2(dir.y, -dir.x);
                var wanted = j.Position + across * (runA.HalfWidthAt(j.AlongA) + 2.4f);

                if (LiftFence.Fenced(fences, wanted, 3.0f) || PisteLighting.NearLift(wanted, 5.5f) || TooCloseBoard(wanted, 35f))
                    continue;
                placedBoards.Add(wanted);

                string numA = ResortCatalog.RunNumber(j.PisteA);
                string numB = ResortCatalog.RunNumber(j.PisteB);
                string destA = ResortCatalog.DestinationFor(runA);
                string destB = ResortCatalog.DestinationFor(runB);
                float remA = Mathf.Max(80f, runA.Length - j.AlongA);
                float remB = Mathf.Max(80f, runB.Length - j.AlongB);

                string header = ResortCatalog.HubName(wanted);
                string lineA = $"{numA}  {runA.Name}  •  {ResortCatalog.FormatDistanceTime(remA, runA.Grade)}\n     → {destA}";
                string lineB = $"{numB}  {runB.Name}  •  {ResortCatalog.FormatDistanceTime(remB, runB.Grade)}\n     → {destB}";

                BuildTrailMapBoard($"TrailMap_{numA}_{numB}", wanted, -dir, header,
                                   numA, runA.Grade, lineA,
                                   numB, runB.Grade, lineB);
            }
        }

        void BuildTrailMapBoard(string name, Vector2 at2D, Vector2 face2D, string hubHeader,
                                string numA, Grade gradeA, string lineA,
                                string numB, Grade gradeB, string lineB)
        {
            var root = new GameObject(name).transform;
            root.SetParent(transform, false);
            ResortProps.PlaceOnSnow(root, at2D, face2D);

            var timber = ResortProps.Surface("BoardTimber", new Color(0.32f, 0.20f, 0.10f), 0.12f);
            var darkWood = ResortProps.Surface("BoardFrame", new Color(0.18f, 0.11f, 0.06f), 0.15f);
            var snow = ResortProps.Surface("BoardSnow", new Color(0.88f, 0.91f, 0.96f), 0.1f);
            var pinRed = ResortProps.Surface("MapPinRed", new Color(0.92f, 0.10f, 0.08f), 0.35f);
            var pinWhite = ResortProps.Surface("MapPinWhite", new Color(0.96f, 0.96f, 0.96f), 0.2f);
            var panelDark = ResortProps.Surface("BoardPanel", new Color(0.10f, 0.14f, 0.20f), 0.18f);

            // Twin timber posts + snow-capped pitched gable roof
            foreach (float sx in new[] { -1.55f, 1.55f })
                ResortProps.Part(root, PrimitiveType.Cube, darkWood, new Vector3(sx, 1.45f, 0f), new Vector3(0.16f, 3.1f, 0.16f), shadows: ShadowCastingMode.On);
            ResortProps.Part(root, PrimitiveType.Cube, timber, new Vector3(0f, 3.08f, -0.18f), new Vector3(3.65f, 0.10f, 0.62f), Quaternion.Euler(22f, 0f, 0f), ShadowCastingMode.Off);
            ResortProps.Part(root, PrimitiveType.Cube, timber, new Vector3(0f, 3.08f, 0.18f), new Vector3(3.65f, 0.10f, 0.62f), Quaternion.Euler(-22f, 0f, 0f), ShadowCastingMode.Off);
            ResortProps.Part(root, PrimitiveType.Cube, snow, new Vector3(0f, 3.18f, -0.18f), new Vector3(3.55f, 0.08f, 0.56f), Quaternion.Euler(22f, 0f, 0f), ShadowCastingMode.Off);
            ResortProps.Part(root, PrimitiveType.Cube, snow, new Vector3(0f, 3.18f, 0.18f), new Vector3(3.55f, 0.08f, 0.56f), Quaternion.Euler(-22f, 0f, 0f), ShadowCastingMode.Off);

            // Main backing board
            ResortProps.Part(root, PrimitiveType.Cube, panelDark, new Vector3(0f, 1.98f, 0f), new Vector3(3.18f, 1.85f, 0.10f), shadows: ShadowCastingMode.On);

            // Left side: Procedural Resort Trail Map Quad + 3D "You Are Here" red pin
            const float mapW = 1.38f, mapH = 1.38f;
            var mapCenter = new Vector3(-0.80f, 1.88f, -0.058f);
            ResortProps.Part(root, PrimitiveType.Quad, mapMaterial, mapCenter, new Vector3(mapW, mapH, 1f), Quaternion.identity, ShadowCastingMode.Off);
            var uv = MapData.ToMap(new Vector3(at2D.x, 0f, at2D.y));
            float px = (Mathf.Clamp01(uv.x) - 0.5f) * (mapW * 0.88f);
            float py = (Mathf.Clamp01(uv.y) - 0.5f) * (mapH * 0.88f);
            ResortProps.Part(root, PrimitiveType.Cylinder, pinWhite, mapCenter + new Vector3(px, py, -0.01f), new Vector3(0.11f, 0.01f, 0.11f), Quaternion.Euler(90f, 0f, 0f), ShadowCastingMode.Off);
            ResortProps.Part(root, PrimitiveType.Cylinder, pinRed, mapCenter + new Vector3(px, py, -0.015f), new Vector3(0.075f, 0.012f, 0.075f), Quaternion.Euler(90f, 0f, 0f), ShadowCastingMode.Off);

            // Header bar across top
            var hdr = ResortProps.SignLabel(root, $"PİST HARİTASI  •  {hubHeader.ToUpperInvariant()}", new Vector3(0f, 2.72f, -0.06f), 0f, 0.15f, new Color(0.96f, 0.86f, 0.42f));
            TrackLabel(root.position, hdr);

            // Right side: colour-coded difficulty badges + branching run info + distance & ski time
            var matA = ResortProps.Surface("Badge_" + gradeA, ResortCatalog.GradeColor(gradeA), 0.25f);
            var matB = ResortProps.Surface("Badge_" + gradeB, ResortCatalog.GradeColor(gradeB), 0.25f);
            ResortProps.Part(root, PrimitiveType.Cylinder, matA, new Vector3(0.08f, 2.22f, -0.058f), new Vector3(0.24f, 0.015f, 0.24f), Quaternion.Euler(90f, 0f, 0f), ShadowCastingMode.Off);
            ResortProps.Part(root, PrimitiveType.Cylinder, matB, new Vector3(0.08f, 1.56f, -0.058f), new Vector3(0.24f, 0.015f, 0.24f), Quaternion.Euler(90f, 0f, 0f), ShadowCastingMode.Off);

            var nA = ResortProps.SignLabel(root, numA, new Vector3(0.08f, 2.22f, -0.075f), 0f, 0.14f, Color.white);
            var nB = ResortProps.SignLabel(root, numB, new Vector3(0.08f, 1.56f, -0.075f), 0f, 0.14f, Color.white);
            var tA = ResortProps.SignLabel(root, lineA, new Vector3(0.26f, 2.22f, -0.06f), 0f, 0.115f, Color.white, TextAnchor.MiddleLeft, TextAlignment.Left);
            var tB = ResortProps.SignLabel(root, lineB, new Vector3(0.26f, 1.56f, -0.06f), 0f, 0.115f, Color.white, TextAnchor.MiddleLeft, TextAlignment.Left);
            TrackLabel(root.position, nA);
            TrackLabel(root.position, nB);
            TrackLabel(root.position, tA);
            TrackLabel(root.position, tB);
        }

        /// <summary>
        /// Places compact alpine distance/time markers along main runs (e.g. "3 UÇURUM · 650 m • 3 dk → Zirve Köyü").
        /// </summary>
        void BuildDistanceTimeMarkers(List<Vector2[]> fences)
        {
            var wood = ResortProps.Surface("DistWood", new Color(0.28f, 0.17f, 0.09f), 0.15f);
            var post = ResortProps.Surface("DistPost", new Color(0.18f, 0.12f, 0.07f), 0.2f);
            var pistes = MountainShape.Pistes;

            for (int p = 0; p < pistes.Length; p++)
            {
                var run = pistes[p];
                if (run.Length < 320f) continue;
                string num = ResortCatalog.RunNumber(p);
                string dest = ResortCatalog.DestinationFor(run);
                var stripeMat = ResortProps.Surface("DistStripe_" + run.Grade, ResortCatalog.GradeColor(run.Grade), 0.25f);

                for (float s = 260f; s < run.Length - 140f; s += 300f)
                {
                    var dir = run.DirectionAt(s);
                    var across = new Vector2(dir.y, -dir.x);
                    var at2D = run.PointAt(s) + across * (run.HalfWidthAt(s) + 1.9f);
                    if (LiftFence.Fenced(fences, at2D, 2.5f) || PisteLighting.NearLift(at2D, 5f) || TooCloseBoard(at2D, 28f))
                        continue;
                    placedBoards.Add(at2D);

                    var root = new GameObject($"DistTime_{num}_{s:0}").transform;
                    root.SetParent(transform, false);
                    ResortProps.PlaceOnSnow(root, at2D, -dir);

                    ResortProps.Part(root, PrimitiveType.Cube, post, new Vector3(0f, 1.15f, 0f), new Vector3(0.12f, 2.4f, 0.12f), shadows: ShadowCastingMode.Off);
                    ResortProps.Part(root, PrimitiveType.Cube, wood, new Vector3(0f, 2.02f, 0f), new Vector3(1.85f, 0.72f, 0.08f), shadows: ShadowCastingMode.Off);
                    ResortProps.Part(root, PrimitiveType.Cube, stripeMat, new Vector3(0f, 1.70f, 0f), new Vector3(1.85f, 0.10f, 0.095f), shadows: ShadowCastingMode.Off);

                    float rem = run.Length - s;
                    string txt = $"[{num}] {run.Name}\n{ResortCatalog.FormatDistanceTime(rem, run.Grade)}\n→ {dest}";
                    var tm = ResortProps.SignLabel(root, txt, new Vector3(0f, 2.06f, -0.055f), 0f, 0.125f, new Color(0.95f, 0.93f, 0.86f));
                    TrackLabel(root.position, tm);
                }
            }
        }

        /// <summary>
        /// Places a 5-level European Avalanche Danger display board right beside the Gondola's
        /// bottom and top stations.
        /// </summary>
        void BuildAvalancheSignsByGondola(List<Vector2[]> fences)
        {
            int gondolaIndex = -1;
            for (int l = 0; l < MountainShape.Lifts.Length; l++)
            {
                if (MountainShape.Lifts[l].Kind == LiftKind.Gondola) { gondolaIndex = l; break; }
            }
            if (gondolaIndex < 0) return;

            var loop = new LiftLoop(gondolaIndex);
            var down = LiftLayout.Direction(gondolaIndex);
            var side = Vector3.Cross(Vector3.up, down).normalized;

            // Bottom station beside the gondola boarding approach, and top station beside the summit exit
            var spots = new (Vector3 pos, Vector3 face, string stationLabel)[]
            {
                (LiftSystem.Gate(loop, false) + side * 4.8f + down * 1.5f, down, "GONDOL ALT İSTASYON"),
                (LiftSystem.Gate(loop, true) + side * 4.6f - down * 1.5f, -down, "ZİRVE GONDOL · 2400 m")
            };

            var timber = ResortProps.Surface("AvTimber", new Color(0.30f, 0.19f, 0.10f), 0.15f);
            var boardBg = ResortProps.Surface("AvBg", new Color(0.11f, 0.13f, 0.16f), 0.2f);
            var yellowHdr = ResortProps.Surface("AvYellowHdr", new Color(0.94f, 0.78f, 0.08f), 0.25f);
            var pointerMat = ResortProps.Surface("AvPointer", new Color(0.98f, 0.98f, 0.98f), 0.2f);
            Color[] tierColors =
            {
                new(0.24f, 0.74f, 0.22f), // 1 Low
                new(0.94f, 0.84f, 0.14f), // 2 Moderate
                new(0.95f, 0.50f, 0.08f), // 3 Considerable
                new(0.86f, 0.12f, 0.10f), // 4 High
                new(0.35f, 0.06f, 0.08f)  // 5 Very High
            };

            for (int i = 0; i < spots.Length; i++)
            {
                var at2D = new Vector2(spots[i].pos.x, spots[i].pos.z);
                if (LiftFence.Fenced(fences, at2D, 1.8f))
                    at2D += new Vector2(side.x, side.z) * 3.2f;

                var root = new GameObject($"AvalancheSign_{i}").transform;
                root.SetParent(transform, false);
                ResortProps.PlaceOnSnow(root, at2D, new Vector2(spots[i].face.x, spots[i].face.z));

                // Frame posts + board + yellow warning header + top beacon
                foreach (float sx in new[] { -1.15f, 1.15f })
                    ResortProps.Part(root, PrimitiveType.Cube, timber, new Vector3(sx, 1.4f, 0f), new Vector3(0.14f, 3.0f, 0.14f), shadows: ShadowCastingMode.On);
                ResortProps.Part(root, PrimitiveType.Cube, boardBg, new Vector3(0f, 1.88f, 0f), new Vector3(2.38f, 1.72f, 0.10f), shadows: ShadowCastingMode.On);
                ResortProps.Part(root, PrimitiveType.Cube, yellowHdr, new Vector3(0f, 2.58f, -0.01f), new Vector3(2.34f, 0.32f, 0.11f), shadows: ShadowCastingMode.Off);

                // Flashing amber avalanche warning beacon on roof top
                var beacon = ResortProps.Part(root, PrimitiveType.Cylinder, beaconOff, new Vector3(0f, 2.90f, 0f), new Vector3(0.22f, 0.16f, 0.22f), shadows: ShadowCastingMode.Off).GetComponent<MeshRenderer>();

                // 5-level colour scale bar on the left side of the board
                for (int lvl = 0; lvl < 5; lvl++)
                {
                    var tierMat = ResortProps.Surface("AvTier_" + lvl, tierColors[lvl], 0.25f);
                    float y = 1.24f + lvl * 0.24f;
                    ResortProps.Part(root, PrimitiveType.Cube, tierMat, new Vector3(-0.72f, y, -0.06f), new Vector3(0.62f, 0.20f, 0.02f), shadows: ShadowCastingMode.Off);
                    var numTm = ResortProps.SignLabel(root, (lvl + 1).ToString(), new Vector3(-0.72f, y, -0.075f), 0f, 0.12f, lvl == 1 ? Color.black : Color.white);
                    TrackLabel(root.position, numTm);
                }

                // Dynamic level indicator arrow pointing at active danger tier
                var ptr = ResortProps.Part(root, PrimitiveType.Cube, pointerMat, new Vector3(-0.34f, 1.48f, -0.07f), new Vector3(0.14f, 0.14f, 0.03f), Quaternion.Euler(0f, 0f, 45f), ShadowCastingMode.Off);

                var titleTm = ResortProps.SignLabel(root, "ÇIĞ TEHLİKESİ", new Vector3(0f, 2.58f, -0.075f), 0f, 0.14f, Color.black, english: "AVALANCHE DANGER");
                var subTm = ResortProps.SignLabel(root, spots[i].stationLabel, new Vector3(0.32f, 2.26f, -0.062f), 0f, 0.11f, new Color(0.96f, 0.86f, 0.45f));
                var statusTm = ResortProps.SignLabel(root, "2 · ORTA", new Vector3(0.32f, 1.66f, -0.062f), 0f, 0.12f, Color.white);
                if (statusTm.TryGetComponent<LocalizedSign>(out var statusSign)) Destroy(statusSign);       // its text follows the weather, set in RefreshAvalancheBoards
                TrackLabel(root.position, titleTm);
                TrackLabel(root.position, subTm);
                TrackLabel(root.position, statusTm);

                avalancheBoards.Add(new AvalancheBoard
                {
                    position = root.position,
                    statusText = statusTm,
                    pointer = ptr,
                    beacon = beacon,
                    renderers = root.GetComponentsInChildren<Renderer>(true)
                });
            }
        }

        /// <summary>
        /// Builds closed-run rope barriers (striped bamboo poles, taut orange/black hazard rope,
        /// warning pennants, and "PİST KAPALI" signs).
        /// </summary>
        void BuildClosedRunRopes(List<Vector2[]> fences)
        {
            var pistes = MountainShape.Pistes;
            var cyl = ResortProps.PrimitiveMesh(PrimitiveType.Cylinder);
            var cube = ResortProps.PrimitiveMesh(PrimitiveType.Cube);
            var bamboo = ResortProps.Surface("RopeBamboo", new Color(0.92f, 0.72f, 0.10f), 0.25f);
            var stripe = ResortProps.Surface("RopeStripe", new Color(0.09f, 0.09f, 0.10f), 0.25f);
            var ropeOrange = ResortProps.Surface("ClosedRopeOrange", new Color(0.96f, 0.34f, 0.05f), 0.2f);
            var signRed = ResortProps.Surface("ClosedSignRed", new Color(0.84f, 0.10f, 0.08f), 0.25f);

            int closures = 0;
            for (int p = 0; p < pistes.Length && closures < 5; p++)
            {
                var run = pistes[p];
                bool pick = run.Grade == Grade.Black || run.Name == "Kartal";
                if (!pick || run.Length < 180f) continue;

                float s = run.Length * (closures == 0 ? 0.22f : 0.42f);
                var dir = run.DirectionAt(s);
                int side = closures % 2 == 0 ? -1 : 1;
                var across = new Vector2(dir.y, -dir.x) * side;
                var start2D = run.PointAt(s) + across * (run.HalfWidthAt(s) + 1.6f);
                if (LiftFence.Fenced(fences, start2D, 3f) || PisteLighting.NearLift(start2D, 6f)) continue;

                // Rope line angled slightly off the piste shoulder closing a steep side chute / closed run
                var tangent = (dir * 0.85f + across * 0.52f).normalized;
                const int poles = 6;
                const float span = 3.2f;
                Vector3 prevTop = Vector3.zero;

                for (int k = 0; k < poles; k++)
                {
                    var pt2D = start2D + tangent * (k * span);
                    var foot = SnowSurface.OnSnow(pt2D);
                    batcher.Add(cyl, bamboo, Matrix4x4.TRS(foot + Vector3.up * 0.85f, Quaternion.identity, new Vector3(0.06f, 0.95f, 0.06f)), 280f);
                    batcher.Add(cyl, stripe, Matrix4x4.TRS(foot + Vector3.up * 1.35f, Quaternion.identity, new Vector3(0.065f, 0.16f, 0.065f)), 280f);

                    var top = foot + Vector3.up * 1.15f;
                    if (k > 0)
                    {
                        var mid = (prevTop + top) * 0.5f;
                        var diff = top - prevTop;
                        var rot = Quaternion.LookRotation(diff.normalized);
                        // Hazard rope + two dangling warning pennants per span
                        batcher.Add(cube, ropeOrange, Matrix4x4.TRS(mid, rot, new Vector3(0.032f, 0.032f, diff.magnitude)), 260f);
                        for (float u = 0.32f; u <= 0.68f; u += 0.36f)
                        {
                            var flagPos = Vector3.Lerp(prevTop, top, u) + Vector3.down * 0.14f;
                            batcher.Add(cube, k % 2 == 0 ? signRed : bamboo, Matrix4x4.TRS(flagPos, rot * Quaternion.Euler(0f, 0f, 12f), new Vector3(0.02f, 0.24f, 0.22f)), 220f);
                        }
                    }
                    prevTop = top;
                }

                // Bold "PİST KAPALI" warning plaque in the middle of the rope line
                var mid2D = start2D + tangent * ((poles - 1) * span * 0.5f);
                var signRoot = new GameObject($"ClosedSign_{closures}").transform;
                signRoot.SetParent(transform, false);
                ResortProps.PlaceOnSnow(signRoot, mid2D, -across);
                ResortProps.Part(signRoot, PrimitiveType.Cube, signRed, new Vector3(0f, 1.38f, 0f), new Vector3(1.65f, 0.68f, 0.06f), shadows: ShadowCastingMode.Off);
                const string closedLabel = "PİST KAPALI\nÇIĞ BÖLGESİ", closedEnglish = "PISTE CLOSED\nAVALANCHE ZONE";
                var tm = ResortProps.SignLabel(signRoot, closedLabel, new Vector3(0f, 1.38f, -0.042f), 0f, 0.135f, Color.white, english: closedEnglish);
                TrackLabel(signRoot.position, tm);
                closures++;
            }
        }

        void TrackLabel(Vector3 pos, TextMesh tm)
        {
            if (!tm) return;
            var mr = tm.GetComponent<MeshRenderer>();
            if (mr) labels.Add(new CulledLabel { position = pos, renderer = mr });
        }

        bool TooCloseBoard(Vector2 at, float minDist)
        {
            float sq = minDist * minDist;
            for (int i = 0; i < placedBoards.Count; i++)
                if ((placedBoards[i] - at).sqrMagnitude < sq) return true;
            return false;
        }

        void RefreshAvalancheBoards(Weather weather)
        {
            lastWeather = weather;
            var info = ResortCatalog.AvalancheFor(weather);
            float ptrY = 1.24f + (info.Level - 1) * 0.24f;
            for (int i = 0; i < avalancheBoards.Count; i++)
            {
                var b = avalancheBoards[i];
                if (b.statusText)
                {
                    b.statusText.text = GameSettings.Lang == GameSettings.Language.English
                        ? $"{info.TitleEn}\n{SignTranslations.English(info.AdviceTr)}"
                        : $"{info.TitleTr}\n{info.AdviceTr}";
                    b.statusText.color = info.Colour;
                }
                if (b.pointer)
                {
                    var lp = b.pointer.localPosition;
                    lp.y = ptrY;
                    b.pointer.localPosition = lp;
                }
            }
        }

        void Update()
        {
            if (builtFor != null && !ReferenceEquals(MountainShape.Map, builtFor)) return;
            if (!cachedCam) cachedCam = Camera.main;
            if (!cachedCam) return;
            var eye = cachedCam.transform.position;

            // Update avalanche danger boards when weather changes + flash warning beacon at level >= 3
            var weather = env ? env.weather : Weather.Clear;
            if (weather != lastWeather) RefreshAvalancheBoards(weather);

            var avInfo = ResortCatalog.AvalancheFor(weather);
            bool flashBeacon = avInfo.Level >= 3 && Mathf.Sin(Time.time * 5.2f) > 0f;
            float boardCullSq = BoardSeen * BoardSeen * DistanceCuller.DetailScale * DistanceCuller.DetailScale;
            for (int i = 0; i < avalancheBoards.Count; i++)
            {
                var b = avalancheBoards[i];
                bool hide = (b.position - eye).sqrMagnitude > boardCullSq;
                if (hide != b.hidden)
                {
                    b.hidden = hide;
                    for (int r = 0; r < b.renderers.Length; r++)
                        if (b.renderers[r]) b.renderers[r].forceRenderingOff = hide;
                }
                if (!hide && b.beacon)
                    b.beacon.sharedMaterial = flashBeacon ? beaconOn : beaconOff;
            }

            // Staggered LOD culling of sign text meshes (every 4th frame slice -> zero frame spikes)
            float labelCullSq = LabelSeen * LabelSeen * DistanceCuller.DetailScale * DistanceCuller.DetailScale;
            int step = 4;
            int offset = Time.frameCount % step;
            for (int i = offset; i < labels.Count; i += step)
            {
                var entry = labels[i];
                if (!entry.renderer) continue;
                bool hide = (entry.position - eye).sqrMagnitude > labelCullSq;
                if (hide != entry.hidden)
                {
                    entry.hidden = hide;
                    entry.renderer.forceRenderingOff = hide;
                    labels[i] = entry;
                }
            }
        }
    }
}
