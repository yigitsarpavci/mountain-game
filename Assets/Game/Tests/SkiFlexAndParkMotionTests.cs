using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class SkiFlexAndParkMotionTests
    {
        [Test]
        public void SkiFlex_FlattensCamberAndBowsUnderCarveLoad()
        {
            var airFlex = new SkiFlex { Camber = 1f, Load = 0f, OnSnow = false };
            var standFlex = new SkiFlex { Camber = 1f, Load = 1f, OnSnow = true };
            var carveFlex = new SkiFlex { Camber = 1f, Load = 2.2f, OnSnow = true };

            // In air, camber arches waist relative to ends (ends sit slightly lower than waist).
            float airTip = SkiShape.VerticalFlex(1f, airFlex);
            float airMid = SkiShape.VerticalFlex(-0.11f, airFlex);
            Assert.Less(airTip, airMid, "Unweighted ski in air should hold positive camber arch");

            // Under heavy carving load, ends bow upward relative to standing flat.
            float standTip = SkiShape.VerticalFlex(1f, standFlex);
            float carveTip = SkiShape.VerticalFlex(1f, carveFlex);
            float carveTail = SkiShape.VerticalFlex(-1f, carveFlex);
            Assert.Greater(carveTip, standTip + 0.02f, "Hard carve load should bow ski tip upward");
            Assert.Greater(carveTail, standTip + 0.015f, "Hard carve load should bow ski tail upward");

            // Snowboard flexes similarly (slightly softer bow).
            float boardCarveTip = SkiShape.VerticalFlex(1f, carveFlex, 0f, isBoard: true);
            Assert.Greater(boardCarveTip, 0.04f, "Snowboard should bow under carve load");
        }

        [Test]
        public void SkiFlex_ButterPressesLiftOppositeEndAndBowPressedEnd()
        {
            var nosePress = new SkiFlex { Camber = 1f, Load = 1f, Press = 1f, OnSnow = true };
            var tailPress = new SkiFlex { Camber = 1f, Load = 1f, Press = -1f, OnSnow = true };

            Assert.Greater(SkiShape.VerticalFlex(-1f, nosePress), 0.2f, "Nose butter should lift tail high off the snow");
            Assert.Greater(SkiShape.VerticalFlex(1f, nosePress), 0.05f, "Nose butter should flex tip upward under load");
            Assert.Greater(SkiShape.VerticalFlex(1f, tailPress), 0.25f, "Tail butter should lift nose high into a wheelie");
            Assert.Greater(SkiShape.VerticalFlex(-1f, tailPress), 0.05f, "Tail butter should flex tail upward under load");
        }

        [Test]
        public void SkiFlex_LandingBounceAndHardSnowChatterDeformEnds()
        {
            var spring = new TipFlexSpring();
            spring.Hit(9f);
            float peak = 0f;
            for (int i = 0; i < 40; i++)
            {
                spring.Step(0.01f);
                peak = Mathf.Max(peak, spring.Value);
            }
            Assert.Greater(peak, 0.05f, "Hard landing should deflect tip flex spring");
            for (int i = 0; i < 120; i++) spring.Step(0.01f);
            Assert.Less(Mathf.Abs(spring.Value), 0.005f, "Tip flex spring should damp back to zero");

            var chatterA = new SkiFlex { Camber = 1f, Load = 1f, Chatter = 1f, Phase = 0.5f, OnSnow = true };
            var chatterB = new SkiFlex { Camber = 1f, Load = 1f, Chatter = 1f, Phase = 4.2f, OnSnow = true };
            float tipDiff = Mathf.Abs(SkiShape.VerticalFlex(1f, chatterA) - SkiShape.VerticalFlex(1f, chatterB));
            float midDiff = Mathf.Abs(SkiShape.VerticalFlex(0f, chatterA) - SkiShape.VerticalFlex(0f, chatterB));
            Assert.Greater(tipDiff, 0.005f, "High-speed hard-snow chatter should vibrate the shovel");
            Assert.Less(midDiff, 1e-4f, "Chatter should stay concentrated at tips/tails, not underfoot");
        }

        [Test]
        public void GrabResolution_MapsDirectionsAndModifierToSixDistinctGrabs()
        {
            Assert.AreEqual(GrabKind.None, KeyboardInputReader.ResolveGrab(false, 0f, 0f, false));
            Assert.AreEqual(GrabKind.Safety, KeyboardInputReader.ResolveGrab(true, 0f, 0f, false));
            Assert.AreEqual(GrabKind.Nose, KeyboardInputReader.ResolveGrab(true, 0f, 1f, false));
            Assert.AreEqual(GrabKind.Tail, KeyboardInputReader.ResolveGrab(true, 0f, -1f, false));
            Assert.AreEqual(GrabKind.Mute, KeyboardInputReader.ResolveGrab(true, -1f, 0f, false));
            Assert.AreEqual(GrabKind.Japan, KeyboardInputReader.ResolveGrab(true, 1f, 0f, false));
            Assert.AreEqual(GrabKind.Critical, KeyboardInputReader.ResolveGrab(true, 0f, 0f, true));
        }

        [Test]
        public void TrickTracker_NamesDistinctGrabsAndAwardsTweakBonus()
        {
            var quick = new TrickTracker();
            quick.AddGrab(0.4f, GrabKind.Mute);
            var quickRes = quick.Evaluate();
            Assert.AreEqual("Mute tutuş", quickRes.Name);

            var tweaked = new TrickTracker();
            tweaked.AddGrab(1.0f, GrabKind.Japan);
            var tweakedRes = tweaked.Evaluate();
            Assert.AreEqual("Stil Japan tutuş", tweakedRes.Name);
            Assert.Greater(tweakedRes.Points, quickRes.Points + 80, "Longer tweaked Japan grab should outscore quick Mute");

            // Legacy AddGrab(seconds) without style preserves original "Tutuş" label.
            var legacy = new TrickTracker();
            legacy.AddGrab(0.5f);
            Assert.AreEqual("Tutuş", legacy.Evaluate().Name);
        }

        [Test]
        public void RailBalance_WideBoxIsForgivingAndThinRailFallsOffWhenUnbalanced()
        {
            var box = new RailBalance();
            box.Reset(0.25f);
            for (int i = 0; i < 150; i++)
                box.Step(0f, 0f, RailLayout.Stability(RailKind.Box), 0f, 8f, 0.02f);
            Assert.IsFalse(box.FellOff, "Wide box should self-center gently without falling off");
            Assert.Less(Mathf.Abs(box.Offset), 0.1f);

            var thin = new RailBalance();
            thin.Reset(0.15f);
            for (int i = 0; i < 150 && !thin.FellOff; i++)
                thin.Step(1f, 0f, RailLayout.Stability(RailKind.Kinked), 5f, 8f, 0.02f);
            Assert.IsTrue(thin.FellOff, "Leaning hard into imbalance on a kinked rail should fall off");
            Assert.AreEqual(1f, thin.FallSide);
        }

        [Test]
        public void GrindState_SwitchUpsAndLipPressTricksScoreExtra()
        {
            var path = RailLayout.Path(3);  // kinked rail
            var grind = GrindState.TryCatch(path, RailKind.Kinked, path.PointAt(1f), path.DirectionAt(1f) * 8f);
            Assert.NotNull(grind);
            grind.Across = 1f;

            // Trigger switch-up by steering opposite Across.
            Assert.IsTrue(grind.TrySwitchUp(-1f));
            Assert.AreEqual(-1f, grind.Across);
            Assert.AreEqual(1, grind.SwitchUps);

            // Hold nose press on the rail.
            for (int i = 0; i < 25; i++)
                grind.Step(Quaternion.Euler(0f, grind.HeadingFor(grind.Across, 0f), 0f) * Vector3.forward, 0f, 1f, false, 0.02f);

            var plain = GrindState.Score(RailKind.Kinked, 12f, 90f, skis: true);
            var styled = GrindState.Score(RailKind.Kinked, 12f, 90f, skis: true, grind.SwitchUps, grind.PressTime, grind.LipTrick);
            Assert.Greater(styled.Points, plain.Points + 150, "Switch-up + nose press should add substantial points");
            StringAssert.Contains("Nose press", styled.Name);
            StringAssert.Contains("Switch-up", styled.Name);
            Assert.AreEqual(0, GrindState.Score(RailKind.Kinked, 12f, 90f, skis: true, 1, 0.6f, LipTrickKind.NosePress, fellOff: true).Points,
                "Falling off the rail scores zero");
        }
    
        [Test]
        public void Shapes_InTheAir_AreNamedAndChainInOneJump()
        {
            var t = new TrickTracker();
            void Make(GrabKind kind, float seconds) { for (float s = 0f; s < seconds; s += 0.02f) { t.AddGrab(0.02f); t.RecordGrabStyle(kind, 0.02f); } }
            Make(GrabKind.Daffy, 0.5f);
            int one = t.Evaluate().Points;
            Assert.AreEqual("Daffy", t.Evaluate().Name.Replace("Stil ", "").Replace("Style ", ""));
            Make(GrabKind.Eagle, 0.4f);
            Assert.That(t.Evaluate().Name, Does.Contain("Daffy").And.Contain("Spread Eagle"));
            Assert.Greater(t.Evaluate().Points, one + 120);
            t.Reset();
            t.AddFlip(-360f); t.AddSpin(540f);
            Assert.AreEqual("Cork 540", t.Evaluate().Name);
            Assert.AreEqual(1f, RiderMotor.ChainFactor(1));
            Assert.AreEqual(3f, RiderMotor.ChainFactor(9));
        }

        [Test]
        public void Shapes_KeepTheLegsWholeAndTheSkisWithTheShins([Values(GrabKind.Eagle, GrabKind.Daffy, GrabKind.BackScratcher, GrabKind.IronCross, GrabKind.Twister)] GrabKind kind)
        {
            var p = RiderPoser.Compute(new PoseInput { Skiing = true, Air = 1f, Grab = 1f, GrabStyle = kind, Tweak = 1f });
            foreach (var (hip, knee, foot) in new[] { (p.HipL, p.KneeL, p.FootL), (p.HipR, p.KneeR, p.FootR) })
            {
                Assert.AreEqual(RiderPoser.Thigh, Vector3.Distance(hip, knee), 0.01f, "thigh");
                Assert.AreEqual(RiderPoser.Shin, Vector3.Distance(knee, foot), 0.01f, "shin");
            }
            if (kind == GrabKind.Daffy) { Assert.Greater(p.FootPitchL, 10f, "front tip up"); Assert.Less(p.FootPitchR, -20f, "back tip down"); }
            if (kind == GrabKind.BackScratcher) Assert.Less(p.FootPitchL, -35f, "both tips hang");
            Assert.AreEqual(0f, RiderPoser.Compute(new PoseInput { Skiing = true, Air = 1f }).FootPitchL);
        }
}
}
