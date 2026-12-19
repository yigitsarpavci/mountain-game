using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>el-tutma: a drink or cigarette sits in the closed fingers and is brought to the mouth.</summary>
    public class HeldPropTests
    {
        static RiderPose Held(float sip, bool eating = false)
        {
            return RiderPoser.Compute(new PoseInput { Hold = 1f, Sip = sip, Eating = eating });
        }

        /// <summary>The middle of the fingers: the wrist plus the finger length along the forearm.</summary>
        static Vector3 Grip(in RiderPose p) => p.HandR + (p.HandR - p.ElbowR).normalized * RiderPoser.FingerReach;

        [Test]
        public void TheGripIsNearTheMouthAtTheSipPeak()
        {
            var p = Held(1f);
            var mouth = p.Head + p.Gaze * 0.17f + new Vector3(0.035f, -0.1f, 0f) + new Vector3(-0.01f, 0.045f, 0.045f);
            Assert.Less(Vector3.Distance(Grip(p), mouth), 0.08f);
        }

        [Test]
        public void TheGripStaysCloseToTheWristAtRest()
        {
            var p = Held(0f);
            Assert.AreEqual(RiderPoser.FingerReach, Vector3.Distance(Grip(p), p.HandR), 1e-3f);
            Assert.Less(Vector3.Distance(Grip(p), p.HandR), 0.1f);      // within 10 cm of the palm point
        }

        [Test]
        public void TheGripRisesFromTheWaistToTheFace()
        {
            Assert.Greater(Grip(Held(1f)).y, Grip(Held(0f)).y + 0.2f);
        }
    }
}
