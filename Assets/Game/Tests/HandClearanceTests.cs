using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class HandClearanceTests
    {
        static readonly Vector3 Hip = new(0f, 0.95f, 0f), Chest = new(0f, 1.45f, 0.05f);

        [Test]
        public void HandSwungIntoThePelvis_IsPushedBackOutsideItsOwnSide()
        {
            // Right hand behind the hip, turned in by the chest twist, sitting inside the body.
            var hand = new Vector3(0.06f, 1.0f, -0.08f);
            var tip = hand + new Vector3(0f, -0.9f, -0.3f);
            var before = tip - hand;
            RiderPoser.KeepHandOffTorso(Hip, Chest, Vector3.right, 1f, ref hand, ref tip);
            var flat = Vector3.ProjectOnPlane(hand - Hip, Vector3.up);
            Assert.GreaterOrEqual(flat.magnitude, RiderPoser.HandClearance - 0.01f);
            Assert.Greater(hand.x, 0f, "the right hand stays on the right side");
            Assert.That(Vector3.Distance(tip - hand, before), Is.LessThan(1e-4f), "the pole moves with the hand");
        }

        [Test]
        public void HandCrossedToTheWrongSide_ComesBackRoundItsOwnSide()
        {
            var hand = new Vector3(-0.1f, 1.1f, -0.05f);   // right hand, past the spine to the left
            var tip = hand;
            RiderPoser.KeepHandOffTorso(Hip, Chest, Vector3.right, 1f, ref hand, ref tip);
            Assert.Greater(hand.x, 0.05f);
        }

        [Test]
        public void ClearHandsAndLowHands_AreLeftAlone()
        {
            var wide = new Vector3(0.4f, 1.1f, 0.3f);
            var tip = wide;
            RiderPoser.KeepHandOffTorso(Hip, Chest, Vector3.right, 1f, ref wide, ref tip);
            Assert.AreEqual(new Vector3(0.4f, 1.1f, 0.3f), wide);

            var tuck = new Vector3(0.08f, 0.6f, 0.2f);
            tip = tuck;
            RiderPoser.KeepHandOffTorso(Hip, Chest, Vector3.right, 1f, ref tuck, ref tip);
            Assert.AreEqual(new Vector3(0.08f, 0.6f, 0.2f), tuck);
        }
    }
}
