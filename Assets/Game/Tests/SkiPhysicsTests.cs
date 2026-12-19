using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class SkiPhysicsTests
    {
        const float Dt = 0.02f;

        [Test]
        public void EdgeGripReducesSidewaysSpeed()
        {
            var result = SkiPhysics.ApplyEdgeGrip(new Vector2(5f, 10f), 16f, 0.85f, Dt);
            Assert.Less(result.x, 5f);
            Assert.Greater(result.y, 10f);
        }

        [Test]
        public void EdgeGripNeverAddsEnergy(
            [Values(-20f, -3f, 0f, 0.1f, 7f)] float side,
            [Values(-15f, 0f, 12f)] float forward,
            [Values(0f, 0.85f, 1f, 5f)] float retention)
        {
            var before = new Vector2(side, forward);
            var after = SkiPhysics.ApplyEdgeGrip(before, 16f, retention, Dt);
            Assert.LessOrEqual(after.magnitude, before.magnitude + 1e-4f);
        }

        [Test]
        public void EdgeGripKeepsBackwardsDirection()
        {
            Assert.Less(SkiPhysics.ApplyEdgeGrip(new Vector2(3f, -8f), 16f, 1f, Dt).y, 0f);
        }

        [TestCase(0.01f)]
        [TestCase(-0.01f)]
        public void ResistanceStopsButNeverReverses(float speed)
        {
            Assert.AreEqual(0f, SkiPhysics.ApplyResistance(speed, 0.05f, 9.3f, 0.006f, 6f, Dt));
        }

        [Test]
        public void TuckingSlowsLessThanStandingUpright()
        {
            var s = new SkiSettings();
            float upright = SkiPhysics.ApplyResistance(20f, s.snowFriction, 9.3f, s.dragUpright, 0f, Dt);
            float tuck = SkiPhysics.ApplyResistance(20f, s.snowFriction, 9.3f, s.dragTuck, 0f, Dt);
            Assert.Greater(tuck, upright);
        }

        [Test]
        public void TurningIsSlowerAtSpeed()
        {
            var s = new SkiSettings();
            Assert.Greater(SkiPhysics.TurnRate(s, 0f), SkiPhysics.TurnRate(s, 30f));
        }

        [TestCase(0f, 0f)]
        [TestCase(180f, 0f)]    // landing backwards is fine
        [TestCase(90f, 90f)]
        [TestCase(150f, 30f)]
        public void MisalignmentTreatsBackwardsAsAligned(float heading, float expected)
        {
            var ski = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            Assert.AreEqual(expected, SkiPhysics.Misalignment(ski, new Vector3(0f, -5f, 10f)), 0.1f);
        }

        [Test]
        public void SidewaysOrHardLandingsCrash()
        {
            var s = new SkiSettings();
            Assert.IsTrue(SkiPhysics.IsCrashLanding(s, 80f, 15f, 3f));
            Assert.IsTrue(SkiPhysics.IsCrashLanding(s, 0f, 20f, 18f));
            Assert.IsFalse(SkiPhysics.IsCrashLanding(s, 10f, 20f, 6f));
            Assert.IsFalse(SkiPhysics.IsCrashLanding(s, 80f, 3f, 3f));
        }

        [Test]
        public void CarvingHoldsSpeedBetterThanSkidding()
        {
            var s = new SkiSettings();
            float carve = SkiPhysics.SlipRetention(s, 0.5f, 0.9f, 18f);
            float skid = SkiPhysics.SlipRetention(s, 4.5f, 0.3f, 18f);
            Assert.Greater(carve, skid);
            Assert.AreEqual(0f, SkiPhysics.SkidDeceleration(s, 0.5f, 0.9f, 18f));
            Assert.Greater(SkiPhysics.SkidDeceleration(s, 4.5f, 0.3f, 18f), 0.5f);
        }

        [Test]
        public void LandingScrubsMoreSpeedOnBadAngleAndCushionsInPowder()
        {
            var s = new SkiSettings();
            float clean = SkiPhysics.LandingSpeedLoss(s, 1f, 5f, 18f);
            float alignedHard = SkiPhysics.LandingSpeedLoss(s, 8f, 5f, 18f);
            float crooked = SkiPhysics.LandingSpeedLoss(s, 8f, 45f, 18f);
            float powderHard = SkiPhysics.LandingSpeedLoss(s, 8f, 5f, 18f, 1f);
            Assert.AreEqual(0f, clean);
            Assert.Greater(crooked, alignedHard);
            Assert.Less(powderHard, alignedHard);
            Assert.Greater(SkiPhysics.LandingImpactLoad(6f, 45f, 18f), SkiPhysics.LandingImpactLoad(6f, 5f, 18f));
        }

        [Test]
        public void SpeedWobbleOnlyAppearsAtHighSpeedWhenFlat()
        {
            Assert.AreEqual(0f, SkiPhysics.SpeedWobble(15f, 0f, 0.1f));
            Assert.AreEqual(0f, SkiPhysics.SpeedWobble(30f, 0.6f, 0.1f));
            Assert.Greater(Mathf.Abs(SkiPhysics.SpeedWobble(30f, 0f, 0.1f)), 0.5f);
        }

        [Test]
        public void PowderDragsWhenSlowAndFloatsAtSpeed()
        {
            float slowDrag = SkiPhysics.PowderDragScale(3f, 1f);
            float fastDrag = SkiPhysics.PowderDragScale(18f, 1f);
            Assert.Greater(slowDrag, fastDrag);
            Assert.Greater(fastDrag, 1f);
            Assert.AreEqual(1f, SkiPhysics.PowderDragScale(18f, 0f));
            Assert.Less(SkiPhysics.PowderPloughScale(18f, 1f), SkiPhysics.PowderPloughScale(3f, 1f));
            Assert.Greater(SkiPhysics.PowderFloat(10f, 1f, 0.13f), SkiPhysics.PowderFloat(10f, 1f, 0.08f));
        }

        [Test]
        public void JumpPopBoostsTimedLipAndPreloadTakeoffs()
        {
            var s = new SkiSettings();
            float flat = SkiPhysics.JumpPopSpeed(s, 0f, 0f, 0f);
            float lipPop = SkiPhysics.JumpPopSpeed(s, 4f, 0.12f, 0f);
            Assert.AreEqual(s.jumpSpeed, flat, 1e-4f);
            Assert.Greater(lipPop, flat * 1.15f);
            Assert.LessOrEqual(lipPop, flat * 1.36f);
            Assert.AreEqual(0f, SkiPhysics.JumpPopSpeed(SkiSettings.Sled(), 4f, 0.12f, 1f));
        }

        [Test]
        public void LegSpringCompressesOnHitAndExtendsOnPop()
        {
            var hit = new LegSpring();
            hit.Hit(8f);
            hit.Step(1f, 0.08f);
            Assert.Greater(hit.Compression, 0.04f);

            var pop = new LegSpring();
            pop.Pop();
            pop.Step(0f, 0.05f);
            Assert.Less(pop.Compression, -0.02f);
        }
    }
}
