using NUnit.Framework;

namespace Mountain.Tests
{
    /// <summary>What the frame-time governor gives up, and in which order.</summary>
    public class ReliefTests
    {
        [Test]
        public void A_Slow_Picture_Shrinks_Before_It_Loses_Any_Far_Detail()
        {
            float scale = 1f; int relief = 0;
            float whenFirst = 0f;
            for (int i = 0; i < 20; i++)
            {
                int before = relief;
                (scale, relief) = AdaptiveResolution.Lower(scale, relief, false);
                if (before == 0 && relief == 1) whenFirst = scale;
            }
            Assert.AreEqual(0.68f, whenFirst, 1e-3f);
            Assert.AreEqual(GameSettings.MostRelief, relief);
            Assert.AreEqual(0.68f, scale, 1e-3f);
        }

        [Test]
        public void A_Slow_Processor_Loses_Far_Detail_Before_Any_Sharpness()
        {
            float scale = 1f; int relief = 0;
            for (int i = 0; i < GameSettings.MostRelief; i++) (scale, relief) = AdaptiveResolution.Lower(scale, relief, true);
            Assert.AreEqual(1f, scale);
            Assert.AreEqual(GameSettings.MostRelief, relief);
        }
    }
}
