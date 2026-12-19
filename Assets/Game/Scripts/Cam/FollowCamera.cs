using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Chases the rider from behind or through their own eyes. At speed it looks along the
    /// direction of travel, stays above the snow, widens FOV with speed, adds subtle head-bob
    /// and landing/edge-chatter impulses, renders an optional first-person ski goggle frame
    /// with lens tint and droplets, and raises/orbits around obstacles so it never clips
    /// inside the rider.
    /// </summary>
    [DefaultExecutionOrder(20)]     // after the rider and lifts have moved
    [RequireComponent(typeof(Camera))]
    public class FollowCamera : MonoBehaviour
    {
        public RiderMotor target;
        public float distance = 7f, height = 3f, lookHeight = 1f;
        public float baseFov = 60f, fastFov = 86f, fastSpeed = 23f;
        public float fastDistanceScale = 0.68f, fastHeightScale = 0.66f;    // closer and lower at speed
        public float shakeAmount = 1f;          // 0 turns camera shake off
        public float headBobAmount = 1f;        // 0 turns speed head-bob off
        public float chatterShakeAmount = 1f;   // scales edge-chatter vibration on hard snow / ice
        public float landingImpulseAmount = 1f; // scales landing, bump and crash impulses
        public float minRiderClearance = 1.65f; // m: chase camera raises/orbits rather than pulling closer than this
        public float crashedRiderClearance = 1.95f; // m: extra room around a tumbling/rising ragdoll
        public float rideDistance = 9.5f, rideHeight = 1.7f;     // outside view on a lift
        public float rollWithLean = 0.2f;   // how much the view banks in turns

        public float orbitSensitivity = 0.25f;      // degrees per pixel dragged
        public float recentreDelay = 2.5f;          // idle seconds before swinging back while moving

        /// <summary>Player's camera rotation around the rider, in degrees.</summary>
        public float OrbitYaw { get; private set; }
        public float OrbitPitch { get; private set; }

        /// <summary>Current edge-chatter intensity (0..1) felt by the camera.</summary>
        public float CurrentChatter { get; private set; }

        /// <summary>Seen through the rider's eyes, used while riding a lift.</summary>
        public bool FirstPerson { get; set; }

        /// <summary>Through your own eyes everywhere (F5), kept between sessions.</summary>
        public static bool Fpv
        {
            get { if (fpvRead < 0) fpvRead = PlayerPrefs.GetInt("fpv", 0); return fpvRead == 1; }
            set { fpvRead = value ? 1 : 0; PlayerPrefs.SetInt("fpv", fpvRead); PlayerPrefs.Save(); }
        }
        static FollowCamera active;
        static int fpvRead = -1;      // read once, not every frame

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ForgetFpv()
        {
            fpvRead = -1;
            active = null;
            InFirstPerson = false;
        }

        static FollowCamera Current => active ? active : FindAnyObjectByType<FollowCamera>();

        /// <summary>What the settings menu shows: the lift's own view while riding one, otherwise F5's.</summary>
        public static bool ShowsFirstPerson
        {
            get
            {
                var camera = Current;
                return camera && camera.target && camera.target.Carried ? camera.FirstPerson : Fpv;
            }
        }

        /// <summary>The settings menu's choice: on a lift it is that ride's own view, otherwise F5's.</summary>
        public static void SetFirstPerson(bool on)
        {
            var camera = Current;
            if (camera && camera.target && camera.target.Carried) { camera.FirstPerson = on; return; }
            if (Fpv == on) return;
            Fpv = on;
            if (camera) camera.LookAhead();
        }

        /// <summary>This frame the view is from the rider's own head: the head itself is hidden.</summary>
        public static bool InFirstPerson { get; private set; }

        /// <summary>Lazily created first-person goggle frame overlay (null until first used).</summary>
        public GoggleFrameOverlay GoggleOverlay => goggleOverlay;

        Camera cam;
        RiderAnimator drawn;
        RiderMotor subscribedTarget;
        EnvironmentController env;
        bool envLookedUp;
        GoggleFrameOverlay goggleOverlay;

        readonly CameraImpulseRig impulses = new();
        HeadBobState headBob;

        Vector3 eyeSmooth, eyeVelocity;
        bool eyeKnown;
        float fpvBank;
        float idle, speedFeel, roll;
        float groundLift, wallReach = 1f;      // chase view: lift over the snow and share of the arm clear of walls
        float escapeYaw, escapePitch;          // spherical obstruction escape offsets (degrees)
        bool recentring;
        Vector3 direction = Vector3.forward, smoothVelocity, smoothOffset, groundUp = Vector3.up;
        Vector3 lastTargetPos;
        bool hasLastTargetPos;
        bool wasCrashed;
        float prevBumpShock;
        Vector2 goggleParallax;

        // Cached rider renderers for emergency inside-body clipping fallback (zero per-frame allocs).
        readonly List<Renderer> riderRenderers = new(16);
        RiderMotor renderersOf;
        bool emergencyBodyHidden;

        // Fixed candidate (yawDeg, pitchDeg) escape offsets tried when a wall/tree sits right behind the rider.
        static readonly Vector2[] EscapeCandidates =
        {
            new(0f, 24f),
            new(28f, 10f),
            new(-28f, 10f),
            new(0f, 46f),
            new(55f, 14f),
            new(-55f, 14f),
            new(38f, 34f),
            new(-38f, 34f),
            new(86f, 16f),
            new(-86f, 16f),
            new(0f, 68f),
            new(0f, 82f)
        };

        void OnEnable()
        {
            active = this;
            SyncTargetEvents();
        }

        void OnDisable()
        {
            UnsubscribeTarget();
            SetEmergencyBodyHide(false);
            if (active == this)
            {
                active = null;
                InFirstPerson = false;
            }
        }

        void OnDestroy()
        {
            UnsubscribeTarget();
            SetEmergencyBodyHide(false);
        }

        void Awake()
        {
            cam = GetComponent<Camera>();
            cam.nearClipPlane = 0.12f;
        }

        void SyncTargetEvents()
        {
            if (subscribedTarget == target) return;
            UnsubscribeTarget();
            if (!target) return;
            subscribedTarget = target;
            subscribedTarget.Landed += OnTargetLanded;
            subscribedTarget.BodyHit += OnTargetBodyHit;
            wasCrashed = subscribedTarget.Crashed;
            prevBumpShock = subscribedTarget.BumpShock;
            lastTargetPos = subscribedTarget.transform.position;
            hasLastTargetPos = true;
        }

        void UnsubscribeTarget()
        {
            if (!subscribedTarget) return;
            subscribedTarget.Landed -= OnTargetLanded;
            subscribedTarget.BodyHit -= OnTargetBodyHit;
            subscribedTarget = null;
        }

        void OnTargetLanded(float impact)
        {
            if (!target || landingImpulseAmount <= 0f) return;
            float softness = Mathf.Max(target.Snow.Powder, target.Snow.Soft);
            float lateralBias = Mathf.Clamp(target.Edge + target.YawRate / 90f, -1f, 1f);
            impulses.TriggerLanding(impact * landingImpulseAmount, softness, lateralBias);
            if (goggleOverlay && InFirstPerson && impact > 2.2f)
                goggleOverlay.AddSprayBurst(Mathf.InverseLerp(2f, 11f, impact));
        }

        void OnTargetBodyHit(Vector3 point, float speed)
        {
            if (landingImpulseAmount <= 0f) return;
            impulses.TriggerBodyHit(speed * landingImpulseAmount);
        }

        /// <summary>Points the view straight ahead again.</summary>
        public void LookAhead()
        {
            OrbitYaw = OrbitPitch = 0f;
            idle = 0f;
            recentring = false;
        }

        readonly RaycastHit[] blocks = new RaycastHit[16];
        // Whether each collider met so far stops the camera; worked out once, not every frame.
        readonly Dictionary<Collider, bool> solidCache = new();
        const float ThinnestSolid = 0.3f;       // m: anything slimmer (flag, pole, rope post) the view may pass
        const float EmergencyHideIn = 0.82f;    // m: only hide rider meshes if camera is truly trapped inside the body
        const float EmergencyHideOut = 0.96f;   // m: hysteresis threshold to restore meshes immediately once clear

        /// <summary>
        /// Clear distance along a ray from <paramref name="from"/> along normalised <paramref name="dir"/>
        /// up to <paramref name="maxLength"/>. Returns <paramref name="maxLength"/> when unobstructed.
        /// </summary>
        public float WallClearDistance(Vector3 from, Vector3 dir, float maxLength, bool anySolid = false)
        {
            if (maxLength < 0.01f) return maxLength;
            int mask = anySolid ? ~SnowSurface.Mask : ~0;
            int count = Physics.SphereCastNonAlloc(from, 0.35f, dir, blocks, maxLength, mask, QueryTriggerInteraction.Ignore);
            float nearest = maxLength;
            for (int i = 0; i < count; i++)
            {
                var hit = blocks[i];
                if (hit.distance <= 0f || hit.distance >= nearest) continue;
                if (anySolid ? BlocksView(hit.collider) : ColliderTags.Has(hit.collider, ColliderTags.Tag.OwnBlocker)) nearest = hit.distance;
            }
            return nearest < maxLength ? Mathf.Max(0f, nearest - 0.05f) : maxLength;
        }

        /// <summary>
        /// Pulls the camera in front of whatever is between it and the rider. Indoors only the
        /// walls count (anySolid false); outside, trees, rocks, masts and buildings do as well.
        /// The snow itself is left to the ground clamp, and the rider, moving bodies, triggers
        /// and slim things like flags and poles never pull the view in.
        /// </summary>
        Vector3 OutOfWalls(Vector3 from, Vector3 wanted, bool anySolid = false, float minDistance = 0.6f)
        {
            var way = wanted - from;
            float length = way.magnitude;
            if (length < 0.01f) return wanted;
            var dir = way / length;
            float clear = WallClearDistance(from, dir, length, anySolid);
            return clear < length ? from + dir * Mathf.Max(minDistance, clear) : wanted;
        }

        /// <summary>
        /// Resolves outdoor obstructions between <paramref name="focus"/> and <paramref name="wanted"/>.
        /// Whenever pulling straight in along the chase arm would bring the camera closer than
        /// <paramref name="minClearance"/> (inside the rider's body), it raises or orbits around
        /// the obstacle in spherical coordinates instead of collapsing onto the rider.
        /// </summary>
        public Vector3 ResolveOutdoorObstruction(Vector3 focus, Vector3 wanted, float minClearance, float dt, bool allowSnowCheck = true)
        {
            var arm = wanted - focus;
            float armLength = arm.magnitude;
            if (armLength < 0.01f) return wanted;
            var baseDir = arm / armLength;

            float safeMin = Mathf.Min(armLength, Mathf.Max(1.05f, minClearance));
            float directClear = WallClearDistance(focus, baseDir, armLength, true);

            float targetYaw = 0f;
            float targetPitch = 0f;

            float bestClear = directClear;
            if (directClear < safeMin)
            {
                float bestScore = float.NegativeInfinity;
                float preferredClear = Mathf.Min(armLength, 3.8f);

                for (int i = 0; i < EscapeCandidates.Length; i++)
                {
                    float cyaw = EscapeCandidates[i].x;
                    float cpitch = EscapeCandidates[i].y;
                    var candDir = CameraFeel.EscapeDirection(baseDir, Vector3.up, cyaw, cpitch);
                    float candClear = WallClearDistance(focus, candDir, armLength, true);

                    // Penalise candidates that would dip below the snow surface.
                    float snowPenalty = 0f;
                    if (allowSnowCheck)
                    {
                        var probe = focus + candDir * Mathf.Max(safeMin, candClear);
                        if (SnowSurface.Raycast(probe + Vector3.up * 20f, Vector3.down, out var sh, 40f) && probe.y < sh.point.y + 0.55f)
                            snowPenalty = 2.5f;
                    }

                    bool meetsMin = candClear >= safeMin;
                    float angleCost = (Mathf.Abs(cyaw) * 0.012f) + (cpitch * 0.010f);
                    // Gentle hysteresis toward the current side so the camera does not flip left/right behind a tree.
                    float sideBonus = (Mathf.Abs(escapeYaw) > 4f && cyaw * escapeYaw > 0f) ? 0.35f : 0f;
                    float score = (meetsMin ? 100f : 0f) + Mathf.Min(candClear, preferredClear) * 2.2f - angleCost - snowPenalty + sideBonus;

                    if (score > bestScore)
                    {
                        bestScore = score;
                        targetYaw = cyaw;
                        targetPitch = cpitch;
                        bestClear = candClear;
                    }
                }
            }

            if (dt <= 0f)
            {
                escapeYaw = targetYaw;
                escapePitch = targetPitch;
            }
            else
            {
                bool escaping = Mathf.Abs(targetYaw) > Mathf.Abs(escapeYaw) || targetPitch > escapePitch;
                float angRate = escaping ? 12f : 4.5f;
                float kAng = 1f - Mathf.Exp(-angRate * dt);
                float nextYaw = Mathf.Lerp(escapeYaw, targetYaw, kAng);
                float nextPitch = Mathf.Lerp(escapePitch, targetPitch, kAng);

                // Never pass through an obstructed intermediate angle that would dip inside the rider.
                var midDir = CameraFeel.EscapeDirection(baseDir, Vector3.up, nextYaw, nextPitch);
                float midClear = WallClearDistance(focus, midDir, armLength, true);
                if (escaping)
                {
                    if (midClear >= safeMin || bestClear < safeMin)
                    {
                        escapeYaw = nextYaw;
                        escapePitch = nextPitch;
                    }
                    else
                    {
                        // Intermediate angle is still blocked inside safeMin: step directly to the clear escape angle.
                        escapeYaw = targetYaw;
                        escapePitch = targetPitch;
                    }
                }
                else if (midClear >= safeMin)
                {
                    escapeYaw = nextYaw;
                    escapePitch = nextPitch;
                }
            }

            var finalDir = (Mathf.Abs(escapeYaw) > 0.01f || Mathf.Abs(escapePitch) > 0.01f)
                ? CameraFeel.EscapeDirection(baseDir, Vector3.up, escapeYaw, escapePitch)
                : baseDir;

            float clearAlongFinal = WallClearDistance(focus, finalDir, armLength, true);
            float effectiveClear = clearAlongFinal >= safeMin
                ? clearAlongFinal
                : Mathf.Max(0.45f, clearAlongFinal);
            float wantedReach = Mathf.Clamp01(effectiveClear / armLength);

            if (dt <= 0f || wantedReach <= wallReach) wallReach = wantedReach;
            else wallReach = Mathf.Lerp(wallReach, wantedReach, 1f - Mathf.Exp(-5f * dt));

            // Never linger closer than safeMin when the chosen escape direction is actually clear!
            if (clearAlongFinal >= safeMin)
                wallReach = Mathf.Max(wallReach, safeMin / armLength);

            return focus + finalDir * (armLength * wallReach);
        }

        /// <summary>
        /// Resolves indoor wall obstructions while attempting a slight raise/orbit inside the room
        /// before ever pulling inside the rider's body.
        /// </summary>
        Vector3 ResolveIndoorObstruction(Vector3 focus, Vector3 wanted, IndoorArea room, float minClearance)
        {
            var clamped = room.KeepIn(wanted, 0.3f);
            var arm = clamped - focus;
            float len = arm.magnitude;
            if (len < 0.01f) return clamped;

            float safeMin = Mathf.Min(len, Mathf.Max(1.0f, minClearance));
            float direct = WallClearDistance(focus, arm / len, len, false);
            if (direct >= safeMin) return focus + (arm / len) * direct;

            var best = focus + (arm / len) * Mathf.Max(0.55f, direct);
            float bestDist = direct;
            var baseDir = arm / len;
            for (int i = 0; i < 6; i++)
            {
                float cyaw = EscapeCandidates[i].x;
                float cpitch = EscapeCandidates[i].y * 0.65f;
                var dir = CameraFeel.EscapeDirection(baseDir, Vector3.up, cyaw, cpitch);
                var candEnd = room.KeepIn(focus + dir * len, 0.3f);
                var candArm = candEnd - focus;
                float candLen = candArm.magnitude;
                if (candLen < 0.1f) continue;
                float c = WallClearDistance(focus, candArm / candLen, candLen, false);
                if (c > bestDist)
                {
                    bestDist = c;
                    best = focus + (candArm / candLen) * c;
                    if (c >= safeMin) break;
                }
            }
            return best;
        }

        Vector3 RiderBodyCenter()
        {
            if (!target) return Vector3.zero;
            if (target.Crashed && target.Fall != null)
                return target.Fall.Root + Vector3.up * 0.55f;
            return target.transform.position + Vector3.up * 0.95f;
        }

        /// <summary>
        /// Final geometric guarantee in third-person: keeps the camera outside the rider's body
        /// exclusion sphere whenever an unobstructed escape exists, and updates the emergency
        /// renderer-hide fallback if genuinely trapped inside a tight enclosure.
        /// </summary>
        Vector3 EnforceBodyClearance(Vector3 position, Vector3 focus, bool anySolid, bool indoors, IndoorArea room)
        {
            var center = RiderBodyCenter();
            bool fallen = target && (target.Crashed || (target.Fall != null && target.Fall.GettingUp));
            float minBodyRadius = indoors ? 0.98f : (fallen ? 1.40f : 1.15f);

            var pushed = CameraFeel.PushOutsideSphere(position, center, minBodyRadius, position - focus);
            if ((pushed - position).sqrMagnitude > 1e-6f)
            {
                if (indoors && room) pushed = room.KeepIn(pushed, 0.25f);
                var fromCenter = pushed - center;
                float dist = fromCenter.magnitude;
                if (dist > 0.01f)
                {
                    float clear = WallClearDistance(center, fromCenter / dist, dist, anySolid);
                    position = center + (fromCenter / dist) * Mathf.Min(dist, clear);
                }
            }

            float finalDist = Vector3.Distance(position, center);
            if (!emergencyBodyHidden && finalDist < EmergencyHideIn) SetEmergencyBodyHide(true);
            else if (emergencyBodyHidden && finalDist >= EmergencyHideOut) SetEmergencyBodyHide(false);

            return position;
        }

        void SetEmergencyBodyHide(bool hide)
        {
            if (emergencyBodyHidden == hide && (!hide || renderersOf == target)) return;
            if (!hide)
            {
                for (int i = 0; i < riderRenderers.Count; i++)
                    if (riderRenderers[i]) riderRenderers[i].forceRenderingOff = false;
                emergencyBodyHidden = false;
                return;
            }

            if (!target) return;
            if (renderersOf != target || riderRenderers.Count == 0)
            {
                riderRenderers.Clear();
                target.GetComponentsInChildren(true, riderRenderers);
                renderersOf = target;
            }
            for (int i = 0; i < riderRenderers.Count; i++)
                if (riderRenderers[i]) riderRenderers[i].forceRenderingOff = true;
            emergencyBodyHidden = true;
        }

        bool BlocksView(Collider collider)
        {
            // The rider's own capsule and limbs, other riders and anything else that moves.
            if (collider.attachedRigidbody) return false;
            if (target && collider.transform.IsChildOf(target.transform)) return false;
            if (solidCache.TryGetValue(collider, out bool solid)) return solid;
            // The snow is the ground clamp's job, even if the layer mask could not leave it out.
            bool snow = collider is TerrainCollider || ((1 << collider.gameObject.layer) & SnowSurface.Mask) != 0;
            bool blocker = ColliderTags.Has(collider, ColliderTags.Tag.Blocker);
            // A fence alone is see-through netting; walls that hide rooms carry a CameraBlocker.
            bool fenceOnly = ColliderTags.Has(collider, ColliderTags.Tag.Barrier) && !ColliderTags.Has(collider, ColliderTags.Tag.Obstacle);
            solid = !snow && (blocker || (Thickness(collider) >= ThinnestSolid && !fenceOnly));
            solidCache[collider] = solid;
            return solid;
        }

        /// <summary>The slimmer of a collider's two level widths, in the world, m.</summary>
        static float Thickness(Collider collider)
        {
            var scale = collider.transform.lossyScale;
            float across = Mathf.Min(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            switch (collider)
            {
                case CapsuleCollider c: return c.radius * 2f * across;
                case SphereCollider s: return s.radius * 2f * across;
                case BoxCollider b: return Mathf.Min(Mathf.Abs(b.size.x * scale.x), Mathf.Abs(b.size.z * scale.z));
                default:
                    var size = collider.bounds.size;
                    return Mathf.Min(size.x, size.z);
            }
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

        SkinBody[] ownSkins;
        RiderMotor ownSkinsOf;

        /// <summary>
        /// At a casino table the view is from the rider's own eyes, turned on the game: the
        /// head is hidden on this screen only (RiderAnimator), so no skull is in the way, and
        /// others still see it, helmet and all. Null without a skinned body to look from.
        /// </summary>
        Vector3? TableEyes(Vector3 lookAt)
        {
            if (!target) return null;
            // Looked up again when the rider or their outfit changes.
            if (ownSkins == null || ownSkins.Length == 0 || !ownSkins[0] || ownSkinsOf != target)
            {
                ownSkins = target.GetComponentsInChildren<SkinBody>(true);
                ownSkinsOf = target;
            }
            foreach (var skin in ownSkins)
            {
                if (!skin || !skin.gameObject.activeInHierarchy || !skin.HeadSphere(out var centre, out float radius)) continue;
                var ahead = Vector3.ProjectOnPlane(lookAt - centre, Vector3.up);
                ahead = ahead.sqrMagnitude > 1e-6f ? ahead.normalized : target.transform.forward;
                // The eyes: a little forward of and level with the skull's middle.
                return centre + ahead * (radius * 0.35f) + Vector3.up * (radius * 0.08f);
            }
            return null;
        }

        void LateUpdate()
        {
            InFirstPerson = false;
            CurrentChatter = 0f;
            if (!target)
            {
                SetEmergencyBodyHide(false);
                StepGoggleOverlay(false, true, 0f, Time.unscaledDeltaTime);
                return;
            }

            SyncTargetEvents();
            float dt = Time.deltaTime;
            float unscaledDt = Time.unscaledDeltaTime;

            // Teleport / respawn reset: drop any leftover impulses, bob or escape angles.
            var posNow = target.transform.position;
            if (hasLastTargetPos && (posNow - lastTargetPos).sqrMagnitude > 400f)
            {
                impulses.Clear();
                headBob.Reset();
                escapeYaw = escapePitch = 0f;
                wallReach = 1f;
                goggleParallax = Vector2.zero;
                if (goggleOverlay) goggleOverlay.ClearDroplets();
            }
            lastTargetPos = posNow;
            hasLastTargetPos = true;

            // Detect crash start and unseen flat-light bump shocks.
            if (!wasCrashed && target.Crashed && landingImpulseAmount > 0f)
                impulses.TriggerCrash(target.CrashSpeed, target.Fall != null ? target.Fall.Severity : 0.5f);
            wasCrashed = target.Crashed;

            float bumpNow = target.BumpShock;
            if (bumpNow > prevBumpShock + 0.12f && bumpNow > 0.18f && landingImpulseAmount > 0f)
                impulses.TriggerBump(bumpNow * landingImpulseAmount);
            prevBumpShock = bumpNow;

            // The lift or heli view belongs to the ride: a ride cut short (R, a station key) must not
            // leave the next one, or the next walk, starting through the rider's eyes.
            if (FirstPerson && !target.Carried) FirstPerson = false;

            var focus = target.transform.position + Vector3.up * lookHeight;
            var velocity3D = target.Body ? target.Body.linearVelocity : Vector3.zero;
            var travel = Vector3.ProjectOnPlane(velocity3D, Vector3.up);
            float speed3D = Mathf.Max(travel.magnitude, target.IsSliding || target.WingOpen || target.Wingsuit ? velocity3D.magnitude : travel.magnitude);
            var facing = Quaternion.Euler(0f, target.Heading, 0f) * Vector3.forward;
            // Follow the direction of travel on skis or a board; stay behind the nose of the ATV.
            var wanted = target.IsSliding && travel.magnitude > 4f ? travel.normalized : facing;
            if (!target.Crashed)
                direction = Vector3.Slerp(direction, wanted, 1f - Mathf.Exp(-(target.Wingsuit && !target.Grounded ? 7.5f : 4f) * dt));

            // Tilt the chase arm with the slope so the camera can see down the hill.
            // The last ground tilt is kept while airborne, so jumps don't jerk the view.
            if (target.Grounded)
                groundUp = Vector3.Slerp(groundUp, target.GroundNormal, 1f - Mathf.Exp(-3f * dt));
            var arm = Vector3.ProjectOnPlane(direction, groundUp);
            arm = arm.sqrMagnitude > 1e-6f ? arm.normalized : Vector3.forward;

            Transform fixedEye = null, fixedFocus = null;
            if (CasinoStation.Active) (fixedEye, fixedFocus) = (CasinoStation.Active.eye, CasinoStation.Active.focus);
            else if (CasinoStation.Watched) (fixedEye, fixedFocus) = (CasinoStation.Watched.eye, CasinoStation.Watched.focus);
            else if (CashierStation.Watching) (fixedEye, fixedFocus) = (CashierStation.Watching.eye, CashierStation.Watching.focus);
            if (fixedEye && fixedFocus)
            {
                SetEmergencyBodyHide(false);
                impulses.Clear();
                headBob.Reset();
                // A set view: your own eyes at a table, or the counter from beside it.
                float k = 1f - Mathf.Exp(-5f * dt);
                var at = Vector3.Lerp(transform.position, fixedEye.position, k);
                // With the game's panel over the lower half of the screen, look a little lower
                // and wider, so the table sits in the half still in view.
                bool panel = CasinoStation.Active && InteractionSystem.MenuOpen;
                float tableFov = panel ? 60f : 52f;
                bool ownEyesAtTable = false;
                if (CasinoStation.Active && TableEyes(fixedFocus.position) is Vector3 eyes)
                {
                    at = Vector3.Lerp(transform.position, eyes, (transform.position - eyes).sqrMagnitude > 4f ? 1f : k);
                    // Sat at the table the eyes are close to it: take in the whole game, the
                    // dealer and the players round it, as your own eyes would.
                    tableFov = panel ? 78f : 70f;
                    ownEyesAtTable = true;
                }
                // From your own eyes, look a little above the table's middle: the dealer, the
                // wheel and the players across it are in view as well as the cloth.
                var aim = fixedFocus.position + (ownEyesAtTable ? Vector3.up * 0.2f : Vector3.zero);
                var look = Quaternion.LookRotation(aim - at);
                if (panel) look *= Quaternion.Euler(Mathf.Atan((ownEyesAtTable ? 0.25f : 0.5f) * Mathf.Tan(tableFov * 0.5f * Mathf.Deg2Rad)) * Mathf.Rad2Deg, 0f, 0f);
                transform.SetPositionAndRotation(at, Quaternion.Slerp(transform.rotation, look, k));
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, tableFov, k);
                speedFeel = roll = groundLift = escapeYaw = escapePitch = 0f; wallReach = 1f;
                smoothOffset = at - focus;
                StepGoggleOverlay(false, true, 0f, unscaledDt);
                return;
            }

            UpdateOrbit(travel.magnitude);
            arm = Quaternion.AngleAxis(OrbitYaw, groundUp) * arm;
            if (CameraInput.FirstPersonPressed())
            {
                if (target.Carried) FirstPerson = !FirstPerson;
                else { Fpv = !Fpv; LookAhead(); }
            }

            var room = IndoorArea.At(target.transform.position, 0.2f);
            cam.nearClipPlane = 0.12f;
            if (Fpv && !target.Carried && !room && OwnEyes(travel, speed3D, dt, unscaledDt))
                return;

            eyeKnown = false;
            if (FirstPerson && target.Carried)
            {
                SetEmergencyBodyHide(false);
                InFirstPerson = true;
                var look = Quaternion.Euler(OrbitPitch, target.Heading + OrbitYaw, 0f);
                transform.SetPositionAndRotation(
                    target.transform.position + Vector3.up * (target.Seated ? 1.32f : 1.68f) + look * new Vector3(0f, 0f, 0.2f), look);
                cam.fieldOfView = 72f;
                speedFeel = roll = groundLift = escapeYaw = escapePitch = 0f; wallReach = 1f;
                direction = Quaternion.Euler(0f, target.Heading, 0f) * Vector3.forward;
                smoothOffset = -direction * distance + Vector3.up * height;
                StepGoggleOverlay(GameSettings.GoggleFrame, target.InCabin, 0f, unscaledDt);
                return;
            }

            if (room)
            {
                headBob.Reset();
                var arm_ = Quaternion.Euler(0f, target.Heading + OrbitYaw, 0f) * Vector3.forward;
                var wanted_ = focus + Quaternion.AngleAxis(OrbitPitch, Vector3.Cross(Vector3.up, arm_)) * (-arm_ * (2.9f * distance / 7f) + Vector3.up * 1.15f);
                var eased = Vector3.SmoothDamp(focus + smoothOffset, room.KeepIn(wanted_, 0.35f), ref smoothVelocity, 0.12f);
                eased = ResolveIndoorObstruction(focus, eased, room, 1.25f);
                eased = EnforceBodyClearance(eased, focus, false, true, room);
                smoothOffset = eased - focus;
                transform.SetPositionAndRotation(eased, Quaternion.LookRotation(focus + arm_ * 1.2f - eased));
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, 64f, 1f - Mathf.Exp(-3f * dt));
                speedFeel = roll = groundLift = escapeYaw = escapePitch = 0f; wallReach = 1f;
                direction = Quaternion.Euler(0f, target.Heading, 0f) * Vector3.forward;
                StepGoggleOverlay(false, true, 0f, unscaledDt);
                return;
            }

            speedFeel = Mathf.Lerp(speedFeel,
                                   target.Carried ? 0f : Mathf.InverseLerp(5f, fastSpeed, speed3D),
                                   1f - Mathf.Exp(-4f * dt));
            // Flying the suit the camera hangs close behind and follows the dive and the zoom, so you see where you are going.
            suitArm = Mathf.MoveTowards(suitArm, target.Wingsuit && !target.Grounded && !target.Crashed ? 1f : 0f, dt / 0.5f);
            if (suitArm > 0f && velocity3D.sqrMagnitude > 4f)
            {
                float path = Mathf.Asin(Mathf.Clamp(velocity3D.normalized.y, -1f, 1f)) * Mathf.Rad2Deg * 0.7f;
                chasePath = Mathf.Lerp(chasePath, path, 1f - Mathf.Exp(-5f * dt));
                var along = Quaternion.AngleAxis(-chasePath, Vector3.Cross(Vector3.up, direction).normalized) * Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
                arm = Vector3.Slerp(arm, along, suitArm);
            }
            else chasePath = 0f;
            var offset = target.Carried
                ? -arm * (rideDistance * distance / 7f) + Vector3.up * rideHeight
                : -arm * (distance * Mathf.Lerp(1f, fastDistanceScale, speedFeel))
                  + Vector3.up * (height * Mathf.Lerp(1f, fastHeightScale, speedFeel));
            if (suitArm > 0f) offset = Vector3.Lerp(offset, -arm * (distance * 0.6f) + Vector3.up * 1.05f, suitArm);
            offset = Quaternion.AngleAxis(OrbitPitch, Vector3.Cross(Vector3.up, arm).normalized) * offset;

            // Smooth the offset, not the world position: smoothing the position would make the
            // camera fall further behind the faster you go, which hides the speed.
            // Paused (the start menu) or not yet placed: there is no time to ease in, so go straight
            // there, or the view would stay inside the rider's back.
            smoothOffset = (smoothOffset - offset).sqrMagnitude > 900f || smoothOffset == Vector3.zero || dt <= 0f
                ? offset
                : Vector3.SmoothDamp(smoothOffset, offset, ref smoothVelocity, 0.1f);

            var position = focus + smoothOffset;
            // Kept above the snow: lifted at once when the ground rises under it, but let down
            // again gently, so a bump passing beneath does not jolt the view.
            float need = 0f;
            if (!target.InCabin && SnowSurface.Raycast(position + Vector3.up * 30f, Vector3.down, out var hit, 60f))
                need = Mathf.Max(0f, hit.point.y + 0.9f - position.y);
            groundLift = need >= groundLift ? need : Mathf.Lerp(groundLift, need, 1f - Mathf.Exp(-4f * dt));
            position.y += groundLift;
            float lower = target.Carried && LiftLine.Riding ? LiftLine.Riding.ClearOfRopes(position, 1.7f) : 0f;
            ropeLower = Mathf.Lerp(ropeLower, lower, 1f - Mathf.Exp(-5f * dt));
            position.y -= ropeLower;

            // Obstacles raise/orbit the camera instead of pulling it inside the rider's body.
            bool fallenOrRising = target.Crashed || (target.Fall != null && target.Fall.GettingUp);
            float clearance = fallenOrRising ? crashedRiderClearance : minRiderClearance;
            position = ResolveOutdoorObstruction(focus, position, clearance, dt);

            // Re-verify snow clearance at the final (possibly orbited) position.
            if (!target.InCabin && SnowSurface.Raycast(position + Vector3.up * 30f, Vector3.down, out var finalHit, 60f))
                position.y = Mathf.Max(position.y, finalHit.point.y + 0.7f);

            position = EnforceBodyClearance(position, focus, true, false, null);

            var lookTarget = focus + arm * (3f * Mathf.Clamp01(1f - Mathf.Abs(OrbitYaw) / 60f));
            var lookDir = lookTarget - position;
            var rotation = lookDir.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(lookDir, Vector3.up) : transform.rotation;

            // Bank into turns, add subtle speed head-bob, edge chatter, landing/crash impulses and speed rumble.
            float lean = target.IsSliding && target.Grounded && !target.Crashed
                ? SkiPhysics.LeanAngle(travel.magnitude, target.YawRate, target.ActiveSettings.maxLean) : 0f;
            // Flying the wing or the suit, the view banks with the flight, though less than the body.
            if (!target.Grounded && !target.Crashed && (target.WingOpen || target.Wingsuit)) lean = target.FlightBank * 0.6f;
            bool suit = target.Wingsuit && !target.Grounded && !target.Crashed;
            roll = Mathf.Lerp(roll, -lean * (suit ? Mathf.Max(rollWithLean, GameSettings.ReduceMotion ? 0.2f : 0.55f) : rollWithLean), 1f - Mathf.Exp(-(suit ? 9f : 5f) * dt));

            EvaluateFeel(dt, speed3D, false, out var feelOffset, out var feelEuler);
            transform.position = position + rotation * feelOffset;
            transform.rotation = rotation * Quaternion.Euler(feelEuler.x, feelEuler.y, roll + feelEuler.z);

            float targetFov = CameraFeel.ComputeTargetFov(
                GameSettings.FieldOfView, baseFov, fastFov, fastSpeed,
                speed3D, target.Tuck, target.Carried, target.Rocketing,
                false, GameSettings.ReduceMotion, impulses.LandingFovDip);
            float fovRate = targetFov > cam.fieldOfView ? 4.2f : 2.8f;
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, 1f - Mathf.Exp(-fovRate * dt));
            StepGoggleOverlay(false, false, roll, unscaledDt);
        }

        void EvaluateFeel(float dt, float speed3D, bool firstPerson, out Vector3 totalOffset, out Vector3 totalEuler)
        {
            float motionComfort = GameSettings.ReduceMotion ? 0.30f : 1f;
            float shakeScale = GameSettings.CameraShake ? motionComfort * Mathf.Max(0f, shakeAmount) : 0f;
            float bobScale = GameSettings.CameraShake ? (GameSettings.ReduceMotion ? 0.22f : 1f) * Mathf.Max(0f, headBobAmount) : 0f;

            // 1. Subtle speed head-bob over snow undulations / moguls / powder.
            headBob.Step(
                speed3D, dt,
                target.IsSliding, target.Grounded, target.Crashed, target.Carried, target.Grinding,
                target.Tuck, target.Snow.Powder, target.Snow.Mogul, target.Snow.WindCrust, target.BumpShock,
                firstPerson, bobScale,
                out var bobPos, out float bobPitch, out float bobRoll);

            // 2. Landing, bump and crash impulses (Cinemachine-Impulse equivalent, zero alloc).
            impulses.Evaluate(dt, firstPerson, out var impPos, out var impEuler);
            impPos *= shakeScale;
            impEuler *= shakeScale;

            // 3. High-frequency ski-edge chatter on hard snow / ice / over-edging / rails.
            float chatter = CameraFeel.ComputeEdgeChatter(
                speed3D, Mathf.Abs(target.Edge), target.EdgeSkid, target.SlipSpeed,
                target.Snow.Ice, target.SnowHardness, target.Snow.Soft, target.Snow.WindCrust, target.Snow.Mogul,
                target.IsSliding, target.Grounded, target.Grinding, target.Crashed);
            CurrentChatter = chatter;
            CameraFeel.EvaluateChatterShake(
                Time.time, chatter * Mathf.Max(0f, chatterShakeAmount) * shakeScale,
                speed3D, target.Edge, firstPerson,
                out var chatterPos, out var chatterEuler);

            // 4. General high-speed snow micro-rumble (softened to complement chatter cleanly).
            float rumble = target.Grounded && !target.Crashed && !target.Carried && (firstPerson ? target.IsSliding : true)
                ? speedFeel * speedFeel * (firstPerson ? 0.35f : 0.65f) * shakeScale
                : 0f;
            Vector3 rumblePos = Vector3.zero;
            Vector3 rumbleEuler = Vector3.zero;
            if (rumble > 0.001f)
            {
                float t = Time.time * 17f;
                float x = Mathf.PerlinNoise(t, 0.2f) - 0.5f;
                float y = Mathf.PerlinNoise(0.7f, t) - 0.5f;
                rumblePos = firstPerson ? Vector3.zero : new Vector3(x * 0.055f, y * 0.048f, 0f) * rumble;
                rumbleEuler = new Vector3(y * 0.55f, x * 0.55f, firstPerson ? 0f : x * 0.75f) * rumble;
            }

            totalOffset = bobPos + impPos + chatterPos + rumblePos;
            totalEuler = new Vector3(bobPitch, 0f, bobRoll) + impEuler + chatterEuler + rumbleEuler;

            // Feed subtle vertical/lateral head inertia to the goggle frame parallax in FPV.
            if (firstPerson && !GameSettings.ReduceMotion)
            {
                var targetPx = new Vector2(-(totalOffset.x * 160f) - fpvBank * 0.35f, -(totalOffset.y * 190f) - totalEuler.x * 1.4f);
                goggleParallax = Vector2.Lerp(goggleParallax, targetPx, 1f - Mathf.Exp(-14f * Mathf.Max(0.001f, dt)));
            }
            else
            {
                goggleParallax = Vector2.zero;
            }
        }

        void StepGoggleOverlay(bool wantFrame, bool indoors, float bankDeg, float dt)
        {
            bool menuOpen = GameMenu.IsOpen || MapView.IsOpen || InteractionSystem.MenuOpen || PrototypeHud.HelpOpen;
            bool shouldShow = wantFrame && !indoors && !menuOpen;
            if (!goggleOverlay)
            {
                if (!shouldShow) return;
                goggleOverlay = GoggleFrameOverlay.Create(transform);
            }

            if (!envLookedUp)
            {
                env = FindAnyObjectByType<EnvironmentController>();
                envLookedUp = true;
            }

            float night = env ? env.Current.Night : 0f;
            float snowRate = env ? env.Current.SnowPerSecond : 0f;
            float airTempC = env ? env.LocalAirTempC : (target ? target.AirTempC : -6f);
            float slush = target ? target.Snow.Slush : 0f;
            float speed = target && target.Body ? target.Body.linearVelocity.magnitude : 0f;
            float spray = 0f;
            if (target && target.IsSliding && target.Grounded && !target.Crashed && speed > 4f)
            {
                float turnSpray = Mathf.InverseLerp(2f, 7f, target.SlipSpeed) * 0.65f + target.BrakeAmount * 0.85f;
                float powderSpray = target.Snow.Powder * Mathf.InverseLerp(6f, 20f, speed) * 0.9f;
                spray = Mathf.Clamp01(Mathf.Max(turnSpray, powderSpray));
            }

            goggleOverlay.Apply(
                wantFrame, GameSettings.Lens, night,
                snowRate, spray, slush, airTempC, speed, bankDeg,
                goggleParallax, indoors, menuOpen, dt);
        }

        /// <summary>
        /// The view from the rider's own head, in any sport or vehicle. The eye follows the
        /// head, smoothing away walking jolts while adding subtle skiing head-bob, edge chatter,
        /// landing impulses, speed FOV widening and the optional ski goggle frame.
        /// </summary>
        float fallView;
        Quaternion fallTurn;
        bool fallTurnKnown;

        /// <summary>The view while falling in first person: most of the head's own turn, or a little of it with reduced motion.</summary>
        public static Quaternion FallLook(Quaternion upright, Quaternion head, float amount, bool reduceMotion) =>
            Quaternion.Slerp(upright, head, Mathf.Clamp01(amount) * (reduceMotion ? 0.2f : 0.8f));

        float gazeSlope, gazeRate, ropeLower, suitPath, suitView, suitArm, chasePath;

        /// <summary>How far down (degrees) the eyes turn for the snow ahead: its drop at half the reach and at all of it, m.</summary>
        public static float GazeDown(float dropNear, float dropFar, float reach)
        {
            float near = Mathf.Atan2(dropNear, reach * 0.5f) * Mathf.Rad2Deg, far = Mathf.Atan2(dropFar, reach) * Mathf.Rad2Deg;
            return Mathf.Clamp((near + far) * 0.5f * 0.68f, -18f, 36f);
        }

        /// <summary>The lowest the eye may be at a spot (world height): a hand's breadth over the highest snow within arm's reach.</summary>
        static float ClearOfSnow(Vector3 at)
        {
            const float Around = 0.4f, Over = 0.3f;
            float top = SnowSurface.HeightAt(at.x, at.z);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                top = Mathf.Max(top, SnowSurface.HeightAt(at.x + Mathf.Cos(a) * Around, at.z + Mathf.Sin(a) * Around));
            }
            return top + Over;
        }

        /// <summary>In a fall the line of sight stays at least this far (degrees) off your own chest.</summary>
        const float OffChest = 66f;

        bool OwnEyes(Vector3 travel, float speed3D, float dt, float unscaledDt)
        {
            if (!drawn) drawn = target.GetComponent<RiderAnimator>();
            if (!drawn || !drawn.head) return false;
            SetEmergencyBodyHide(false);
            InFirstPerson = true;
            var face = Quaternion.Euler(0f, target.Heading, 0f);
            bool suit = target.Wingsuit && !target.Grounded && !target.Crashed;
            // A flip turns the head over, and the view with it: the world goes round, not just the body.
            var flip = Quaternion.Euler(target.Crashed || target.Grounded ? 0f : target.Tricks.Flip, 0f, 0f);
            bool flipping = Mathf.Abs(Mathf.DeltaAngle(0f, target.Tricks.Flip)) > 1f && !target.Grounded && !target.Crashed;
            // Downhill the eyes look a little down the slope ahead.
            // Read off the snow in front, not from under the skis, and in the air as well: over a lip or a
            // bump the old way let go of the slope and the view swung up to the sky.
            float wantedGaze = 0f;
            if (target.IsSliding && !target.WingOpen && !suit)
            {
                var ahead = face * Vector3.forward;
                var feet = target.transform.position;
                float reach = Mathf.Lerp(8f, 20f, Mathf.InverseLerp(3f, 25f, speed3D));
                var near = feet + ahead * reach * 0.5f; var far = feet + ahead * reach;
                wantedGaze = GazeDown(feet.y - SnowSurface.HeightAt(near.x, near.z), feet.y - SnowSurface.HeightAt(far.x, far.z), reach);
            }
            gazeSlope = eyeKnown ? Mathf.SmoothDamp(gazeSlope, wantedGaze, ref gazeRate, 0.16f, Mathf.Infinity, Mathf.Max(dt, 1e-4f)) : wantedGaze;
            float slope = gazeSlope;
            // Down no further than a real neck goes: chest, knees, skis and pole baskets, never inside the collar.
            float pitch = Mathf.Clamp(OrbitPitch + slope + (target.IsSliding ? 10f : 6f), -70f, 64f);
            // Looking down tips the head on the neck, so the eyes travel forward and down over the chest,
            // as when you look at your own boots; looking up leaves them where they are.
            float nod = Mathf.Clamp(pitch, 0f, 64f) * 0.8f;
            var neckPivot = drawn.head.position - face * flip * new Vector3(0f, 0.12f, 0f);
            var eye = neckPivot + face * flip * Quaternion.Euler(nod, 0f, 0f) * new Vector3(0f, 0.18f, 0.13f);
            // Laid out in the wingsuit the head leads the body: the eyes sit in front of it, not above a standing neck.
            if (suit) eye = drawn.head.position + (target.Body ? target.Body.linearVelocity.normalized : face * Vector3.forward) * 0.17f + Vector3.up * 0.04f;
            // Smoothed as a place on the body, not in the world: there, at speed, the eye trailed behind and above
            // the body by an amount that changed with every frame's length, which showed as shaking.
            var root = target.transform.position;
            eye -= root;
            if (!eyeKnown || (eye - eyeSmooth).sqrMagnitude > 4f) { eyeSmooth = eye; eyeVelocity = Vector3.zero; eyeKnown = true; }
            // Sideways and forward it keeps up closely; up and down it is smoothed more, which
            // takes out the bob of each step but still follows a crouch or a jump.
            var flat = new Vector3(eye.x, eyeSmooth.y, eye.z);
            eyeSmooth = Vector3.SmoothDamp(eyeSmooth, flat, ref eyeVelocity, 0.06f, Mathf.Infinity, Mathf.Max(dt, 1e-4f));
            eyeSmooth.y = Mathf.Lerp(eyeSmooth.y, eye.y, 1f - Mathf.Exp(-(target.Kind == MoveKind.Walk ? 7f : 12f) * dt));
            if (flipping) eyeSmooth = eye;      // turning over, the eye goes round with the head at once
            var seeFrom = root + eyeSmooth;

            float bank = 0f;
            if (target.IsSliding && target.Grounded && !target.Crashed)
                bank = -SkiPhysics.LeanAngle(travel.magnitude, target.YawRate, target.ActiveSettings.maxLean) * 0.25f;
            else if (!target.Grounded && target.WingOpen) bank = -target.FlightBank * 0.5f;
            if (suit) bank = -target.FlightBank * (GameSettings.ReduceMotion ? 0.3f : 0.82f);
            fpvBank = Mathf.Lerp(fpvBank, bank, 1f - Mathf.Exp(-(suit ? 14f : 5f) * dt));
            var look = face * flip * Quaternion.Euler(pitch, OrbitYaw, fpvBank);
            // Flying, you look along the flight, horizon tipping with the body, and turn your head from there.
            float path = suit && speed3D > 2f ? Mathf.Asin(Mathf.Clamp(target.Body.linearVelocity.y / speed3D, -1f, 1f)) * Mathf.Rad2Deg : 0f;
            suitPath = eyeKnown ? Mathf.Lerp(suitPath, path, 1f - Mathf.Exp(-8f * dt)) : path;
            suitView = Mathf.MoveTowards(suitView, suit ? 1f : 0f, dt / 0.35f);
            if (suitView > 0f) look = Quaternion.Slerp(look, face * Quaternion.Euler(4f - suitPath * 0.85f, target.FlightBank * 0.28f, fpvBank) * Quaternion.Euler(OrbitPitch, OrbitYaw, 0f), Mathf.SmoothStep(0f, 1f, suitView));

            // Falling, you stay behind your own eyes: they go where the head goes, and most of its tumbling shows.
            bool down = target.Crashed || (target.Fall != null && target.Fall.GettingUp);
            fallView = Mathf.MoveTowards(fallView, down ? 1f : 0f, dt / (down ? 0.12f : 0.45f));
            if (fallView > 0f)
            {
                var headTurn = drawn.head.rotation;
                fallTurn = fallTurnKnown ? Quaternion.Slerp(fallTurn, headTurn, 1f - Mathf.Exp(-9f * dt)) : headTurn;
                fallTurnKnown = true;
                var fallEye = drawn.head.position + fallTurn * new Vector3(0f, 0.12f, 0.2f);
                seeFrom = Vector3.Lerp(seeFrom, fallEye, fallView);
                look = FallLook(look, fallTurn, fallView, GameSettings.ReduceMotion);
                // Curled up in a tumble the chin meets the chest, and the eyes would look into the jacket: turn
                // them off it, and let nothing closer than a forearm be drawn over the view.
                var sight = look * Vector3.forward;
                var toChest = drawn.head.position - fallTurn * new Vector3(0f, 0.32f, 0f) - seeFrom;
                float off = Vector3.Angle(sight, toChest);
                if (off < OffChest && off > 0.5f)
                    look = Quaternion.AngleAxis(-(OffChest - off) * fallView, Vector3.Cross(sight, toChest).normalized) * look;
            }
            else fallTurnKnown = false;

            cam.nearClipPlane = Mathf.Lerp(0.12f, 0.34f, fallView);
            speedFeel = Mathf.Lerp(speedFeel, Mathf.InverseLerp(5f, fastSpeed, speed3D), 1f - Mathf.Exp(-4f * dt));
            EvaluateFeel(dt, speed3D, true, out var feelOffset, out var feelEuler);

            // Last of all, so nothing after it can push the view under: clear of the snow all round, the uphill side too.
            seeFrom += look * feelOffset;
            if (fallView > 0f || target.IsSliding) seeFrom.y = Mathf.Max(seeFrom.y, ClearOfSnow(seeFrom));
            transform.SetPositionAndRotation(seeFrom, look * Quaternion.Euler(feelEuler));

            float targetFov = CameraFeel.ComputeTargetFov(
                GameSettings.FieldOfView, baseFov, fastFov, fastSpeed,
                speed3D, target.Tuck, false, target.Rocketing,
                true, GameSettings.ReduceMotion, impulses.LandingFovDip);
            float fovRate = targetFov > cam.fieldOfView ? 4.2f : 2.8f;
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, 1f - Mathf.Exp(-fovRate * dt));

            roll = groundLift = escapeYaw = escapePitch = 0f; wallReach = 1f;
            direction = face * Vector3.forward;
            smoothOffset = -direction * distance + Vector3.up * height;
            StepGoggleOverlay(GameSettings.GoggleFrame, false, fpvBank, unscaledDt);
            return true;
        }
    }
}
