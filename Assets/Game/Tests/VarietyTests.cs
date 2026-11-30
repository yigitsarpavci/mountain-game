using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>Things that repeat do not repeat exactly, and still stay within sense.</summary>
    public class VarietyTests
    {
        [Test]
        public void EachSlotsEventComesAtItsOwnMomentAndFitsInside()
        {
            float first = -1f;
            bool differs = false;
            int last = int.MinValue;
            for (float time = 0f; time < 200f; time += 0.05f)
            {
                float since = Rhythm.Since(time, 7, 10f, 4f, out int index);
                Assert.That(since, Is.InRange(-6.001f, 10.001f));
                if (index == last || since < 0f) continue;
                last = index;
                float starts = Mathf.Repeat(time - since, 10f);
                if (first < 0f) first = starts;
                else differs |= Mathf.Abs(starts - first) > 0.5f;
            }
            Assert.IsTrue(differs, "not by the clock");
        }

        [Test]
        public void AHorseLeftStandingDoesMoreThanOneThing()
        {
            var seen = new System.Collections.Generic.HashSet<HorseVisual.Fidget>();
            for (float time = 0f; time < 300f; time += 0.1f)
            {
                seen.Add(HorseVisual.FidgetAt(time, 42, out float amount, out _));
                Assert.That(amount, Is.InRange(0f, 1f));
            }
            Assert.GreaterOrEqual(seen.Count, 4);
        }

        [Test]
        public void ChairsSwingDifferentlyAndMoreInAWind()
        {
            float calm = 0f, windy = 0f;
            for (float time = 0f; time < 60f; time += 0.1f)
            {
                calm = Mathf.Max(calm, Mathf.Abs(Breeze.Swing(time, 3, 0f, 1f, 1f).y));
                windy = Mathf.Max(windy, Mathf.Abs(Breeze.Swing(time, 3, 0f, 14f, 1f).y));
                Assert.Less(Breeze.Swing(time, 3, 14f, 20f, 1f).magnitude, 18f);
            }
            Assert.Greater(windy, calm * 2f);
            Assert.AreNotEqual(Breeze.Swing(5f, 1, 0f, 5f, 1f), Breeze.Swing(5f, 2, 0f, 5f, 1f));
        }

        [Test]
        public void FlagsStreamDownwindAndStayAlmostLevelInACalm()
        {
            var blown = FlagFlutter.ClothTurn(new Vector3(0f, 0f, 14f), 3f, 0) * Vector3.right;
            Assert.Greater(blown.z, 0.7f);
            var limp = FlagFlutter.ClothTurn(Vector3.zero, 3f, 0) * Vector3.right;
            Assert.Greater(limp.x, 0.9f, "still pointing the way it was set");
            Assert.That(limp.y, Is.InRange(-0.3f, 0.05f), "a stiff panel droops only a little");
        }

        [Test]
        public void EnginesChangeGearAndLandingsSoundAsHardAsTheyAre()
        {
            Assert.Less(RiderAudio.Revs(MoveKind.Atv, 0.35f, 1f), RiderAudio.Revs(MoveKind.Atv, 0.32f, 1f));
            Assert.Greater(RiderAudio.Revs(MoveKind.Atv, 0.95f, 1f), RiderAudio.Revs(MoveKind.Atv, 0.4f, 1f));
            Assert.AreEqual(0f, RiderAudio.LandingLoudness(0.3f));
            Assert.Greater(RiderAudio.LandingLoudness(9f), RiderAudio.LandingLoudness(3f));
        }

        [Test]
        public void OnlyASkiddedTrackHasRaggedEdges()
        {
            var at = new Vector3(12.3f, 0f, 4.7f);
            Assert.AreEqual(1f, SkiTrack.Ragged(at, 0.04f, 0f), 1e-5f);
            Assert.That(SkiTrack.Ragged(at, 0.25f, 0f), Is.InRange(0.35f, 1.65f));
            Assert.Greater(BendablePole.Force(15f), BendablePole.Force(1f));
        }

        [Test]
        public void AWheelsSpringSettlesWhereTheGroundIs()
        {
            float at = 0f, rate = 1.5f;
            for (int i = 0; i < 180; i++) AtvVisual.Spring(ref at, ref rate, 0.05f, 1f / 60f);
            Assert.AreEqual(0.05f, at, 0.003f);
        }

        [TestCase(110f, 58f)]
        [TestCase(-110f, 96f)]
        public void EveryWayTheHelicopterGoesClearsTheMountain(float bulge, float height)
        {
            var (pad, drop) = HeliSki.Ends();
            var route = HeliSki.Route(pad, drop, bulge, height);
            Assert.Less(Vector3.Distance(route.PointAt(route.Length), drop), 0.1f);
            Assert.Less(Vector3.Distance(route.PointAt(0f), pad), 0.1f);
            for (float s = 8f; s < route.Length - 8f; s += 5f)
            {
                var p = route.PointAt(s);
                Assert.Greater(p.y, MountainShape.Height(p.x, p.z) + 0.2f, $"at {s:0}");
            }
        }
    }
}
