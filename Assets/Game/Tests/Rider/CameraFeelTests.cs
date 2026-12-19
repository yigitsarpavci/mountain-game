using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class CameraFeelTests
    {
        // Far from built maps so test colliders never touch scene geometry.
        const float FarX = 63000f, FarZ = 63000f;

        [Test]
        public void FirstPersonGazeKeepsTheSnowAheadInView()
        {
            for (float slope = 0f; slope <= 40f; slope += 5f)
                foreach (float reach in new[] { 8f, 14f, 20f })
                {
                    float fall = Mathf.Tan(slope * Mathf.Deg2Rad);
                    float pitch = 10f + FollowCamera.GazeDown(fall * reach * 0.5f, fall * reach, reach);
                    // A point on the snow 10 m ahead, seen from 1.6 m up, must lie well inside a 60 degree high view.
                    float down = Mathf.Atan2(1.6f + fall * 10f, 10f) * Mathf.Rad2Deg;
                    Assert.Less(Mathf.Abs(down - pitch), 22f, $"slope {slope}, reach {reach}");
                }
        }

        [Test]
        public void FallingInFirstPersonTurnsWithTheHead()
        {
            var head = Quaternion.Euler(0f, 0f, 100f);
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.identity, FollowCamera.FallLook(Quaternion.identity, head, 0f, false)), 0.1f);
            Assert.AreEqual(80f, Quaternion.Angle(Quaternion.identity, FollowCamera.FallLook(Quaternion.identity, head, 1f, false)), 0.5f);
            Assert.AreEqual(20f, Quaternion.Angle(Quaternion.identity, FollowCamera.FallLook(Quaternion.identity, head, 1f, true)), 0.5f);
        }

        [Test]
        public void HeadBob_ScalesSubtlyWithSpeedAndStopsWhenAirborneOrStopped()
        {
            var bob = new HeadBobState();

            // Stopped: zero bob.
            bob.Step(0f, 0.016f, true, true, false, false, false, 0f, 0f, 0f, 0f, 0f, true, 1f,
                out var stopPos, out float stopPitch, out float stopRoll);
            Assert.AreEqual(Vector3.zero, stopPos);
            Assert.AreEqual(0f, stopPitch, 1e-5f);
            Assert.AreEqual(0f, stopRoll, 1e-5f);

            // Skiing at moderate speed vs high speed: subtle bounded vertical bob that grows with speed.
            float peakSlow = 0f, peakFast = 0f;
            for (int i = 0; i < 80; i++)
            {
                bob.Step(7f, 0.02f, true, true, false, false, false, 0f, 0f, 0f, 0f, 0f, true, 1f,
                    out var p, out _, out _);
                peakSlow = Mathf.Max(peakSlow, Mathf.Abs(p.y));
            }
            for (int i = 0; i < 80; i++)
            {
                bob.Step(22f, 0.02f, true, true, false, false, false, 0.4f, 0f, 0f, 0f, 0f, true, 1f,
                    out var p, out _, out _);
                peakFast = Mathf.Max(peakFast, Mathf.Abs(p.y));
            }
            Assert.Greater(peakFast, peakSlow, "higher speed should drive slightly stronger head-bob");
            Assert.Less(peakFast, 0.04f, "first-person head-bob must remain subtle and comfortable");

            // Going airborne fades bob down to zero.
            Vector3 airPos = Vector3.one;
            for (int i = 0; i < 90; i++)
                bob.Step(20f, 0.02f, true, false, false, false, false, 0f, 0f, 0f, 0f, 0f, true, 1f,
                    out airPos, out _, out _);
            Assert.AreEqual(0f, airPos.magnitude, 1e-3f, "head-bob must settle to zero while airborne");
        }

        [Test]
        public void HeadBob_ModulatesWithMogulsAndPowderDamping()
        {
            var mogulBob = new HeadBobState();
            var powderBob = new HeadBobState();
            float mogulPeak = 0f, powderPeak = 0f;

            for (int i = 0; i < 90; i++)
            {
                mogulBob.Step(16f, 0.02f, true, true, false, false, false, 0f, 0f, 0.9f, 0f, 0f, false, 1f,
                    out var mp, out _, out _);
                powderBob.Step(16f, 0.02f, true, true, false, false, false, 0f, 0.9f, 0f, 0f, 0f, false, 1f,
                    out var pp, out _, out _);
                mogulPeak = Mathf.Max(mogulPeak, Mathf.Abs(mp.y));
                powderPeak = Mathf.Max(powderPeak, Mathf.Abs(pp.y));
            }

            Assert.Greater(mogulPeak, powderPeak * 1.4f, "moguls should feel livelier than cushioned deep powder");
        }

        [Test]
        public void LandingImpulse_DipsAndRebounds_AndPowderCushionsHardpack()
        {
            var hardRig = new CameraImpulseRig();
            var powderRig = new CameraImpulseRig();

            hardRig.TriggerLanding(9.5f, softness: 0f, lateralBias: 0.4f);
            powderRig.TriggerLanding(9.5f, softness: 0.9f, lateralBias: 0.4f);

            Assert.Greater(hardRig.ActiveCount, 0);
            Assert.Greater(hardRig.LandingFovDip, powderRig.LandingFovDip, "hardpack landing should punch FOV harder than powder");

            float minHardY = 0f, maxHardPitch = 0f, minPowderY = 0f;
            for (int i = 0; i < 40; i++)
            {
                hardRig.Evaluate(0.015f, false, out var hp, out var hr);
                powderRig.Evaluate(0.015f, false, out var pp, out _);
                minHardY = Mathf.Min(minHardY, hp.y);
                maxHardPitch = Mathf.Max(maxHardPitch, hr.x);
                minPowderY = Mathf.Min(minPowderY, pp.y);
            }

            Assert.Less(minHardY, -0.05f, "landing impulse should dip downward");
            Assert.Greater(maxHardPitch, 1.0f, "landing impulse should pitch nose slightly downward");
            Assert.Less(minHardY, minPowderY, "hardpack landing dip should exceed deep powder landing dip");

            // After enough time, all impulses expire cleanly to zero.
            Vector3 endPos = Vector3.one, endRot = Vector3.one;
            for (int i = 0; i < 60; i++)
                hardRig.Evaluate(0.02f, false, out endPos, out endRot);
            Assert.AreEqual(0, hardRig.ActiveCount);
            Assert.AreEqual(Vector3.zero, endPos);
            Assert.AreEqual(Vector3.zero, endRot);
        }

        [Test]
        public void ImpulseRig_CrashBumpAndBodyHitRespectCooldownAndDecay()
        {
            var rig = new CameraImpulseRig();
            rig.TriggerCrash(18f, 0.85f);
            rig.TriggerBump(0.6f);
            int beforeHits = rig.ActiveCount;
            rig.TriggerBodyHit(10f);
            int afterFirstHit = rig.ActiveCount;
            rig.TriggerBodyHit(10f); // blocked by cooldown
            Assert.AreEqual(afterFirstHit, rig.ActiveCount, "simultaneous ragdoll limb hits should be rate-limited");
            Assert.Greater(afterFirstHit, beforeHits);

            rig.Evaluate(0.02f, true, out var fpPos, out var fpRot);
            Assert.LessOrEqual(fpPos.magnitude, 0.141f, "FPV impulse offset must stay bounded");
            Assert.LessOrEqual(Mathf.Abs(fpRot.x), 5.51f);
            Assert.IsFalse(float.IsNaN(fpPos.x) || float.IsNaN(fpRot.z));

            rig.Clear();
            Assert.AreEqual(0, rig.ActiveCount);
            Assert.AreEqual(0f, rig.LandingFovDip);
        }

        [Test]
        public void EdgeChatter_SpikesOnIceAndOverEdging_AndDampsInPowder()
        {
            float iceEdge = CameraFeel.ComputeEdgeChatter(
                speed: 20f, absEdge: 0.85f, edgeSkid: 0.7f, slipSpeed: 4.5f,
                ice: 0.9f, hardness: 0.9f, soft: 0f, windCrust: 0f, mogul: 0f,
                sliding: true, grounded: true, grinding: false, crashed: false);

            float powderCarve = CameraFeel.ComputeEdgeChatter(
                speed: 20f, absEdge: 0.85f, edgeSkid: 0.1f, slipSpeed: 2f,
                ice: 0f, hardness: 0.2f, soft: 0.9f, windCrust: 0f, mogul: 0f,
                sliding: true, grounded: true, grinding: false, crashed: false);

            float airborne = CameraFeel.ComputeEdgeChatter(
                speed: 22f, absEdge: 1f, edgeSkid: 1f, slipSpeed: 5f,
                ice: 1f, hardness: 1f, soft: 0f, windCrust: 0f, mogul: 0f,
                sliding: true, grounded: false, grinding: false, crashed: false);

            float rail = CameraFeel.ComputeEdgeChatter(
                speed: 12f, absEdge: 0f, edgeSkid: 0f, slipSpeed: 0f,
                ice: 0f, hardness: 0f, soft: 0f, windCrust: 0f, mogul: 0f,
                sliding: true, grounded: true, grinding: true, crashed: false);

            Assert.Greater(iceEdge, 0.65f, "hard ice over-edging at speed should produce strong chatter");
            Assert.Less(powderCarve, 0.15f, "deep powder should heavily damp edge chatter");
            Assert.AreEqual(0f, airborne, "no edge chatter while airborne");
            Assert.Greater(rail, 0.35f, "rail grind should produce steady chatter vibration");

            CameraFeel.EvaluateChatterShake(1.23f, iceEdge, 20f, 0.85f, false, out var pos, out var rot);
            Assert.Greater(pos.magnitude + rot.magnitude, 0.05f);
        }

        [Test]
        public void SpeedFov_WidensMonotonically_AddsTuckAndRocket_AndRespectsCaps()
        {
            float prev = 0f;
            foreach (float v in new[] { 0f, 6f, 12f, 18f, 25f, 34f })
            {
                float fov = CameraFeel.ComputeTargetFov(60f, 60f, 96f, 23f, v, 0f, false, false, false, false, 0f);
                Assert.GreaterOrEqual(fov, prev - 1e-4f, $"FOV must widen monotonically at {v} m/s");
                prev = fov;
            }
            Assert.Greater(prev, 90f, "high speed should widen FOV substantially");

            float upright = CameraFeel.ComputeTargetFov(60f, 60f, 96f, 23f, 24f, 0f, false, false, false, false, 0f);
            float tucked = CameraFeel.ComputeTargetFov(60f, 60f, 96f, 23f, 24f, 1f, false, false, false, false, 0f);
            float rocket = CameraFeel.ComputeTargetFov(60f, 60f, 96f, 23f, 24f, 0f, false, true, false, false, 0f);
            float reduced = CameraFeel.ComputeTargetFov(60f, 60f, 96f, 23f, 24f, 0f, false, false, false, true, 0f);
            Assert.Greater(tucked, upright + 1.5f, "aerodynamic tuck should widen speed FOV slightly");
            Assert.Greater(rocket, upright + 3.5f, "wingsuit rocket should add FOV boost");
            Assert.Less(reduced, upright, "ReduceMotion should soften dynamic FOV swing");

            float extremeMax = CameraFeel.ComputeTargetFov(GameSettings.MaxFov, 60f, 96f, 23f, 45f, 1f, false, true, false, false, 0f);
            Assert.LessOrEqual(extremeMax, 108f, "chase FOV must stay optically bounded even at max base FOV");

            float carried = CameraFeel.ComputeTargetFov(64f, 60f, 96f, 23f, 20f, 0f, true, false, false, false, 0f);
            Assert.AreEqual(64f, carried, 1e-4f, "lift ride keeps resting FOV");
        }

        [Test]
        public void GoggleFrame_CenterIsClear_RimAndNoseBridgeOpaque()
        {
            Assert.AreEqual(0f, GoggleFrameOverlay.FrameAlphaAt(0f, 0f), 1e-5f, "centre sightline must be 100% clear");
            Assert.AreEqual(0f, GoggleFrameOverlay.FrameAlphaAt(0.45f, 0.35f), 1e-5f, "mid-viewport must stay clear");
            Assert.AreEqual(0f, GoggleFrameOverlay.FrameAlphaAt(-0.45f, -0.25f), 1e-5f);
            Assert.Greater(GoggleFrameOverlay.FrameAlphaAt(0.99f, 0.99f), 0.95f, "outer corners must be solid goggle frame");
            Assert.Greater(GoggleFrameOverlay.FrameAlphaAt(0f, -0.95f), 0.9f, "bottom-centre nose bridge must be framed");
            // Nose bridge rises higher at nx=0 than at nx=0.45 along the lower edge.
            Assert.Greater(GoggleFrameOverlay.FrameAlphaAt(0f, -0.78f), GoggleFrameOverlay.FrameAlphaAt(0.45f, -0.78f),
                "anatomical nose bridge cutout should rise at bottom centre");

            Assert.Greater(GoggleFrameOverlay.DropletAlphaAt(0f, 0f), 0.1f, "droplet centre visible");
            Assert.AreEqual(0f, GoggleFrameOverlay.DropletAlphaAt(1f, 1f), 1e-5f, "outside droplet radius is transparent");
        }

        [Test]
        public void GoggleLensTint_DiffersAcrossLensesAndDimsAtNight()
        {
            var clearDay = GoggleFrameOverlay.LensTintColor(GameSettings.GoggleLens.Clear, 0f, 1f);
            var amberDay = GoggleFrameOverlay.LensTintColor(GameSettings.GoggleLens.Amber, 0f, 1f);
            var roseDay = GoggleFrameOverlay.LensTintColor(GameSettings.GoggleLens.Rose, 0f, 1f);
            var amberNight = GoggleFrameOverlay.LensTintColor(GameSettings.GoggleLens.Amber, 1f, 1f);

            Assert.Greater(amberDay.a, clearDay.a, "amber lens should have stronger optical tint than clear");
            Assert.Greater(roseDay.a, clearDay.a, "rose lens should have stronger optical tint than clear");
            Assert.Greater(amberDay.r, amberDay.b, "amber lens should be warm");
            Assert.Greater(roseDay.b, amberDay.b, "rose lens should carry more pink/blue than amber");
            Assert.Less(amberNight.a, amberDay.a, "lens tint should dim at night for readability");
        }

        [Test]
        public void GoggleDroplets_SpawnInSnowAndSpray_SlideDownward_AndDryIndoors()
        {
            var pool = new GoggleDropletPool();
            Assert.AreEqual(0, pool.ActiveCount);

            // Falling snow + spray spawns droplets up to fixed capacity.
            for (int i = 0; i < 60; i++)
                pool.Step(0.05f, snowRate: 800f, spray: 0.7f, slush: 0.4f, airTempC: -2f, speed: 14f, bankDeg: 10f, indoors: false);
            Assert.Greater(pool.ActiveCount, 0, "snowfall and spray should spawn lens droplets");
            Assert.LessOrEqual(pool.ActiveCount, GoggleDropletPool.Capacity);

            // Burst adds droplets and heavy droplets slide downward over time.
            pool.Clear();
            pool.AddBurst(1f);
            Assert.Greater(pool.ActiveCount, 0);
            float sumYBefore = 0f;
            int slidingBefore = 0;
            for (int i = 0; i < GoggleDropletPool.Capacity; i++)
            {
                var d = pool.Get(i);
                if (d.Active && d.SlideSpeed > 0f) { sumYBefore += d.Y; slidingBefore++; }
            }
            for (int step = 0; step < 30; step++)
                pool.Step(0.05f, snowRate: 0f, spray: 0f, slush: 0f, airTempC: -2f, speed: 10f, bankDeg: 0f, indoors: false);
            if (slidingBefore > 0)
            {
                float sumYAfter = 0f;
                int stillActive = 0;
                for (int i = 0; i < GoggleDropletPool.Capacity; i++)
                {
                    var d = pool.Get(i);
                    if (d.Active && d.SlideSpeed > 0f) { sumYAfter += d.Y; stillActive++; }
                }
                if (stillActive == slidingBefore)
                    Assert.Less(sumYAfter, sumYBefore, "heavy droplets should slide downward under gravity");
            }

            // Stepping indoors dries out all droplets cleanly.
            for (int i = 0; i < 100; i++)
                pool.Step(0.1f, snowRate: 900f, spray: 0f, slush: 0f, airTempC: 18f, speed: 0f, bankDeg: 0f, indoors: true);
            Assert.AreEqual(0, pool.ActiveCount, "indoors should dry all lens droplets");
        }

        [Test]
        public void GameSettings_GoggleFrame_TogglesAndFiresChanged()
        {
            bool saved = GameSettings.GoggleFrame;
            int fired = 0;
            void OnChanged() => fired++;
            GameSettings.Changed += OnChanged;
            try
            {
                GameSettings.GoggleFrame = !saved;
                Assert.AreEqual(!saved, GameSettings.GoggleFrame);
                Assert.GreaterOrEqual(fired, 1);
                GameSettings.GoggleFrame = saved;
                Assert.AreEqual(saved, GameSettings.GoggleFrame);
            }
            finally
            {
                GameSettings.Changed -= OnChanged;
                GameSettings.GoggleFrame = saved;
            }
        }

        [Test]
        public void FollowCamera_ObstructionCloseBehindRider_RaisesOrOrbitsInsteadOfPullingInsideBody()
        {
            var camGo = new GameObject("CamTest");
            var treeGo = new GameObject("TestTreeTrunk");
            try
            {
                var cam = camGo.AddComponent<FollowCamera>();
                var focus = new Vector3(FarX, 10f, FarZ);
                var wanted = focus + new Vector3(0f, 1.8f, -6.5f);

                // Place a thick tree trunk directly behind the rider at 0.75 m along the chase arm.
                var col = treeGo.AddComponent<CapsuleCollider>();
                col.radius = 0.45f;
                col.height = 8f;
                treeGo.transform.position = focus + new Vector3(0f, 1f, -1.15f);
                Physics.SyncTransforms();

                // Even on the very first frame (dt = 0.016), the camera must NOT collapse to 0.6 m inside the rider.
                var resolved = cam.ResolveOutdoorObstruction(focus, wanted, cam.minRiderClearance, 0.016f, allowSnowCheck: false);
                float distStanding = Vector3.Distance(focus, resolved);
                Assert.GreaterOrEqual(distStanding, cam.minRiderClearance - 0.02f,
                    $"camera must raise/orbit around tree trunk instead of pulling to {distStanding:F2} m inside rider");

                // Simulate a crashed rider needing extra clearance (1.95 m): stays cleanly outside ragdoll radius.
                var resolvedCrashed = cam.ResolveOutdoorObstruction(focus, wanted, cam.crashedRiderClearance, 0.016f, allowSnowCheck: false);
                float distCrashed = Vector3.Distance(focus, resolvedCrashed);
                Assert.GreaterOrEqual(distCrashed, cam.crashedRiderClearance - 0.02f,
                    $"crashed camera must stay >= {cam.crashedRiderClearance:F2} m clear, got {distCrashed:F2} m");
            }
            finally
            {
                Object.DestroyImmediate(treeGo);
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void CameraFeel_PushOutsideSphere_NeverCollapsesInsideBody()
        {
            var center = new Vector3(10f, 5f, 20f);
            var inside = center + new Vector3(0f, 0f, -0.4f);
            var pushed = CameraFeel.PushOutsideSphere(inside, center, 1.25f, Vector3.back);
            Assert.GreaterOrEqual(Vector3.Distance(pushed, center), 1.249f);
            Assert.Greater(pushed.y, center.y, "escape from very close range should stay above ground level");

            // Coincident point falls back cleanly without NaN.
            var exact = CameraFeel.PushOutsideSphere(center, center, 1.25f, Vector3.zero);
            Assert.GreaterOrEqual(Vector3.Distance(exact, center), 1.249f);
            Assert.IsFalse(float.IsNaN(exact.x) || float.IsNaN(exact.y) || float.IsNaN(exact.z));
        }

        [Test]
        public void FollowCamera_EmergencyBodyHide_RestoresRenderersCleanlyOnDisable()
        {
            var riderGo = new GameObject("TestRiderForCamHide");
            var camGo = new GameObject("TestCamForHide");
            try
            {
                var motor = riderGo.AddComponent<RiderMotor>();
                var bodyCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bodyCube.transform.SetParent(riderGo.transform, false);
                var rend = bodyCube.GetComponent<Renderer>();

                var cam = camGo.AddComponent<FollowCamera>();
                cam.target = motor;

                var hideMethod = typeof(FollowCamera).GetMethod("SetEmergencyBodyHide", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(hideMethod);

                hideMethod.Invoke(cam, new object[] { true });
                Assert.IsTrue(rend.forceRenderingOff, "emergency hide should suppress renderer via forceRenderingOff");

                // Disabling FollowCamera must always restore forceRenderingOff = false.
                // Edit mode does not send OnDisable to a plain MonoBehaviour: call it as the engine would.
                cam.enabled = false;
                typeof(FollowCamera).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.Invoke(cam, null);
                Assert.IsFalse(rend.forceRenderingOff, "disabling camera must restore rider renderers cleanly");
            }
            finally
            {
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(riderGo);
            }
        }
    }
}
