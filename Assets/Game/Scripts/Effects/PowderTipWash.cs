using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain
{
    /// <summary>
    /// Pure powder tip-porpoising and snow-over-tip physics: drives how deeply ski/board tips
    /// dip beneath the snow veil during turn compression, how fast snow pours over the shovels,
    /// how much clinging snow rides on top of the tips, and rebound shedding bursts.
    /// Zero allocations, directly unit-testable.
    /// </summary>
    public static class PowderTipPhysics
    {
        /// <summary>
        /// Target 0..1 tip submersion for <see cref="SkiShape.PowderSubmerge"/>:
        /// rises toward 1 during downward compression dives, loaded carves, and deep slow ploughing;
        /// drops toward 0 during buoyant rebound pop-ups and fast planing so the tips poke cleanly out.
        /// </summary>
        public static float EvaluateTipDive(float sinkDepth, float sinkVelocity, float edge,
                                            float brakeAmount, float speed, float deepPowder)
        {
            float p = Mathf.InverseLerp(0.15f, 0.65f, Mathf.Clamp01(deepPowder));
            if (p <= 0f || sinkDepth <= 0.05f) return 0f;

            float sunk = Mathf.InverseLerp(0.05f, 0.38f, sinkDepth);
            // Positive sinkVelocity means sinking deeper into a compression dive; negative means rebounding up.
            float diving = Mathf.InverseLerp(0.04f, 0.85f, sinkVelocity);
            float rebound = Mathf.InverseLerp(-0.08f, -0.75f, sinkVelocity);
            float turnLoad = Mathf.Clamp01(Mathf.Abs(edge) * 0.72f + Mathf.Clamp01(brakeAmount) * 0.85f);
            float slowPlough = Mathf.InverseLerp(12f, 2.5f, speed) * 0.35f;

            float raw = sunk * (0.14f + 0.58f * diving + 0.36f * turnLoad + slowPlough) - rebound * 0.65f;
            return Mathf.Clamp01(raw * p);
        }

        /// <summary>
        /// Continuous emission rate (particles/s per ski) for snow flowing up and over the upturned
        /// shovel as the ski planes through deep powder.
        /// </summary>
        public static float OverTipFlowRate(float speed, float sinkDepth, float deepPowder, float submerge)
        {
            float p = Mathf.InverseLerp(0.15f, 0.68f, Mathf.Clamp01(deepPowder));
            if (p <= 0f || sinkDepth <= 0.05f || speed < 1.2f) return 0f;

            float sunk = Mathf.InverseLerp(0.05f, 0.36f, sinkDepth);
            float pace = Mathf.InverseLerp(1.2f, 16f, speed);
            float wash = 0.45f + 0.85f * Mathf.Clamp01(submerge);
            return p * sunk * pace * wash * 44f;
        }

        /// <summary>
        /// Discrete count of clinging snow clumps/flecks shed off a ski shovel as the tip
        /// pops/rebounds back above the powder surface after a compression dive.
        /// </summary>
        public static int TipShedBurstCount(float sinkVelocity, float prevSubmerge, float sinkDepth,
                                            float deepPowder, float speed)
        {
            if (deepPowder < 0.22f || sinkDepth < 0.08f || speed < 1.5f) return 0;
            if (sinkVelocity > -0.22f || prevSubmerge < 0.28f) return 0;

            float pop = Mathf.InverseLerp(-0.22f, -1.1f, sinkVelocity);
            float load = Mathf.InverseLerp(0.28f, 0.85f, prevSubmerge);
            return Mathf.Clamp(Mathf.RoundToInt(1f + (pop * 0.65f + load * 0.55f) * 4.5f), 1, 6);
        }

        /// <summary>
        /// Smoothly updates the 0..1 clinging snow load sitting atop a ski shovel: builds while
        /// snow washes over the tip in deep powder, and flakes off on rebound, air, or groomers.
        /// </summary>
        public static float StepShovelLoad(float currentLoad, float submerge, float sinkDepth,
                                           float deepPowder, float speed, bool grounded, float dt)
        {
            if (dt <= 0f) return Mathf.Clamp01(currentLoad);
            float target = 0f;
            if (grounded && deepPowder > 0.18f && sinkDepth > 0.06f)
            {
                float p = Mathf.InverseLerp(0.18f, 0.65f, deepPowder);
                float sunk = Mathf.InverseLerp(0.06f, 0.34f, sinkDepth);
                float moving = Mathf.InverseLerp(0.5f, 6.5f, speed);
                target = Mathf.Clamp01(p * sunk * (0.28f + 0.72f * Mathf.Clamp01(submerge)) * (0.35f + 0.65f * moving));
            }
            float rate = target > currentLoad ? 3.4f : (grounded ? 1.85f : 4.8f);
            return Mathf.MoveTowards(Mathf.Clamp01(currentLoad), target, rate * dt);
        }
    }

    /// <summary>
    /// Renders snow riding over ski/board tips in deep powder:
    /// 1) Flowing bow-wave snow veil and curling grains streaming backward across the upturned shovels,
    /// 2) Lightweight pooled lit snow cushions riding on top of the shovels during compression dives,
    /// 3) Clump shedding bursts as tips rebound proudly out of the snow.
    /// Zero per-frame heap allocations.
    /// </summary>
    public sealed class PowderTipWash
    {
        const int CapsPerDeck = 2;
        const int MaxOverTipPerFrame = 10;

        readonly Transform root;
        readonly Material capMat;
        readonly Transform[] leftCaps = new Transform[CapsPerDeck];
        readonly Transform[] rightCaps = new Transform[CapsPerDeck];
        readonly Transform[] boardCaps = new Transform[CapsPerDeck];

        float submergeSmooth;
        float shovelLoad;
        float washPending;
        float shedCooldown;

        public float CurrentSubmerge => submergeSmooth;
        public float CurrentShovelLoad => shovelLoad;

        public PowderTipWash(Transform parent)
        {
            var go = new GameObject("Powder Tip Wash");
            go.transform.SetParent(parent, false);
            root = go.transform;

            var capShader = Shader.Find("Mountain/SnowCap") ?? Shader.Find("Universal Render Pipeline/Lit");
            capMat = new Material(capShader) { name = "PowderTipSnowCap" };
            if (capMat.HasProperty("_BaseColor")) capMat.SetColor("_BaseColor", new Color(0.95f, 0.975f, 1f, 1f));
            capMat.enableInstancing = true;

            BuildCaps(leftCaps, "TipCapL");
            BuildCaps(rightCaps, "TipCapR");
            BuildCaps(boardCaps, "TipCapBoard");
        }

        void BuildCaps(Transform[] slots, string prefix)
        {
            var variants = SnowClumpMesh.Variants;
            for (int i = 0; i < slots.Length; i++)
            {
                var go = new GameObject($"{prefix}_{i}");
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = variants[(i + 1) % variants.Length];
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = capMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;
                go.SetActive(false);
                slots[i] = go.transform;
            }
        }

        public void Clear()
        {
            submergeSmooth = 0f;
            shovelLoad = 0f;
            washPending = 0f;
            shedCooldown = 0f;
            HideAll();
        }

        public void Destroy()
        {
            if (capMat) UnityEngine.Object.Destroy(capMat);
            if (root) UnityEngine.Object.Destroy(root.gameObject);
        }

        void HideAll()
        {
            SetGroupActive(leftCaps, false);
            SetGroupActive(rightCaps, false);
            SetGroupActive(boardCaps, false);
        }

        static void SetGroupActive(Transform[] slots, bool active)
        {
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] && slots[i].gameObject.activeSelf != active)
                    slots[i].gameObject.SetActive(active);
        }

        /// <summary>
        /// Steps tip submersion, updates clinging snow cushions on the shovels, and emits
        /// snow pouring over the tips into the shared spray/cloud/chunk systems.
        /// </summary>
        public void Step(RiderMotor motor, SkiShape skiL, SkiShape skiR, SkiShape board,
                         float deepPowder, float dt,
                         Action<ParticleSystem.EmitParams> emitSpray,
                         Action<ParticleSystem.EmitParams> emitCloud,
                         Action<ParticleSystem.EmitParams> emitChunk)
        {
            if (!motor || dt <= 0f) return;

            bool slidingGear = (motor.IsSkiing || motor.Kind == MoveKind.Snowboard)
                               && motor.Grounded && !motor.Carried && !motor.Crashed && !motor.Grinding
                               && !IndoorArea.At(motor.transform.position);
            float sink = slidingGear ? motor.SinkDepth : 0f;
            float speed = motor.Body ? motor.Body.linearVelocity.magnitude : 0f;

            float prevSubmerge = submergeSmooth;
            float targetDive = slidingGear
                ? PowderTipPhysics.EvaluateTipDive(sink, motor.SinkVelocity, motor.Edge, motor.BrakeAmount, speed, deepPowder)
                : 0f;
            float blendRate = targetDive > submergeSmooth ? 7.5f : 5.2f;
            submergeSmooth = Mathf.Lerp(submergeSmooth, targetDive, 1f - Mathf.Exp(-blendRate * dt));

            // Feed smooth tip submerge to SkiShape for next frame's rockered shovel rise.
            if (skiL) skiL.PowderSubmerge = submergeSmooth;
            if (skiR) skiR.PowderSubmerge = submergeSmooth;
            if (board) board.PowderSubmerge = submergeSmooth;

            shovelLoad = PowderTipPhysics.StepShovelLoad(shovelLoad, submergeSmooth, sink, deepPowder, speed, slidingGear, dt);
            if (shedCooldown > 0f) shedCooldown -= dt;

            if (!slidingGear || sink <= 0.04f || deepPowder <= 0.15f)
            {
                HideAll();
                return;
            }

            var up = motor.GroundNormal;
            var vel = motor.Body.linearVelocity;

            if (motor.IsSkiing)
            {
                SetGroupActive(boardCaps, false);
                bool showL = skiL && skiL.gameObject.activeInHierarchy && skiL.Lift < 0.04f && shovelLoad > 0.04f;
                bool showR = skiR && skiR.gameObject.activeInHierarchy && skiR.Lift < 0.04f && shovelLoad > 0.04f;
                PlaceShovelCaps(leftCaps, skiL, up, showL, isBoard: false);
                PlaceShovelCaps(rightCaps, skiR, up, showR, isBoard: false);

                EmitOverTipFlow(skiL, skiR, null, vel, up, speed, sink, deepPowder, dt, emitSpray, emitCloud);
                EmitReboundShed(skiL, skiR, null, vel, up, speed, sink, deepPowder, prevSubmerge, motor.SinkVelocity, emitChunk, emitSpray);
            }
            else if (motor.Kind == MoveKind.Snowboard)
            {
                SetGroupActive(leftCaps, false);
                SetGroupActive(rightCaps, false);
                bool showB = board && board.gameObject.activeInHierarchy && shovelLoad > 0.04f;
                PlaceShovelCaps(boardCaps, board, up, showB, isBoard: true);

                EmitOverTipFlow(null, null, board, vel, up, speed, sink, deepPowder, dt, emitSpray, emitCloud);
                EmitReboundShed(null, null, board, vel, up, speed, sink, deepPowder, prevSubmerge, motor.SinkVelocity, emitChunk, emitSpray);
            }
            else
            {
                HideAll();
            }
        }

        void PlaceShovelCaps(Transform[] slots, SkiShape deck, Vector3 up, bool show, bool isBoard)
        {
            if (!show || !deck)
            {
                SetGroupActive(slots, false);
                return;
            }

            var shovel = deck.Shovel;
            var tip = deck.Tip;
            var deckDir = tip - shovel;
            if (deckDir.sqrMagnitude < 1e-5f)
            {
                SetGroupActive(slots, false);
                return;
            }
            var fwd = deckDir.normalized;
            var right = Vector3.Cross(up, fwd);
            if (right.sqrMagnitude < 1e-5f) right = Vector3.right;
            else right.Normalize();
            var deckUp = Vector3.Cross(fwd, right).normalized;
            var rot = Quaternion.LookRotation(fwd, deckUp);

            float wBase = isBoard ? 0.24f : 0.135f;
            float loadScale = Mathf.Lerp(0.35f, 1f, shovelLoad);

            for (int i = 0; i < slots.Length; i++)
            {
                var tr = slots[i];
                if (!tr) continue;
                if (!tr.gameObject.activeSelf) tr.gameObject.SetActive(true);

                // First cushion sits near the shovel bend; second sits closer to the upturned nose.
                float t = i == 0 ? 0.22f : 0.58f;
                float taper = i == 0 ? 1.0f : 0.72f;
                tr.position = Vector3.Lerp(shovel, tip, t) + deckUp * (0.012f + 0.016f * shovelLoad * taper);
                tr.rotation = rot;
                tr.localScale = new Vector3(
                    wBase * taper * loadScale,
                    (0.032f + 0.048f * shovelLoad) * taper,
                    (isBoard ? 0.24f : 0.21f) * taper * loadScale);
            }
        }

        void EmitOverTipFlow(SkiShape skiL, SkiShape skiR, SkiShape board, Vector3 vel, Vector3 up,
                             float speed, float sink, float deepPowder, float dt,
                             Action<ParticleSystem.EmitParams> emitSpray,
                             Action<ParticleSystem.EmitParams> emitCloud)
        {
            float perDeckRate = PowderTipPhysics.OverTipFlowRate(speed, sink, deepPowder, submergeSmooth);
            float totalRate = board ? perDeckRate * 1.35f : perDeckRate * 2f;
            int count = SnowSprayPhysics.ConsumePending(ref washPending, totalRate, dt, MaxOverTipPerFrame);
            if (count <= 0) return;

            for (int i = 0; i < count; i++)
            {
                SkiShape deck = board ? board : ((i & 1) == 0 ? skiL : skiR);
                if (!deck || !deck.gameObject.activeInHierarchy || deck.Lift >= 0.04f) continue;

                var shovel = deck.Shovel;
                var tip = deck.Tip;
                var fwd = deck.WorldForward;
                var right = Vector3.Cross(up, fwd);
                if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
                else right.Normalize();

                float sideSign = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                float across = UnityEngine.Random.Range(-0.07f, 0.07f) * (board ? 1.8f : 1f);
                var origin = Vector3.Lerp(shovel, tip, UnityEngine.Random.Range(0.05f, 0.85f))
                             + right * across + up * UnityEngine.Random.Range(0.01f, 0.05f);

                // Snow rides UP and BACKWARD across the upturned tip, parting gently off both edges.
                float backFlow = UnityEngine.Random.Range(0.75f, 2.25f) * Mathf.InverseLerp(1f, 12f, speed);
                var flowVel = vel * UnityEngine.Random.Range(0.28f, 0.52f)
                              - fwd * backFlow
                              + up * UnityEngine.Random.Range(0.28f, 0.88f + 0.55f * submergeSmooth)
                              + right * (sideSign * UnityEngine.Random.Range(0.22f, 0.95f));

                if (i % 3 == 0 && emitCloud != null)
                {
                    // Soft semi-opaque flowing snow veil sliding across the shovel.
                    emitCloud(new ParticleSystem.EmitParams
                    {
                        position = origin + up * 0.02f,
                        velocity = flowVel * 0.72f,
                        startSize = UnityEngine.Random.Range(0.14f, 0.28f + 0.14f * submergeSmooth),
                        startLifetime = UnityEngine.Random.Range(0.28f, 0.58f),
                        rotation = UnityEngine.Random.Range(0f, 360f),
                        startColor = new Color(1f, 1f, 1f, UnityEngine.Random.Range(0.22f, 0.42f))
                    });
                }
                else if (emitSpray != null)
                {
                    // Crisp cascading bow-wave snow grains pouring over the ski nose.
                    emitSpray(new ParticleSystem.EmitParams
                    {
                        position = origin,
                        velocity = flowVel,
                        startSize = UnityEngine.Random.Range(0.045f, 0.11f + 0.04f * submergeSmooth),
                        startLifetime = UnityEngine.Random.Range(0.22f, 0.48f),
                        rotation = UnityEngine.Random.Range(0f, 360f),
                        startColor = new Color(1f, 1f, 1f, UnityEngine.Random.Range(0.45f, 0.80f))
                    });
                }
            }
        }

        void EmitReboundShed(SkiShape skiL, SkiShape skiR, SkiShape board, Vector3 vel, Vector3 up,
                             float speed, float sink, float deepPowder, float prevSubmerge, float sinkVelocity,
                             Action<ParticleSystem.EmitParams> emitChunk,
                             Action<ParticleSystem.EmitParams> emitSpray)
        {
            if (shedCooldown > 0f) return;
            int shed = PowderTipPhysics.TipShedBurstCount(sinkVelocity, prevSubmerge, sink, deepPowder, speed);
            if (shed <= 0) return;

            shedCooldown = 0.35f;
            for (int i = 0; i < shed; i++)
            {
                SkiShape deck = board ? board : ((i & 1) == 0 ? skiL : skiR);
                if (!deck || !deck.gameObject.activeInHierarchy) continue;

                var pos = Vector3.Lerp(deck.Shovel, deck.Tip, UnityEngine.Random.Range(0.15f, 0.9f)) + up * 0.04f;
                var fwd = deck.WorldForward;
                var right = Vector3.Cross(up, fwd).normalized;
                var launch = vel * UnityEngine.Random.Range(0.45f, 0.72f)
                             + up * UnityEngine.Random.Range(0.85f, 2.05f)
                             + right * UnityEngine.Random.Range(-0.95f, 0.95f);

                if (emitChunk != null)
                {
                    emitChunk(new ParticleSystem.EmitParams
                    {
                        position = pos,
                        velocity = launch,
                        startSize = UnityEngine.Random.Range(0.022f, 0.052f),
                        startLifetime = UnityEngine.Random.Range(0.26f, 0.55f),
                        rotation = UnityEngine.Random.Range(0f, 360f),
                        startColor = new Color(0.96f, 0.98f, 1f, 0.92f)
                    });
                }
                if (emitSpray != null)
                {
                    emitSpray(new ParticleSystem.EmitParams
                    {
                        position = pos,
                        velocity = launch * 0.8f + UnityEngine.Random.insideUnitSphere * 0.35f,
                        startSize = UnityEngine.Random.Range(0.05f, 0.12f),
                        startLifetime = UnityEngine.Random.Range(0.24f, 0.48f),
                        rotation = UnityEngine.Random.Range(0f, 360f),
                        startColor = new Color(1f, 1f, 1f, 0.62f)
                    });
                }
            }
        }
    }
}
