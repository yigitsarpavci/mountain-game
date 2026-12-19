using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class TrackStepAlignmentTests
    {
        [Test]
        public void HerringbonePlantMatchesAlternatingLeftAndRightTouchdown()
        {
            // First half (0..0.5): left ski lifted, no plant mid-swing.
            Assert.AreEqual(0, TrackGeometry.HerringbonePlant(0.10f, 0.25f, true));
            // Crossing 0.5: left ski plants.
            Assert.AreEqual(-1, TrackGeometry.HerringbonePlant(0.48f, 0.52f, true));
            // Second half (0.5..1.0): right ski lifted, no plant mid-swing.
            Assert.AreEqual(0, TrackGeometry.HerringbonePlant(0.60f, 0.80f, true));
            // Wrapping 1.0 -> 0.0: right ski plants.
            Assert.AreEqual(1, TrackGeometry.HerringbonePlant(0.98f, 0.02f, true));
            // Clean half-step finish resetting Phase to 0 still plants the lifted ski.
            Assert.AreEqual(-1, TrackGeometry.HerringbonePlant(0.48f, 0f, true));
            Assert.AreEqual(1, TrackGeometry.HerringbonePlant(0.98f, 0f, true));
            // Inactive never plants.
            Assert.AreEqual(0, TrackGeometry.HerringbonePlant(0.48f, 0.52f, false));
        }

        [Test]
        public void HerringbonePoseSplaysSkisInVAndAlternatesLift()
        {
            var leftLift = RiderPoser.Compute(new PoseInput { Skiing = true, Herringbone = 1f, Push = 1f, PushPhase = 0.25f });
            Assert.Less(leftLift.SkiYawL, -20f, "left ski tip splayed left");
            Assert.Greater(leftLift.SkiYawR, 20f, "right ski tip splayed right");
            Assert.Greater(leftLift.FootL.y, RiderPoser.AnkleHeight + 0.05f, "left ski lifted during 0..0.5");
            Assert.AreEqual(RiderPoser.AnkleHeight, leftLift.FootR.y, 0.01f, "right ski planted during 0..0.5");

            var rightLift = RiderPoser.Compute(new PoseInput { Skiing = true, Herringbone = 1f, Push = 1f, PushPhase = 0.75f });
            Assert.Greater(rightLift.FootR.y, RiderPoser.AnkleHeight + 0.05f, "right ski lifted during 0.5..1.0");
            Assert.AreEqual(RiderPoser.AnkleHeight, rightLift.FootL.y, 0.01f, "left ski planted during 0.5..1.0");
        }

        [Test]
        public void SnowboardPushPlantFiresAtStartOfKickNotRecovery()
        {
            Assert.IsTrue(TrackGeometry.SnowboardPushPlant(0f, 0.04f, true));
            Assert.IsTrue(TrackGeometry.SnowboardPushPlant(0.98f, 0.02f, true));
            Assert.IsFalse(TrackGeometry.SnowboardPushPlant(0.20f, 0.30f, true));
            Assert.IsFalse(TrackGeometry.SnowboardPushPlant(0.48f, 0.52f, true));
            Assert.IsFalse(TrackGeometry.SnowboardPushPlant(0.98f, 0.02f, false));
        }

        [Test]
        public void WalkStepIndexTransitionsAtCosineZeroTouchdowns()
        {
            int beforeLeft = TrackGeometry.WalkStepIndex(0.24f, out _);
            int atLeft = TrackGeometry.WalkStepIndex(0.26f, out int leftSide);
            Assert.AreNotEqual(beforeLeft, atLeft);
            Assert.AreEqual(-1, leftSide, "left foot plants at quarter cycle (pi/2)");

            int beforeRight = TrackGeometry.WalkStepIndex(0.74f, out _);
            int atRight = TrackGeometry.WalkStepIndex(0.76f, out int rightSide);
            Assert.AreNotEqual(beforeRight, atRight);
            Assert.AreEqual(1, rightSide, "right foot plants at three-quarter cycle (3*pi/2)");
        }
    }
}
