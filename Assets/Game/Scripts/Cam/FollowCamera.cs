using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Chases the rider from behind. At speed it looks along the direction of travel,
    /// stays above the snow and widens the view to give a sense of speed.
    /// </summary>
    [DefaultExecutionOrder(20)]     // after the rider and lifts have moved
    [RequireComponent(typeof(Camera))]
    public class FollowCamera : MonoBehaviour
    {
        public RiderMotor target;
        public float distance = 7f, height = 3f, lookHeight = 1f;
        public float baseFov = 60f, fastFov = 96f, fastSpeed = 23f;
        public float fastDistanceScale = 0.74f, fastHeightScale = 0.66f;    // closer and lower at speed
        public float shakeAmount = 1f;      // 0 turns camera shake off
        public float rideDistance = 9.5f, rideHeight = 1.7f;     // outside view on a lift
        public float rollWithLean = 0.2f;   // how much the view banks in turns

        public float orbitSensitivity = 0.25f;      // degrees per pixel dragged
        public float recentreDelay = 2.5f;          // idle seconds before swinging back while moving

        /// <summary>Player's camera rotation around the rider, in degrees.</summary>
        public float OrbitYaw { get; private set; }
        public float OrbitPitch { get; private set; }

        /// <summary>Seen through the rider's eyes, used while riding a lift.</summary>
        public bool FirstPerson { get; set; }

        /// <summary>Through your own eyes everywhere (F5), kept between sessions.</summary>
        public static bool Fpv
        {
            get { if (fpvRead < 0) fpvRead = PlayerPrefs.GetInt("fpv", 0); return fpvRead == 1; }
            set { fpvRead = value ? 1 : 0; PlayerPrefs.SetInt("fpv", fpvRead); PlayerPrefs.Save(); }
        }
        static int fpvRead = -1;      // read once, not every frame

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ForgetFpv() => fpvRead = -1;

        /// <summary>What the settings menu shows: the lift's own view while riding one, otherwise F5's.</summary>
        public static bool ShowsFirstPerson
        {
            get
            {
                var camera = FindAnyObjectByType<FollowCamera>();
                return camera && camera.target && camera.target.Carried ? camera.FirstPerson : Fpv;
            }
        }

        /// <summary>The settings menu's choice: on a lift it is that ride's own view, otherwise F5's.</summary>
        public static void SetFirstPerson(bool on)
        {
            var camera = FindAnyObjectByType<FollowCamera>();
            if (camera && camera.target && camera.target.Carried) { camera.FirstPerson = on; return; }
            if (Fpv == on) return;
            Fpv = on;
            if (camera) camera.LookAhead();
        }

        /// <summary>This frame the view is from the rider's own head: the head itself is hidden.</summary>
        public static bool InFirstPerson { get; private set; }

        Camera cam;
        RiderAnimator drawn;
        Vector3 eyeSmooth, eyeVelocity;
        bool eyeKnown;
        float fpvBank;
        float idle, speedFeel, roll;
        bool recentring;
        Vector3 direction = Vector3.forward, smoothVelocity, smoothOffset, groundUp = Vector3.up;

        void Awake()
        {
            cam = GetComponent<Camera>();
            cam.nearClipPlane = 0.12f;
#if UNITY_WEBGL && !UNITY_EDITOR
            // Safari/ANGLE WebGL2 can render a black 3D framebuffer when HDR + MSAA are active.
            cam.allowHDR = false;
            cam.allowMSAA = false;
#endif
        }

        /// <summary>Points the view straight ahead again.</summary>
        public void LookAhead()
        {
            OrbitYaw = OrbitPitch = 0f;
            idle = 0f;
            recentring = false;
        }

        readonly RaycastHit[] blocks = new RaycastHit[12];

        /// <summary>
        /// Pulls the camera in front of any building between it and the rider, so you can
        /// never look inside one through its wall.
        /// </summary>
        Vector3 OutOfWalls(Vector3 from, Vector3 wanted)
        {
            var way = wanted - from;
            float length = way.magnitude;
            if (length < 0.01f) return wanted;
            int count = Physics.SphereCastNonAlloc(from, 0.35f, way / length, blocks, length, ~0, QueryTriggerInteraction.Ignore);
            float nearest = length;
            for (int i = 0; i < count; i++)
                if (blocks[i].distance > 0f && blocks[i].distance < nearest && blocks[i].collider.GetComponent<CameraBlocker>())
                    nearest = blocks[i].distance;
            return nearest < length ? from + way / length * Mathf.Max(0.6f, nearest - 0.05f) : wanted;
        }

        public void Orbit(float yaw, float pitch)
        {
            OrbitYaw = Mathf.Repeat(OrbitYaw + yaw + 180f, 360f) - 180f;
            bool free = target && (target.Carried || Fpv);       // on a lift or through your own eyes there is more to look at
            OrbitPitch = Mathf.Clamp(OrbitPitch + pitch, free ? -55f : -18f, free ? 65f : 55f);
            idle = 0f;
            recentring = false;
        }

        void UpdateOrbit(float speed)
        {
            var drag = CameraInput.OrbitDrag();
            if (drag.sqrMagnitude > 0.01f) Orbit(drag.x * orbitSensitivity, -drag.y * orbitSensitivity);
            else idle += Time.deltaTime;

            // Through your own eyes the wheel does nothing, so leaving it does not jump to another distance.
            if (!Fpv && !FirstPerson) distance = Mathf.Clamp(distance - CameraInput.Zoom() * 0.6f, 4f, 14f);

            if (CameraInput.RecentrePressed()) recentring = true;
            if (recentring || (idle > recentreDelay && speed > 4f && !target.Carried))
            {
                float k = 1f - Mathf.Exp(-3f * Time.deltaTime);
                OrbitYaw = Mathf.LerpAngle(OrbitYaw, 0f, k);
                OrbitPitch = Mathf.Lerp(OrbitPitch, 0f, k);
            }
        }

        void LateUpdate()
        {
            InFirstPerson = false;
            if (!target) return;

            var focus = target.transform.position + Vector3.up * lookHeight;
            var travel = Vector3.ProjectOnPlane(target.Body.linearVelocity, Vector3.up);
            var facing = Quaternion.Euler(0f, target.Heading, 0f) * Vector3.forward;
            // Follow the direction of travel on skis or a board; stay behind the nose of the ATV.
            var wanted = target.IsSliding && travel.magnitude > 4f ? travel.normalized : facing;
            if (!target.Crashed)
                direction = Vector3.Slerp(direction, wanted, 1f - Mathf.Exp(-4f * Time.deltaTime));

            // Tilt the chase arm with the slope so the camera can see down the hill.
            // The last ground tilt is kept while airborne, so jumps don't jerk the view.
            if (target.Grounded)
                groundUp = Vector3.Slerp(groundUp, target.GroundNormal, 1f - Mathf.Exp(-3f * Time.deltaTime));
            var arm = Vector3.ProjectOnPlane(direction, groundUp).normalized;

            Transform fixedEye = null, fixedFocus = null;
            if (CasinoStation.Active) (fixedEye, fixedFocus) = (CasinoStation.Active.eye, CasinoStation.Active.focus);
            else if (CashierStation.Watching) (fixedEye, fixedFocus) = (CashierStation.Watching.eye, CashierStation.Watching.focus);
            if (fixedEye && fixedFocus)
            {
                // A set view: your own eyes at a table, or the counter from beside it.
                float k = 1f - Mathf.Exp(-5f * Time.deltaTime);
                var at = Vector3.Lerp(transform.position, fixedEye.position, k);
                // With the game's panel over the lower half of the screen, look a little lower
                // and wider, so the table sits in the half still in view.
                bool panel = CasinoStation.Active && InteractionSystem.MenuOpen;
                float tableFov = panel ? 60f : 52f;
                var look = Quaternion.LookRotation(fixedFocus.position - at);
                if (panel) look *= Quaternion.Euler(Mathf.Atan(0.5f * Mathf.Tan(tableFov * 0.5f * Mathf.Deg2Rad)) * Mathf.Rad2Deg, 0f, 0f);
                transform.SetPositionAndRotation(at, Quaternion.Slerp(transform.rotation, look, k));
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, tableFov, k);
                speedFeel = roll = 0f;
                smoothOffset = at - focus;
                return;
            }

            UpdateOrbit(travel.magnitude);
            arm = Quaternion.AngleAxis(OrbitYaw, groundUp) * arm;
            if (CameraInput.FirstPersonPressed())
            {
                if (target.Carried) FirstPerson = !FirstPerson;
                else { Fpv = !Fpv; LookAhead(); }
            }
            if (Fpv && !target.Carried && !target.Crashed && !IndoorArea.At(target.transform.position, 0.2f) && OwnEyes(travel))
                return;
            eyeKnown = false;
            if (FirstPerson && target.Carried)
            {
                InFirstPerson = true;
                var look = Quaternion.Euler(OrbitPitch, target.Heading + OrbitYaw, 0f);
                transform.SetPositionAndRotation(
                    target.transform.position + Vector3.up * (target.Seated ? 1.32f : 1.68f) + look * new Vector3(0f, 0f, 0.2f), look);
                cam.fieldOfView = 72f;
                speedFeel = roll = 0f;
                direction = Quaternion.Euler(0f, target.Heading, 0f) * Vector3.forward;
                smoothOffset = -direction * distance + Vector3.up * height;
                return;
            }

            var room = IndoorArea.At(target.transform.position, 0.2f);
            if (room)
            {
                var arm_ = Quaternion.Euler(0f, target.Heading + OrbitYaw, 0f) * Vector3.forward;
                var wanted_ = focus + Quaternion.AngleAxis(OrbitPitch, Vector3.Cross(Vector3.up, arm_)) * (-arm_ * (2.9f * distance / 7f) + Vector3.up * 1.15f);
                var eased = Vector3.SmoothDamp(focus + smoothOffset, room.KeepIn(wanted_, 0.35f), ref smoothVelocity, 0.12f);
                eased = OutOfWalls(focus, room.KeepIn(eased, 0.3f));
                smoothOffset = eased - focus;
                transform.SetPositionAndRotation(eased, Quaternion.LookRotation(focus + arm_ * 1.2f - eased));
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, 64f, 1f - Mathf.Exp(-3f * Time.deltaTime));
                speedFeel = roll = 0f;
                direction = Quaternion.Euler(0f, target.Heading, 0f) * Vector3.forward;
                return;
            }

            speedFeel = Mathf.Lerp(speedFeel,
                                   target.Carried ? 0f : Mathf.InverseLerp(5f, fastSpeed, travel.magnitude),
                                   1f - Mathf.Exp(-4f * Time.deltaTime));
            var offset = target.Carried
                ? -arm * (rideDistance * distance / 7f) + Vector3.up * rideHeight
                : -arm * (distance * Mathf.Lerp(1f, fastDistanceScale, speedFeel))
                  + Vector3.up * (height * Mathf.Lerp(1f, fastHeightScale, speedFeel));
            offset = Quaternion.AngleAxis(OrbitPitch, Vector3.Cross(Vector3.up, arm).normalized) * offset;

            // Smooth the offset, not the world position: smoothing the position would make the
            // camera fall further behind the faster you go, which hides the speed.
            smoothOffset = (smoothOffset - offset).sqrMagnitude > 900f
                ? offset
                : Vector3.SmoothDamp(smoothOffset, offset, ref smoothVelocity, 0.1f);

            var position = focus + smoothOffset;
            if (!target.InCabin && SnowSurface.Raycast(position + Vector3.up * 30f, Vector3.down, out var hit, 60f))
                position.y = Mathf.Max(position.y, hit.point.y + 0.9f);

            position = OutOfWalls(focus, position);

            var rotation = Quaternion.LookRotation(
                focus + arm * (3f * Mathf.Clamp01(1f - Mathf.Abs(OrbitYaw) / 60f)) - position, Vector3.up);

            // Bank into turns, and rattle a little when skiing fast on the snow.
            float lean = target.IsSliding && target.Grounded && !target.Crashed
                ? SkiPhysics.LeanAngle(travel.magnitude, target.YawRate, target.ActiveSettings.maxLean) : 0f;
            roll = Mathf.Lerp(roll, -lean * rollWithLean, 1f - Mathf.Exp(-5f * Time.deltaTime));
            float shake = target.Grounded && !target.Crashed && !target.Carried ? speedFeel * speedFeel * shakeAmount * (GameSettings.CameraShake ? 1f : 0f) : 0f;
            float t = Time.time * 17f;
            float x = Mathf.PerlinNoise(t, 0.2f) - 0.5f, y = Mathf.PerlinNoise(0.7f, t) - 0.5f;

            transform.position = position + rotation * new Vector3(x * 0.07f, y * 0.06f, 0f) * shake;
            transform.rotation = rotation * Quaternion.Euler(y * 0.7f * shake, x * 0.7f * shake, roll + x * shake);

            float fov = Mathf.Lerp(GameSettings.FieldOfView, GameSettings.FieldOfView + (fastFov - baseFov),
                                   target.Carried ? 0f : Mathf.InverseLerp(5f, fastSpeed, travel.magnitude));
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, 1f - Mathf.Exp(-3f * Time.deltaTime));
        }

        /// <summary>
        /// The view from the rider's own head, in any sport or vehicle. The eye follows the
        /// head, but its small jolts are smoothed away so walking does not bob the picture;
        /// it looks where the rider faces, the mouse looking round, and it banks a little
        /// in a carve or a wing turn.
        /// </summary>
        bool OwnEyes(Vector3 travel)
        {
            if (!drawn) drawn = target.GetComponent<RiderAnimator>();
            if (!drawn || !drawn.head) return false;
            InFirstPerson = true;
            var face = Quaternion.Euler(0f, target.Heading, 0f);
            // A flip turns the head over, and the view with it: the world goes round, not just the body.
            var flip = Quaternion.Euler(target.Crashed || target.Grounded ? 0f : target.Tricks.Flip, 0f, 0f);
            bool flipping = Mathf.Abs(Mathf.DeltaAngle(0f, target.Tricks.Flip)) > 1f && !target.Grounded && !target.Crashed;
            // Downhill the eyes look a little down the slope ahead.
            float slope = 0f;
            if (target.Grounded && target.IsSliding)
            {
                var ahead = face * Vector3.forward;
                slope = -Mathf.Asin(Mathf.Clamp(Vector3.Dot(Vector3.ProjectOnPlane(ahead, target.GroundNormal).normalized, Vector3.up), -1f, 1f)) * Mathf.Rad2Deg * 0.6f;
            }
            // Down no further than a real neck goes: chest, knees, skis and pole baskets, never inside the collar.
            float pitch = Mathf.Clamp(OrbitPitch + slope + (target.IsSliding ? 13f : 6f), -70f, 64f);
            // Looking down tips the head on the neck, so the eyes travel forward and down over the chest,
            // as when you look at your own boots; looking up leaves them where they are.
            float nod = Mathf.Clamp(pitch, 0f, 64f) * 0.8f;
            var neckPivot = drawn.head.position - face * flip * new Vector3(0f, 0.12f, 0f);
            var eye = neckPivot + face * flip * Quaternion.Euler(nod, 0f, 0f) * new Vector3(0f, 0.18f, 0.13f);
            if (!eyeKnown || (eye - eyeSmooth).sqrMagnitude > 4f) { eyeSmooth = eye; eyeVelocity = Vector3.zero; eyeKnown = true; }
            // Sideways and forward it keeps up closely; up and down it is smoothed more, which
            // takes out the bob of each step but still follows a crouch or a jump.
            var flat = new Vector3(eye.x, eyeSmooth.y, eye.z);
            eyeSmooth = Vector3.SmoothDamp(eyeSmooth, flat, ref eyeVelocity, 0.02f);
            eyeSmooth.y = Mathf.Lerp(eyeSmooth.y, eye.y, 1f - Mathf.Exp(-(target.Kind == MoveKind.Walk ? 7f : 18f) * Time.deltaTime));
            if (flipping) eyeSmooth = eye;      // turning over, the eye goes round with the head at once

            float bank = 0f;
            if (target.IsSliding && target.Grounded && !target.Crashed)
                bank = -SkiPhysics.LeanAngle(travel.magnitude, target.YawRate, target.ActiveSettings.maxLean) * 0.25f;
            else if (!target.Grounded && target.WingOpen) bank = -target.FlightBank * 0.5f;
            fpvBank = Mathf.Lerp(fpvBank, bank, 1f - Mathf.Exp(-5f * Time.deltaTime));
            var look = face * flip * Quaternion.Euler(pitch, OrbitYaw, fpvBank);

            speedFeel = Mathf.Lerp(speedFeel, Mathf.InverseLerp(5f, fastSpeed, travel.magnitude), 1f - Mathf.Exp(-4f * Time.deltaTime));
            float shake = target.Grounded && target.IsSliding ? speedFeel * speedFeel * 0.5f * (GameSettings.CameraShake ? 1f : 0f) : 0f;
            float t = Time.time * 17f;
            float x = Mathf.PerlinNoise(t, 0.2f) - 0.5f, y = Mathf.PerlinNoise(0.7f, t) - 0.5f;
            transform.SetPositionAndRotation(eyeSmooth, look * Quaternion.Euler(y * shake, x * shake, 0f));
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, Mathf.Lerp(GameSettings.FieldOfView + 16f, GameSettings.FieldOfView + 34f, speedFeel), 1f - Mathf.Exp(-3f * Time.deltaTime));
            roll = 0f;
            direction = face * Vector3.forward;
            smoothOffset = -direction * distance + Vector3.up * height;
            return true;
        }
    }
}
