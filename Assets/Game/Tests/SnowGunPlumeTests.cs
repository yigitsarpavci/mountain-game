using NUnit.Framework;

namespace Mountain.Tests
{
    public class SnowGunPlumeTests
    {
        [Test]
        public void GunsRunFullAtNightTrickleAtNoonAndStopWhenWarm()
        {
            Assert.That(SnowGunPlume.Output(3f, -8f), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(SnowGunPlume.Output(12.5f, -8f), Is.LessThan(0.2f));
            Assert.That(SnowGunPlume.Output(3f, 1f), Is.EqualTo(0f));
        }
    }
}
