using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class PowderTests
    {
        const float Dt = 0.02f;

        [Test]
        public void HeliPadsAreHardGround([Values(MapId.Zirve)] MapId id)
        {
            var before = MountainShape.Map.Id;
            try
            {
                MountainShape.Use(id);
                var village = MountainShape.Map.Helipad;
                foreach (var off in new[] { Vector2.zero, new Vector2(5.5f, 0f), new Vector2(0f, -5.5f) })
                    Assert.Less(MountainShape.Powder(village.x + off.x, village.y + off.y), 0.01f, "village helipad");
                if (MountainShape.Map.Heli == null) return;
                foreach (var pad in MountainShape.Map.Heli.Pickups)
                    foreach (var off in new[] { Vector2.zero, new Vector2(6f, 0f), new Vector2(0f, -8f) })
                        Assert.Less(MountainShape.Powder(pad.At.x + off.x, pad.At.y + off.y), 0.01f, pad.Name);
            }
            finally { MountainShape.Use(before); }
        }

        [Test]
        public void GroomedPisteHasZeroSinkTrenchAndPowderDrag()
        {
            var feel = SnowConditions.At(1f, 0f, 16f, 0.5f);
            Assert.AreEqual(0f, feel.Powder, 1e-5f);
            Assert.AreEqual(0f, feel.Depth, 1e-5f);
            Assert.AreEqual(0f, SkiPhysics.PowderTargetSink(feel.Depth, 12f, SkiPhysics.DefaultSkiWidth, 0.8f, 0.5f), 1e-5f);
            Assert.AreEqual(0f, SkiPhysics.PowderSinkDecel(10f, 0f, 0f), 1e-5f);
            Assert.AreEqual(1f, SkiPhysics.PowderPushScale(0f, 0f), 1e-5f);
            Assert.AreEqual(0f, SkiPhysics.CrashBuryDepth(0f, 12f), 1e-5f);
            Assert.AreEqual(0.048f, TrackGeometry.PowderTrenchHalfWidth(0.048f, 0f, 12f, false), 1e-5f);
            Assert.AreEqual(0f, TrackGeometry.PowderWallHeight(0f, 12f), 1e-5f);
            Assert.AreEqual(0f, SnowSprayPhysics.FaceShotIntensity(14f, 0.9f, 0.9f, 0f, 0f, 0f), 1e-5f);
            Assert.AreEqual(0f, SnowSprayPhysics.BootBreakRate(8f, 0f, 0f), 1e-5f);
        }

        [Test]
        public void PlaningRiderSinksMuchLessAtSpeedButNeverZero()
        {
            float pack = SnowConditions.PackDepth(1f, 0.5f);
            float w = SkiPhysics.DefaultSkiWidth;
            float slow = SkiPhysics.PowderTargetSink(pack, 3f, w, 0f, 0f);
            float mid = SkiPhysics.PowderTargetSink(pack, 12f, w, 0f, 0f);
            float fast = SkiPhysics.PowderTargetSink(pack, 20f, w, 0f, 0f);
            Assert.Less(fast, slow * 0.4f);
            Assert.Less(mid, slow * 0.45f);
            Assert.Greater(fast, 0f);
            Assert.Greater(SkiPhysics.PowderDragScale(20f, 1f), 1f, "powder still drags more than groomed at speed");
        }

        [Test]
        public void RiderSinksDeepWhenStoppedAndPlanesHigherAtSpeed()
        {
            float pack = SnowConditions.PackDepth(1f, 0.5f);
            float stopped = SkiPhysics.PowderTargetSink(pack, 0f, SkiPhysics.DefaultSkiWidth, 0f, 0f);
            float medium = SkiPhysics.PowderTargetSink(pack, 10f, SkiPhysics.DefaultSkiWidth, 0f, 0f);
            float fast = SkiPhysics.PowderTargetSink(pack, 22f, SkiPhysics.DefaultSkiWidth, 0f, 0f);

            // Thigh-deep stopped, knee-deep cruising, shin-deep planing (skis still under snow).
            Assert.Greater(stopped, 0.55f);
            Assert.Less(medium, stopped);
            Assert.Less(fast, medium);
            Assert.Greater(fast, 0.10f, "never zero: skis still ride in the snow");
        }

        [Test]
        public void WiderSkisAndSnowboardsFloatHigherThanNarrowSkis()
        {
            float pack = SnowConditions.PackDepth(1f, 0.5f);
            float narrow = SkiPhysics.PowderTargetSink(pack, 10f, 0.068f, 0f, 0f);
            float standard = SkiPhysics.PowderTargetSink(pack, 10f, SkiPhysics.DefaultSkiWidth, 0f, 0f);
            float fatSki = SkiPhysics.PowderTargetSink(pack, 10f, 0.128f, 0f, 0f);
            float board = SkiPhysics.PowderTargetSink(pack, 10f, SkiSettings.Snowboard().skiWidth, 0f, 0f);

            Assert.Greater(narrow, standard);
            Assert.Less(fatSki, standard);
            Assert.Less(board, fatSki);
        }

        [Test]
        public void TurnsAndBrakingPushRiderDeeperIntoPowder()
        {
            float pack = SnowConditions.PackDepth(1f, 0.5f);
            float straight = SkiPhysics.PowderTargetSink(pack, 12f, SkiPhysics.DefaultSkiWidth, 0f, 0f);
            float pressure = SkiPhysics.PowderTurnPressure(12f, 45f, 0.85f);
            float turning = SkiPhysics.PowderTargetSink(pack, 12f, SkiPhysics.DefaultSkiWidth, pressure, 0f);
            float braking = SkiPhysics.PowderTargetSink(pack, 12f, SkiPhysics.DefaultSkiWidth, 0f, 1f);

            Assert.Greater(turning, straight + 0.06f);
            Assert.Greater(braking, straight + 0.06f);
        }

        [Test]
        public void PowderSinkBouncesUpOnTurnReboundAndCushionsLandings()
        {
            var sink = new PowderSink();
            for (int i = 0; i < 80; i++) sink.Step(0.36f, PowderSink.MaxSink, true, Dt);
            Assert.AreEqual(0.36f, sink.Depth, 0.03f);

            // Releasing a loaded turn springs upward (float-up bounce rhythm).
            sink.Rebound(0.9f);
            float minDepth = sink.Depth;
            for (int i = 0; i < 20; i++)
            {
                sink.Step(0.30f, PowderSink.MaxSink, true, Dt);
                minDepth = Mathf.Min(minDepth, sink.Depth);
            }
            Assert.Less(minDepth, 0.25f);

            // Landing drives deeper than equilibrium before rebounding back up.
            var landing = new PowderSink();
            landing.Hit(9f, 1f);
            float maxDepth = 0f;
            for (int i = 0; i < 25; i++)
            {
                landing.Step(0.24f, PowderSink.MaxSink, true, Dt);
                maxDepth = Mathf.Max(maxDepth, landing.Depth);
            }
            Assert.Greater(maxDepth, 0.30f);

            // Airborne clears back to zero smoothly, and large dt stays finite and clamped.
            for (int i = 0; i < 30; i++) landing.Step(0f, PowderSink.MaxSink, false, Dt);
            Assert.AreEqual(0f, landing.Depth, 1e-4f);
            landing.Step(0.5f, PowderSink.MaxSink, true, 0.5f);
            Assert.IsFalse(float.IsNaN(landing.Depth));
            Assert.GreaterOrEqual(landing.Depth, 0f);
            Assert.LessOrEqual(landing.Depth, PowderSink.MaxSink);
        }

        [Test]
        public void FlatPowderBleedsSpeedAndReducesPolingWhileFallLinePlanes()
        {
            var s = new SkiSettings();
            var groomed = SnowConditions.At(1f, 0f, 0f, 0.5f);
            var powder = SnowConditions.At(0f, 1f, 0f, 0.5f);

            float vGroomed = 8f, vFlatPow = 8f;
            var sink = new PowderSink { Depth = 0.35f };
            for (int i = 0; i < 120; i++)
            {
                vGroomed = SkiPhysics.ApplyResistance(vGroomed, s.snowFriction * groomed.Friction, 9.81f, s.dragUpright, 0f, Dt);

                float target = SkiPhysics.PowderTargetSink(powder.Depth, vFlatPow, s.skiWidth, 0f, 0f);
                sink.Step(target, PowderSink.MaxSink, true, Dt);
                float extra = SkiPhysics.PowderSinkDecel(vFlatPow, sink.Depth, 1f);
                vFlatPow = SkiPhysics.ApplyResistance(vFlatPow, s.snowFriction * powder.Friction * SkiPhysics.PowderDragScale(vFlatPow, 1f, s.skiWidth),
                                                      9.81f, s.dragUpright, extra, Dt);
                vFlatPow = SnowConditions.Plough(vFlatPow, powder.Plough * SkiPhysics.PowderPloughScale(vFlatPow, 1f, s.skiWidth), Dt);
            }

            Assert.Less(vFlatPow, vGroomed * 0.45f, "Flat powder should slow dramatically compared to groomed snow.");
            Assert.Less(SkiPhysics.PowderPushScale(0.5f, 1f), 0.5f, "Poling in knee/thigh-deep flat powder should be sluggish.");

            // On a 28-degree fall-line, gravity overcomes drag and sustains planing speed.
            float vSteep = 4f;
            float slopeAccel = 9.81f * Mathf.Sin(28f * Mathf.Deg2Rad);
            float normalAccel = 9.81f * Mathf.Cos(28f * Mathf.Deg2Rad);
            var steepSink = new PowderSink { Depth = 0.5f };
            for (int i = 0; i < 250; i++)
            {
                vSteep += slopeAccel * Dt;
                float target = SkiPhysics.PowderTargetSink(powder.Depth, vSteep, s.skiWidth, 0f, 0f);
                steepSink.Step(target, PowderSink.MaxSink, true, Dt);
                float extra = SkiPhysics.PowderSinkDecel(vSteep, steepSink.Depth, 1f);
                vSteep = SkiPhysics.ApplyResistance(vSteep, s.snowFriction * powder.Friction * SkiPhysics.PowderDragScale(vSteep, 1f, s.skiWidth),
                                                    normalAccel, s.dragUpright, extra, Dt);
                vSteep = SnowConditions.Plough(vSteep, powder.Plough * SkiPhysics.PowderPloughScale(vSteep, 1f, s.skiWidth), Dt);
            }
            Assert.Greater(vSteep, 11f, "A steep fall-line in powder should build and hold planing speed.");
            Assert.Less(steepSink.Depth, 0.42f, "Planing down a fall-line should rise clearly higher than stopped depth.");
        }

        [Test]
        public void GroundContactWidensToleranceOnlyInPowder()
        {
            Assert.AreEqual(GroundContact.Touch(MoveKind.Ski), GroundContact.Touch(MoveKind.Ski, 0f), 1e-5f);
            Assert.Greater(GroundContact.Touch(MoveKind.Ski, 1f), GroundContact.Touch(MoveKind.Ski));
            Assert.Greater(GroundContact.Bridge(MoveKind.Ski, 1f), GroundContact.Bridge(MoveKind.Ski));

            // A 6 cm facet dip past BridgeTime drops contact on hardpack but stays stable in deep powder.
            Assert.IsFalse(GroundContact.Counts(MoveKind.Ski, 0.06f, 0.1f, 0.2f, true, false, 0f));
            Assert.IsTrue(GroundContact.Counts(MoveKind.Ski, 0.06f, 0.1f, 0.2f, true, false, 1f));
        }

        [Test]
        public void PowderTrenchesAreWiderAtSlowSpeedWithWallsAndDeepShading()
        {
            float slowWidth = TrackGeometry.PowderTrenchHalfWidth(0.048f, 0.52f, 2f, false);
            float fastWidth = TrackGeometry.PowderTrenchHalfWidth(0.048f, 0.20f, 18f, false);
            Assert.Greater(slowWidth, fastWidth);
            Assert.Greater(fastWidth, 0.10f);

            float wall = TrackGeometry.PowderWallHeight(0.45f, 6f);
            Assert.Greater(wall, 0.08f);
            Assert.Greater(TrackGeometry.GrooveDepth(0.35f, 1f, 0.45f), TrackGeometry.GrooveDepth(0.35f, 1f, 0f));
        }

        [Test]
        public void DeepPowderGeneratesBootBreakFaceShotsAndHangingCloud()
        {
            var surface = SnowSprayPhysics.Evaluate(12f, 0.7f, 0.7f, 2f, 0f, 1f, 0.9f, 0f);
            var sunk = SnowSprayPhysics.Evaluate(12f, 0.7f, 0.7f, 2f, 0f, 1f, 0.9f, 0f, 0.38f);
            Assert.Greater(sunk.CloudRate, surface.CloudRate * 1.4f);
            Assert.Greater(sunk.UpwardSpeed, surface.UpwardSpeed * 1.3f);
            Assert.Greater(sunk.SprayRate, surface.SprayRate);

            float turnFaceShot = SnowSprayPhysics.FaceShotIntensity(12f, 0.85f, 0.8f, 0f, 0.32f, 0.9f);
            float straightFaceShot = SnowSprayPhysics.FaceShotIntensity(12f, 0f, 0f, 0f, 0.32f, 0.9f);
            Assert.Greater(turnFaceShot, 0.40f);
            Assert.AreEqual(0f, straightFaceShot, 1e-5f);

            Assert.Greater(SnowSprayPhysics.BootBreakRate(1.5f, 0.42f, 0.85f), 5f);
        }

        [Test]
        public void PowderAudioSoundsDeeperAndMoreMuffledWhenSunk()
        {
            RiderAudio.PowderAudioProfile(12f, 0f, 0f, 0.2f, 0.1f, 1f, out float lightVol, out float lightPitch, out float lightHz);
            RiderAudio.PowderAudioProfile(12f, 0.42f, 1f, 0.2f, 0.1f, 1f, out float deepVol, out float deepPitch, out float deepHz);
            RiderAudio.PowderAudioProfile(12f, 0.42f, 1f, 0.9f, 0.5f, 1f, out float turnVol, out _, out _);

            Assert.Less(deepPitch, lightPitch - 0.15f);
            Assert.Less(deepHz, lightHz * 0.5f);
            Assert.Greater(deepVol, lightVol);
            Assert.Greater(turnVol, deepVol);
        }

        [Test]
        public void CrashBuryDepthAndWalkSinkScaleWithPowder()
        {
            float slowBury = SkiPhysics.CrashBuryDepth(1f, 3f);
            float fastBury = SkiPhysics.CrashBuryDepth(1f, 16f);
            Assert.Greater(slowBury, 0.15f);
            Assert.Greater(fastBury, slowBury);
            Assert.LessOrEqual(fastBury, 0.30f);

            float pack = SnowConditions.PackDepth(1f, 0.5f);
            float walkSink = SkiPhysics.PowderWalkSink(pack, 1.5f);
            Assert.Greater(walkSink, 0.22f);
            Assert.Less(walkSink, 0.45f);
        }

        [Test]
        public void TrenchProfileHasFlatFloorSteepWallAndBermCrest()
        {
            const float rim = 0.3f;
            Assert.AreEqual(TrackGeometry.TrenchCols, TrackGeometry.TrenchU.Length);
            Assert.AreEqual(TrackGeometry.TrenchCols, TrackGeometry.TrenchH.Length);
            Assert.AreEqual(0f, TrackGeometry.TrenchProfileHeight(0f, rim), 1e-5f);
            Assert.AreEqual(0f, TrackGeometry.TrenchProfileHeight(0.39f, rim), 1e-5f);
            Assert.AreEqual(rim, TrackGeometry.TrenchProfileHeight(0.68f, rim), 1e-5f);
            Assert.AreEqual(rim, TrackGeometry.TrenchProfileHeight(-0.68f, rim), 1e-5f);
            Assert.AreEqual(0f, TrackGeometry.TrenchProfileHeight(1f, rim), 1e-5f);
            // The wall climbs more than half the berm over a few percent of the width: steep.
            float wallRise = TrackGeometry.TrenchProfileHeight(0.56f, rim) - TrackGeometry.TrenchProfileHeight(0.40f, rim);
            Assert.Greater(wallRise, 0.5f * rim);
            // Columns are ordered left to right and symmetric.
            for (int c = 1; c < TrackGeometry.TrenchCols; c++) Assert.Greater(TrackGeometry.TrenchU[c], TrackGeometry.TrenchU[c - 1]);
            for (int c = 0; c < TrackGeometry.TrenchCols; c++)
                Assert.AreEqual(TrackGeometry.TrenchH[c], TrackGeometry.TrenchH[TrackGeometry.TrenchCols - 1 - c], 1e-5f);
        }

        [Test]
        public void TrenchTagSeparatesFromGrooveDepthAndRoundTrips()
        {
            Assert.IsFalse(TrackGeometry.IsTrenchTag(TrackGeometry.GrooveDepth(0.05f, 1f, 0.6f)));
            Assert.IsFalse(TrackGeometry.IsTrenchTag(1.15f));
            float tag = TrackGeometry.PackTrench(0.25f);
            Assert.IsTrue(TrackGeometry.IsTrenchTag(tag));
            Assert.AreEqual(0.25f, TrackGeometry.UnpackTrenchRim(tag), 1e-4f);
            Assert.IsTrue(TrackGeometry.IsTrenchTag(TrackGeometry.PackTrench(0f)));
        }

        [Test]
        public void BermsGrowWithSinkAndPileUpOnTheOutsideOfTurns()
        {
            Assert.AreEqual(0f, TrackGeometry.PowderWallHeight(0f, 5f));
            Assert.Greater(TrackGeometry.PowderWallHeight(0.6f, 3f), TrackGeometry.PowderWallHeight(0.3f, 3f));
            Assert.Greater(TrackGeometry.PowderWallHeight(0.6f, 3f), TrackGeometry.PowderWallHeight(0.6f, 20f));
            Assert.LessOrEqual(TrackGeometry.PowderWallHeight(5f, 0f), TrackGeometry.MaxRim);

            // Turning right (positive yaw rate) heaps snow on the left berm.
            float bias = TrackGeometry.TurnBermBias(50f, 12f);
            Assert.Less(bias, -0.3f);
            Assert.Greater(TrackGeometry.BermScale(bias, -1f), TrackGeometry.BermScale(bias, 1f));
            Assert.AreEqual(1f, TrackGeometry.BermScale(0f, 1f), 1e-5f);
            Assert.AreEqual(0f, TrackGeometry.TurnBermBias(50f, 0.5f), 1e-5f);
        }

        [Test]
        public void PostholesAreAsDeepAsTheSinkAndHolesOpenRoundStandingLegs()
        {
            Assert.AreEqual(0f, TrackGeometry.PostholeRim(0f));
            Assert.Greater(TrackGeometry.PostholeRim(0.45f), TrackGeometry.PostholeRim(0.15f));
            Assert.LessOrEqual(TrackGeometry.PostholeRim(2f), 0.32f);
            Assert.Greater(TrackGeometry.PostholeHalfLength(0.4f), TrackGeometry.PostholeHalfWidth(0.4f));
            Assert.Greater(TrackGeometry.StandHoleRadius(0.5f), 0.45f);
        }

        [Test]
        public void VehicleRutsExistOnlyInDeepPowder()
        {
            foreach (var kind in new[] { MoveKind.Car, MoveKind.Atv, MoveKind.Snowmobile, MoveKind.Sled })
            {
                Assert.AreEqual(0f, TrackGeometry.RutSink(kind, 0f), kind.ToString());
                Assert.Greater(TrackGeometry.RutSink(kind, 1f), 0.08f, kind.ToString());
            }
            Assert.Greater(TrackGeometry.RutSink(MoveKind.Car, 1f), TrackGeometry.RutSink(MoveKind.Snowmobile, 1f));
            Assert.AreEqual(0f, TrackGeometry.RutSink(MoveKind.Ski, 1f));
            Assert.Greater(TrackGeometry.RutHalfWidth(0.13f, 0.3f), 0.13f);
            Assert.AreEqual(0.13f, TrackGeometry.RutHalfWidth(0.13f, 0f), 1e-6f);
        }
    }
}
