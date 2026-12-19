using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>A ski pole never runs through the skier.</summary>
    public class PoleClearTests
    {
        static readonly PoleClear.Rod[] Body =
        {
            new(new Vector3(0f, 0.7f, -0.2f), new Vector3(0f, 1.0f, 0.15f), 0.2f),
            new(new Vector3(0.1f, 0.65f, -0.2f), new Vector3(0.13f, 0.5f, 0.2f), 0.12f)
        };

        [Test]
        public void A_Pole_Through_The_Body_Swings_Out_And_Keeps_Its_Length([Values(-1f, 1f)] float side)
        {
            var hand = new Vector3(side * 0.16f, 0.95f, 0.45f);
            var tip = hand + new Vector3(side * -0.08f, -0.2f, -1f).normalized * RiderPoser.PoleLength;
            Assert.Greater(PoleClear.Depth(hand, tip, Body, 2), 0.05f);
            var clear = PoleClear.Swing(hand, tip, side, Body, 2, RiderPoser.SnowLine);
            Assert.Less(PoleClear.Depth(hand, clear, Body, 2), 0.02f);
            Assert.AreEqual(RiderPoser.PoleLength, Vector3.Distance(hand, clear), 1e-3f);
            Assert.GreaterOrEqual(clear.y, RiderPoser.SnowLine - 1e-3f);
        }

        [Test]
        public void A_Pole_That_Is_Clear_Stays_Where_It_Is()
        {
            var hand = new Vector3(0.6f, 0.95f, 0.4f);
            var tip = hand + new Vector3(0.2f, -0.6f, -0.8f).normalized * RiderPoser.PoleLength;
            Assert.AreEqual(0f, Vector3.Distance(tip, PoleClear.Swing(hand, tip, 1f, Body, 2, RiderPoser.SnowLine)), 1e-3f);
        }
    }
}
