using NUnit.Framework;

namespace Mountain.Tests
{
    /// <summary>Pure rules behind the second performance pass.</summary>
    public class Perf2Tests
    {
        [Test]
        public void FarTubesSkipTwoFramesOfThree()
        {
            float far = (BodyTube.FarBeyond + 5f) * (BodyTube.FarBeyond + 5f);
            int remade = 0;
            for (int frame = 0; frame < 30; frame++) if (!BodyTube.SkipFrame(far, frame, 7)) remade++;
            Assert.AreEqual(30 / BodyTube.FarEvery, remade);
            for (int frame = 0; frame < 6; frame++) Assert.IsFalse(BodyTube.SkipFrame(10f * 10f, frame, 7), "near tubes are never skipped");
        }

        [Test]
        public void CasinoIdleStopsBeyondFortyMetres()
        {
            Assert.IsFalse(CasinoStation.BeyondIdleRange(39f * 39f));
            Assert.IsTrue(CasinoStation.BeyondIdleRange(41f * 41f));
        }

        [Test]
        public void PitRimSettlesWithAge()
        {
            Assert.AreEqual(1f, PostholeTrail.AgeFade(0f), 1e-5f);
            Assert.AreEqual(1f, PostholeTrail.AgeFade(PostholeTrail.FadeAfter), 1e-5f);
            Assert.AreEqual(PostholeTrail.FadeFloor, PostholeTrail.AgeFade(1e5f), 1e-5f);
            Assert.Less(PostholeTrail.AgeFade(100f), PostholeTrail.AgeFade(60f));
        }

        [TestCase(MapId.Zirve)]
        public void AltitudeBarRangeIsPerMapAndOrdered(MapId id)
        {
            MountainShape.Use(id);
            var (min, max) = MountainShape.AltitudeRange;
            Assert.Less(min, max);
            float village = MountainShape.Map.Altitude(MountainShape.VillageHeight);
            Assert.GreaterOrEqual(village, min);
            Assert.LessOrEqual(village, max);
        }
    }
}
