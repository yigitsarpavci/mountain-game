using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Mountain
{
    /// <summary>
    /// Session drop-in marker & high-contrast line/route guidance (Ideas #9 & #24):
    /// - F2 drops a high-contrast alpine session flag at your current snow spot & heading.
    /// - F3 instantly warps back to that session flag (using SnowSurface.Settle, preserving score)
    ///   for rapid retries of kickers, rail lines, powder chutes or race entries.
    /// - During a timed race, floats a crisp high-contrast beacon over the next slalom gate
    ///   (adapting to color-blind mode) with a subtle ground-hugging guidance ribbon so gates
    ///   never disappear into snow glare or fog.
    /// Zero per-frame allocations; shadows disabled for M2 Air performance.
    /// </summary>
    public class RouteMarkerSystem : MonoBehaviour
    {
        public static RouteMarkerSystem Instance { get; private set; }
        public static bool HasSessionMarker => Instance && Instance.hasMarker;
        public static Vector3 SessionMarkerPosition => Instance ? Instance.markerPos : Vector3.zero;
        public static float SessionMarkerHeading => Instance ? Instance.markerHeading : 0f;
        public bool HasMarker => hasMarker;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        RiderMotor rider;
        bool hasMarker;
        Vector3 markerPos;
        float markerHeading;

        // Session marker visual (bamboo pole + high-contrast pennant + subtle vertical beam).
        Transform sessionRoot, sessionFlag;
        Material poleMat, flagMat, beamMat;
        Mesh flagMesh;

        // Next race gate high-contrast chevron beacon + guidance line.
        Transform gateBeaconRoot;
        MeshRenderer gateBeaconMr;
        Material gateBeaconMat;
        RouteArrows arrows;
        bool lastGateRed;
        GameSettings.ColorBlindMode lastColorBlind = (GameSettings.ColorBlindMode)(-1);

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (poleMat) Destroy(poleMat);
            if (flagMat) Destroy(flagMat);
            if (flagMesh) Destroy(flagMesh);
            if (beamMat) Destroy(beamMat);
            if (gateBeaconMat) Destroy(gateBeaconMat);
            arrows?.Destroy();
            if (sessionRoot) Destroy(sessionRoot.gameObject);
            if (gateBeaconRoot) Destroy(gateBeaconRoot.gameObject);
        }

        float findRiderAt;   // a missing rider is looked for now and then, not every frame

        void Start()
        {
            rider = FindAnyObjectByType<RiderMotor>();
            BuildVisuals();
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

            if (!GameMenu.IsOpen && !GameMenu.PhotoModeActive && !MapView.IsOpen
                && !PrototypeHud.HelpOpen && !InteractionSystem.MenuOpen && !RadialWheel.Busy)
            {
                var kb = Keyboard.current;
                if (kb != null)
                {
                    if (kb.f2Key.wasPressedThisFrame) PlaceSessionMarker();
                    else if (kb.f3Key.wasPressedThisFrame) WarpToSessionMarker();
                }
            }

            AnimateSessionFlag();
            UpdateRaceGateBeacon();
        }

        /// <summary>Plants the session drop-in flag at the rider's current snow position & heading.</summary>
        public bool PlaceSessionMarker()
        {
            if (!rider || !rider.Body) return false;
            if (rider.Carried || rider.Sitting)
            {
                UiToast.Show(
                    GameSettings.T("İşaret sadece karda konur",
                                   "Markers only go on snow"),
                    ToastKind.Warning, 2.4f);
                return false;
            }

            var settled = SnowSurface.Settle(rider.transform.position);
            SetSessionMarker(settled, rider.Heading);
            UiToast.Show(
                GameSettings.T("İşaret kondu  •  F3: buraya dön", "Marker set  •  F3: return here"),
                ToastKind.Success, 2.6f);
            return true;
        }

        /// <summary>Sets the session marker directly (also used by tests and tools).</summary>
        public void SetSessionMarker(Vector3 worldPos, float heading)
        {
            if (!Instance) Instance = this;
            hasMarker = true;
            markerPos = worldPos;
            markerHeading = heading;
            if (sessionRoot)
            {
                sessionRoot.gameObject.SetActive(true);
                sessionRoot.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, heading, 0f));
            }
        }

        /// <summary>Warps the rider cleanly back to the planted session marker, preserving score.</summary>
        public bool WarpToSessionMarker()
        {
            if (!rider) return false;
            if (!hasMarker)
            {
                UiToast.Show(
                    GameSettings.T("Önce F2 ile işaret koy", "Set a marker with F2 first"),
                    ToastKind.Info, 2.4f);
                return false;
            }

            var safe = SnowSurface.Settle(markerPos);
            rider.PlaceAt(safe, markerHeading);
            if (GhostRunSystem.Instance) GhostRunSystem.Instance.RestartFreeRecording();
            UiToast.Show(
                GameSettings.T("İşarete dönüldü", "Back at your marker"),
                ToastKind.Info, 1.8f);
            return true;
        }

        public void ClearSessionMarker()
        {
            hasMarker = false;
            if (sessionRoot) sessionRoot.gameObject.SetActive(false);
        }

        void AnimateSessionFlag()
        {
            if (!hasMarker || !sessionFlag) return;
            // The cloth flies in its shader, off downwind; all it needs is a pole that stands still.
            sessionFlag.rotation = Quaternion.identity;
        }

        /// <summary>Computes high-contrast gate color respecting the active color-blind mode.</summary>
        public static Color HighContrastGateColor(bool redGate, GameSettings.ColorBlindMode mode)
        {
            if (mode == GameSettings.ColorBlindMode.Off)
                return redGate ? new Color(1f, 0.24f, 0.14f, 1f) : new Color(0.12f, 0.58f, 1f, 1f);
            if (mode == GameSettings.ColorBlindMode.Tritanopia)
                return redGate ? new Color(0.98f, 0.22f, 0.34f, 1f) : new Color(0.0f, 0.78f, 0.78f, 1f);
            // Deuteranopia / Protanopia: bright orange-amber vs vivid cyan-blue.
            return redGate ? new Color(1f, 0.62f, 0.08f, 1f) : new Color(0.14f, 0.60f, 1f, 1f);
        }

        void UpdateRaceGateBeacon()
        {
            if (!gateBeaconRoot) return;
            bool show = RaceCourses.Live && RaceCourses.HasActiveNextGate && GameSettings.Hud != GameSettings.HudMode.Off;
            if (!show)
            {
                if (gateBeaconRoot.gameObject.activeSelf) gateBeaconRoot.gameObject.SetActive(false);
                arrows?.Hide();
                return;
            }

            var gate = RaceCourses.ActiveNextGate;
            var snow = SnowSurface.OnSnow(gate.Centre);
            float bob = Mathf.Sin(Time.time * 4.5f) * 0.28f;
            gateBeaconRoot.gameObject.SetActive(true);
            gateBeaconRoot.position = snow + Vector3.up * (4.1f + bob);
            gateBeaconRoot.rotation = Quaternion.Euler(0f, Time.time * 95f, 45f);

            var cb = GameSettings.ColorBlind;
            if (cb != lastColorBlind || gate.Red != lastGateRed)
            {
                lastColorBlind = cb;
                lastGateRed = gate.Red;
                var c = HighContrastGateColor(gate.Red, cb);
                if (gateBeaconMat)
                {
                    gateBeaconMat.color = c;
                    if (gateBeaconMat.HasProperty("_BaseColor")) gateBeaconMat.SetColor("_BaseColor", c);
                }
            }

            // The way there, laid on the snow.
            if (rider) (arrows ??= new RouteArrows(transform)).Show(rider.transform.position, RaceCourses.ActiveGates, RaceCourses.ActiveNextIndex, Time.deltaTime, cb);
        }

        void BuildVisuals()
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");

            // 1. Session marker (orange high-contrast alpine pennant + dark pole + translucent beacon).
            poleMat = MakeUnlit(shader, "SessionPoleMat", new Color(0.12f, 0.14f, 0.18f, 1f), transparent: false);
            flagMat = MakeUnlit(Shader.Find("Mountain/Flag") ?? shader, "SessionFlagMat", AlpinePalette.Orange, transparent: false);
            beamMat = MakeUnlit(shader, "SessionBeamMat", new Color(1f, 0.45f, 0.12f, 0.26f), transparent: true);

            var sRoot = new GameObject("Session Marker Visual");
            sRoot.transform.SetParent(transform, false);
            sessionRoot = sRoot.transform;

            AddPart(PrimitiveType.Cylinder, sessionRoot, "Pole", new Vector3(0f, 1.3f, 0f), new Vector3(0.06f, 1.3f, 0.06f), poleMat);
            var flagPivot = new GameObject("FlagPivot").transform;
            flagPivot.SetParent(sessionRoot, false);
            flagPivot.localPosition = new Vector3(0f, 2.28f, 0f);
            sessionFlag = flagPivot;
            var cloth = new GameObject("Pennant", typeof(MeshFilter), typeof(MeshRenderer));
            cloth.transform.SetParent(flagPivot, false);
            cloth.GetComponent<MeshFilter>().sharedMesh = flagMesh = Cloth(0.92f, 0.46f);
            cloth.GetComponent<MeshRenderer>().sharedMaterial = flagMat;
            AddPart(PrimitiveType.Cylinder, sessionRoot, "Beacon", new Vector3(0f, 4.5f, 0f), new Vector3(0.16f, 4.5f, 0.16f), beamMat);
            sessionRoot.gameObject.SetActive(false);

            // 2. High-contrast floating diamond beacon above next slalom gate.
            gateBeaconMat = MakeUnlit(shader, "GateBeaconMat", AlpinePalette.Orange, transparent: false);
            var gRoot = GameObject.CreatePrimitive(PrimitiveType.Cube);
            gRoot.name = "Next Gate Beacon";
            gRoot.transform.SetParent(transform, false);
            gRoot.transform.localScale = new Vector3(0.85f, 0.85f, 0.85f);
            var col = gRoot.GetComponent<Collider>();
            if (col) Destroy(col);
            gateBeaconMr = gRoot.GetComponent<MeshRenderer>();
            if (gateBeaconMr)
            {
                gateBeaconMr.sharedMaterial = gateBeaconMat;
                gateBeaconMr.shadowCastingMode = ShadowCastingMode.Off;
                gateBeaconMr.receiveShadows = false;
            }
            gateBeaconRoot = gRoot.transform;
            gateBeaconRoot.gameObject.SetActive(false);

        }

        /// <summary>A flag for the cloth shader (Flag.shader): the tangent leads out from the pole, the second uv says how far.</summary>
        static Mesh Cloth(float length, float height)
        {
            const int across = 14, up = 5;
            var points = new Vector3[(across + 1) * (up + 1)];
            var normals = new Vector3[points.Length];
            var tangents = new Vector4[points.Length];
            var uv = new Vector2[points.Length];
            var sewn = new Vector2[points.Length];
            var triangles = new int[across * up * 6];
            for (int y = 0, i = 0; y <= up; y++)
                for (int x = 0; x <= across; x++, i++)
                {
                    float u = x / (float)across, v = y / (float)up;
                    points[i] = new Vector3(u * length, (v - 0.5f) * height, 0f);
                    normals[i] = Vector3.forward;
                    tangents[i] = new Vector4(1f, 0f, 0f, 1f);
                    uv[i] = new Vector2(u, v);
                    sewn[i] = new Vector2(u * length, 0f);
                }
            for (int y = 0, t = 0; y < up; y++)
                for (int x = 0; x < across; x++)
                {
                    int a = y * (across + 1) + x, b = a + across + 1;
                    foreach (int corner in new[] { a, b, a + 1, a + 1, b, b + 1 }) triangles[t++] = corner;
                }
            return new Mesh
            {
                name = "Session Flag", vertices = points, normals = normals, tangents = tangents, uv = uv, uv2 = sewn, triangles = triangles,
                bounds = new Bounds(Vector3.zero, new Vector3(length * 2.2f, height + length * 1.4f, length * 2.2f))
            };
        }

        static Material MakeUnlit(Shader shader, string name, Color col, bool transparent)
        {
            var mat = new Material(shader) { name = name, color = col };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            if (transparent)
            {
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.renderQueue = (int)RenderQueue.Transparent;
            }
            return mat;
        }

        static void AddPart(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var col = go.GetComponent<Collider>();
            if (col) Destroy(col);
            var mr = go.GetComponent<MeshRenderer>();
            if (mr)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
        }
    }
}
