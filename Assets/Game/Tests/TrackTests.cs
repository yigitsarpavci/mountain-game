using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class TrackTests
    {
        [Test]
        public void AGrooveNeverChangesHandsOrSwingsSharplyWhenTheSkiPivots()
        {
            // The ski's way of travel swinging right round, including straight back on itself.
            var axis = Vector3.right;
            for (int i = 1; i <= 120; i++)
            {
                float heading = i * 37f;
                var wanted = Quaternion.Euler(0f, heading, 0f) * Vector3.right;
                var next = TrackGeometry.SteadyAxis(axis, wanted);
                Assert.Less(Vector3.Angle(axis, next), TrackGeometry.MaxAxisTurn + 0.01f);
                Assert.Greater(Vector3.Dot(axis, next), 0f);
                axis = next;
            }
        }

        [Test]
        public void AGrooveStillFollowsASteadyTurn()
        {
            var axis = Vector3.right;
            for (int heading = 5; heading <= 90; heading += 5)
                axis = TrackGeometry.SteadyAxis(axis, Quaternion.Euler(0f, heading, 0f) * Vector3.right);
            Assert.Less(Vector3.Angle(axis, Quaternion.Euler(0f, 90f, 0f) * Vector3.right), 1f);
        }
    }
}
