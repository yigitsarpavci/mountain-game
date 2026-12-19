using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class IceClimbTests
    {
        GameObject made;

        /// <summary>A plain leaning wall 20 m high and 10 m wide, facing +z.</summary>
        IceWall Wall()
        {
            made = new GameObject("ice test");
            var wall = made.AddComponent<IceWall>();
            wall.outward = Vector3.forward;
            wall.width = 10f;
            wall.face = new Vector3[IceWall.Across * IceWall.Up];
            wall.crest = new Vector3[IceWall.Across];
            for (int c = 0; c < IceWall.Across; c++)
            {
                float x = Mathf.Lerp(-5f, 5f, c / (IceWall.Across - 1f));
                for (int r = 0; r < IceWall.Up; r++)
                {
                    float g = r / (IceWall.Up - 1f);
                    wall.face[r * IceWall.Across + c] = new Vector3(x, 20f * g, -3f * g);
                }
                wall.crest[c] = new Vector3(x, 20f, -5f);
            }
            return wall;
        }

        [TearDown]
        public void Clean() { if (made) Object.DestroyImmediate(made); }

        [Test]
        public void SteadyClimbingReachesTheTopAndStandsOnTheCrest()
        {
            var climb = new IceClimb(Wall(), 0.5f, false);
            bool done = false;
            var before = climb.Place();
            for (float t = 0f; t < 90f && !done; t += 0.02f)
            {
                done = !climb.Step(1f, 0f, false, 0.02f, out var stand);
                if (done) { Assert.Less((stand - new Vector3(0f, 20f, -5f)).magnitude, 0.05f); break; }
                var now = climb.Place();
                Assert.Less((now - before).magnitude, 0.2f, $"no jump at {t:F1} s in {climb.State}");
                before = now;
            }
            Assert.IsTrue(done);
            Assert.GreaterOrEqual(climb.Screws.Count, 4);
        }

        [Test]
        public void HurryingTooLongSlipsAndTheRopeCatchesAtTheLastScrew()
        {
            var climb = new IceClimb(Wall(), 0.5f, false);
            bool slipped = false;
            float highest = 0f;
            for (float t = 0f; t < 120f; t += 0.02f)
            {
                // Up and down, never resting.
                float way = climb.Height > 14f ? -1f : climb.Height < 11f ? 1f : Mathf.Sin(t) > 0f ? 1f : -1f;
                Assert.IsTrue(climb.Step(way, 0f, true, 0.02f, out _));
                highest = Mathf.Max(highest, climb.Height);
                if (climb.State == IceClimb.Phase.Slipping) slipped = true;
                else if (slipped) break;
            }
            Assert.IsTrue(slipped);
            Assert.AreEqual(IceClimb.Phase.Climbing, climb.State);
            Assert.Greater(climb.Height, highest - IceClimb.ScrewEvery - 3f, "the rope caught the fall");
            Assert.Greater(climb.Grip, 0.3f);
        }

        [Test]
        public void RopingDownComesToTheFoot()
        {
            var climb = new IceClimb(Wall(), 0.5f, true);
            bool done = false;
            for (float t = 0f; t < 20f && !done; t += 0.02f)
            {
                done = !climb.Step(0f, 0f, false, 0.02f, out var stand);
                if (done) { Assert.Less(stand.y, 0.1f); Assert.Greater(stand.z, 0.5f); }
            }
            Assert.IsTrue(done);
        }

        [Test]
        public void TheClimberKeepsHoldAndNoLimbGoesIntoTheIce()
        {
            for (int tilt = 0; tilt <= 2; tilt++)
            for (float c = 0f; c < 1f; c += 0.02f)
            {
                float lean = tilt * 0.14f;
                var p = RiderPoser.Compute(new PoseInput { Ice = 1f, IceCycle = c, IceTilt = lean, SkiBoots = 1f });
                float Wall(float y) => IceClimb.Reach + (y - 1f) * lean;
                foreach (var v in new[] { p.KneeL, p.KneeR, p.ElbowL, p.ElbowR, p.HandL, p.HandR, p.Head, p.Chest })
                    Assert.Less(v.z, Wall(v.y) + 0.02f, $"tilt {lean} cycle {c:F2} at {v}");
                int holding = 0;
                foreach (float turn in new[] { RiderPoser.IceHandL, RiderPoser.IceHandR, RiderPoser.IceFootL, RiderPoser.IceFootR })
                {
                    RiderPoser.IceLimb(c, turn, out _, out float drawn);
                    if (drawn < 0.01f) holding++;
                }
                Assert.GreaterOrEqual(holding, 2);
                Assert.That((p.KneeL - p.HipL).magnitude, Is.EqualTo(RiderPoser.Thigh).Within(0.01f));
            }
        }
    }
}
