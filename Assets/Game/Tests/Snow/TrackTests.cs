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

        [Test]
        public void HerringboneStampsStayOnTheirOwnSideOfTheCentreLine()
        {
            // RiderPoser herringbone stance: feet at ±0.35 m, skis splayed ±28 deg.
            const float soleTail = 0.15f, soleHalfWidth = 0.085f;
            float visualTail = soleTail * TrackGeometry.HerringboneLength * TrackGeometry.PrintVisualScale;
            float visualHalfW = soleHalfWidth * TrackGeometry.HerringboneWidth * TrackGeometry.PrintVisualScale;

            var leftForward = Quaternion.Euler(0f, -28f, 0f) * Vector3.forward;
            var rightForward = Quaternion.Euler(0f, 28f, 0f) * Vector3.forward;
            var leftCentre = TrackGeometry.HerringboneStampPoint(new Vector3(-0.35f, 0f, 0f), leftForward, Vector3.up);
            var rightCentre = TrackGeometry.HerringboneStampPoint(new Vector3(0.35f, 0f, 0f), rightForward, Vector3.up);

            float leftInnerTailX = (leftCentre - leftForward * visualTail).x + visualHalfW * Mathf.Cos(28f * Mathf.Deg2Rad);
            float rightInnerTailX = (rightCentre - rightForward * visualTail).x - visualHalfW * Mathf.Cos(28f * Mathf.Deg2Rad);

            Assert.Less(leftInnerTailX, 0f, "Left herringbone mark should not cross the centre line.");
            Assert.Greater(rightInnerTailX, 0f, "Right herringbone mark should not cross the centre line.");
            Assert.GreaterOrEqual(TrackGeometry.HerringboneLength, 2f, "Stamp length >= 2 keeps crisp V orientation without boot jitter.");
            Assert.Less(TrackGeometry.HerringboneLength, 3f, "Stamp should be much shorter than a full ski to avoid a lattice.");
        }

        [Test]
        public void HerringboneStampPointProjectsOntoSlopeAndHandlesDegenerateForward()
        {
            var normal = new Vector3(0f, 0.8f, 0.6f).normalized;
            var contact = new Vector3(-0.35f, 1f, 0f);
            var shifted = TrackGeometry.HerringboneStampPoint(contact, Vector3.forward, normal);

            Assert.AreEqual(0f, Vector3.Dot(shifted - contact, normal), 1e-5f);
            Assert.AreEqual(TrackGeometry.HerringboneForwardOffset, (shifted - contact).magnitude, 1e-5f);
            Assert.AreEqual(contact, TrackGeometry.HerringboneStampPoint(contact, normal, normal));
        }

        [Test]
        public void FrontWheelRutWidthStaysSlightlyNarrowerThanRearTyre()
        {
            Assert.Greater(TrackGeometry.FrontWheelWidthScale, 0.5f);
            Assert.LessOrEqual(TrackGeometry.FrontWheelWidthScale, 1f);
            foreach (float rearTyre in new[] { 0.13f, 0.17f })
            {
                float frontTyre = rearTyre * TrackGeometry.FrontWheelWidthScale;
                Assert.Greater(TrackGeometry.TrackVisualHalfWidth(frontTyre), 0.1f);
                Assert.LessOrEqual(TrackGeometry.TrackVisualHalfWidth(frontTyre), TrackGeometry.TrackVisualHalfWidth(rearTyre));
            }
        }
    }
}
