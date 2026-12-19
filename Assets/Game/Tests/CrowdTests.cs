using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>Other people keep their own room: where they start, as they move and where they start again.</summary>
    public class CrowdTests
    {
        static void AssertApart(IReadOnlyList<Vector2> people, float gap, string when)
        {
            for (int i = 0; i < people.Count; i++)
                for (int k = i + 1; k < people.Count; k++)
                    Assert.GreaterOrEqual(Vector2.Distance(people[i], people[k]), gap - 0.01f, $"{i} and {k} {when}");
        }

        [Test]
        public void GridQueriesMatchTheFullScan()
        {
            var rng = new System.Random(7);
            var list = new List<Vector2>();
            var grid = new PointGrid();
            var motion = new List<Vector2>();
            for (int i = 0; i < 150; i++)
            {
                var p = new Vector2((float)rng.NextDouble() * 120f - 60f, (float)rng.NextDouble() * 120f - 60f);
                list.Add(p); grid.Add(p); motion.Add(new Vector2(0f, -(float)rng.NextDouble() * 10f));
            }
            for (int round = 0; round < 40; round++)
            {
                int m = rng.Next(list.Count);
                var q = round % 5 == 0 ? NpcSpacing.Nowhere : new Vector2((float)rng.NextDouble() * 120f - 60f, (float)rng.NextDouble() * 120f - 60f);
                list[m] = q; grid[m] = q;
                for (int s = 0; s < 30; s++)
                {
                    int self = rng.Next(list.Count);
                    var at = list[self];
                    var to = at + new Vector2((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f) * 3f;
                    Assert.AreEqual(NpcSpacing.Clear(at, list, 3f, self), NpcSpacing.Clear(at, grid, 3f, self));
                    Assert.AreEqual(NpcSpacing.Crowds(at, to, list, self, 1.5f), NpcSpacing.Crowds(at, to, grid, self, 1.5f));
                    Assert.AreEqual(NpcSpacing.KeepApart(null, at, to, list, self, 0.8f, 0.3f, 1f), NpcSpacing.KeepApart(null, at, to, grid, self, 0.8f, 0.3f, 1f));
                    Assert.AreEqual(NpcSpacing.Avoid(at, to - at + Vector2.up, list, self, 2.4f, out float a),
                                    NpcSpacing.Avoid(at, to - at + Vector2.up, grid, self, 2.4f, out float b));
                    Assert.AreEqual(a, b);
                    NpcSpacing.Yield(at, Vector2.down, 12f, list, motion, self, out float s1, out float l1);
                    NpcSpacing.Yield(at, Vector2.down, 12f, grid, motion, self, out float s2, out float l2);
                    Assert.AreEqual(s1, s2, 1e-5f); Assert.AreEqual(l1, l2, 1e-5f);
                }
            }
            grid.RemoveRange(100, 50); list.RemoveRange(100, 50);
            Assert.AreEqual(list.Count, grid.Count);
            Assert.AreEqual(NpcSpacing.Clear(list[3], list, 3f, 3), NpcSpacing.Clear(list[3], grid, 3f, 3));
        }

        [Test]
        public void ThoseOfferedTheVerySameSpotStillStandApart()
        {
            var map = new ObstacleMap();
            map.Add(Footprint.Circle(Vector2.zero, 1.5f));
            var taken = new List<Vector2>();
            for (int i = 0; i < 40; i++)
            {
                var at = NpcSpacing.Spread(() => Vector2.zero, map, 0.55f, taken, 1.6f);
                Assert.IsTrue(map.Free(at, 0.55f), $"{i} at {at}");
                taken.Add(at);
            }
            AssertApart(taken, 1.6f, "at the start");
        }

        [Test]
        public void AVillageFullStartsSpreadOutAndClearOfThePlayer()
        {
            var random = new System.Random(5);
            Vector2 Street() => new((float)random.NextDouble() * 16f - 8f, (float)random.NextDouble() * 90f - 45f);
            var home = new Vector2(0f, -20f);
            var taken = new List<Vector2>();
            for (int i = 0; i < 34; i++)
                taken.Add(NpcSpacing.Spread(Street, null, 0.5f, taken, 1.6f, keepAway: home, keepRadius: 6f));
            AssertApart(taken, 1.6f, "in the street");
            foreach (var at in taken) Assert.GreaterOrEqual(Vector2.Distance(at, home), 6f);
        }

        /// <summary>Walks everyone toward their goals as the crowd does, checking their room at every step.</summary>
        static void Walk(List<Vector2> people, IReadOnlyList<Vector2> goals, float seconds)
        {
            const float dt = 0.02f;
            for (float time = 0f; time < seconds; time += dt)
                for (int i = 0; i < people.Count; i++)
                {
                    var to = goals[i] - people[i];
                    if (to.magnitude < 0.3f) continue;
                    var way = NpcSpacing.Avoid(people[i], to, people, i, 2.4f, out float pace);
                    people[i] = NpcSpacing.KeepApart(null, people[i], people[i] + way * (1.1f * pace * dt), people, i,
                                                     NpcSpacing.WalkerGap, 0.3f, 2.5f * dt);
                    AssertApart(people, NpcSpacing.WalkerGap, $"after {time:F2} s");
                }
        }

        [Test]
        public void WalkersAllMakingForOneSpotNeverPileUp()
        {
            var people = new List<Vector2>();
            var goals = new List<Vector2>();
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI * 2f / 12f;
                people.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 5f);
                goals.Add(Vector2.zero);
            }
            Walk(people, goals, 12f);
        }

        [Test]
        public void TwoMeetingHeadOnPassEachOther()
        {
            var people = new List<Vector2> { new(0f, -5f), new(0f, 5f) };
            var goals = new List<Vector2> { new(0f, 5f), new(0f, -5f) };
            Walk(people, goals, 16f);
            for (int i = 0; i < 2; i++) Assert.Less(Vector2.Distance(people[i], goals[i]), 0.35f, $"{i} ended at {people[i]}");
        }

        [Test]
        public void SomeoneWalkedIntoStepsAside()
        {
            const float dt = 0.02f;
            var people = new List<Vector2> { new(0f, -2f), Vector2.zero };       // the first is the player
            for (int i = 0; i < 200; i++)
            {
                people[0] += new Vector2(0f, 1.4f * dt);
                people[1] = NpcSpacing.KeepApart(null, people[1], people[1], people, 1, NpcSpacing.WalkerGap, 0.3f, 2.5f * dt);
                Assert.Greater(Vector2.Distance(people[0], people[1]), NpcSpacing.WalkerGap - 0.1f);
            }
        }

        static Piste Wide() => new("Test", Grade.Blue, 20f, 0f, new Vector2(0f, 0f), new Vector2(0f, 400f));

        /// <summary>Skis some people down one run as the crowd does, without the weave.</summary>
        static void Slide(Piste piste, float[] distance, float[] cruise, float seconds)
        {
            const float dt = 0.02f;
            int n = distance.Length;
            var side = new float[n];
            var speed = (float[])cruise.Clone();
            var at = new List<Vector2>();
            var motion = new List<Vector2>();
            for (int i = 0; i < n; i++)
            {
                at.Add(NpcSpacing.OnRun(piste, distance[i], 0f));
                motion.Add(new Vector2(0f, speed[i]));
            }
            for (float time = 0f; time < seconds; time += dt)
                for (int i = 0; i < n; i++)
                {
                    speed[i] = Mathf.MoveTowards(speed[i], cruise[i], 1.6f * dt);
                    NpcSpacing.Yield(at[i], NpcSpacing.Downhill(piste, distance[i]), Mathf.Clamp(speed[i] * 1.5f, 5f, 16f),
                                     at, motion, i, out float shift, out float limit);
                    if (speed[i] > limit) speed[i] = Mathf.MoveTowards(speed[i], limit, 9f * dt);
                    float wanted = Mathf.Clamp(shift != 0f ? side[i] + shift : 0f, -18f, 18f);
                    float newSide = Mathf.MoveTowards(side[i], wanted, NpcSteering.SideSpeed(speed[i]) * dt);
                    float newDistance = distance[i] + speed[i] * dt;
                    if (!NpcSpacing.Glide(piste, distance[i], side[i], ref newDistance, ref newSide, at, i))
                        speed[i] = Mathf.MoveTowards(speed[i], 0f, 10f * dt);
                    motion[i] = new Vector2(0f, (newDistance - distance[i]) / dt);
                    distance[i] = newDistance;
                    side[i] = newSide;
                    at[i] = NpcSpacing.OnRun(piste, newDistance, newSide);
                    AssertApart(at, NpcSpacing.SkierGap, $"after {time:F2} s");
                }
        }

        [Test]
        public void ASkierGetsRoundOneWhoHasStopped()
        {
            var distance = new[] { 70f, 40f };
            Slide(Wide(), distance, new[] { 0f, 8f }, 10f);
            Assert.Greater(distance[1], 90f, "the one behind went by");
            Assert.AreEqual(70f, distance[0], 0.01f);
        }

        [Test]
        public void SkiersBunchedOnARunNeverCloseInOnOneAnother()
        {
            var distance = new[] { 52f, 48f, 44f, 40f, 36f, 32f, 28f, 24f };
            var cruise = new[] { 4f, 9f, 6f, 11f, 5f, 8f, 10f, 7f };
            Slide(Wide(), distance, cruise, 20f);
            foreach (float far in distance) Assert.Greater(far, 70f, "all of them got on their way");
        }

        [Test]
        public void NobodyStartsAgainInViewOrOnTopOfAnother()
        {
            // Six runs from one summit, with the player there looking north.
            var runs = new List<Piste>();
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                runs.Add(new Piste("Spoke", Grade.Blue, 20f, 0f, Vector2.zero, new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * 900f));
            }
            var sight = new Sight(new Vector2(0f, 7f), Vector2.up);
            var taken = new List<Vector2>();
            for (int i = 0; i < 24; i++) taken.Add(NpcSpacing.Nowhere);
            for (int i = 0; i < 24; i++)
            {
                var run = runs[i % 6];
                float distance = NpcSpacing.RestartDistance(run, 25f, run.Length * 0.8f, 9f, null, taken, i,
                                                            NpcSpacing.RestartGap, sight);
                Assert.Greater(distance, 0f, $"room for number {i}");
                taken[i] = run.PointAt(distance);
                Assert.IsFalse(sight.Notices(taken[i]), $"{i} appeared in view at {taken[i]}");
            }
            AssertApart(taken, NpcSpacing.RestartGap, "at the top");
        }

        [Test]
        public void WhatIsNearOrAheadIsNoticed()
        {
            var sight = new Sight(Vector2.zero, Vector2.up);
            Assert.IsTrue(sight.Notices(new Vector2(0f, -20f)), "close behind");
            Assert.IsTrue(sight.Notices(new Vector2(30f, 100f)), "ahead");
            Assert.IsFalse(sight.Notices(new Vector2(0f, -100f)), "well behind");
            Assert.IsFalse(sight.Notices(new Vector2(0f, 300f)), "too far to see");
        }

        [Test]
        public void FigureFurtherOffIsPosedLessOften()
        {
            Assert.AreEqual(1, NpcCrowd.PoseEvery(5f, false));
            Assert.Greater(NpcCrowd.PoseEvery(35f, false), NpcCrowd.PoseEvery(20f, false));
            Assert.Greater(NpcCrowd.PoseEvery(10f, true), NpcCrowd.PoseEvery(10f, false));
        }
    }
}
