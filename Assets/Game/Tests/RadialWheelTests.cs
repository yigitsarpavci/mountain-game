using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>The selection wheels: slices from angles, key cycling, the timer, cancelling, time scale, rules.</summary>
    public class RadialWheelTests
    {
        const float Eps = 1e-4f;

        // ----- slices from angles -----
        [Test]
        public void SlicesRunClockwiseFromTheTop()
        {
            Assert.AreEqual(0, RadialMath.SliceFromAngle(0f, 6));
            Assert.AreEqual(0, RadialMath.SliceFromAngle(29f, 6));
            Assert.AreEqual(1, RadialMath.SliceFromAngle(31f, 6));
            Assert.AreEqual(1, RadialMath.SliceFromAngle(60f, 6));
            Assert.AreEqual(3, RadialMath.SliceFromAngle(180f, 6));
            Assert.AreEqual(5, RadialMath.SliceFromAngle(325f, 6));
            Assert.AreEqual(0, RadialMath.SliceFromAngle(331f, 6), "past the border it is the first slice again");
            Assert.AreEqual(0, RadialMath.SliceFromAngle(359f, 6), "just left of the top is still the first slice");
            Assert.AreEqual(0, RadialMath.SliceFromAngle(360f, 6));
            Assert.AreEqual(5, RadialMath.SliceFromAngle(-35f, 6));
            Assert.AreEqual(0, RadialMath.SliceFromAngle(35f, 5));
            Assert.AreEqual(1, RadialMath.SliceFromAngle(37f, 5));
            Assert.AreEqual(-1, RadialMath.SliceFromAngle(10f, 0));
        }

        [Test]
        public void EverySliceIsFoundAtItsOwnCentreAngle()
        {
            foreach (int count in new[] { 2, 3, 5, 6, 8 })
                for (int i = 0; i < count; i++)
                    Assert.AreEqual(i, RadialMath.SliceFromAngle(RadialMath.CenterAngle(i, count), count), $"{i} of {count}");
        }

        [Test]
        public void AnOffsetFromTheCentrePointsAtASliceAndTheMiddleIsADeadZone()
        {
            Assert.AreEqual(0f, RadialMath.AngleOf(new Vector2(0f, 1f)), Eps);
            Assert.AreEqual(90f, RadialMath.AngleOf(new Vector2(1f, 0f)), Eps);
            Assert.AreEqual(180f, RadialMath.AngleOf(new Vector2(0f, -1f)), Eps);
            Assert.AreEqual(270f, RadialMath.AngleOf(new Vector2(-1f, 0f)), Eps);
            Assert.AreEqual(0, RadialMath.SliceFromOffset(new Vector2(0f, 100f), 4, 10f));
            Assert.AreEqual(1, RadialMath.SliceFromOffset(new Vector2(100f, 0f), 4, 10f));
            Assert.AreEqual(2, RadialMath.SliceFromOffset(new Vector2(0f, -100f), 4, 10f));
            Assert.AreEqual(3, RadialMath.SliceFromOffset(new Vector2(-100f, 0f), 4, 10f));
            Assert.AreEqual(-1, RadialMath.SliceFromOffset(new Vector2(3f, 3f), 4, 10f), "inside the dead zone");
            Assert.AreEqual(-1, RadialMath.SliceFromOffset(Vector2.zero, 4, 0f));
        }

        // ----- key presses -----
        [Test]
        public void OpeningLightsTheRequestedSliceAndEachPressMovesOn()
        {
            var wheel = new RadialWheelModel();
            wheel.Open(6, 2, 0f);
            Assert.IsTrue(wheel.IsOpen);
            Assert.AreEqual(2, wheel.Highlight);
            wheel.Press(0.1f);
            Assert.AreEqual(3, wheel.Highlight);
            for (int i = 0; i < 3; i++) wheel.Press(0.2f);
            Assert.AreEqual(0, wheel.Highlight, "after the last slice it comes round to the first");
            wheel.Step(-1, 0.3f);
            Assert.AreEqual(5, wheel.Highlight, "and back round the other way");
        }

        [Test]
        public void ASlicePastTheEndIsKeptInsideTheWheel()
        {
            var wheel = new RadialWheelModel();
            wheel.Open(5, 99, 0f);
            Assert.AreEqual(4, wheel.Highlight);
            wheel.Open(5, -3, 0f);
            Assert.AreEqual(0, wheel.Highlight);
        }

        [Test]
        public void TheLitSliceIsChosenByItselfAfterTheLastPress()
        {
            var wheel = new RadialWheelModel();
            wheel.Open(6, 0, 0f);
            Assert.IsFalse(wheel.AutoCommitDue(0.5f));
            Assert.IsTrue(wheel.AutoCommitDue(RadialWheelModel.AutoCommitSeconds + 0.01f), "a single tap still picks the first slice");
            wheel.Press(0.5f);
            Assert.IsFalse(wheel.AutoCommitDue(0.5f + RadialWheelModel.AutoCommitSeconds - 0.05f), "each press starts the wait again");
            Assert.IsTrue(wheel.AutoCommitDue(0.5f + RadialWheelModel.AutoCommitSeconds + 0.01f));
            Assert.AreEqual(1, wheel.Confirm());
            Assert.IsFalse(wheel.IsOpen);
            Assert.IsFalse(wheel.AutoCommitDue(100f), "nothing is chosen twice");
        }

        [Test]
        public void TheTimerShowsHowFarTheWaitHasRun()
        {
            var wheel = new RadialWheelModel();
            wheel.Open(6, 0, 1f);
            Assert.AreEqual(0f, wheel.AutoCommitProgress(1f), Eps);
            Assert.AreEqual(0.5f, wheel.AutoCommitProgress(1f + RadialWheelModel.AutoCommitSeconds * 0.5f), 1e-3f);
            Assert.AreEqual(1f, wheel.AutoCommitProgress(50f), Eps);
            wheel.Hover(2, 2f);
            Assert.AreEqual(0f, wheel.AutoCommitProgress(3f), Eps, "no timer once the pointer is in use");
        }

        [Test]
        public void ThePointerLightsASliceAndStopsTheTimer()
        {
            var wheel = new RadialWheelModel();
            wheel.Open(6, 0, 0f);
            Assert.IsTrue(wheel.Hover(4, 0.1f));
            Assert.AreEqual(4, wheel.Highlight);
            Assert.IsFalse(wheel.Hover(4, 0.2f), "the same slice is no change");
            Assert.IsFalse(wheel.Hover(-1, 0.2f), "the dead zone lights nothing");
            Assert.IsFalse(wheel.Hover(9, 0.2f));
            Assert.AreEqual(4, wheel.Highlight);
            Assert.IsFalse(wheel.AutoCommitDue(50f), "with the mouse in use a click or a key decides");
            wheel.Press(1f);
            Assert.AreEqual(5, wheel.Highlight);
            Assert.IsTrue(wheel.AutoCommitDue(1f + RadialWheelModel.AutoCommitSeconds + 0.01f), "a key press brings the timer back");
        }

        [Test]
        public void ClickingASliceChoosesThatSlice()
        {
            var wheel = new RadialWheelModel();
            wheel.Open(6, 0, 0f);
            Assert.AreEqual(3, wheel.ConfirmAt(3));
            Assert.IsFalse(wheel.IsOpen);
            Assert.AreEqual(-1, wheel.ConfirmAt(2), "closed already");
            wheel.Open(6, 1, 0f);
            Assert.AreEqual(1, wheel.ConfirmAt(-1), "a click in the middle takes the lit slice");
        }

        [Test]
        public void CancellingChoosesNothing()
        {
            var wheel = new RadialWheelModel();
            wheel.Open(6, 0, 0f);
            wheel.Cancel();
            Assert.IsFalse(wheel.IsOpen);
            Assert.AreEqual(-1, wheel.Confirm());
            Assert.IsFalse(wheel.AutoCommitDue(50f));
            wheel.Press(1f);
            Assert.AreEqual(0, wheel.Highlight, "a closed wheel does not move");
        }

        [Test]
        public void AHeldWheelOnThePadNeverChoosesOnATimer()
        {
            var wheel = new RadialWheelModel();
            wheel.Open(5, 0, 0f, hold: true);
            Assert.IsFalse(wheel.AutoCommitDue(100f));
            wheel.Press(1f);
            Assert.IsFalse(wheel.AutoCommitDue(100f));
            Assert.AreEqual(1, wheel.Confirm(), "letting go of LB takes the lit slice");
        }

        // ----- time -----
        [Test]
        public void TimeSlowsToTheTargetAndComesBackExactly()
        {
            var lease = new TimeScaleLease();
            Assert.IsTrue(lease.Begin(1f));
            float scale = 1f;
            for (int i = 0; i < 120; i++) scale = lease.Step(scale, TimeScaleLease.Slow, 1f / 60f);
            Assert.AreEqual(TimeScaleLease.Slow, scale, Eps);
            Assert.AreEqual(1f, lease.Unslowed(scale), "a menu storing the scale gets the real one");
            Assert.AreEqual(1f, lease.End(scale));
            Assert.IsFalse(lease.Active);
        }

        [Test]
        public void TimeEasesRatherThanJumps()
        {
            var lease = new TimeScaleLease();
            lease.Begin(1f);
            float once = lease.Step(1f, TimeScaleLease.Slow, 1f / 60f);
            Assert.Less(once, 1f);
            Assert.Greater(once, TimeScaleLease.Slow);
        }

        [Test]
        public void ThePausedGameIsNotSlowedFurther()
        {
            var lease = new TimeScaleLease();
            Assert.IsFalse(lease.Begin(0f));
            Assert.IsFalse(lease.Active);
            Assert.AreEqual(0f, lease.Step(0f, TimeScaleLease.Slow, 0.016f), "nothing is set without a lease");
            Assert.AreEqual(0f, lease.End(0f));
        }

        [Test]
        public void ASlowerGameIsNeverSpeededUpToTheTarget()
        {
            var lease = new TimeScaleLease();
            lease.Begin(0.2f);
            float scale = 0.2f;
            for (int i = 0; i < 60; i++) scale = lease.Step(scale, TimeScaleLease.Slow, 1f / 60f);
            Assert.AreEqual(0.2f, scale, Eps);
            Assert.AreEqual(0.2f, lease.End(scale));
        }

        [Test]
        public void WhenAnotherOwnerTakesTheTimeTheWheelLeavesItAlone()
        {
            var lease = new TimeScaleLease();
            lease.Begin(1f);
            float scale = lease.Step(1f, TimeScaleLease.Slow, 0.016f);
            // The pause menu sets zero.
            scale = lease.Step(0f, TimeScaleLease.Slow, 0.016f);
            Assert.AreEqual(0f, scale, "the pause menu's zero stands");
            Assert.IsFalse(lease.Active);
            Assert.AreEqual(0f, lease.End(0f), "and is not overwritten with the old value");
            Assert.AreEqual(0f, lease.Unslowed(0f));
        }

        [Test]
        public void TheRealTimeScaleIsRestoredExactly()
        {
            float before = Time.timeScale;
            try
            {
                Time.timeScale = 0.8f;
                var lease = new TimeScaleLease();
                Assert.IsTrue(lease.Begin(Time.timeScale));
                for (int i = 0; i < 80; i++) Time.timeScale = lease.Step(Time.timeScale, TimeScaleLease.Slow, 0.02f);
                Assert.AreEqual(TimeScaleLease.Slow, Time.timeScale, Eps);
                Time.timeScale = lease.End(Time.timeScale);
                Assert.AreEqual(0.8f, Time.timeScale);
            }
            finally { Time.timeScale = before; }
        }

        [Test]
        public void WithNoWheelTheMenuSeesTheTimeAsItIs()
        {
            Assert.AreEqual(1f, RadialWheel.Unslowed(1f));
            Assert.AreEqual(0.5f, RadialWheel.Unslowed(0.5f));
            Assert.IsFalse(RadialWheel.IsOpen);
            Assert.IsFalse(RadialWheel.Busy);
        }

        // ----- what is on the wheels -----
        [Test]
        public void EverySliceKeepsItsOldDirectKey()
        {
            var expected = new Dictionary<WheelItem, string>
            {
                [WheelItem.Car] = "X", [WheelItem.Snowmobile] = "Y", [WheelItem.Sledge] = "L", [WheelItem.Horse] = "P",
                [WheelItem.Wing] = "O", [WheelItem.Wingsuit] = "I", [WheelItem.Carry] = "N", [WheelItem.Skis] = "E",
                [WheelItem.Snowboard] = "B"
            };
            foreach (var wheel in new[] { WheelCatalog.Vehicle, WheelCatalog.Flight })
                foreach (var entry in wheel)
                {
                    if (entry.Item == WheelItem.Atv) { Assert.AreEqual("", entry.Key, "V is the wheel itself"); continue; }
                    Assert.AreEqual(expected[entry.Item], entry.Key, entry.Name);
                }
        }

        [Test]
        public void TheWheelsHoldWhatTheBriefAsksFor()
        {
            var vehicles = new List<WheelItem>();
            foreach (var entry in WheelCatalog.Vehicle) vehicles.Add(entry.Item);
            CollectionAssert.AreEqual(new[]
            {
                WheelItem.Atv, WheelItem.Car, WheelItem.Snowmobile, WheelItem.Horse, WheelItem.Sledge, WheelItem.Skis
            }, vehicles);
            var flight = new List<WheelItem>();
            foreach (var entry in WheelCatalog.Flight) flight.Add(entry.Item);
            CollectionAssert.AreEquivalent(new[]
            {
                WheelItem.Wing, WheelItem.Wingsuit, WheelItem.Carry, WheelItem.Snowboard, WheelItem.Skis
            }, flight);
            Assert.AreEqual(0, WheelCatalog.IndexOf(WheelKind.Vehicle, WheelItem.Atv));
            Assert.AreEqual(-1, WheelCatalog.IndexOf(WheelKind.Flight, WheelItem.Atv));
        }

        [Test]
        public void EverySliceHasWordsThatFitAndNoUnsupportedGlyphs()
        {
            char[] forbidden = { '\u2022', '\u2014', '\u2013', '\u25BA', '\u2715', '\u2192' };
            foreach (var wheel in new[] { WheelCatalog.Vehicle, WheelCatalog.Flight })
            {
                Assert.LessOrEqual(wheel.Length, 8, "the drawing keeps room for eight slices");
                var seen = new HashSet<WheelItem>();
                foreach (var entry in wheel)
                {
                    Assert.IsTrue(seen.Add(entry.Item), "an item twice on one wheel: " + entry.Name);
                    Assert.IsFalse(string.IsNullOrWhiteSpace(entry.Name));
                    Assert.IsFalse(string.IsNullOrWhiteSpace(entry.Glyph));
                    Assert.IsFalse(string.IsNullOrWhiteSpace(entry.Description));
                    Assert.LessOrEqual(entry.Description.Length, 30, "one short line: " + entry.Name);
                    foreach (char bad in forbidden)
                        foreach (string text in new[] { entry.Name, entry.Glyph, entry.Description })
                            Assert.Less(text.IndexOf(bad), 0, $"{entry.Name}: unsupported glyph U+{(int)bad:X4}");
                }
            }
        }

        // ----- what may be chosen -----
        static RiderFacts OnFoot() => new() { Kind = MoveKind.Walk, Grounded = true, HasStoredGear = true };
        static RiderFacts OnSkis() => new() { Kind = MoveKind.Ski, Grounded = true, FlatSpeed = 5f, Speed = 5f };

        [Test]
        public void OnFootEverythingToRideIsOpen()
        {
            var facts = OnFoot();
            foreach (var item in new[] { WheelItem.Atv, WheelItem.Car, WheelItem.Snowmobile, WheelItem.Horse, WheelItem.Sledge, WheelItem.Skis, WheelItem.Snowboard, WheelItem.Carry })
                Assert.IsNull(WheelRules.Check(item, facts), item.ToString());
        }

        [Test]
        public void ARideCannotBeChangedFastOrInTheAir()
        {
            var facts = OnSkis();
            Assert.AreEqual("Önce yavaşla", WheelRules.Check(WheelItem.Atv, facts));
            facts.Speed = WheelRules.MaxRideChangeSpeed - 0.1f;
            Assert.IsNull(WheelRules.Check(WheelItem.Atv, facts));
            facts.Grounded = false;
            Assert.AreEqual("Havadayken olmaz", WheelRules.Check(WheelItem.Atv, facts));
        }

        [Test]
        public void NothingCanBeChosenCarriedSeatedOrFallen()
        {
            var facts = OnFoot();
            facts.Carried = true;
            Assert.IsNotNull(WheelRules.Check(WheelItem.Car, facts));
            facts = OnFoot();
            facts.Sitting = true;
            Assert.IsNotNull(WheelRules.Check(WheelItem.Car, facts));
            facts = OnFoot();
            facts.Crashed = true;
            Assert.IsNotNull(WheelRules.Check(WheelItem.Carry, facts));
        }

        [Test]
        public void IndoorsNoRideIsOfferedButCarryingStillIs()
        {
            var facts = OnFoot();
            facts.Indoor = true;
            Assert.AreEqual("İçeride olmaz", WheelRules.Check(WheelItem.Horse, facts));
            Assert.AreEqual("İçeride olmaz", WheelRules.Check(WheelItem.Skis, facts));
            Assert.IsNull(WheelRules.Check(WheelItem.Carry, facts), "the N key works indoors too");
        }

        [Test]
        public void TheWingNeedsSkisAndSpeedAndTheSuitNeedsSkis()
        {
            var facts = OnFoot();
            Assert.AreEqual("Kayak gerekir", WheelRules.Check(WheelItem.Wing, facts));
            Assert.AreEqual("Kayak gerekir", WheelRules.Check(WheelItem.Wingsuit, facts));

            facts = OnSkis();
            Assert.IsNull(WheelRules.Check(WheelItem.Wing, facts), "on the snow the wing may open");
            Assert.IsNull(WheelRules.Check(WheelItem.Wingsuit, facts));

            facts.Grounded = false;      // in the air
            Assert.AreEqual("Biraz hızlan", WheelRules.Check(WheelItem.Wing, facts));
            facts.FlatSpeed = WheelRules.WingMinSpeed;
            Assert.IsNull(WheelRules.Check(WheelItem.Wing, facts));
            Assert.IsNull(WheelRules.Check(WheelItem.Wingsuit, facts));

            facts.Wingsuit = true;
            Assert.AreEqual("Wingsuit açıkken olmaz", WheelRules.Check(WheelItem.Wing, facts));
        }

        [Test]
        public void CarryingNeedsSomethingToCarryAndTwoFeetOnTheGround()
        {
            var facts = OnFoot();
            facts.HasStoredGear = false;
            Assert.AreEqual("Taşıyacak bir şey yok", WheelRules.Check(WheelItem.Carry, facts));
            facts = OnSkis();
            Assert.IsNull(WheelRules.Check(WheelItem.Carry, facts), "on skis it puts the poles away, like the N key");
            facts.Kind = MoveKind.Snowboard;
            Assert.AreEqual("Önce yaya ol", WheelRules.Check(WheelItem.Carry, facts));
        }

        [Test]
        public void WhatIsOnNowIsMarkedAndChoosingItAgainGetsOff()
        {
            var facts = new RiderFacts { Kind = MoveKind.Atv, Grounded = true };
            Assert.IsTrue(WheelRules.IsActive(WheelItem.Atv, facts));
            Assert.IsFalse(WheelRules.IsActive(WheelItem.Car, facts));
            Assert.IsNull(WheelRules.Check(WheelItem.Atv, facts), "the same key that got on gets off");
            facts = new RiderFacts { Kind = MoveKind.Ski, WingOpen = true };
            Assert.IsTrue(WheelRules.IsActive(WheelItem.Skis, facts));
            Assert.IsTrue(WheelRules.IsActive(WheelItem.Wing, facts));
            Assert.IsFalse(WheelRules.IsActive(WheelItem.Wingsuit, facts));
            Assert.IsFalse(WheelRules.IsActive(WheelItem.Carry, facts));
        }

        // ----- the way the choice reaches the rider -----
        [Test]
        public void AChoiceReachesTheRiderThroughTheSameFlagsAsTheOldKeys()
        {
            var expected = new (WheelItem item, System.Func<RiderInput, bool> flag)[]
            {
                (WheelItem.Atv, i => i.ToggleAtvPressed), (WheelItem.Car, i => i.ToggleCarPressed),
                (WheelItem.Snowmobile, i => i.ToggleSnowmobilePressed), (WheelItem.Horse, i => i.ToggleHorsePressed),
                (WheelItem.Sledge, i => i.ToggleSledPressed), (WheelItem.Skis, i => i.ToggleSkiPressed),
                (WheelItem.Snowboard, i => i.ToggleSnowboardPressed), (WheelItem.Wing, i => i.ToggleWingPressed),
                (WheelItem.Wingsuit, i => i.ToggleWingsuitPressed), (WheelItem.Carry, i => i.ToggleCarryPressed)
            };
            var go = new GameObject("Wheel reader test");
            try
            {
                var reader = go.AddComponent<KeyboardInputReader>();
                foreach (var (item, flag) in expected)
                {
                    reader.QueueWheelChoice(item);
                    var first = reader.Consume();
                    Assert.IsTrue(flag(first), $"{item} sets its flag");
                    int set = 0;
                    foreach (var other in expected) if (other.flag(first)) set++;
                    Assert.AreEqual(1, set, $"{item} sets only its own flag");
                    Assert.IsFalse(flag(reader.Consume()), $"{item} is for one step only");
                }
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
