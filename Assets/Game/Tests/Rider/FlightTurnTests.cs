using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>A banked suit rolls like an aircraft; small ripples do not throw the rider off the snow.</summary>
    public class FlightTurnTests
    {
        [Test]
        public void Banking_Right_Drops_The_Right_Arm_And_Lifts_The_Left()
        {
            foreach (float heading in new[] { 0f, 70f, 200f })
            {
                var level = RiderMotor.SuitAttitude(80f, heading, 0f);
                var turned = RiderMotor.SuitAttitude(80f, heading, 60f);
                Assert.AreEqual(0f, (level * Vector3.right).y, 0.02f);
                Assert.Less((turned * Vector3.right).y, -0.7f, "right arm down");
                Assert.Greater((turned * Vector3.left).y, 0.7f, "left arm up");
                // The body goes on pointing along the flight.
                Assert.Less(Vector3.Angle(level * Vector3.up, turned * Vector3.up), 15f);
            }
        }

        [Test]
        public void Ripples_Are_Ridden_Out_But_Jumps_Are_Not()
        {
            Assert.IsTrue(GroundContact.Hugs(0.12f, 1.5f, 0.1f, 0.05f));
            Assert.IsFalse(GroundContact.Hugs(0.12f, 1.5f, 0.1f, 0.9f), "the snow falls away: a jump");
            Assert.IsFalse(GroundContact.Hugs(0.12f, 4f, 0.1f, 0.2f), "thrown up by a lip");
            Assert.IsFalse(GroundContact.Hugs(0.5f, 0f, 0.1f, 0.2f));
        }
    }
}
