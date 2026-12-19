using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class Tarama2RegressionTests
    {
        [Test]
        public void HelpClosesWhenMapOrMenuOpensOverIt()
        {
            Assert.IsTrue(PrototypeHud.ShouldCloseHelp(helpOpen: true, mapOpen: true, menuOpen: false));
            Assert.IsTrue(PrototypeHud.ShouldCloseHelp(helpOpen: true, mapOpen: false, menuOpen: true));
            Assert.IsFalse(PrototypeHud.ShouldCloseHelp(helpOpen: true, mapOpen: false, menuOpen: false));
            Assert.IsFalse(PrototypeHud.ShouldCloseHelp(helpOpen: false, mapOpen: true, menuOpen: true));
        }

        [Test]
        public void CloseHelpIsSafeWithoutActiveHudInstance()
        {
            PrototypeHud.CloseHelp();
            Assert.IsFalse(PrototypeHud.HelpOpen);
        }

        [Test]
        public void ChairliftDownhillNpcChairIsEmptyAndKeepsBarRaised()
        {
            var loop = new LiftLoop(LiftKind.Chair, new[] { Vector3.zero, new Vector3(0f, 30f, 120f) });
            float midUphill = loop.UpLength * 0.5f;
            float midDownhill = loop.UpLength + loop.ArcLength + loop.UpLength * 0.5f;

            bool uphillAboard = LiftLine.IsPassengerAboard(loop, LiftKind.Chair, taken: true, midUphill, drag: false);
            Assert.IsTrue(uphillAboard);
            Assert.IsTrue(LiftLine.BarDown(loop, midUphill, occupied: uphillAboard));

            bool downhillAboard = LiftLine.IsPassengerAboard(loop, LiftKind.Chair, taken: true, midDownhill, drag: false);
            Assert.IsFalse(downhillAboard);
            Assert.IsFalse(LiftLine.BarDown(loop, midDownhill, occupied: downhillAboard));

            // A player riding downhill still gets the safety bar lowered.
            Assert.IsTrue(LiftLine.BarDown(loop, midDownhill, occupied: true));
        }

        [Test]
        public void GondolaPassengerRemainsAboardOnDownhillLeg()
        {
            var loop = new LiftLoop(LiftKind.Gondola, new[] { Vector3.zero, new Vector3(0f, 30f, 120f) });
            float midDownhill = loop.UpLength + loop.ArcLength + loop.UpLength * 0.5f;

            Assert.IsTrue(LiftLine.IsPassengerAboard(loop, LiftKind.Gondola, taken: true, midDownhill, drag: false));
            Assert.IsFalse(LiftLine.IsPassengerAboard(loop, LiftKind.Gondola, taken: false, midDownhill, drag: false));
        }
    }
}
