using NUnit.Framework;

namespace Mountain.Tests
{
    public class MarshmallowTests
    {
        [Test]
        public void ItBrownsThenBurnsAndNeverGetsLighter()
        {
            float before = 2f;
            for (float t = 0f; t < 40f; t += 0.5f)
            {
                float light = EmoteInfo.MarshmallowColour(t).grayscale;
                Assert.LessOrEqual(light, before + 1e-4f, $"at {t} s");
                before = light;
            }
            Assert.Greater(EmoteInfo.MarshmallowColour(0f).grayscale, 0.85f);
            Assert.Less(EmoteInfo.MarshmallowColour(EmoteInfo.CharcoalAt).grayscale, 0.08f);
        }

        [Test]
        public void ItIsEatenInBitesAtTheMouth()
        {
            Assert.AreEqual(0f, EmoteInfo.MarshmallowRaise(0f));
            int bitten = 0;
            for (float t = 0f; t < EmoteInfo.EatingTakes; t += 0.02f)
            {
                int now = EmoteInfo.Bitten(t);
                if (now > bitten) Assert.Greater(EmoteInfo.MarshmallowRaise(t), 0.85f, $"bite {now} is taken at the mouth");
                Assert.GreaterOrEqual(now, bitten);
                bitten = now;
            }
            Assert.AreEqual(EmoteInfo.Bites, bitten);
            Assert.Less(EmoteInfo.MarshmallowRaise(EmoteInfo.EatingTakes), 0.01f);
        }
    }
}
