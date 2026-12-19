using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>
    /// Regressions found after the overnight batch (regresyon agent): things that worked at e96efca.
    /// </summary>
    public class RegresyonTests
    {
        static readonly PropertyInfo WheelClosedFrame =
            typeof(RadialWheel).GetProperty(nameof(RadialWheel.ClosedFrame), BindingFlags.Public | BindingFlags.Static);

        static bool LiftKeysWindowed() =>
            (bool)typeof(LiftInput).GetProperty("Windowed", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);

        [TearDown]
        public void ResetWheel() => WheelClosedFrame.SetValue(null, -1);

        /// <summary>
        /// The pad's B both cancels the selection wheel and boards a lift / uses a place. RadialWheel runs first
        /// (execution order -60) and is already closed when LiftSystem reads B, so the lift keys must stay
        /// blocked for the whole frame the wheel closed in, not only while it is open.
        /// </summary>
        [Test]
        public void LiftKeys_AreBlocked_OnTheFrameTheWheelClosed()
        {
            WheelClosedFrame.SetValue(null, -1);
            Assume.That(RadialWheel.IsOpen, Is.False);
            bool before = LiftKeysWindowed();

            WheelClosedFrame.SetValue(null, Time.frameCount);
            Assert.IsTrue(RadialWheel.Busy, "the wheel counts as busy on the frame it closed");
            Assert.IsTrue(LiftKeysWindowed(), "B that cancelled the wheel must not also board the lift");

            WheelClosedFrame.SetValue(null, Time.frameCount - 5);
            Assert.AreEqual(before, LiftKeysWindowed(), "a wheel closed frames ago no longer blocks the lift keys");
        }
    }
}
