using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class WorldReviewTests
    {
        [Test]
        public void LiftsRunAtRealSpeeds()
        {
            Assert.AreEqual(6f, LiftLayout.Speed(LiftKind.Gondola), 0.5f);
            Assert.That(LiftLayout.Speed(LiftKind.Chair), Is.InRange(2.3f, 5f));
            Assert.That(LiftLayout.Speed(LiftKind.TBar), Is.InRange(2.5f, 3.5f));
            Assert.That(LiftLayout.Speed(LiftKind.Platter), Is.InRange(2.5f, 3.5f));
            Assert.That(LiftLayout.Speed(LiftKind.RopeTow), Is.InRange(1f, 2.5f));
            foreach (LiftKind kind in System.Enum.GetValues(typeof(LiftKind)))
                Assert.Less(LiftLayout.StationSpeed(kind), LiftLayout.Speed(kind), kind.ToString());
        }

        [Test]
        public void RaceClockNeverReadsSixtySeconds()
        {
            // The decimal mark follows the machine's language, so only the rest is checked.
            StringAssert.StartsWith("1:00", RaceCourses.Clock(59.996f));
            StringAssert.StartsWith("1:05", RaceCourses.Clock(65.3f));
            StringAssert.EndsWith("sn", RaceCourses.Clock(9.5f));
            StringAssert.DoesNotContain("60", RaceCourses.Clock(59.999f));
        }

        [Test]
        public void ALoopClockWrappedByOnePeriodPutsCarriersInTheSamePlace()
        {
            var loop = new LiftLoop(LiftKind.Chair, new[] { Vector3.zero, new Vector3(0f, 30f, 120f) });
            for (int k = 0; k < 9; k++)
            {
                float t = loop.Period * k / 9f;
                Assert.AreEqual(loop.DistanceAtTime(t), loop.DistanceAtTime(t + loop.Period), 0.05f);
            }
        }
    }
}
