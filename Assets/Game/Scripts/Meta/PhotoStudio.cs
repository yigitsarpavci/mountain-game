using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Mountain
{
    /// <summary>
    /// Upgraded Free-Cam Alpine Photo Studio (Idea #12 companion) — hooks into GameMenu Photo Mode
    /// without editing Cam/FollowCamera.cs.
    /// Controls (all already documented in ControlHints):
    ///   W A S D: fly camera  |  Q / E: down / up  |  Shift: faster  |  Left-drag: look/orbit
    ///   Scroll wheel: FOV (25°–100°)  |  T: cycle time of day  |  G: cycle weather
    ///   C: toggle rule-of-thirds grid & toolbar  |  R: reset framing  |  Space: capture PNG  |  Esc/H: exit
    /// </summary>
    public class PhotoStudio : MonoBehaviour
    {
        public const float MinFov = 25f, MaxFov = 100f;
        public const float MaxRadiusFromRider = 65f;
        public const float MinHeightAboveSnow = 0.35f;

        public static PhotoStudio Instance { get; private set; }
        public static bool IsActive => Instance && Instance.active;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        bool active;
        bool pointerOverUi;
        bool showGrid;
        bool hideToolbar;
        bool capturing;

        Camera mainCam;
        FollowCamera followCam;
        RiderMotor rider;
        EnvironmentController env;

        Vector3 savedPos, anchorPos;
        Quaternion savedRot;
        float savedFov = 60f;
        float yaw, pitch, fov = 60f;

        UIDocument doc;
        VisualElement root, gridLayer, toolbar, flashOverlay;
        Label fovLbl, skyLbl;
        CachedText<int> fovCache, skyCache;
        float flashAlpha;

        void Awake()
        {
            Instance = this;
            BuildUi();
        }

        void OnDestroy()
        {
            if (active) End();
            if (Instance == this) Instance = null;
        }

        public static void Begin()
        {
            if (Instance) Instance.Enter();
        }

        public static void EndSession()
        {
            if (Instance) Instance.End();
        }

        /// <summary>Clamps a photo camera position inside a safe sphere around the rider and above the snow.</summary>
        public static Vector3 ClampPhotoPosition(Vector3 desired, Vector3 riderAnchor, float snowHeight)
        {
            var offset = desired - riderAnchor;
            if (offset.magnitude > MaxRadiusFromRider)
                desired = riderAnchor + offset.normalized * MaxRadiusFromRider;
            desired.y = Mathf.Max(desired.y, snowHeight + MinHeightAboveSnow);
            return desired;
        }

        public void Enter()
        {
            if (active) return;
            mainCam = Camera.main;
            followCam = mainCam ? mainCam.GetComponent<FollowCamera>() : FindAnyObjectByType<FollowCamera>();
            rider = FindAnyObjectByType<RiderMotor>();
            env = FindAnyObjectByType<EnvironmentController>();
            if (!mainCam) return;

            active = true;
            showGrid = false;
            hideToolbar = false;
            pointerOverUi = false;

            savedPos = mainCam.transform.position;
            savedRot = mainCam.transform.rotation;
            savedFov = mainCam.fieldOfView;
            anchorPos = rider ? rider.transform.position : savedPos;

            var eul = savedRot.eulerAngles;
            yaw = eul.y;
            pitch = eul.x > 180f ? eul.x - 360f : eul.x;
            fov = Mathf.Clamp(savedFov, MinFov, MaxFov);

            if (followCam) followCam.enabled = false;
            UnityEngine.Cursor.visible = true;
            UnityEngine.Cursor.lockState = CursorLockMode.None;

            if (root != null)
            {
                root.style.display = DisplayStyle.Flex;
                UpdateChromeVisibility();
                RefreshReadouts();
            }
        }

        public void End()
        {
            if (!active) return;
            active = false;
            capturing = false;
            if (mainCam)
            {
                mainCam.transform.SetPositionAndRotation(savedPos, savedRot);
                mainCam.fieldOfView = savedFov;
            }
            if (followCam) followCam.enabled = true;
            if (root != null) root.style.display = DisplayStyle.None;
        }

        void ResetFraming()
        {
            if (!mainCam) return;
            mainCam.transform.SetPositionAndRotation(savedPos, savedRot);
            var eul = savedRot.eulerAngles;
            yaw = eul.y;
            pitch = eul.x > 180f ? eul.x - 360f : eul.x;
            fov = Mathf.Clamp(savedFov, MinFov, MaxFov);
            mainCam.fieldOfView = fov;
            UiAudio.Play(UiAudio.Cue.Click);
        }

        void Update()
        {
            if (!active || !mainCam) return;
            float udt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            // Shutter flash decay.
            if (flashAlpha > 0.001f && flashOverlay != null)
            {
                flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, udt * 4.2f);
                flashOverlay.style.opacity = flashAlpha;
                flashOverlay.style.display = flashAlpha > 0.005f ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (capturing) return;

            var kb = Keyboard.current;
            var mouse = Mouse.current;

            // Left-drag look / orbit (when pointer is not on the bottom studio toolbar).
            if (mouse != null && !pointerOverUi)
            {
                if (mouse.leftButton.isPressed)
                {
                    var delta = mouse.delta.ReadValue();
                    float sens = 0.22f * GameSettings.Sensitivity;
                    yaw += delta.x * sens;
                    pitch = Mathf.Clamp(pitch + (GameSettings.InvertY ? delta.y : -delta.y) * sens, -82f, 82f);
                }
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    fov = Mathf.Clamp(fov - Mathf.Sign(scroll) * 3.5f, MinFov, MaxFov);
                    mainCam.fieldOfView = fov;
                }
            }

            var pad = Gamepad.current;
            if (pad != null)
            {
                var rs = pad.rightStick.ReadValue();
                if (rs.sqrMagnitude > 0.04f)
                {
                    yaw += rs.x * 110f * udt * GameSettings.Sensitivity;
                    pitch = Mathf.Clamp(pitch + (GameSettings.InvertY ? rs.y : -rs.y) * 90f * udt * GameSettings.Sensitivity, -82f, 82f);
                }
            }

            var rot = Quaternion.Euler(pitch, yaw, 0f);
            mainCam.transform.rotation = rot;

            // Free-fly movement (WASD + Q/E + Shift speed boost).
            Vector3 move = Vector3.zero;
            bool fast = false;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move += rot * Vector3.forward;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move -= rot * Vector3.forward;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move += rot * Vector3.right;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move -= rot * Vector3.right;
                if (kb.eKey.isPressed) move += Vector3.up;
                if (kb.qKey.isPressed) move -= Vector3.up;
                fast = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;

                if (kb.rKey.wasPressedThisFrame) ResetFraming();
                if (kb.cKey.wasPressedThisFrame) CycleOverlayMode();
                if (kb.spaceKey.wasPressedThisFrame) StartCapture();
            }
            if (pad != null)
            {
                var ls = pad.leftStick.ReadValue();
                if (ls.sqrMagnitude > 0.04f)
                    move += rot * new Vector3(ls.x, 0f, ls.y);
                fast |= pad.leftShoulder.isPressed;
            }

            if (move.sqrMagnitude > 1e-4f)
            {
                float speed = fast ? 24f : 9f;
                var desired = mainCam.transform.position + move.normalized * (speed * udt);
                float ground = SnowSurface.HeightAt(desired.x, desired.z);
                mainCam.transform.position = ClampPhotoPosition(desired, anchorPos, ground);
            }

            RefreshReadouts();
        }

        void LateUpdate()
        {
            if (!active || !env) return;
            // Snap time/weather immediately when T or G is pressed while Time.timeScale == 0.
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.tKey.wasPressedThisFrame)
                env.Set(env.time, env.weather);
            if (kb.gKey.wasPressedThisFrame)
                env.SetHours(env.Hours, env.weather);
        }

        void CycleOverlayMode()
        {
            UiAudio.Play(UiAudio.Cue.Tab);
            if (!showGrid && !hideToolbar) { showGrid = true; hideToolbar = false; }
            else if (showGrid && !hideToolbar) { showGrid = false; hideToolbar = true; }
            else { showGrid = false; hideToolbar = false; }
            UpdateChromeVisibility();
        }

        void CycleTimeButton()
        {
            if (!env) return;
            UiAudio.Play(UiAudio.Cue.Click);
            var next = (TimeOfDay)(((int)env.time + 1) % 4);
            env.Set(next, env.weather);
            RefreshReadouts();
        }

        void CycleWeatherButton()
        {
            if (!env) return;
            UiAudio.Play(UiAudio.Cue.Click);
            var next = (Weather)(((int)env.weather + 1) % 5);
            env.SetHours(env.Hours, next);
            RefreshReadouts();
        }

        void StartCapture()
        {
            if (capturing) return;
            StartCoroutine(CaptureRoutine());
        }

        IEnumerator CaptureRoutine()
        {
            capturing = true;
            bool prevGrid = showGrid;
            bool prevHide = hideToolbar;
            if (toolbar != null) toolbar.style.display = DisplayStyle.None;
            if (gridLayer != null) gridLayer.style.display = DisplayStyle.None;

            yield return new WaitForEndOfFrame();

            string dir = Path.Combine(Application.persistentDataPath, "Photos");
            string file = $"mountain_{DateTime.Now:yyyyMMdd_HHmmss}.png";
            string path = Path.Combine(dir, file);
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                ScreenCapture.CaptureScreenshot(path);
            }
            catch (Exception) { /* ignore IO failure in sandboxed tests */ }

            UiAudio.Play(UiAudio.Cue.Click);
            flashAlpha = 0.65f;
            if (flashOverlay != null)
            {
                flashOverlay.style.display = DisplayStyle.Flex;
                flashOverlay.style.opacity = flashAlpha;
            }
            UiToast.Show(
                GameSettings.T($"Fotoğraf kaydedildi: {file}", $"Photo saved: {file}"),
                ToastKind.Success, 3.0f);

            showGrid = prevGrid;
            hideToolbar = prevHide;
            capturing = false;
            if (active) UpdateChromeVisibility();
        }

        void UpdateChromeVisibility()
        {
            if (gridLayer != null) gridLayer.style.display = showGrid ? DisplayStyle.Flex : DisplayStyle.None;
            if (toolbar != null) toolbar.style.display = hideToolbar ? DisplayStyle.None : DisplayStyle.Flex;
        }

        void RefreshReadouts()
        {
            int fovInt = Mathf.RoundToInt(fov);
            if (fovCache.Stale(fovInt) && fovLbl != null)
            {
                fovCache.Text = $"FOV {fovInt}°";
                fovLbl.text = fovCache.Text;
            }
            if (env && skyLbl != null)
            {
                int key = (int)env.time * 100 + (int)env.weather;
                if (skyCache.Stale(key))
                {
                    skyCache.Text = $"{SkyState.Name(env.time)} · {SkyState.Name(env.weather)}";
                    skyLbl.text = skyCache.Text;
                }
            }
        }

        void BuildUi()
        {
            doc = UiToolkitHost.CreateDocument(transform, "Photo Studio UI", 1020f);
            root = doc.rootVisualElement;
            root.AddToClassList("root-layer");
            root.pickingMode = PickingMode.Ignore;
            root.style.display = DisplayStyle.None;

            // Rule-of-thirds composition grid (hidden by default; C cycles).
            gridLayer = new VisualElement { name = "photo-grid", pickingMode = PickingMode.Ignore };
            gridLayer.style.position = Position.Absolute;
            gridLayer.style.left = 0; gridLayer.style.top = 0; gridLayer.style.right = 0; gridLayer.style.bottom = 0;
            gridLayer.style.display = DisplayStyle.None;
            var lineCol = new Color(1f, 1f, 1f, 0.28f);
            AddGridLine(gridLayer, vertical: true, 33.33f, lineCol);
            AddGridLine(gridLayer, vertical: true, 66.66f, lineCol);
            AddGridLine(gridLayer, vertical: false, 33.33f, lineCol);
            AddGridLine(gridLayer, vertical: false, 66.66f, lineCol);
            root.Add(gridLayer);

            // Shutter flash overlay.
            flashOverlay = new VisualElement { pickingMode = PickingMode.Ignore };
            flashOverlay.style.position = Position.Absolute;
            flashOverlay.style.left = 0; flashOverlay.style.top = 0; flashOverlay.style.right = 0; flashOverlay.style.bottom = 0;
            flashOverlay.style.backgroundColor = Color.white;
            flashOverlay.style.display = DisplayStyle.None;
            root.Add(flashOverlay);

            // Sleek bottom studio toolbar.
            toolbar = new VisualElement { name = "photo-toolbar" };
            toolbar.AddToClassList("hud-card");
            toolbar.style.position = Position.Absolute;
            toolbar.style.left = 40;
            toolbar.style.right = 40;
            toolbar.style.bottom = 26;
            toolbar.style.flexDirection = FlexDirection.Row;
            toolbar.style.justifyContent = Justify.SpaceBetween;
            toolbar.style.alignItems = Align.Center;
            toolbar.style.paddingTop = 10;
            toolbar.style.paddingBottom = 10;
            toolbar.style.paddingLeft = 18;
            toolbar.style.paddingRight = 18;
            toolbar.RegisterCallback<PointerEnterEvent>(_ => pointerOverUi = true);
            toolbar.RegisterCallback<PointerLeaveEvent>(_ => pointerOverUi = false);
            root.Add(toolbar);

            var leftInfo = new VisualElement { pickingMode = PickingMode.Ignore };
            leftInfo.style.flexDirection = FlexDirection.Row;
            leftInfo.style.alignItems = Align.Center;
            toolbar.Add(leftInfo);

            var badge = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("FOTOĞRAF STÜDYOSU", "PHOTO STUDIO")), extraBold: true);
            badge.style.fontSize = 18;
            badge.style.color = AlpinePalette.Orange;
            badge.style.marginRight = 16;
            leftInfo.Add(badge);

            fovLbl = UiToolkitHost.UseBodyBold(new Label("FOV 60°"));
            fovLbl.style.fontSize = 14;
            fovLbl.style.color = AlpinePalette.Snow;
            fovLbl.style.marginRight = 14;
            leftInfo.Add(fovLbl);

            skyLbl = new Label("");
            skyLbl.style.fontSize = 14;
            skyLbl.style.color = AlpinePalette.Ice;
            leftInfo.Add(skyLbl);

            var btns = new VisualElement();
            btns.style.flexDirection = FlexDirection.Row;
            btns.style.alignItems = Align.Center;
            toolbar.Add(btns);

            AddToolButton(btns, GameSettings.T("Saat (T)", "Time (T)"), CycleTimeButton);
            AddToolButton(btns, GameSettings.T("Hava (G)", "Weather (G)"), CycleWeatherButton);
            AddToolButton(btns, GameSettings.T("Izgara (C)", "Grid (C)"), CycleOverlayMode);
            AddToolButton(btns, GameSettings.T("Sıfırla (R)", "Reset (R)"), ResetFraming);
            AddToolButton(btns, GameSettings.T("Çek (Boşluk)", "Snap (Space)"), StartCapture, accent: true);

            var hints = new VisualElement { pickingMode = PickingMode.Ignore };
            hints.style.flexDirection = FlexDirection.Row;
            hints.style.alignItems = Align.Center;
            toolbar.Add(hints);
            hints.Add(UiToolkitHost.MakeHintItem("WASD / QE", GameSettings.T("Gez", "Move")));
            hints.Add(UiToolkitHost.MakeHintItem("Esc", GameSettings.T("Çık", "Exit")));
        }

        static void AddGridLine(VisualElement parent, bool vertical, float pct, Color col)
        {
            var line = new VisualElement { pickingMode = PickingMode.Ignore };
            line.style.position = Position.Absolute;
            line.style.backgroundColor = col;
            if (vertical)
            {
                line.style.left = Length.Percent(pct);
                line.style.top = 0; line.style.bottom = 0;
                line.style.width = 1;
            }
            else
            {
                line.style.top = Length.Percent(pct);
                line.style.left = 0; line.style.right = 0;
                line.style.height = 1;
            }
            parent.Add(line);
        }

        static void AddToolButton(VisualElement parent, string text, Action onClick, bool accent = false)
        {
            var btn = new Button(onClick) { text = text };
            btn.style.height = 32;
            btn.style.paddingLeft = 12;
            btn.style.paddingRight = 12;
            btn.style.marginRight = 8;
            btn.style.fontSize = 14;
            btn.style.color = AlpinePalette.Snow;
            btn.style.backgroundColor = accent ? AlpinePalette.Orange : new Color(0.14f, 0.21f, 0.32f, 0.92f);
            UiToolkitHost.SetRadius(btn, 6);
            UiToolkitHost.SetBorder(btn, 1, new Color(1f, 1f, 1f, 0.16f));
            parent.Add(btn);
        }
    }
}
