using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain
{
    /// <summary>
    /// Pure slope-rolling kinematics and spawn rules for loose-snow sluff clumps tumbling
    /// downhill beside the rider in deep powder. Extends <see cref="SnowRealismController"/>'s
    /// sluff waves without duplicating sluff-wave simulation. Zero allocations, unit-testable.
    /// </summary>
    public static class PowderSluffPhysics
    {
        public struct RollingClump
        {
            public bool Active;
            public Vector3 Position;
            public Vector3 Velocity;
            public Vector3 SpinAxis;
            public float SpinAngle;
            public float Radius;        // 0.05..0.14 m (10..28 cm snowballs/clumps)
            public float Age;
            public float Lifetime;      // 2.2..4.8 s
            public float PuffTimer;
        }

        /// <summary>
        /// Spawn rate (clumps/s) for loose snow clumps dislodged beside the rider during
        /// deep-powder turns, traverses, or braking. Zero on groomed runs or flat snow.
        /// </summary>
        public static float TurnClumpRate(float speed, float slopeDeg, float edge,
                                          float brakeAmount, float sinkDepth, float deepPowder)
        {
            if (deepPowder < 0.20f || sinkDepth < 0.06f || slopeDeg < 12f || speed < 2.2f) return 0f;

            float p = Mathf.InverseLerp(0.20f, 0.72f, Mathf.Clamp01(deepPowder));
            float sunk = Mathf.InverseLerp(0.06f, 0.34f, sinkDepth);
            float steep = Mathf.InverseLerp(12f, 34f, slopeDeg);
            float carve = Mathf.Clamp01(Mathf.Abs(edge) * 0.85f + Mathf.Clamp01(brakeAmount) * 0.90f);
            float pace = Mathf.InverseLerp(2.2f, 16f, speed);

            // Even moderate powder turns dislodge rolling rollerballs; hard steep turns shed plenty.
            return p * sunk * (0.28f + 0.72f * steep) * (0.22f + 0.95f * carve) * pace * 7.5f;
        }

        /// <summary>
        /// Computes a spawn position and initial rolling velocity on the outside/downhill flank
        /// beside the rider so clumps tumble down the fall line visibly alongside them.
        /// </summary>
        public static void ComputeBesideSpawn(Vector3 riderPos, Vector3 forward, Vector3 right,
                                              Vector3 groundNormal, float turnSign,
                                              float sideMagnitude, float aheadOffset, Vector3 riderVel,
                                              out Vector3 spawnPos, out Vector3 initialVel)
        {
            var fall = Vector3.ProjectOnPlane(Vector3.down, groundNormal);
            var fallDir = fall.sqrMagnitude > 1e-4f ? fall.normalized : Vector3.ProjectOnPlane(forward, groundNormal).normalized;
            if (fallDir.sqrMagnitude < 1e-4f) fallDir = Vector3.forward;

            // Outside of turn first; if riding straight, favour the downhill cross-slope flank.
            float sideSign;
            if (Mathf.Abs(turnSign) > 0.1f)
            {
                sideSign = -Mathf.Sign(turnSign);
            }
            else
            {
                float crossFall = Vector3.Dot(fallDir, right);
                sideSign = Mathf.Abs(crossFall) > 0.12f ? Mathf.Sign(crossFall) : (sideMagnitude >= 0f ? 1f : -1f);
            }

            float lateral = Mathf.Lerp(0.80f, 2.35f, Mathf.Clamp01(Mathf.Abs(sideMagnitude)));
            spawnPos = riderPos
                       + right * (sideSign * lateral)
                       + forward * aheadOffset
                       + groundNormal * 0.12f;

            var riderPlanar = Vector3.ProjectOnPlane(riderVel, groundNormal);
            initialVel = fallDir * Mathf.Lerp(2.6f, 5.4f, Mathf.Clamp01(fall.magnitude * 1.8f))
                         + right * (sideSign * Mathf.Lerp(0.55f, 1.65f, Mathf.Clamp01(Mathf.Abs(sideMagnitude))))
                         + riderPlanar * 0.36f
                         + groundNormal * Mathf.Lerp(0.45f, 1.35f, Mathf.Clamp01(Mathf.Abs(sideMagnitude)));
        }

        /// <summary>
        /// Steps one rolling sluff clump down the slope for <paramref name="dt"/> seconds.
        /// Accelerates along the fall line on steeper faces, bounces gently over bumps,
        /// rolls its spin angle proportional to ground speed, and crumbles away at end of life.
        /// Returns false once expired.
        /// </summary>
        public static bool StepClump(ref RollingClump c, float groundY, Vector3 groundNormal, float dt,
                                     out bool bounced, out float scaleFactor)
        {
            bounced = false;
            scaleFactor = 0f;
            if (!c.Active || dt <= 0f) return false;

            c.Age += dt;
            if (c.Age >= c.Lifetime)
            {
                c.Active = false;
                return false;
            }

            if (groundNormal.sqrMagnitude < 1e-4f) groundNormal = Vector3.up;
            else groundNormal.Normalize();

            float surfaceY = groundY + c.Radius * 0.72f;
            bool airborne = c.Position.y > surfaceY + 0.06f;

            if (airborne)
            {
                c.Velocity += Physics.gravity * dt;
                c.Position += c.Velocity * dt;
                c.SpinAngle += 320f * dt;
            }
            else
            {
                var fall = Vector3.ProjectOnPlane(Vector3.down, groundNormal);
                float sinSlope = fall.magnitude;
                float slopeDeg = Mathf.Acos(Mathf.Clamp01(groundNormal.y)) * Mathf.Rad2Deg;

                var planar = Vector3.ProjectOnPlane(c.Velocity, groundNormal);
                if (sinSlope > 1e-4f)
                {
                    var fallDir = fall / sinSlope;
                    // Slopes steeper than ~10 deg keep loose clumps rolling downhill.
                    float accel = Mathf.Max(0f, sinSlope - 0.16f) * 9.81f * 0.82f;
                    float drag = slopeDeg < 14f ? 2.9f : 0.42f;
                    planar = Vector3.Lerp(planar, fallDir * planar.magnitude, 1f - Mathf.Exp(-2.6f * dt));
                    planar += fallDir * (accel * dt);
                    float spd = Mathf.MoveTowards(planar.magnitude, 0f, drag * dt);
                    spd = Mathf.Min(spd, 12.5f);
                    planar = planar.sqrMagnitude > 1e-5f ? planar.normalized * spd : Vector3.zero;
                }
                else
                {
                    planar = Vector3.MoveTowards(planar, Vector3.zero, 3.8f * dt);
                }

                c.Velocity = planar;
                c.Position += c.Velocity * dt;

                // Roll spin axis perpendicular to travel and slope normal.
                float groundSpeed = planar.magnitude;
                if (groundSpeed > 0.05f)
                {
                    var axis = Vector3.Cross(groundNormal, planar / groundSpeed);
                    if (axis.sqrMagnitude > 1e-4f) c.SpinAxis = axis.normalized;
                    c.SpinAngle += (groundSpeed / Mathf.Max(c.Radius, 0.04f)) * Mathf.Rad2Deg * dt;
                }

                // Stop clumps that settle on gentle runouts.
                if (c.Age > 0.65f && groundSpeed < 0.45f)
                {
                    c.Active = false;
                    return false;
                }
            }

            // Ground contact + soft powder bounce when landing from a hop.
            if (c.Position.y <= surfaceY)
            {
                float intoGround = -Vector3.Dot(c.Velocity, groundNormal);
                c.Position.y = surfaceY;
                var along = Vector3.ProjectOnPlane(c.Velocity, groundNormal);
                if (intoGround > 0.85f)
                {
                    bounced = true;
                    // Soft snow absorbs most vertical speed, leaving a small lively tumble hop.
                    c.Velocity = along * 0.84f + groundNormal * Mathf.Clamp(intoGround * 0.34f, 0.35f, 1.85f);
                }
                else
                {
                    c.Velocity = along;
                }
            }

            float lifeFrac = c.Age / Mathf.Max(c.Lifetime, 0.01f);
            float grow = Mathf.Clamp01(c.Age / 0.06f);
            float crumble = lifeFrac < 0.72f ? 1f : Mathf.Clamp01(1f - (lifeFrac - 0.72f) / 0.28f);
            scaleFactor = grow * crumble;
            return true;
        }
    }

    /// <summary>
    /// Pooled lit 3D snow clumps that roll and tumble downhill beside the rider in deep powder
    /// and along <see cref="SnowRealismController"/>'s active sluff fronts.
    /// Zero per-frame heap allocations; GPU-instanced, shadow-casting off for M2 Air perf.
    /// </summary>
    public sealed class PowderSluffClumps
    {
        public static PowderSluffClumps Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatic() => Instance = null;

        readonly Transform root;
        readonly Material clumpMat;
        readonly PowderSluffPhysics.RollingClump[] pool;
        readonly Transform[] visuals;
        readonly int capacity;

        int nextSlot;
        float turnPending;
        float sluffPending;

        public int ActiveCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < capacity; i++)
                    if (pool[i].Active) n++;
                return n;
            }
        }

        public PowderSluffClumps(Transform parent, bool lightPlatform)
        {
            capacity = lightPlatform ? 12 : 24;
            pool = new PowderSluffPhysics.RollingClump[capacity];
            visuals = new Transform[capacity];

            var go = new GameObject("Powder Sluff Clumps");
            go.transform.SetParent(parent, false);
            root = go.transform;

            var capShader = Shader.Find("Mountain/SnowCap") ?? Shader.Find("Universal Render Pipeline/Lit");
            clumpMat = new Material(capShader) { name = "PowderSluffClumpMat" };
            if (clumpMat.HasProperty("_BaseColor")) clumpMat.SetColor("_BaseColor", new Color(0.93f, 0.96f, 1f, 1f));
            clumpMat.enableInstancing = true;

            var variants = SnowClumpMesh.Variants;
            for (int i = 0; i < capacity; i++)
            {
                var item = new GameObject($"SluffClump_{i}");
                item.transform.SetParent(root, false);
                item.AddComponent<MeshFilter>().sharedMesh = variants[i % variants.Length];
                var mr = item.AddComponent<MeshRenderer>();
                mr.sharedMaterial = clumpMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;
                item.SetActive(false);
                visuals[i] = item.transform;
            }

            Instance = this;
        }

        public void Clear()
        {
            turnPending = 0f;
            sluffPending = 0f;
            for (int i = 0; i < capacity; i++)
            {
                pool[i].Active = false;
                if (visuals[i]) visuals[i].gameObject.SetActive(false);
            }
        }

        public void Destroy()
        {
            if (Instance == this) Instance = null;
            if (clumpMat) UnityEngine.Object.Destroy(clumpMat);
            if (root) UnityEngine.Object.Destroy(root.gameObject);
        }

        /// <summary>
        /// Spawns rolling snow clumps beside the rider during deep-powder turns, traverses, or braking.
        /// </summary>
        public void EmitTurnClumps(RiderMotor motor, float deepPowder, float turnSign, float dt)
        {
            if (!motor || !motor.Grounded || motor.Crashed || motor.Carried || motor.Grinding
                || !motor.IsSliding || dt <= 0f) return;

            var up = motor.GroundNormal;
            float slopeDeg = Mathf.Acos(Mathf.Clamp01(up.y)) * Mathf.Rad2Deg;
            float speed = motor.Body ? motor.Body.linearVelocity.magnitude : 0f;
            float rate = PowderSluffPhysics.TurnClumpRate(speed, slopeDeg, motor.Edge, motor.BrakeAmount, motor.SinkDepth, deepPowder);
            int count = SnowSprayPhysics.ConsumePending(ref turnPending, rate, dt, 3);
            if (count <= 0) return;

            var pos = motor.transform.position;
            var fwd = motor.visual ? motor.visual.forward : motor.transform.forward;
            var right = motor.visual ? motor.visual.right : motor.transform.right;
            var vel = motor.Body.linearVelocity;

            for (int i = 0; i < count; i++)
            {
                float sideMag = UnityEngine.Random.Range(0.15f, 1f) * (UnityEngine.Random.value < 0.85f ? 1f : -1f);
                float ahead = UnityEngine.Random.Range(-0.25f, 1.35f);
                PowderSluffPhysics.ComputeBesideSpawn(pos, fwd, right, up, turnSign, sideMag, ahead, vel,
                                                      out var spawnPos, out var initVel);
                if (SnowSurface.Raycast(spawnPos + up * 1.2f, -up, out var hit, 3.2f))
                    spawnPos = hit.point + hit.normal * 0.12f;
                SpawnOne(spawnPos, initVel, UnityEngine.Random.Range(0.055f, 0.135f), UnityEngine.Random.Range(2.4f, 4.6f));
            }
        }

        /// <summary>
        /// Spawns a ring of downhill-rolling clumps when landing hard into deep powder.
        /// </summary>
        public void EmitLandingClumps(Vector3 impactPoint, Vector3 groundNormal, Vector3 riderVel,
                                      float impact, float deepPowder)
        {
            if (deepPowder < 0.22f || impact < 2.5f) return;
            int count = Mathf.Clamp(Mathf.RoundToInt(2f + impact * 0.65f * deepPowder), 2, 7);
            var fall = Vector3.ProjectOnPlane(Vector3.down, groundNormal);
            var fallDir = fall.sqrMagnitude > 1e-4f ? fall.normalized : Vector3.forward;
            var side = Vector3.Cross(groundNormal, fallDir).normalized;

            for (int i = 0; i < count; i++)
            {
                float lat = UnityEngine.Random.Range(-1.8f, 1.8f);
                float fwd = UnityEngine.Random.Range(-0.3f, 1.1f);
                var p = impactPoint + side * lat + fallDir * fwd + groundNormal * 0.14f;
                var v = fallDir * UnityEngine.Random.Range(2.8f, 5.8f)
                        + side * (lat * UnityEngine.Random.Range(0.6f, 1.3f))
                        + riderVel * 0.25f
                        + groundNormal * UnityEngine.Random.Range(0.8f, 2.2f);
                SpawnOne(p, v, UnityEngine.Random.Range(0.06f, 0.145f), UnityEngine.Random.Range(2.6f, 4.8f));
            }
        }

        /// <summary>
        /// Called by <see cref="SnowRealismController"/> along its active sluff fronts so existing
        /// steep-slope sluff waves gain persistent rolling 3D snowballs rather than duplicating sluffs.
        /// </summary>
        public void EmitFromSluff(Vector3 frontPos, Vector3 sluffVel, Vector3 groundNormal,
                                  float width, float strength, float dt)
        {
            if (dt <= 0f) return;
            int count = SnowSprayPhysics.ConsumePending(ref sluffPending, Mathf.Lerp(5f, 12f, strength), dt, 2);
            if (count <= 0) return;

            var dir = sluffVel.sqrMagnitude > 0.01f ? sluffVel.normalized : Vector3.forward;
            var side = Vector3.Cross(groundNormal, dir);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
            else side.Normalize();

            for (int i = 0; i < count; i++)
            {
                float offset = UnityEngine.Random.Range(-width * 0.45f, width * 0.45f);
                var p = frontPos + side * offset + groundNormal * 0.14f;
                var v = sluffVel * UnityEngine.Random.Range(0.88f, 1.25f)
                        + side * UnityEngine.Random.Range(-0.9f, 0.9f)
                        + groundNormal * UnityEngine.Random.Range(0.45f, 1.45f);
                SpawnOne(p, v, UnityEngine.Random.Range(0.065f, 0.15f), UnityEngine.Random.Range(2.2f, 4.4f));
            }
        }

        void SpawnOne(Vector3 pos, Vector3 vel, float radius, float lifetime)
        {
            int slot = -1;
            for (int i = 0; i < capacity; i++)
            {
                int idx = (nextSlot + i) % capacity;
                if (!pool[idx].Active)
                {
                    slot = idx;
                    break;
                }
            }
            if (slot < 0) slot = nextSlot;
            nextSlot = (slot + 1) % capacity;

            pool[slot] = new PowderSluffPhysics.RollingClump
            {
                Active = true,
                Position = pos,
                Velocity = vel,
                SpinAxis = UnityEngine.Random.onUnitSphere,
                SpinAngle = UnityEngine.Random.Range(0f, 360f),
                Radius = radius,
                Age = 0f,
                Lifetime = lifetime,
                PuffTimer = 0.08f
            };

            var tr = visuals[slot];
            if (tr)
            {
                tr.position = pos;
                tr.localScale = Vector3.one * (radius * 2.1f);
                tr.rotation = UnityEngine.Random.rotation;
                if (!tr.gameObject.activeSelf) tr.gameObject.SetActive(true);
            }
        }

        public void Step(float dt, Action<ParticleSystem.EmitParams> emitPuff)
        {
            if (dt <= 0f) return;
            for (int i = 0; i < capacity; i++)
            {
                if (!pool[i].Active) continue;
                var c = pool[i];

                float groundY = MountainShape.Height(c.Position.x, c.Position.z);
                var normal = MountainShape.Normal(c.Position.x, c.Position.z, 1.2f);
                if (SnowSurface.Raycast(new Vector3(c.Position.x, c.Position.y + 1.8f, c.Position.z),
                                        Vector3.down, out var hit, 5.5f))
                {
                    groundY = hit.point.y;
                    normal = hit.normal;
                }

                bool alive = PowderSluffPhysics.StepClump(ref c, groundY, normal, dt, out bool bounced, out float scale);
                var tr = visuals[i];
                if (!alive)
                {
                    pool[i].Active = false;
                    if (tr && tr.gameObject.activeSelf) tr.gameObject.SetActive(false);
                    continue;
                }

                // Small trailing snow dust on bounce or fast downhill roll.
                if (emitPuff != null)
                {
                    c.PuffTimer -= dt;
                    float spd = c.Velocity.magnitude;
                    if (bounced || (spd > 3.2f && c.PuffTimer <= 0f))
                    {
                        c.PuffTimer = bounced ? 0.12f : 0.24f;
                        emitPuff(new ParticleSystem.EmitParams
                        {
                            position = c.Position - normal * (c.Radius * 0.35f),
                            velocity = c.Velocity * 0.22f + normal * UnityEngine.Random.Range(0.25f, 0.85f)
                                       + UnityEngine.Random.insideUnitSphere * 0.25f,
                            startSize = c.Radius * UnityEngine.Random.Range(2.0f, 3.4f),
                            startLifetime = UnityEngine.Random.Range(0.32f, 0.65f),
                            rotation = UnityEngine.Random.Range(0f, 360f),
                            startColor = new Color(1f, 1f, 1f, bounced ? 0.34f : 0.20f)
                        });
                    }
                }

                pool[i] = c;
                if (tr)
                {
                    tr.position = c.Position;
                    tr.rotation = Quaternion.AngleAxis(c.SpinAngle, c.SpinAxis);
                    float d = c.Radius * 2.15f * scale;
                    tr.localScale = new Vector3(d, d, d);
                }
            }
        }
    }
}
