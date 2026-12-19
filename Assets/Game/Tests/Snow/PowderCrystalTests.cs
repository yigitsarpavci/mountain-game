using Mountain;
using NUnit.Framework;

public class PowderCrystalTests
{
    [Test]
    public void CrystalsFlyOnlyInSunlitDeepPowderAndDoNotFlicker()
    {
        Assert.IsFalse(PowderCrystals.Wanted(false, 0f, 1f, 0f), "groomed snow");
        Assert.IsTrue(PowderCrystals.Wanted(false, 10f, 1f, 0f), "deep powder in the sun");
        Assert.IsFalse(PowderCrystals.Wanted(false, 10f, 1f, 0.8f), "night");
        Assert.IsFalse(PowderCrystals.Wanted(false, 10f, 0f, 0f), "shade");
        Assert.IsFalse(PowderCrystals.Wanted(false, 3f, 1f, 0f), "not enough to start");
        Assert.IsTrue(PowderCrystals.Wanted(true, 3f, 1f, 0f), "enough to keep going");
    }
}
