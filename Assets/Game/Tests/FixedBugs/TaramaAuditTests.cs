using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class TaramaAuditTests
    {
        static int Card(string text)
        {
            int rank = "23456789TJQKA".IndexOf(text[0]), suit = "cdhs".IndexOf(text[1]);
            return suit * 13 + rank;
        }

        [Test]
        public void PokerHand_SpanEvaluate_MatchesListOverloadAndHandlesEmpty()
        {
            Assert.AreEqual(0, PokerHand.Evaluate(null));
            Assert.AreEqual(0, PokerHand.Evaluate(Array.Empty<int>()));
            Assert.AreEqual(0, PokerHand.EvaluateSpan(ReadOnlySpan<int>.Empty));

            string[] hands =
            {
                "Ah Kd 9c 7s 4d 3h 2c",     // high card
                "Ah Ad 9c 7s 4d 3h 2c",     // pair
                "Ah Ad Kc Ks 5d 5h 2c",     // three pairs -> two pair (A, K) with 5 kicker
                "Ah Ad Ac 9s 4d 3h 2c",     // trips
                "Ah 2d 3c 4s 5d Kh 9c",     // wheel straight
                "Ah Th 7h 4h 2h Kd Kc",     // flush
                "Kh Kd Kc 5s 5d 5h 2c",     // two trips -> full house K over 5
                "Ah Ad Ac As 2d 2h 2s",     // quads + trips -> quads A with 2 kicker
                "9h 8h 7h 6h 5h Ad Ac"      // straight flush
            };

            int prev = -1;
            foreach (var h in hands)
            {
                int[] cards = Array.ConvertAll(h.Split(' '), Card);
                int listScore = PokerHand.Evaluate(cards);
                int spanScore = PokerHand.EvaluateSpan(cards);
                Assert.AreEqual(listScore, spanScore, h);
                Assert.Greater(spanScore, prev, h);
                prev = spanScore;
            }
        }

        [Test]
        public void PokerBrain_Equity_IsDeterministicAndBounded()
        {
            var holeAces = new[] { Card("As"), Card("Ah") };
            var holeJunk = new[] { Card("7c"), Card("2d") };
            var empty = Array.Empty<int>();

            Assert.AreEqual(1f, PokerBrain.Equity(holeAces, empty, 0, new System.Random(1)));

            float run1 = PokerBrain.Equity(holeAces, empty, 2, new System.Random(42), 200);
            float run2 = PokerBrain.Equity(holeAces, empty, 2, new System.Random(42), 200);
            Assert.AreEqual(run1, run2, "Same seed must produce identical equity.");
            Assert.That(run1, Is.InRange(0.55f, 0.9f));

            float junk = PokerBrain.Equity(holeJunk, empty, 2, new System.Random(42), 200);
            Assert.Less(junk, run1);
        }

        [Test]
        public void LiftSystem_WaitDisplaySeconds_ClampsOverflowAndInfinity()
        {
            Assert.AreEqual(999, LiftSystem.WaitDisplaySeconds(float.PositiveInfinity));
            Assert.AreEqual(999, LiftSystem.WaitDisplaySeconds(float.MaxValue));
            Assert.AreEqual(999, LiftSystem.WaitDisplaySeconds(float.NaN));
            Assert.AreEqual(0, LiftSystem.WaitDisplaySeconds(-3f));
            Assert.AreEqual(1, LiftSystem.WaitDisplaySeconds(0.1f));
            Assert.AreEqual(13, LiftSystem.WaitDisplaySeconds(12.2f));
        }

        [Test]
        public void LiftLine_SecondsUntil_ReturnsInfinityWhenFull_AndBarLoweredBoundsSafe()
        {
            MountainShape.Use(MapId.Zirve);
            var lineGo = new GameObject("TestLift");
            var c0 = new GameObject("C0");
            var c1 = new GameObject("C1");
            var p0 = new GameObject("P0");
            var p1 = new GameObject("P1");
            try
            {
                var line = lineGo.AddComponent<LiftLine>();
                line.carriers = new[] { c0.transform, c1.transform };
                line.Occupy(0, p0);
                line.Occupy(1, p1);

                float wait = line.SecondsUntil(line.Loop.BoardUp);
                Assert.IsTrue(float.IsPositiveInfinity(wait), "Full lift should report positive infinity wait.");
                Assert.AreEqual(999, LiftSystem.WaitDisplaySeconds(wait));

                Assert.AreEqual(0f, line.BarLowered(-1));
                Assert.AreEqual(0f, line.BarLowered(99));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(p1);
                UnityEngine.Object.DestroyImmediate(p0);
                UnityEngine.Object.DestroyImmediate(c1);
                UnityEngine.Object.DestroyImmediate(c0);
                UnityEngine.Object.DestroyImmediate(lineGo);
            }
        }

        [Test]
        public void PingSystem_ProjectIndicator_MirrorsOnlyNegativeZ()
        {
            const float screenH = 1080f, uiW = 1920f, uiH = 1080f;

            // On-screen center point is not clamped.
            bool offCenter = PingSystem.ProjectIndicator(new Vector3(960f, 540f, 20f), screenH, uiW, uiH, out _, out _, out string arrowCenter);
            Assert.IsFalse(offCenter);
            Assert.IsNull(arrowCenter);

            // Small positive z on the right side must stay on the right (not mirrored).
            bool offNear = PingSystem.ProjectIndicator(new Vector3(1700f, 540f, 0.02f), screenH, uiW, uiH, out float nearX, out _, out string arrowNear);
            Assert.IsTrue(offNear);
            Assert.Greater(nearX, uiW * 0.5f);
            Assert.AreEqual(">", arrowNear);

            // Negative z with screen.x on the left (mirrored by negative perspective divide) flips to the right edge.
            bool offBehind = PingSystem.ProjectIndicator(new Vector3(200f, 540f, -2f), screenH, uiW, uiH, out float behindX, out _, out string arrowBehind);
            Assert.IsTrue(offBehind);
            Assert.Greater(behindX, uiW * 0.5f);
            Assert.AreEqual(">", arrowBehind);
        }

        [Test]
        public void RouletteStation_PocketAngle_HandlesOutOfRangeSafely()
        {
            Assert.AreEqual(0f, RouletteStation.PocketAngle(0), 1e-4f);
            Assert.AreEqual(0f, RouletteStation.PocketAngle(-1), 1e-4f);
            Assert.AreEqual(0f, RouletteStation.PocketAngle(99), 1e-4f);
            for (int n = 0; n <= 36; n++)
                Assert.That(RouletteStation.PocketAngle(n), Is.InRange(0f, 360f));
        }

        [Test]
        public void ObstacleMap_FreeLength_HandlesZeroRadiusSafely()
        {
            var map = new ObstacleMap();
            map.Add(Footprint.Circle(new Vector2(5f, 0f), 1f));
            float free = map.FreeLength(Vector2.zero, new Vector2(10f, 0f), 0f, 4f);
            Assert.IsFalse(float.IsNaN(free));
            Assert.That(free, Is.InRange(0f, 10f));
        }

        [Test]
        public void TreeInstancer_ExecutesAfterDistanceCuller()
        {
            var cullerOrder = typeof(DistanceCuller).GetCustomAttribute<DefaultExecutionOrder>();
            var instancerOrder = typeof(TreeInstancer).GetCustomAttribute<DefaultExecutionOrder>();
            Assert.IsNotNull(cullerOrder);
            Assert.IsNotNull(instancerOrder);
            Assert.Greater(instancerOrder.order, cullerOrder.order,
                "TreeInstancer must run strictly after DistanceCuller so ShowsNear reflects the current frame.");
        }

        [Test]
        public void FollowCamera_CachesActiveInstanceAndClearsInFirstPersonOnDisable()
        {
            bool savedFpv = FollowCamera.Fpv;
            var camGo = new GameObject("TestFollowCam");
            try
            {
                var cam = camGo.AddComponent<FollowCamera>();
                FollowCamera.Fpv = false;
                Assert.IsFalse(FollowCamera.ShowsFirstPerson);

                FollowCamera.SetFirstPerson(true);
                Assert.IsTrue(FollowCamera.ShowsFirstPerson);

                cam.enabled = false;
                Assert.IsFalse(FollowCamera.InFirstPerson);
            }
            finally
            {
                FollowCamera.Fpv = savedFpv;
                if (camGo) UnityEngine.Object.DestroyImmediate(camGo);
            }
        }
    }
}
