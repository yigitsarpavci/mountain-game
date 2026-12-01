using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class MovementTests
    {
        [Test]
        public void EdgeEngagesGraduallyAndReleasesFaster()
        {
            float engaged = SkiPhysics.UpdateEdge(0f, 1f, 3.5f, 7f, 0.1f);
            float released = SkiPhysics.UpdateEdge(1f, 0f, 3.5f, 7f, 0.1f);
            Assert.AreEqual(0.35f, engaged, 1e-4f);
            Assert.AreEqual(0.3f, released, 1e-4f);
        }

        [Test]
        public void SkiddingKeepsLessSpeedThanCarving()
        {
            var s = new SkiSettings();
            Assert.AreEqual(s.carveRetention, SkiPhysics.SlipRetention(s, 0.2f), 1e-4f);
            Assert.AreEqual(s.skidRetention, SkiPhysics.SlipRetention(s, -9f), 1e-4f);
        }

        [Test]
        public void LeanFollowsTurnDirectionAndIsLimited()
        {
            Assert.Greater(SkiPhysics.LeanAngle(10f, 40f, 40f), 0f);
            Assert.Less(SkiPhysics.LeanAngle(10f, -40f, 40f), 0f);
            Assert.AreEqual(40f, SkiPhysics.LeanAngle(30f, 140f, 40f), 1e-4f);
        }

        [Test]
        public void CarvingTurnsStayWithinEdgeGrip()
        {
            var s = new SkiSettings();
            Assert.Less(s.carveAccel, s.edgeGrip, "a clean carve must be holdable by the edges");
            for (float speed = 1f; speed <= 35f; speed += 1f)
            {
                float rate = SkiPhysics.GroundTurnRate(s, speed, false);
                Assert.LessOrEqual(speed * rate * Mathf.Deg2Rad, s.carveAccel + 0.01f);
            }
            Assert.Greater(SkiPhysics.GroundTurnRate(s, 20f, true), SkiPhysics.GroundTurnRate(s, 20f, false) * 1.5f);
        }

        [Test]
        public void CarvingSkisAreNotMirrorImages()
        {
            var p = RiderPoser.Compute(new PoseInput { Skiing = true, Edge = 1f, Lean = 48f, CarveL = 0.92f, CarveR = 0.92f });
            Assert.Greater(p.FootR.z - p.FootL.z, 0.15f, "inside ski leads in a right turn");
            Assert.Greater(Mathf.Abs(p.SkiRollL - p.SkiRollR), 3f);
            Assert.Greater(Mathf.Abs(p.SkiBendL - p.SkiBendR), 0.005f);
            Assert.Greater(Vector3.Distance(p.HipL, p.FootL), Vector3.Distance(p.HipR, p.FootR) + 0.05f,
                           "outside leg is long, inside leg is bent");
        }

        [Test]
        public void CarvingPosesKeepBoneLengths([Values(-52f, -25f, 25f, 52f)] float lean, [Values(0f, 1f)] float tuck)
        {
            float carve = lean / RiderPoser.FullCarveLean;
            var p = RiderPoser.Compute(new PoseInput
            {
                Skiing = true, Edge = Mathf.Sign(lean), Lean = lean, CarveL = carve, CarveR = carve, Tuck = tuck
            });
            AssertBones(p.HipL, p.KneeL, p.FootL, RiderPoser.Thigh, RiderPoser.Shin);
            AssertBones(p.HipR, p.KneeR, p.FootR, RiderPoser.Thigh, RiderPoser.Shin);
            AssertBones(p.ShoulderL, p.ElbowL, p.HandL, RiderPoser.UpperArm, RiderPoser.ForeArm);
            AssertBones(p.ShoulderR, p.ElbowR, p.HandR, RiderPoser.UpperArm, RiderPoser.ForeArm);
        }

        [Test]
        public void PoleBendsWhilePushedThenStandsUpAgain([Values(1f / 120f, 1f / 20f)] float dt)
        {
            var spring = new PoleSpring();
            for (float t = 0f; t < 0.3f; t += dt) spring.Step(true, dt);
            Assert.AreEqual(PoleSpring.BentAngle, spring.Angle, 5f);

            for (float t = 0f; t < 3f; t += dt) spring.Step(false, dt);
            Assert.AreEqual(0f, spring.Angle, 0.5f);
        }

        [Test]
        public void FastRiderCannotSkipPastAPole()
        {
            var pole = new Vector3(0f, 0f, 5f);
            Assert.Less(PoleSpring.DistanceToPath(pole, new Vector3(0.2f, 0f, 3f), new Vector3(0.2f, 0f, 7f)), 0.25f);
            Assert.Greater(PoleSpring.DistanceToPath(pole, new Vector3(2f, 0f, 3f), new Vector3(2f, 0f, 7f)), 1.9f);
        }

        [Test]
        public void NightIsDarkerThanDay([Values] Weather weather)
        {
            var day = SkyState.Compose(TimeOfDay.Day, weather);
            var night = SkyState.Compose(TimeOfDay.Night, weather);
            Assert.Less(night.SunIntensity, day.SunIntensity);
            Assert.Less(night.Sky.grayscale, day.Sky.grayscale);
        }

        [Test]
        public void BadWeatherHidesMoreAndSlowsTheSnow()
        {
            var clear = SkyState.Compose(TimeOfDay.Day, Weather.Clear);
            var storm = SkyState.Compose(TimeOfDay.Day, Weather.Blizzard);
            Assert.Less(storm.FogEnd, clear.FogEnd);
            Assert.Greater(storm.SnowPerSecond, clear.SnowPerSecond);
            Assert.Greater(storm.WindSpeed, clear.WindSpeed);
            Assert.Greater(storm.SnowFriction, clear.SnowFriction);
        }

        [Test]
        public void VehiclesClimbASteepSlopeAndHoldWhenParked([Values] bool car)
        {
            var v = car ? VehicleTuning.Car : VehicleTuning.Atv;
            var kind = car ? MoveKind.Car : MoveKind.Atv;
            float uphill = -9.81f * Mathf.Sin(20f * Mathf.Deg2Rad), speed = 0f;      // an ordinary piste
            for (int i = 0; i < 250; i++) speed = VehiclePhysics.StepSpeed(v, speed, 1f, uphill, 0.02f, kind);
            Assert.That(speed, Is.InRange(3f, v.MaxSpeed * 0.6f), "it gets up, well short of its speed on the flat");

            float parked = 0f;
            for (int i = 0; i < 250; i++) parked = VehiclePhysics.StepSpeed(v, parked, 0f, uphill, 0.02f);
            Assert.AreEqual(0f, parked, 1e-4f);
        }

        [Test]
        public void VehiclesBrakeBeforeReversingAndSteerOnlyWhenRolling()
        {
            var v = VehicleTuning.Atv;
            float speed = 10f;
            speed = VehiclePhysics.StepSpeed(v, speed, -1f, 0f, 0.1f);
            Assert.That(speed, Is.InRange(9f, 9.6f), "brakes bite, as hard as snow allows");
            for (int i = 0; i < 300; i++) speed = VehiclePhysics.StepSpeed(v, speed, -1f, 0f, 0.02f);
            Assert.That(speed, Is.InRange(-v.MaxReverse - 0.2f, -2f));

            Assert.AreEqual(0f, VehiclePhysics.TurnRate(v, 0f, 1f));
            Assert.Greater(VehiclePhysics.TurnRate(v, 8f, 1f), 0f);
            Assert.Less(VehiclePhysics.TurnRate(v, -4f, 1f), 0f);
        }

        [Test]
        public void PolesComeOutOnSteepPitchesWithoutFlickering()
        {
            Assert.IsFalse(WalkMode.ShouldClimb(false, 15f));
            Assert.IsTrue(WalkMode.ShouldClimb(false, 20f));
            Assert.IsTrue(WalkMode.ShouldClimb(true, 15f));
            Assert.IsFalse(WalkMode.ShouldClimb(true, 8f));
        }

        [Test]
        public void ClimbingPoseKeepsBoneLengthsAndPlantsPoles([Values(0.3f, 1f)] float climb)
        {
            for (float phase = 0f; phase < 6.28f; phase += 0.5f)
            {
                var p = RiderPoser.Compute(new PoseInput { Climb = climb, Walk = 1f, WalkPhase = phase });
                AssertBones(p.HipL, p.KneeL, p.FootL, RiderPoser.Thigh, RiderPoser.Shin);
                AssertBones(p.HipR, p.KneeR, p.FootR, RiderPoser.Thigh, RiderPoser.Shin);
                AssertBones(p.ShoulderL, p.ElbowL, p.HandL, RiderPoser.UpperArm, RiderPoser.ForeArm);
                AssertBones(p.ShoulderR, p.ElbowR, p.HandR, RiderPoser.UpperArm, RiderPoser.ForeArm);
                if (climb >= 1f) Assert.Less(Mathf.Min(p.PoleTipL.y, p.PoleTipR.y), 0.05f, "one pole is always planted");
            }
        }

        [Test]
        public void SeatedAndSnowboardPosesKeepBoneLengths(
            [Values] bool atv, [Values(-50f, 0f, 50f)] float lean, [Values(0f, 1f)] float tuck, [Values(0f, 1f)] float air)
        {
            for (float phase = 0f; phase < 1f; phase += 0.25f)
            {
                var p = RiderPoser.Compute(new PoseInput
                {
                    Atv = atv, Board = !atv, Lean = lean, Edge = lean / 50f, Tuck = tuck, Air = air, Grab = air,
                    Push = phase > 0.4f ? 1f : 0f, PushPhase = phase
                });
                AssertBones(p.HipL, p.KneeL, p.FootL, RiderPoser.Thigh, RiderPoser.Shin);
                AssertBones(p.HipR, p.KneeR, p.FootR, RiderPoser.Thigh, RiderPoser.Shin);
                AssertBones(p.ShoulderL, p.ElbowL, p.HandL, RiderPoser.UpperArm, RiderPoser.ForeArm);
                AssertBones(p.ShoulderR, p.ElbowR, p.HandR, RiderPoser.UpperArm, RiderPoser.ForeArm);
            }
        }

        [Test]
        public void SnowboarderStandsSidewaysWithLeftFootForward()
        {
            var p = RiderPoser.Compute(new PoseInput { Board = true });
            Assert.Greater(p.FootL.z - p.FootR.z, 0.4f);
            Assert.Greater(p.Gaze.z, 0.5f, "looks where they are going");
        }

        [Test]
        public void FloodlightsStandBesideTheRunsAndLightThem()
        {
            var posts = PisteLighting.Posts();
            Assert.Greater(posts.Count, 100);
            foreach (var (foot, aim) in posts)
            {
                MountainShape.PisteAt(foot.x, foot.z, out float onRun);
                Assert.Less(Vector3.Distance(foot, aim), PisteLighting.Reach);
                Assert.AreEqual(MountainShape.Height(foot.x, foot.z), foot.y, 0.01f);
            }
            Assert.AreEqual(1f, PisteLighting.Falloff(0f), 1e-4f);
            Assert.AreEqual(0f, PisteLighting.Falloff(PisteLighting.Reach), 1e-4f);
        }

        [Test]
        public void CarryingGearHoldsTheRightHandStill()
        {
            var a = RiderPoser.Compute(new PoseInput { Walk = 1f, WalkPhase = 1.2f, HandCarry = 1f });
            var b = RiderPoser.Compute(new PoseInput { Walk = 1f, WalkPhase = 4.4f, HandCarry = 1f });
            Assert.Less(Vector3.Distance(a.HandR, b.HandR), 0.03f);
            Assert.Greater(Vector3.Distance(a.HandL, b.HandL), 0.1f, "the free arm still swings");
        }

        [Test]
        public void HalfpipeHasAFlatFloorSteepeningWallsAndAGentleOutside()
        {
            Assert.AreEqual(0f, MountainShape.PipeProfile(0f));
            Assert.AreEqual(0f, MountainShape.PipeProfile(MountainShape.PipeFloor));
            Assert.AreEqual(MountainShape.PipeDepth, MountainShape.PipeProfile(MountainShape.PipeLip), 1e-3f);
            Assert.AreEqual(MountainShape.PipeProfile(-9f), MountainShape.PipeProfile(9f), 1e-4f);
            Assert.Greater(MountainShape.PipeProfile(11f) - MountainShape.PipeProfile(10f),
                           MountainShape.PipeProfile(7f) - MountainShape.PipeProfile(6f));
            for (float u = 0f; u < 25f; u += 0.25f)
                Assert.Less(Mathf.Abs(MountainShape.PipeProfile(u + 0.25f) - MountainShape.PipeProfile(u)) / 0.25f, 1.35f,
                            "never so steep that the rider cannot stand");
        }

        [Test]
        public void EveryRailStandsAboveTheSnowAndRunsDownhill([Values(0, 1, 2, 3, 4)] int index)
        {
            var path = RailLayout.Path(index);
            Assert.Greater(path.PointAt(0f).y, path.PointAt(path.Length).y);
            for (float s = 0f; s <= path.Length; s += 0.5f)
            {
                var p = path.PointAt(s);
                Assert.That(p.y - MountainShape.Height(p.x, p.z), Is.InRange(0.2f, 1.25f), $"at {s:0.0} m");
            }
        }

        [Test]
        public void RailIsCaughtOnlyWhenOnTopAndMovingAlongIt()
        {
            var path = RailLayout.Path(0);
            var on = path.PointAt(2f);
            var along = path.DirectionAt(2f) * 8f;
            Assert.NotNull(GrindState.TryCatch(path, RailKind.Straight, on + Vector3.down * 0.1f, along), "skis just short of the top still catch");
            Assert.IsNull(GrindState.TryCatch(path, RailKind.Straight, on + Vector3.down * 0.4f, along), "no magnet from the snow beside it");
            Assert.NotNull(GrindState.TryCatch(path, RailKind.Straight, on + Vector3.up * 0.3f, along), "lands from a jump");
            var across = Vector3.Cross(Vector3.up, along);
            Assert.IsNull(GrindState.TryCatch(path, RailKind.Straight, on + across.normalized * 1.5f, along), "beside it");
            Assert.IsNull(GrindState.TryCatch(path, RailKind.Straight, on, across), "crossing it");
            Assert.IsNull(GrindState.TryCatch(path, RailKind.Straight, on + Vector3.up * 2f, along), "far above it");
        }

        [Test]
        public void GrindingSlidesToTheEndAndScoresMoreSideways()
        {
            var path = RailLayout.Path(2);
            var grind = GrindState.TryCatch(path, RailKind.Down, path.PointAt(1f), path.DirectionAt(1f) * 8f);
            for (int i = 0; i < 400 && !grind.Finished; i++) grind.Step(path.DirectionAt(grind.Along), 0.02f);
            Assert.IsTrue(grind.Finished);
            Assert.Greater(grind.Distance, path.Length - 2f);
            Assert.Greater(GrindState.Score(RailKind.Down, 15f, 90f).Points, GrindState.Score(RailKind.Down, 15f, 5f).Points);
            Assert.AreEqual(0, GrindState.Score(RailKind.Down, 1f, 90f).Points);
        }

        [Test]
        public void SkisGoAcrossThinRailsButMayRideABoxStraight()
        {
            Assert.IsTrue(RailLayout.SkisMustTurnAcross(RailKind.Straight));
            Assert.IsFalse(RailLayout.SkisMustTurnAcross(RailKind.Box));
            Assert.AreEqual("Düz ray slayt", GrindState.Score(RailKind.Straight, 10f, 90f, true).Name);
        }

        [Test]
        public void BrakingBuildsGraduallyAndBitesHarderAtSpeed()
        {
            var s = new SkiSettings();
            Assert.Less(SkiPhysics.BrakeDeceleration(s, 0.3f, 12f), SkiPhysics.BrakeDeceleration(s, 1f, 12f) * 0.15f);
            Assert.Greater(SkiPhysics.BrakeDeceleration(s, 1f, 20f), SkiPhysics.BrakeDeceleration(s, 1f, 5f));
            Assert.AreEqual(0f, SkiPhysics.HockeyShare(1f), "a plough when slow");
            Assert.AreEqual(1f, SkiPhysics.HockeyShare(12f), "sideways at speed");
        }

        [Test]
        public void HockeyStopAndRailSlidePosesAreBuiltCorrectly(
            [Values(-1f, -0.4f, 0.4f, 1f)] float side, [Values] bool board, [Values] bool rail)
        {
            if (rail && board) Assert.Pass("rail slide pose is for skis");
            var p = RiderPoser.Compute(new PoseInput
            {
                Skiing = !board, Board = board, BrakeTurn = rail ? 0f : side, RailAcross = rail ? side : 0f
            });
            AssertBones(p.HipL, p.KneeL, p.FootL, RiderPoser.Thigh, RiderPoser.Shin);
            AssertBones(p.HipR, p.KneeR, p.FootR, RiderPoser.Thigh, RiderPoser.Shin);
            AssertBones(p.ShoulderL, p.ElbowL, p.HandL, RiderPoser.UpperArm, RiderPoser.ForeArm);
            AssertBones(p.ShoulderR, p.ElbowR, p.HandR, RiderPoser.UpperArm, RiderPoser.ForeArm);
            if (!rail && !board && Mathf.Abs(side) == 1f)
            {
                Assert.Greater(Mathf.Abs(p.SkiYawL), 65f, "skis nearly square to travel");
                Assert.Less(Mathf.Abs(p.SkiYawL - p.SkiYawR), 8f, "and parallel, not a wedge");
            }
            if (rail && Mathf.Abs(side) == 1f) Assert.Greater(p.FootR.x - p.FootL.x, 0.6f, "feet spread along the rail");
        }

        [Test]
        public void SnowmobileIsQuickestAndSlidesTheMost()
        {
            Assert.Greater(VehicleTuning.Snowmobile.MaxSpeed, VehicleTuning.Car.MaxSpeed);
            Assert.Less(VehicleTuning.Snowmobile.Grip, VehicleTuning.Car.Grip);
            Assert.AreEqual(VehicleTuning.Snowmobile.MaxSpeed, VehicleTuning.For(MoveKind.Snowmobile).MaxSpeed);
        }

        [Test]
        public void TheWingAlwaysSinksFliesSlowerFlaredAndFasterDiving()
        {
            var heading = Vector3.forward;
            float Speed(float control, out float vertical)
            {
                var v = new Vector3(0f, 4f, 12f);
                for (int i = 0; i < 300; i++) v = GlidePhysics.Step(v, heading, control, 0.02f);
                vertical = v.y;
                return new Vector2(v.x, v.z).magnitude;
            }
            float dive = Speed(1f, out float diveSink), trim = Speed(0f, out float trimSink), flare = Speed(-1f, out float flareSink);
            Assert.Greater(dive, trim);
            Assert.Greater(trim, flare);
            Assert.Less(diveSink, trimSink);
            Assert.Less(trimSink, flareSink);
            Assert.Less(flareSink, 0f, "even flared it never climbs");
        }

        [Test]
        public void AFallKeepsBonesWholeAndEndsStanding([Values(-1f, 1f)] float side)
        {
            // Caught sideways at speed, to one side or the other.
            var start = FallTests.Start(FallCause.CaughtEdge, 9f, seed: 7);
            start.YawRate = side * 120f;
            var fall = FallTests.Begin(start, new FallTests.Slope(0f));
            float lowestChest = 99f;
            var p = fall.Pose(1f);
            for (int n = 0; n < 1500 && fall.Active; n++)
            {
                fall.Step(0.02f);
                p = fall.Pose(1f);
                AssertBones(p.HipL, p.KneeL, p.FootL, RiderPoser.Thigh, RiderPoser.Shin);
                AssertBones(p.HipR, p.KneeR, p.FootR, RiderPoser.Thigh, RiderPoser.Shin);
                AssertBones(p.ShoulderL, p.ElbowL, p.HandL, RiderPoser.UpperArm, RiderPoser.ForeArm);
                AssertBones(p.ShoulderR, p.ElbowR, p.HandR, RiderPoser.UpperArm, RiderPoser.ForeArm);
                Assert.Greater(p.Head.y, 0.05f, "head stays above the snow");
                lowestChest = Mathf.Min(lowestChest, p.Chest.y);
            }
            Assert.IsFalse(fall.Active, "the fall comes to an end");
            Assert.Less(lowestChest, 0.45f, "lying down mid-fall");
            Assert.Greater(p.Hip.y - fall.Root.y, 0.9f, "back on the feet");
        }

        [Test]
        public void SledgeIsSlowerToTurnThanSkisAndHorseSitsHigh()
        {
            Assert.Less(SkiSettings.Sled().turnRateSlow, new SkiSettings().turnRateSlow);
            Assert.AreEqual(0f, SkiSettings.Sled().jumpSpeed);
            var rider = RiderPoser.Compute(new PoseInput { Mounted = true });
            Assert.Greater(rider.Hip.y, 1.5f);
            AssertBones(rider.HipL, rider.KneeL, rider.FootL, RiderPoser.Thigh, RiderPoser.Shin);
            var sledger = RiderPoser.Compute(new PoseInput { Sledging = true });
            Assert.Less(sledger.Hip.y, 0.6f);
            AssertBones(sledger.HipR, sledger.KneeR, sledger.FootR, RiderPoser.Thigh, RiderPoser.Shin);
        }

        [Test]
        public void NothingRunsAwayDownhill()
        {
            foreach (var v in new[] { VehicleTuning.Atv, VehicleTuning.Car, VehicleTuning.Snowmobile, VehicleTuning.Horse })
            {
                float speed = 0f;
                for (int i = 0; i < 1000; i++) speed = VehiclePhysics.StepSpeed(v, speed, 1f, 4.5f, 0.02f);
                Assert.LessOrEqual(speed, v.MaxSpeed * 1.15f + 0.3f);
            }
        }

        [Test]
        public void HorseWorksUpThroughItsGaitsAndStopsWhenAsked()
        {
            float speed = 0f, urged = 0f;
            var seen = new System.Collections.Generic.HashSet<Gait>();
            for (int i = 0; i < 500; i++)
            {
                urged += 0.02f;
                speed = HorseMotion.StepSpeed(speed, HorseMotion.Wanted(true, false, urged, 0f), false, 0.02f);
                seen.Add(HorseMotion.GaitAt(speed));
            }
            CollectionAssert.IsSubsetOf(new[] { Gait.Walk, Gait.Trot, Gait.Canter }, seen);
            Assert.AreEqual(HorseMotion.CanterSpeed, speed, 0.1f, "the gallop must be asked for");
            for (int i = 0; i < 250; i++) speed = HorseMotion.StepSpeed(speed, HorseMotion.Wanted(true, true, 9f, 0f), false, 0.02f);
            Assert.AreEqual(HorseMotion.GallopSpeed, speed, 0.1f);
            for (int i = 0; i < 100; i++) speed = HorseMotion.StepSpeed(speed, 0f, true, 0.02f);
            Assert.Less(speed, 0.3f);
            Assert.Less(HorseMotion.Wanted(true, true, 9f, 0.4f), HorseMotion.GallopSpeed, "slower uphill");
            Assert.Greater(HorseMotion.TurnRate(1f), HorseMotion.TurnRate(11f));
        }

        [Test]
        public void HoovesStayPlantedWhileBearingWeightAndLiftToStep([Values] Gait gait)
        {
            if (gait == Gait.Halt) return;
            float duty = HorseVisual.Duty(gait), previous = HorseVisual.HoofPath(0f, duty).x;
            for (float t = 0.01f; t < duty; t += 0.01f)
            {
                var p = HorseVisual.HoofPath(t, duty);
                Assert.AreEqual(0f, p.y, 1e-5f, "on the ground");
                // It moves back exactly as fast as the body moves on: no skating.
                Assert.AreEqual(-0.01f, p.x - previous, 1e-3f);
                previous = p.x;
            }
            Assert.Greater(HorseVisual.HoofPath(duty + (1f - duty) * 0.5f, duty).y, 0.9f);
            var beats = new System.Collections.Generic.HashSet<float>();
            for (int leg = 0; leg < 4; leg++) beats.Add(HorseVisual.LandsAt(gait, leg));
            Assert.AreEqual(gait == Gait.Walk || gait == Gait.Gallop ? 4 : gait == Gait.Trot ? 2 : 3, beats.Count);
        }

        [Test]
        public void DivingTheWingComesDownFasterThanTheMountainFallsAway()
        {
            var (forward, sink) = GlidePhysics.Trim(1f);
            Assert.Greater(sink / forward, ZirveMap.Gradient * 1.25f, "so you can always land");
            var (slow, gentle) = GlidePhysics.Trim(-1f);
            Assert.Less(gentle / slow, ZirveMap.Gradient, "flared it floats along the slope");
        }

        [Test]
        public void SittingDownPassesSmoothlyFromStandingToSeated()
        {
            var last = RiderPoser.Compute(new PoseInput());
            for (int i = 1; i <= 20; i++)
            {
                var next = RiderPoser.Compute(new PoseInput { Sit = i / 20f });
                Assert.Less(Vector3.Distance(last.Hip, next.Hip), 0.09f, "no jump on the way down");
                Assert.LessOrEqual(next.Hip.y, last.Hip.y + 1e-4f, "the hips only go down");
                last = next;
            }
            Assert.AreEqual(RiderPoser.SeatHeight + 0.1f, last.Hip.y, 1e-3f);
        }

        [Test]
        public void TheRopeTowsRopeRunsBesideTheBodyAndInTheHands()
        {
            var pose = RiderPoser.Compute(new PoseInput { Skiing = true, Rope = 1f });
            Assert.Greater(LiftLayout.RopeBeside, 0.3f, "clear of the jacket and hips");
            Assert.AreEqual(-LiftLayout.RopeBeside, pose.HandL.x, 0.07f, "the leading hand is on the rope");
            var side = LiftLayout.BesideRope(LiftKind.RopeTow, Vector3.forward);
            Assert.AreEqual(LiftLayout.RopeBeside, side.x, 1e-4f, "the passenger is to the right of the rope");
            Assert.AreEqual(Vector3.zero, LiftLayout.BesideRope(LiftKind.TBar, Vector3.forward));
        }

        [Test]
        public void DragLiftPassengersStandUprightOnTheirSkis()
        {
            var seated = RiderPoser.Compute(new PoseInput { Sit = 1f, Chair = true, Skiing = true });
            Assert.Less(seated.HipL.y - seated.KneeL.y, 0.12f, "chairlift riders remain seated");

            foreach (bool platter in new[] { false, true })
            foreach (float uphill in new[] { 0f, 16f, 20f })
            foreach (float dragSide in platter ? new[] { 0f } : new[] { -1f, 0f, 1f })
            {
                var p = RiderPoser.Compute(new PoseInput
                {
                    Skiing = true, Drag = 1f, Platter = platter, Uphill = uphill, DragSide = dragSide
                });
                string label = $"{(platter ? "platter" : "tbar")} uphill={uphill} side={dragSide}";
                AssertBones(p.HipL, p.KneeL, p.FootL, RiderPoser.Thigh, RiderPoser.Shin);
                AssertBones(p.HipR, p.KneeR, p.FootR, RiderPoser.Thigh, RiderPoser.Shin);
                AssertBones(p.ShoulderL, p.ElbowL, p.HandL, RiderPoser.UpperArm, RiderPoser.ForeArm);
                AssertBones(p.ShoulderR, p.ElbowR, p.HandR, RiderPoser.UpperArm, RiderPoser.ForeArm);
                Assert.AreEqual(RiderPoser.AnkleHeight, p.FootL.y, 1e-4f, label + " left ski on snow");
                Assert.AreEqual(RiderPoser.AnkleHeight, p.FootR.y, 1e-4f, label + " right ski on snow");
                Assert.AreEqual(0f, p.SkiYawL, 1e-4f, label);
                Assert.AreEqual(0f, p.SkiRollL, 1e-4f, label);

                // In world space (undoing the uphill slope tilt of the skis), hips stay clearly above knees.
                var slope = Quaternion.Euler(-uphill, 0f, 0f);
                var hip = slope * p.Hip;
                var chest = slope * p.Chest;
                var hipL = slope * p.HipL;
                var kneeL = slope * p.KneeL;
                var hipR = slope * p.HipR;
                var kneeR = slope * p.KneeR;
                Assert.Greater(hipL.y - kneeL.y, 0.35f, label + " left hip clearly above knee");
                Assert.Greater(hipR.y - kneeR.y, 0.35f, label + " right hip clearly above knee");
                Assert.Greater(hip.y, seated.Hip.y + 0.35f, label + " standing far higher than seated");

                float bendL = Vector3.Angle(p.KneeL - p.HipL, p.FootL - p.KneeL);
                float bendR = Vector3.Angle(p.KneeR - p.HipR, p.FootR - p.KneeR);
                Assert.Less(bendL, 42f, label + " small left knee bend");
                Assert.Less(bendR, 42f, label + " small right knee bend");

                var spine = chest - hip;
                Assert.That(Vector3.Angle(Vector3.up, spine), Is.InRange(4f, 18f), label + " slight torso lean");
                Assert.Greater(spine.z, 0f, label + " leaning slightly forward with the pull");
            }

            // Small bump bobbing keeps the rider standing and preserves bone lengths.
            var bump = RiderPoser.Compute(new PoseInput { Skiing = true, Drag = 1f, Compress = 0.04f });
            Assert.Greater(bump.HipL.y - bump.KneeL.y, 0.35f, "still standing over a bump");
            Assert.Less(Vector3.Angle(bump.KneeL - bump.HipL, bump.FootL - bump.KneeL), 55f, "soft knee flex over a bump");
            AssertBones(bump.HipL, bump.KneeL, bump.FootL, RiderPoser.Thigh, RiderPoser.Shin);

            var tbar = RiderPoser.Compute(new PoseInput { Skiing = true, Drag = 1f });
            var platterPose = RiderPoser.Compute(new PoseInput { Skiing = true, Drag = 1f, Platter = true });
            Assert.Greater(platterPose.FootR.x - platterPose.FootL.x, tbar.FootR.x - tbar.FootL.x,
                           "platter stance leaves room for the pole between the legs");
            Assert.That(LiftLayout.DragBarHeight, Is.InRange(tbar.Hip.y - 0.22f, tbar.Hip.y - 0.08f),
                        "hanger meets just behind and below the standing buttocks");
            Assert.Greater(LiftLayout.DragTrail(LiftKind.Platter), 0.5f);
            Assert.AreEqual(0f, LiftLayout.DragTrail(LiftKind.TBar));
        }

        [Test]
        public void OnAChairWithTheBarDownFeetRestOnTheRailAndHandsHoldTheBar()
        {
            foreach (bool skis in new[] { false, true })
            {
                var pose = RiderPoser.Compute(new PoseInput { Sit = 1f, Chair = true, Bar = 1f, Skiing = skis });
                float sole = skis ? RiderPoser.SkiAndBootSole : RiderPoser.BootSole;
                Assert.AreEqual(RiderPoser.FootrestTop + sole, pose.FootL.y, 0.01f);
                Assert.AreEqual(RiderPoser.FootrestForward, pose.FootR.z, 0.01f);
                Assert.Less(Vector3.Distance(pose.HandR, RiderPoser.BarGrip), 0.03f, "the right hand is on the bar");
                Assert.AreEqual(RiderPoser.Shin, Vector3.Distance(pose.KneeL, pose.FootL), 0.03f, "the legs keep their length");
            }
            var raised = RiderPoser.Compute(new PoseInput { Sit = 1f, Chair = true, Bar = 0f });
            Assert.Greater(Vector3.Distance(raised.HandR, RiderPoser.BarGrip), 0.15f, "nothing to hold while the bar is up");
        }

        [Test]
        public void WalkingMovesTheWholeBodySmoothlyAndArmsOppositeTheLegs()
        {
            foreach (float run in new[] { 0f, 1f })
            {
                RiderPose last = default;
                bool first = true;
                float handTravel = 0f, shoulderTurn = 0f;
                for (int i = 0; i <= 90; i++)
                {
                    var pose = RiderPoser.Compute(new PoseInput { Walk = 1f, Run = run, WalkPhase = i / 90f * Mathf.PI * 2f });
                    if (!first)
                    {
                        Assert.Less(Vector3.Distance(last.HandL, pose.HandL), 0.06f, "no jumps between frames");
                        Assert.Less(Vector3.Distance(last.KneeR, pose.KneeR), 0.1f);
                        handTravel += Vector3.Distance(last.HandL, pose.HandL);
                    }
                    shoulderTurn = Mathf.Max(shoulderTurn, Mathf.Abs(pose.ShoulderL.z - pose.ShoulderR.z));
                    if (pose.FootL.z > 0.2f) Assert.Less(pose.HandL.z, pose.HandR.z, "the left arm goes back as the left leg goes forward");
                    Assert.AreEqual(RiderPoser.Thigh, Vector3.Distance(pose.HipL, pose.KneeL), 0.01f);
                    last = pose;
                    first = false;
                }
                Assert.Greater(handTravel, 0.6f, "the arms swing");
                Assert.Greater(shoulderTurn, 0.04f, "the shoulders turn");
            }
        }

        [Test]
        public void BreathingLiftsTheChestALittle()
        {
            var inhaled = RiderPoser.Compute(new PoseInput { Breath = Mathf.PI * 0.5f });
            var exhaled = RiderPoser.Compute(new PoseInput { Breath = Mathf.PI * 1.5f });
            Assert.AreEqual(0.014f, inhaled.Chest.y - exhaled.Chest.y, 1e-3f);
            Assert.AreEqual(inhaled.FootL.y, exhaled.FootL.y, 1e-5f);
        }

        [Test]
        public void SkisLeaveTheSnowOverCrestsButNotOverTinySteps()
        {
            Assert.IsTrue(GroundContact.Counts(MoveKind.Ski, 0.01f, 0.2f, 1f, true), "resting on the snow");
            Assert.IsFalse(GroundContact.Counts(MoveKind.Ski, 0.2f, 0f, 0f, true), "a hand's width up is flying");
            Assert.IsFalse(GroundContact.Counts(MoveKind.Ski, 0.02f, 5f, 0f, true), "thrown hard off a lip");
            Assert.IsTrue(GroundContact.Counts(MoveKind.Ski, 0.02f, 2.4f, 0f, true), "a seam between facets taken fast");
            Assert.IsTrue(GroundContact.Counts(MoveKind.Ski, 0.1f, 0.3f, 0.04f, true), "the gap between two facets");
            Assert.IsFalse(GroundContact.Counts(MoveKind.Ski, 0.1f, 0.3f, 0.2f, true), "but not for long");
            Assert.IsFalse(GroundContact.Counts(MoveKind.Ski, 0.01f, 2f, 1f, false), "still rising from a jump: not landed");
            Assert.IsTrue(GroundContact.Counts(MoveKind.Ski, 0.01f, -3f, 1f, false), "coming down onto the snow");
            Assert.IsFalse(GroundContact.Counts(MoveKind.Walk, 0.1f, 2.5f, 1f, false), "no second jump on the way up a hill");
            Assert.IsTrue(GroundContact.Counts(MoveKind.Walk, 0.2f, 0.4f, 1f, true), "walking steps down without hopping");
        }

        [Test]
        public void LegsGiveOnLandingStretchInTheAirAndSettle()
        {
            var legs = new LegSpring();
            for (int i = 0; i < 60; i++) legs.Step(0f, 1f / 60f);
            Assert.Less(legs.Compression, -0.05f, "legs hang in the air");
            legs.Hit(5f);
            float deepest = -1f;
            for (int i = 0; i < 30; i++) { legs.Step(1f, 1f / 60f); deepest = Mathf.Max(deepest, legs.Compression); }
            Assert.Greater(deepest, 0.07f, "they fold on landing");
            Assert.LessOrEqual(deepest, LegSpring.MostGive);
            for (int i = 0; i < 120; i++) legs.Step(1f, 1f / 60f);
            Assert.AreEqual(0f, legs.Compression, 0.005f, "and come back to rest");
            for (int i = 0; i < 120; i++) legs.Step(2.4f, 1f / 30f);
            Assert.AreEqual(0.105f, legs.Compression, 0.01f, "a hard turn or hollow keeps them bent");
        }

        [Test]
        public void SinkingHipsKeepTheBonesWholeAndTheFeetPlanted()
        {
            var level = RiderPoser.Compute(new PoseInput { Skiing = true });
            var low = RiderPoser.Compute(new PoseInput { Skiing = true, Compress = 0.2f });
            Assert.AreEqual(level.Hip.y - 0.2f, low.Hip.y, 0.01f);
            Assert.Less(Vector3.Distance(level.FootL, low.FootL), 1e-4f);
            AssertBones(low.HipL, low.KneeL, low.FootL, RiderPoser.Thigh, RiderPoser.Shin);
            AssertBones(low.HipR, low.KneeR, low.FootR, RiderPoser.Thigh, RiderPoser.Shin);
            Assert.AreEqual(RiderPoser.UpperArm, Vector3.Distance(low.ShoulderL, low.ElbowL), 0.01f);
        }

        [Test]
        public void LegsNeverStretchTheHipsComeDownInstead()
        {
            var pose = RiderPoser.Compute(new PoseInput { Skiing = true });
            // The snow falls away under one ski, further than that leg could reach.
            var footL = pose.FootL + Vector3.down * 0.22f;
            RiderPoser.Reachable(ref pose, footL, pose.FootR);
            Assert.LessOrEqual(Vector3.Distance(pose.HipL, footL), RiderPoser.LongestLeg + 1e-3f);
            var knee = RiderPoser.SolveJoint(pose.HipL, footL, RiderPoser.Thigh, RiderPoser.Shin, pose.KneeHint);
            AssertBones(pose.HipL, knee, footL, RiderPoser.Thigh, RiderPoser.Shin);
            // The other knee takes up the difference by bending more.
            var other = RiderPoser.SolveJoint(pose.HipR, pose.FootR, RiderPoser.Thigh, RiderPoser.Shin, pose.KneeHint);
            AssertBones(pose.HipR, other, pose.FootR, RiderPoser.Thigh, RiderPoser.Shin);
            Assert.Greater(other.z - (pose.HipR.z + pose.FootR.z) * 0.5f, knee.z - (pose.HipL.z + footL.z) * 0.5f);
        }

        [Test]
        public void KneesBendMoreOnSteepSlopesAndBeforeABump()
        {
            float Bend(PoseInput input)
            {
                var p = RiderPoser.Compute(input);
                return Vector3.Angle(p.KneeL - p.HipL, p.FootL - p.KneeL);
            }
            float flat = Bend(new PoseInput { Skiing = true });
            Assert.Greater(Bend(new PoseInput { Skiing = true, Pitch = 1f }), flat + 8f, "steep");
            Assert.Greater(Bend(new PoseInput { Skiing = true, Compress = RiderPoser.Anticipate(0.4f) }), flat + 15f, "pulling up for a bump");
            Assert.Less(Bend(new PoseInput { Skiing = true, Compress = RiderPoser.Anticipate(-0.4f) }), flat - 3f, "pushing down into a hollow");
        }

        [Test]
        public void EdgesBiteFullyOnlyOnceTipped()
        {
            Assert.AreEqual(0.5f, SkiPhysics.EdgeBite(0f), 1e-4f);
            Assert.AreEqual(1f, SkiPhysics.EdgeBite(-0.8f), 1e-4f);
        }

        [Test]
        public void TheWingKeepsItsSpeedThroughATurnAndDropsWithoutAirspeed()
        {
            var velocity = new Vector3(0f, -4.4f, 15f);
            float heading = 0f;
            for (int i = 0; i < 150; i++)
            {
                heading += GlidePhysics.TurnRate * 0.02f;
                velocity = GlidePhysics.Step(velocity, Quaternion.Euler(0f, heading, 0f) * Vector3.forward, 0f, 0.02f);
            }
            var flat = new Vector3(velocity.x, 0f, velocity.z);
            Assert.Greater(flat.magnitude, 13.5f, "no speed lost to turning");
            Assert.Less(Vector3.Angle(flat, Quaternion.Euler(0f, heading, 0f) * Vector3.forward), 15f, "and it goes where it points");
            var still = GlidePhysics.Step(Vector3.zero, Vector3.forward, -1f, 0.1f);
            Assert.Less(still.y, -0.9f, "with no air over it, even flared, you fall");
        }

        [Test]
        public void HoldingTheBrakeNeverRollsAVehicleForwardDownHill()
        {
            float speed = 4f;
            for (int i = 0; i < 400; i++) speed = VehiclePhysics.StepSpeed(VehicleTuning.Atv, speed, -1f, 5.5f, 0.02f);
            Assert.LessOrEqual(speed, 0.51f);
            Assert.GreaterOrEqual(speed, -0.01f - VehicleTuning.Atv.MaxReverse * 1.2f);
        }

        [Test]
        public void SkisCannotBeSkatedUpAHill()
        {
            Assert.AreEqual(1f, Uphill.SkatePower(-5f), 1e-4f, "downhill and flat: full push");
            Assert.AreEqual(0f, Uphill.SkatePower(10f), 1e-4f, "no skating up a real slope");
            Assert.That(Uphill.HerringboneSpeed(12f) * 3.6f, Is.InRange(2f, 5f), "herringbone is a slow walk, km/h");
            Assert.Less(Uphill.HerringboneSpeed(24f), Uphill.HerringboneSpeed(8f));
            Assert.AreEqual(0f, Uphill.HerringboneSpeed(34f), "too steep for anything but sliding back");
        }

        [Test]
        public void EnginesLoseSpeedAsTheSlopeRisesAndGiveUpPastTheirLimit()
        {
            float Climb(MoveKind kind, VehicleTuning v, float degrees)
            {
                float slope = -9.81f * Mathf.Sin(degrees * Mathf.Deg2Rad), speed = 0f;
                for (int i = 0; i < 600; i++) speed = VehiclePhysics.StepSpeed(v, speed, 1f, slope, 0.02f, kind);
                return speed * 3.6f;
            }
            Assert.Greater(Climb(MoveKind.Car, VehicleTuning.Car, 3f), 55f);
            Assert.Less(Climb(MoveKind.Car, VehicleTuning.Car, 20f), 30f);
            Assert.Less(Climb(MoveKind.Car, VehicleTuning.Car, 30f), 1f, "a car cannot take 30 degrees of snow");
            Assert.Greater(Climb(MoveKind.Snowmobile, VehicleTuning.Snowmobile, 30f), 5f, "a snowmobile still can");
            Assert.Greater(Climb(MoveKind.Snowmobile, VehicleTuning.Snowmobile, 20f), Climb(MoveKind.Car, VehicleTuning.Car, 20f));
        }

        [Test]
        public void SomeoneOnFootStandsUprightOnASlopeButSkisLieAlongIt()
        {
            var slope = Quaternion.Euler(25f, 0f, 0f) * Vector3.up;
            Assert.Less(Vector3.Angle(Vector3.up, RiderMotor.BodyUp(MoveKind.Walk, slope, false, false)), 4f);
            Assert.That(Vector3.Angle(Vector3.up, RiderMotor.BodyUp(MoveKind.Walk, slope, true, false)), Is.InRange(8f, 12f));
            Assert.Less(Vector3.Angle(slope, RiderMotor.BodyUp(MoveKind.Ski, slope, false, false)), 0.1f);
        }

        [Test]
        public void StandingStillTheKneesAreOnlyALittleBent()
        {
            var p = RiderPoser.Compute(new PoseInput());
            Assert.Less(Vector3.Angle(p.KneeL - p.HipL, p.FootL - p.KneeL), 38f);
            Assert.AreEqual(RiderPoser.Thigh, Vector3.Distance(p.HipL, p.KneeL), 0.01f);
        }

        [Test]
        public void ABumpTakenWhileTurningDoesNotThrowYouButASidewaysJumpDoes()
        {
            var s = new SkiSettings();
            // Half a second off a roll with a turn key held: the skis come round only a little.
            Assert.Less(SkiPhysics.AirTurnRate(s, false) * 0.5f, s.crashAngle - 10f);
            Assert.AreEqual(s.airSpinRate, SkiPhysics.AirTurnRate(s, true));
            Assert.IsFalse(SkiPhysics.IsCrashLanding(s, 62f, 14f, 3f, false, 0.5f), "a hop forgives");
            Assert.IsTrue(SkiPhysics.IsCrashLanding(s, 62f, 14f, 3f, true, 0.5f), "a jump landed sideways does not");
            Assert.IsTrue(SkiPhysics.IsCrashLanding(s, 86f, 14f, 3f, false, 0.5f), "square across still catches");
            Assert.IsTrue(SkiPhysics.IsCrashLanding(s, 0f, 14f, s.crashImpact + 1f, false, 0.5f), "and so does a real drop");
        }

        [Test]
        public void FlagsOnlyDroopALittle()
        {
            for (float t = 0f; t < 20f; t += 0.7f)
                Assert.Less(Vector3.Angle(FlagFlutter.ClothTurn(Vector3.zero, t, 3) * Vector3.right, Vector3.right), 18f);
        }

        [Test]
        public void SeatedHandsRestOnTheThighs()
        {
            var pose = RiderPoser.Compute(new PoseInput { Sit = 1f });
            foreach (var (hand, hip, knee) in new[] { (pose.HandL, pose.HipL, pose.KneeL), (pose.HandR, pose.HipR, pose.KneeR) })
            {
                var thigh = knee - hip;
                float t = Mathf.Clamp01(Vector3.Dot(hand - hip, thigh) / thigh.sqrMagnitude);
                Assert.AreEqual(RiderPoser.ThighTop, Vector3.Distance(hand, hip + thigh * t), 0.03f, "the hand lies on the leg, not in the air");
            }
        }

        [Test]
        public void ReinsHangBetweenTheirEnds()
        {
            Vector3 from = new(0f, 2f, 0f), to = new(1f, 2f, 0f);
            Assert.Less(Vector3.Distance(from, HorseReins.Sagging(from, to, 0.1f, 0f)), 1e-4f);
            Assert.Less(Vector3.Distance(to, HorseReins.Sagging(from, to, 0.1f, 1f)), 1e-4f);
            Assert.AreEqual(1.9f, HorseReins.Sagging(from, to, 0.1f, 0.5f).y, 1e-4f);
        }

        [Test]
        public void TricksAreNamedAndScored()
        {
            var t = new TrickTracker();
            t.AddSpin(-350f);
            Assert.AreEqual("360", t.Evaluate().Name);
            Assert.AreEqual(200, t.Evaluate().Points);

            t.AddFlip(-355f);
            Assert.AreEqual("Arka takla + 360", t.Evaluate().Name);
            Assert.AreEqual(900, t.Evaluate().Points);      // combo is worth 1.5x
        }

        [Test]
        public void SmallMovementsScoreNothing()
        {
            var t = new TrickTracker();
            t.AddSpin(60f);
            t.AddGrab(0.1f);
            Assert.AreEqual(0, t.Evaluate().Points);
        }

        [Test]
        public void FlipSettlesOnlyWhenCloseToUpright()
        {
            var nearly = new TrickTracker();
            nearly.AddFlip(340f);
            nearly.SettleFlip(90f);
            Assert.AreEqual(360f, nearly.Flip, 1e-3f);

            var farOff = new TrickTracker();
            farOff.AddFlip(300f);
            farOff.SettleFlip(90f);
            Assert.AreEqual(60f, farOff.FlipError, 1e-3f);

            var upsideDown = new TrickTracker();
            upsideDown.AddFlip(180f);
            upsideDown.SettleFlip(90f);
            Assert.AreEqual(180f, upsideDown.FlipError, 1e-3f);
        }

        [Test]
        public void SomeoneJustPutDownStandsAtOnceButGetsNoMidAirJump()
        {
            Assert.IsTrue(GroundContact.Counts(MoveKind.Ski, 0.15f, 0f, 1f, false, true), "stepped out just above the snow");
            Assert.IsFalse(GroundContact.Counts(MoveKind.Ski, 0.15f, 0f, 1f, false), "the same gap after a jump is still air");
            Assert.IsFalse(GroundContact.Counts(MoveKind.Walk, 1f, 0f, 1f, false, true), "put down high up, they fall");
            Assert.IsFalse(GroundContact.LateJump(false, 0.02f, 0f, true));
            Assert.IsTrue(GroundContact.LateJump(false, 0.02f, 0f, false), "just off a crest it still goes");
        }

        [Test]
        public void TheWingRecoversFromAStallInsteadOfFallingEverFaster()
        {
            var v = new Vector3(0f, -15f, 6f);
            v = GlidePhysics.Step(v, Vector3.forward, -1f, 0.02f);
            Assert.Greater(v.y, -15f, "a fast fall is checked even with little air speed");
            var stalled = Vector3.zero;
            for (int i = 0; i < 25; i++) stalled = GlidePhysics.Step(stalled, Vector3.forward, 0f, 0.02f);
            for (int i = 0; i < 500; i++)
            {
                stalled = GlidePhysics.Step(stalled, Vector3.forward, 0f, 0.02f);
                Assert.Greater(stalled.y, -9f, "a stall has a top falling speed");
            }
        }

        [Test]
        public void TheBrakeHoldsStillOrSlidesSmoothlyWhenTooSteep()
        {
            var v = VehicleTuning.Atv;
            float held = 0.3f;
            for (int i = 0; i < 100; i++) held = VehiclePhysics.StepSpeed(v, held, -1f, 5.2f, 0.02f);
            Assert.AreEqual(0f, held, 1e-4f, "no stutter on a steep pitch it can hold");
            float sliding = 0f, last = 0f;
            for (int i = 0; i < 200; i++)
            {
                sliding = VehiclePhysics.StepSpeed(v, sliding, -1f, 6.5f, 0.02f);
                Assert.GreaterOrEqual(sliding, last - 1e-4f, "once sliding it does not catch and let go");
                last = sliding;
            }
            Assert.Greater(sliding, 1.5f);
        }

        [Test]
        public void AFastSledStillTurnsOnlyAsTightAsItsRunnersHold()
        {
            var s = SkiSettings.Sled();
            Assert.AreEqual(0f, SkiPhysics.GroundTurnRate(s, 0f, false));
            for (float speed = 2f; speed <= 25f; speed += 1f)
                Assert.LessOrEqual(speed * SkiPhysics.GroundTurnRate(s, speed, false) * Mathf.Deg2Rad, s.carveAccel + 0.01f);
        }

        [Test]
        public void AHorseCanWalkDownOffSteepSnowAndCannotStopDeadOnACliff()
        {
            Assert.AreEqual(HorseMotion.WalkSpeed, HorseMotion.Wanted(true, true, 9f, -0.45f, 30f), 1e-4f);
            Assert.AreEqual(0f, HorseMotion.Wanted(true, true, 9f, 0f, 30f), "not across it");
            Assert.AreEqual(1f, HorseMotion.Grip(20f), 1e-4f);
            Assert.AreEqual(5f, HorseMotion.StepSpeed(5f, 0f, true, 0.02f, false, HorseMotion.Grip(36f)), 1e-4f);
            Assert.AreEqual(5f, HorseMotion.StepSpeed(5f, 0f, false, 0.02f, false, HorseMotion.Grip(36f)), 1e-4f);
        }

        [Test]
        public void CleanBigLandingsStandAndAnOrdinaryJumpTakesA180ButNoBackflip([Values] bool board)
        {
            var s = board ? SkiSettings.Snowboard() : new SkiSettings();
            float pipe = Mathf.Sqrt(2f * 9.81f * (MountainShape.PipeDepth + 1f));
            Assert.IsFalse(SkiPhysics.IsCrashLanding(s, 0f, 12f, pipe), "a metre over the lip, down to the floor");
            Assert.IsFalse(SkiPhysics.IsCrashLanding(s, 0f, 20f, GlidePhysics.Trim(1f).sink), "diving the wing onto the flat");
            Assert.IsTrue(SkiPhysics.IsCrashLanding(s, 0f, 20f, 15f));

            // A hop on flat snow, the shortest jump there is.
            float air = 2f * s.jumpSpeed / 9.81f, rate = 0f, spin = 0f;
            var flip = new TrickTracker();
            for (float t = 0f; t < air; t += 0.02f)
            {
                rate = Mathf.MoveTowards(rate, s.airSpinRate, SkiPhysics.AirSpinEase * 0.02f);
                spin += rate * 0.02f;
                flip.AddFlip(-s.flipRate * 0.02f);
            }
            Assert.GreaterOrEqual(spin, 150f);
            Assert.Greater(flip.FlipError, s.flipTolerance, "no backflip off flat ground");
        }

        /// <summary>Every blend of every pose must keep bones their real length and feet above the snow.</summary>
        [Test]
        public void PosesKeepBoneLengthsAndFeetAboveSnow(
            [Values(0f, 1f)] float tuck, [Values(0f, 1f)] float push, [Values(-1f, 0f, 1f)] float edge,
            [Values(0f, 1f)] float air, [Values(0f, 1f)] float brake)
        {
            for (float phase = 0f; phase < 1f; phase += 0.125f)
            {
                var p = RiderPoser.Compute(new PoseInput
                {
                    Skiing = true, Tuck = tuck, Push = push, Edge = edge, Air = air, Brake = brake,
                    Grab = air, PushPhase = phase, WalkPhase = phase * 6.28f
                });
                AssertBones(p.HipL, p.KneeL, p.FootL, RiderPoser.Thigh, RiderPoser.Shin);
                AssertBones(p.HipR, p.KneeR, p.FootR, RiderPoser.Thigh, RiderPoser.Shin);
                AssertBones(p.ShoulderL, p.ElbowL, p.HandL, RiderPoser.UpperArm, RiderPoser.ForeArm);
                AssertBones(p.ShoulderR, p.ElbowR, p.HandR, RiderPoser.UpperArm, RiderPoser.ForeArm);
                Assert.GreaterOrEqual(Mathf.Min(p.FootL.y, p.FootR.y), RiderPoser.AnkleHeight - 1e-3f);
            }
        }

        static void AssertBones(Vector3 root, Vector3 joint, Vector3 end, float upper, float lower)
        {
            Assert.AreEqual(upper, Vector3.Distance(root, joint), 0.01f);
            Assert.AreEqual(lower, Vector3.Distance(joint, end), 0.03f);
        }

        [Test]
        public void TuckingLowersTheHead()
        {
            var upright = RiderPoser.Compute(new PoseInput { Skiing = true });
            var tucked = RiderPoser.Compute(new PoseInput { Skiing = true, Tuck = 1f });
            Assert.Less(tucked.Head.y, upright.Head.y - 0.4f);
        }

        [Test]
        public void SkatingAndWalkingMoveTheLegs()
        {
            var a = RiderPoser.Compute(new PoseInput { Skiing = true, Push = 1f, PushPhase = 0.25f });
            var b = RiderPoser.Compute(new PoseInput { Skiing = true, Push = 1f, PushPhase = 0.75f });
            Assert.Greater(Vector3.Distance(a.FootL, b.FootL), 0.15f);

            var c = RiderPoser.Compute(new PoseInput { Walk = 1f, WalkPhase = Mathf.PI / 2f });
            Assert.Greater(c.FootL.z - c.FootR.z, 0.4f);
        }
    }
}
