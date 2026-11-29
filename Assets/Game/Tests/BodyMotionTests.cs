using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class BodyMotionTests
    {
        [Test]
        public void BodyDynamics_AccelerationPushesTrunkOpposite_AndSettles()
        {
            var dyn = new BodyDynamics();
            // Step forward acceleration (+z) while sliding (active=0): trunk lags backward (-z).
            for (int i = 0; i < 30; i++)
                dyn.Step(new Vector3(0f, 0f, i * 0.4f), Quaternion.identity, 0.02f, active: 0f);
            Assert.Less(dyn.Lag.z, -0.01f, "Forward acceleration should throw trunk back");
            Assert.Less(dyn.HandLag.z, -0.01f, "Hands should trail behind acceleration");

            // Hold constant velocity: springs settle back toward zero.
            var cruise = new Vector3(0f, 0f, 12f);
            for (int i = 0; i < 120; i++)
                dyn.Step(cruise, Quaternion.identity, 0.02f, active: 0f);
            Assert.Less(dyn.Lag.magnitude, 0.005f, "Trunk lag should settle at constant speed");
            Assert.Less(dyn.HandLag.magnitude, 0.005f, "Hand lag should settle at constant speed");
        }

        [Test]
        public void BodyDynamics_LandImpactDrivesTrunkAndHandsDown()
        {
            var dyn = new BodyDynamics();
            dyn.Step(Vector3.zero, Quaternion.identity, 0.02f);
            dyn.Land(6f);
            for (int i = 0; i < 6; i++)
                dyn.Step(Vector3.zero, Quaternion.identity, 0.02f);
            Assert.Less(dyn.Lag.y, -0.01f, "Landing should drive trunk downward");
            Assert.Less(dyn.HandLag.y, -0.02f, "Landing should drive hands downward");
        }

        [Test]
        public void BodyDynamics_TeleportJumpIsIgnored()
        {
            var dyn = new BodyDynamics();
            dyn.Step(Vector3.zero, Quaternion.identity, 0.02f);
            dyn.Step(new Vector3(0f, 0f, 100f), Quaternion.identity, 0.02f); // 5000 m/s^2 > 250
            Assert.Less(dyn.Lag.magnitude, 0.001f);
        }

        [Test]
        public void Carve_CounterRotatesChestTwist()
        {
            var straight = RiderPoser.Compute(new PoseInput { Skiing = true });
            var rightCarve = RiderPoser.Compute(new PoseInput
            {
                Skiing = true,
                Lean = 35f,
                CarveL = 0.7f,
                CarveR = 0.7f,
                Turn = 0.8f
            });
            Assert.AreEqual(0f, straight.Twist, 0.01f);
            Assert.Less(rightCarve.Twist, -8f, "Carving right should counter-rotate chest left (negative twist)");
            Assert.Greater(rightCarve.Gaze.x, 0.1f, "Head should look into the right turn");
        }

        [Test]
        public void PolePlant_AdvancesPlantedHandAndDropsTip()
        {
            var basePose = RiderPoser.Compute(new PoseInput { Skiing = true, Speed = 0.5f });
            var plantPose = RiderPoser.Compute(new PoseInput
            {
                Skiing = true,
                Speed = 0.5f,
                Plant = 0.4f,
                PlantSide = 1f
            });
            Assert.Greater(plantPose.HandR.z, basePose.HandR.z + 0.04f, "Right pole plant should reach right hand forward");
            Assert.Less(plantPose.PoleTipR.y, basePose.PoleTipR.y + 0.05f);
        }

        [Test]
        public void Airborne_SpinFlipWindmillAndLand_MoveUpperBody()
        {
            var spinPose = RiderPoser.Compute(new PoseInput { Skiing = true, Air = 1f, Spin = 1f });
            Assert.Greater(spinPose.Twist, 20f, "Right spin should wind chest right");
            Assert.Greater(spinPose.Gaze.x, 0.3f, "Head should lead the spin");

            var flipPose = RiderPoser.Compute(new PoseInput { Skiing = true, Air = 1f, Flip = 1f });
            var neutralAir = RiderPoser.Compute(new PoseInput { Skiing = true, Air = 1f });
            Assert.Greater(flipPose.Chest.z, neutralAir.Chest.z + 0.05f, "Forward flip should tuck chest forward");

            var wheelA = RiderPoser.Compute(new PoseInput { Skiing = true, Air = 1f, Windmill = 1f, Idle = 0.1f });
            var wheelB = RiderPoser.Compute(new PoseInput { Skiing = true, Air = 1f, Windmill = 1f, Idle = 0.45f });
            Assert.Greater(Vector3.Distance(wheelA.HandL, wheelB.HandL), 0.15f, "Windmill should circle arms over time");

            var landPose = RiderPoser.Compute(new PoseInput { Skiing = true, Air = 1f, Land = 1f });
            Assert.Less(landPose.FootL.y, neutralAir.FootL.y, "Reaching for landing should extend legs downward");
        }

        [Test]
        public void SwitchRiding_TwistsChestAndLooksBack()
        {
            var normal = RiderPoser.Compute(new PoseInput { Skiing = true });
            var sw = RiderPoser.Compute(new PoseInput { Skiing = true, Switch = 1f });
            Assert.Greater(sw.Twist, 25f, "Switch riding should twist upper body");
            Assert.Less(sw.Gaze.z, normal.Gaze.z - 0.5f, "Head should look back over shoulder when riding switch");
        }

        [Test]
        public void StillIdle_ShiftsWeightAndGlances()
        {
            var a = RiderPoser.Compute(new PoseInput { Still = 1f, Idle = 2f });
            var b = RiderPoser.Compute(new PoseInput { Still = 1f, Idle = 14f });
            Assert.Greater(Mathf.Abs(a.Hip.x - b.Hip.x), 0.01f, "Idle should shift weight between legs");
            Assert.Greater(Vector3.Angle(a.Gaze, b.Gaze), 5f, "Idle should glance around");
        }

        [Test]
        public void Herringbone_SplaysSkisInVAndSetsInsideEdges()
        {
            var pose = RiderPoser.Compute(new PoseInput
            {
                Skiing = true,
                Push = 1f,
                Herringbone = 1f,
                PushPhase = 0.25f
            });
            Assert.Less(pose.SkiYawL, -20f, "Left ski tip should point outward left in V");
            Assert.Greater(pose.SkiYawR, 20f, "Right ski tip should point outward right in V");
            Assert.Greater(pose.SkiRollL, 15f, "Left ski inside edge should dig in");
            Assert.Less(pose.SkiRollR, -15f, "Right ski inside edge should dig in");
            Assert.Greater(pose.FootL.y, pose.FootR.y + 0.05f, "Left foot should step up on first half of cycle");
        }

        [Test]
        public void PuppetEase_InterpolatesUpperBodyFields()
        {
            var from = new PoseInput { Turn = 0f, Speed = 0f, Still = 0f, Herringbone = 0f, Lag = Vector3.zero };
            var to = new PoseInput { Turn = 1f, Speed = 1f, Still = 1f, Herringbone = 1f, Lag = new Vector3(0.1f, 0f, 0f) };
            var mid = Puppet.Ease(from, to, 10f, 0.07f);
            Assert.That(mid.Turn, Is.InRange(0.2f, 0.8f));
            Assert.That(mid.Speed, Is.InRange(0.2f, 0.8f));
            Assert.That(mid.Still, Is.InRange(0.2f, 0.8f));
            Assert.That(mid.Herringbone, Is.InRange(0.2f, 0.8f));
            Assert.That(mid.Lag.x, Is.InRange(0.02f, 0.08f));
        }
    }
}
