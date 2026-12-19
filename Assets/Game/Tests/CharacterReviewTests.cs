using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>Guards for the character review: no pops between poses, no impossible joints.</summary>
    public class CharacterReviewTests
    {
        [Test]
        public void AJointWithAHintAlongTheLimbStillKeepsBothBonesTheirLength()
        {
            var hip = new Vector3(0f, 0.9f, 0f);
            var foot = new Vector3(0f, 0.15f, 0.2f);
            var knee = RiderPoser.SolveJoint(hip, foot, RiderPoser.Thigh, RiderPoser.Shin, foot - hip);
            Assert.AreEqual(RiderPoser.Thigh, Vector3.Distance(hip, knee), 1e-3f);
            Assert.AreEqual(RiderPoser.Shin, Vector3.Distance(knee, foot), 1e-3f);
        }

        [Test]
        public void AHockeyStopAndARailSlideBeginWithoutAJump()
        {
            var before = new PoseInput { Skiing = true, Brake = 0.5f, Compress = 0.05f, Lean = 20f, CarveL = 0.4f, CarveR = 0.4f, Edge = 0.4f };
            var a = before; a.BrakeTurn = 0.0009f;
            var b = before; b.BrakeTurn = 0.0011f;
            AssertClose(RiderPoser.Compute(a), RiderPoser.Compute(b), "hockey stop");

            var c = before; c.Brake = 0f; c.RailAcross = 0.0009f;
            var d = before; d.Brake = 0f; d.RailAcross = 0.0011f;
            AssertClose(RiderPoser.Compute(c), RiderPoser.Compute(d), "rail slide");
        }

        [Test]
        public void TheLegsGiveOnlyOnceInAHockeyStop()
        {
            var stop = new PoseInput { Skiing = true, BrakeTurn = 1f };
            var pressed = stop; pressed.Compress = 0.06f;
            float drop = RiderPoser.Compute(stop).Hip.y - RiderPoser.Compute(pressed).Hip.y;
            Assert.AreEqual(0.06f, drop, 0.012f);
        }

        [Test]
        public void TheHeadNeverTurnsFurtherThanANeckCan()
        {
            var p = RiderPoser.Compute(new PoseInput { Skiing = true, Switch = 1f, Turn = 1f, Look = 80f, Still = 1f, Idle = 7f });
            float gaze = Mathf.Atan2(p.Gaze.x, p.Gaze.z) * Mathf.Rad2Deg;
            Assert.LessOrEqual(Mathf.Abs(Mathf.DeltaAngle(p.StanceYaw + p.Twist, gaze)), RiderPoser.NeckTurn + 0.5f);
        }

        [Test]
        public void ASnowboarderRidingSwitchLooksTheWayTheyAreGoing()
        {
            var regular = RiderPoser.Compute(new PoseInput { Board = true });
            var riddenSwitch = RiderPoser.Compute(new PoseInput { Board = true, Switch = 1f });
            Assert.Greater(regular.Gaze.z, 0.5f);
            Assert.Less(riddenSwitch.Gaze.z, -0.5f, "over the other shoulder, toward the end that leads");
            Assert.Less(Mathf.Abs(regular.Twist), 60f);
            Assert.Greater(Mathf.Abs(regular.Twist), 5f, "the chest opens toward the nose with the shoulders");
        }

        [Test]
        public void ASnowboardersShouldersTurnTheWayTheBoardIsTurning()
        {
            foreach (float sw in new[] { 0f, 1f })
            {
                float way = sw > 0.5f ? -1f : 1f;
                RiderPose At(float edge, float lean) => RiderPoser.Compute(new PoseInput { Board = true, Skiing = true, Switch = sw, Edge = edge, Lean = lean * RiderPoser.FullCarveLean, Speed = 0.6f });
                // Opening toward the nose is a negative twist riding regular, a positive one riding switch.
                float heel = At(-1f, -1f).Twist * way, toe = At(1f, 1f).Twist * way, flat = At(0f, 0f).Twist * way;
                Assert.Less(heel, flat - 8f, "open on the heel edge");
                Assert.Greater(toe, flat + 5f, "closed on the toe edge");
                Assert.Greater(At(1f, 0f).Twist * way, flat + 8f, "the shoulders go before the board does");
                // Nothing jumps on the way from one edge to the other.
                var last = At(-1f, -1f);
                for (int k = 1; k <= 60; k++)
                {
                    var next = At(Mathf.Min(1f, -1f + k / 15f), -1f + k / 30f);
                    foreach (var (a, b) in new[] { (last.HandL, next.HandL), (last.HandR, next.HandR), (last.KneeL, next.KneeL), (last.KneeR, next.KneeR), (last.ElbowL, next.ElbowL), (last.ElbowR, next.ElbowR) })
                        Assert.Less(Vector3.Distance(a, b), 0.09f, $"switch {sw} step {k}");
                    last = next;
                }
            }
        }

        [Test]
        public void PolesStayInOnePieceWhileSittingDownOnSkis()
        {
            var last = RiderPoser.Compute(new PoseInput { Skiing = true });
            for (int k = 1; k <= 100; k++)
            {
                var next = RiderPoser.Compute(new PoseInput { Skiing = true, Sit = k / 100f, Chair = true });
                Assert.Less(Vector3.Distance(last.PoleTipL, next.PoleTipL), 0.15f, "left tip at sit " + k);
                Assert.Less(Vector3.Distance(last.PoleTipR, next.PoleTipR), 0.15f, "right tip at sit " + k);
                last = next;
            }
        }

        [Test]
        public void ABlendCarriesTheWristsAlong()
        {
            var a = new RiderPose { WristL = 20f, WristR = -10f, Gaze = Vector3.forward };
            var b = new RiderPose { Gaze = Vector3.forward };
            var mid = RiderPoser.Between(a, b, 0.5f);
            Assert.AreEqual(10f, mid.WristL, 1e-4f);
            Assert.AreEqual(-5f, mid.WristR, 1e-4f);
        }

        [Test]
        public void APuppetsStepsMatchTheGroundItCovers()
        {
            float cycle = RiderPoser.WalkCycleDistance(0.85f, 0f);
            Assert.AreEqual(Mathf.PI * 0.5f, Puppet.Stride(0f, cycle * 0.25f), 1e-3f);
        }

        [Test]
        public void APuppetEasesIntoAHockeyStopAndTheWingsuit()
        {
            var to = new PoseInput { BrakeTurn = 1f, RailAcross = -1f, Fly = 1f, SpeedBar = 1f, Pitch = 1f };
            var mid = Puppet.Ease(default, to, 10f, 0.07f);
            Assert.That(mid.BrakeTurn, Is.InRange(0.2f, 0.8f));
            Assert.That(mid.RailAcross, Is.InRange(-0.8f, -0.2f));
            Assert.That(mid.Fly, Is.InRange(0.2f, 0.8f));
            Assert.That(mid.SpeedBar, Is.InRange(0.2f, 0.8f));
            Assert.That(mid.Pitch, Is.InRange(0.2f, 0.8f));
        }

        [Test]
        public void TheNeckEasesIntoItsLimitRatherThanStoppingDead()
        {
            Assert.AreEqual(40f, RiderPoser.NeckEase(40f), 1e-4f, "free well short of the limit");
            float last = RiderPoser.NeckFree;
            for (float wanted = RiderPoser.NeckFree + 5f; wanted < 200f; wanted += 5f)
            {
                float eased = RiderPoser.NeckEase(wanted);
                Assert.Greater(eased, last, "still turning a little further");
                Assert.Less(eased, RiderPoser.NeckTurn + 1e-3f, "never past the limit");
                Assert.AreEqual(-eased, RiderPoser.NeckEase(-wanted), 1e-4f);
                last = eased;
            }
        }

        [Test]
        public void AWingsuitFlyerSpreadsArchesAndLooksAhead()
        {
            var p = RiderPoser.Compute(new PoseInput { Skiing = true, Fly = 1f });
            Assert.Less(p.HandL.x, p.ShoulderL.x - 0.45f, "left arm out wide");
            Assert.Greater(p.HandR.x, p.ShoulderR.x + 0.45f, "right arm out wide");
            Assert.Less(p.HandL.y, p.ShoulderL.y, "arms swept back toward the hips");
            Assert.Less(p.Chest.z, p.Hip.z, "the back arched, not rounded");
            Assert.Greater(p.Gaze.y, 0.6f, "the head up, looking along the flight");
            Assert.Greater(p.FootR.x - p.FootL.x, 0.5f, "legs spread for the leg wing");
            Assert.Less(Vector3.Distance(p.HipL, p.FootL), RiderPoser.LongestLeg - 0.004f, "knees a little bent");
            Assert.AreEqual(RiderPoser.Thigh, Vector3.Distance(p.HipL, p.KneeL), 1e-3f);
            Assert.AreEqual(RiderPoser.Shin, Vector3.Distance(p.KneeL, p.FootL), 1e-3f);
        }

        [Test]
        public void OnAChairTheSkisDangleAndBothPolesGoToOneHand()
        {
            var a = RiderPoser.Compute(new PoseInput { Skiing = true, Sit = 1f, Chair = true, Idle = 0.5f });
            var b = RiderPoser.Compute(new PoseInput { Skiing = true, Sit = 1f, Chair = true, Idle = 2.5f });
            Assert.Greater(Mathf.Abs(a.FootL.z - b.FootL.z), 0.02f, "hanging skis swing");
            var c = RiderPoser.Compute(new PoseInput { Skiing = true, Sit = 1f, Chair = true, Bar = 1f, Idle = 0.5f });
            var d = RiderPoser.Compute(new PoseInput { Skiing = true, Sit = 1f, Chair = true, Bar = 1f, Idle = 2.5f });
            Assert.AreEqual(c.FootL.z, d.FootL.z, 1e-4f, "still on the footrest");
            Assert.AreEqual(RiderPoser.PoleLength, Vector3.Distance(a.HandL, a.PoleTipL), 1e-3f);
            Assert.Less(a.PoleTipL.x, a.HandL.x, "the poles hang outside the left leg");
            Assert.AreEqual(0f, RiderPoser.ChairPoleHand(0.2f, true));
            Assert.AreEqual(1f, RiderPoser.ChairPoleHand(1f, true));
            Assert.AreEqual(0f, RiderPoser.ChairPoleHand(1f, false));
        }

        [Test]
        public void RiderStyleBodyProportionsStayWithinRealisticBounds()
        {
            var extremeLow = new RiderStyle { Height = 0.2f, Build = -5f, SkinTone = -99 }.Clamped();
            Assert.AreEqual(RiderStyle.MinHeight, extremeLow.Height, 1e-4f);
            Assert.AreEqual(0f, extremeLow.Build, 1e-4f);
            Assert.AreEqual(RiderStyle.DefaultSkinTone, extremeLow.SkinTone);
            Assert.Greater(extremeLow.BuildScale, 0.8f);

            var extremeHigh = new RiderStyle { Height = 3f, Build = 5f, SkinTone = 99, JacketSwatch = 99 }.Clamped();
            Assert.AreEqual(RiderStyle.MaxHeight, extremeHigh.Height, 1e-4f);
            Assert.AreEqual(1f, extremeHigh.Build, 1e-4f);
            Assert.AreEqual(RiderStyle.SkinToneCount - 1, extremeHigh.SkinTone);
            Assert.AreEqual(RiderStyle.SwatchCount - 1, extremeHigh.JacketSwatch);
            Assert.Less(extremeHigh.BuildScale, 1.25f);

            Assert.AreEqual(RiderStyle.ForNpc(42), RiderStyle.ForNpc(42), "NPC outfit style is deterministic");
        }

        static void AssertClose(in RiderPose a, in RiderPose b, string what)
        {
            const float most = 0.02f;
            Assert.Less(Vector3.Distance(a.Hip, b.Hip), most, what + ": hips");
            Assert.Less(Vector3.Distance(a.Chest, b.Chest), most, what + ": chest");
            Assert.Less(Vector3.Distance(a.Head, b.Head), most, what + ": head");
            Assert.Less(Vector3.Distance(a.HandL, b.HandL), most, what + ": left hand");
            Assert.Less(Vector3.Distance(a.HandR, b.HandR), most, what + ": right hand");
            Assert.Less(Vector3.Distance(a.FootL, b.FootL), most, what + ": left foot");
            Assert.Less(Vector3.Distance(a.FootR, b.FootR), most, what + ": right foot");
            Assert.Less(Vector3.Angle(a.Gaze, b.Gaze), 2f, what + ": gaze");
        }
    }
}
