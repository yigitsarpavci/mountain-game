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

        Camera cam;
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
            bool free = target && target.Carried;       // on a lift there is more to look at
            OrbitPitch = Mathf.Clamp(OrbitPitch + pitch, free ? -55f : -18f, free ? 65f : 55f);
            idle = 0f;
            recentring = false;
        }

        void UpdateOrbit(float speed)
        {
            var drag = CameraInput.OrbitDrag();
            if (drag.sqrMagnitude > 0.01f) Orbit(drag.x * orbitSensitivity, -drag.y * orbitSensitivity);
            else idle += Time.deltaTime;

            distance = Mathf.Clamp(distance - CameraInput.Zoom() * 0.6f, 4f, 14f);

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

            UpdateOrbit(travel.magnitude);
            arm = Quaternion.AngleAxis(OrbitYaw, groundUp) * arm;
            if (FirstPerson && target.Carried)
            {
                var look = Quaternion.Euler(OrbitPitch, target.Heading + OrbitYaw, 0f);
                transform.SetPositionAndRotation(
                    target.transform.position + Vector3.up * (target.Seated ? 1.32f : 1.68f) + look * new Vector3(0f, 0f, 0.2f), look);
                cam.fieldOfView = 72f;
                speedFeel = roll = 0f;
                direction = Quaternion.Euler(0f, target.Heading, 0f) * Vector3.forward;
                smoothOffset = -direction * distance + Vector3.up * height;
                return;
            }

            Transform fixedEye = null, fixedFocus = null;
            if (CasinoStation.Active) (fixedEye, fixedFocus) = (CasinoStation.Active.eye, CasinoStation.Active.focus);
            else if (CashierStation.Watching) (fixedEye, fixedFocus) = (CashierStation.Watching.eye, CashierStation.Watching.focus);
            if (fixedEye)
            {
                // A set view: your own eyes at a table, or the counter from beside it.
                float k = 1f - Mathf.Exp(-5f * Time.deltaTime);
                var at = Vector3.Lerp(transform.position, fixedEye.position, k);
                transform.SetPositionAndRotation(at, Quaternion.Slerp(transform.rotation,
                    Quaternion.LookRotation(fixedFocus.position - at), k));
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, 52f, k);
                speedFeel = roll = 0f;
                smoothOffset = at - focus;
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
            float shake = target.Grounded && !target.Crashed && !target.Carried ? speedFeel * speedFeel * shakeAmount : 0f;
            float t = Time.time * 17f;
            float x = Mathf.PerlinNoise(t, 0.2f) - 0.5f, y = Mathf.PerlinNoise(0.7f, t) - 0.5f;

            transform.position = position + rotation * new Vector3(x * 0.07f, y * 0.06f, 0f) * shake;
            transform.rotation = rotation * Quaternion.Euler(y * 0.7f * shake, x * 0.7f * shake, roll + x * shake);

            float fov = Mathf.Lerp(baseFov, fastFov,
                                   target.Carried ? 0f : Mathf.InverseLerp(5f, fastSpeed, travel.magnitude));
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, 1f - Mathf.Exp(-3f * Time.deltaTime));
        }
    }
}
