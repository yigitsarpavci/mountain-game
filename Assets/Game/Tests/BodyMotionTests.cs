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

        /// <summary>A pose some way into a slalom turn (-1 hard left, 1 hard right).</summary>
        static PoseInput InTurn(float edge) => new()
        {
            Skiing = true, Speed = 0.5f, Edge = edge, Turn = edge * 0.6f,
            Lean = edge * 47f, CarveL = edge * 0.9f, CarveR = edge * 0.9f
        };

        [Test]
        public void PolePlant_SwingsWithoutWhippingRound([Values(-1f, -0.6f, -0.36f, 0.36f, 0.6f, 1f)] float edge)
        {
            var input = InTurn(edge);
            input.PlantSide = Mathf.Sign(edge);
            var last = RiderPoser.Compute(input);
            for (int k = 1; k <= 200; k++)
            {
                input.Plant = k < 200 ? k / 200f : 0f;
                var pose = RiderPoser.Compute(input);
                var tip = edge > 0f ? pose.PoleTipR : pose.PoleTipL;
                var hand = edge > 0f ? pose.HandR : pose.HandL;
                var before = edge > 0f ? last.PoleTipR : last.PoleTipL;
                // The whole swing is about 3.5 m; the old whip covered 1 m in a few of these steps.
                Assert.Less(Vector3.Distance(tip, before), 0.07f, "the tip jumped at plant " + input.Plant);
                Assert.GreaterOrEqual(tip.y, RiderPoser.SnowLine - 0.001f, "tip under the snow");
                Assert.AreEqual(RiderPoser.PoleLength, Vector3.Distance(hand, tip), 0.001f, "pole length");
                if (k > 80 && k < 100)
                {
                    Assert.AreEqual(RiderPoser.SnowLine, tip.y, 0.02f, "the planted tip touches the snow");
                    Assert.Greater(tip.z, hand.z + 0.3f, "the planted tip is ahead of the hand");
                }
                last = pose;
            }
        }

        [Test]
        public void PoleTips_MoveSmoothlyThroughATurnWhileTheHandsSwing()
        {
            foreach (var lag in new[] { new Vector3(0.15f, 0f, 0f), new Vector3(-0.15f, 0f, 0f), new Vector3(0f, 0f, -0.15f), new Vector3(0f, 0.1f, 0f) })
            {
                RiderPose last = default;
                for (int k = 0; k <= 1000; k++)
                {
                    var input = InTurn(-1f + k / 500f);
                    input.HandLag = lag;
                    var pose = RiderPoser.Compute(input);
                    if (k > 0)
                    {
                        Assert.Less(Vector3.Distance(pose.PoleTipL, last.PoleTipL), 0.02f, "left tip, edge " + input.Edge);
                        Assert.Less(Vector3.Distance(pose.PoleTipR, last.PoleTipR), 0.02f, "right tip, edge " + input.Edge);
                    }
                    last = pose;
                }
            }
        }

        [Test]
        public void Poles_KeepTheirLengthWhenTheSnowTakesTheHipsDown()
        {
            var pose = RiderPoser.Compute(InTurn(0.8f));
            var low = Vector3.down * 0.25f;
            RiderPoser.Reachable(ref pose, pose.FootL + low, pose.FootR + low);
            Assert.AreEqual(RiderPoser.PoleLength, Vector3.Distance(pose.HandL, pose.PoleTipL), 0.001f);
            Assert.AreEqual(RiderPoser.PoleLength, Vector3.Distance(pose.HandR, pose.PoleTipR), 0.001f);
            Assert.GreaterOrEqual(Mathf.Min(pose.PoleTipL.y, pose.PoleTipR.y), RiderPoser.SnowLine - 0.001f);
        }

        [Test]
        public void PolePlanter_PlantsOnceInEveryQuickTurn([Values(1f / 60f, 1f / 144f)] float dt)
        {
            var planter = new PolePlanter();
            float edge = 0f, time = 0f, last = 0f;
            int plants = 0;
            const float half = 0.45f;
            const int turns = 12;
            while (time < half * turns)
            {
                float steer = (int)(time / half) % 2 == 0 ? 1f : -1f;
                edge = SkiPhysics.UpdateEdge(edge, steer, 2.4f, 5f, dt);
                planter.Step(edge, true, dt);
                if (planter.Plant > 0f && (last <= 0f || planter.Plant < last))
                {
                    Assert.AreEqual(steer, planter.Side, "the pole on the inside of the new turn");
                    plants++;
                }
                last = planter.Plant;
                time += dt;
            }
            Assert.AreEqual(turns, plants);
        }

        [Test]
        public void PolePlanter_NeitherRepeatsInOneTurnNorPlantsLate()
        {
            var planter = new PolePlanter();
            const float dt = 0.01f;
            planter.Step(1f, true, dt);
            Assert.AreEqual(1f, planter.Side);
            // Turning the other way at once: the first plant is still going, and is not cut off.
            planter.Step(0f, true, dt);
            planter.Step(-1f, true, dt);
            Assert.AreEqual(1f, planter.Side);
            // By the time it is over, that turn is too far gone for a plant.
            for (int i = 0; i < 200; i++) planter.Step(-1f, true, dt);
            Assert.AreEqual(1f, planter.Side);
            Assert.AreEqual(0f, planter.Plant);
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
