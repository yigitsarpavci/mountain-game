using Mountain;
using NUnit.Framework;

public class SnowConditionsTests
{
    [Test]
    public void GroomedFlatSnowIsNeutral()
    {
        var f = SnowConditions.At(1f, 0f, 12f, 0.5f);
        Assert.AreEqual(1f, f.Grip, 0.01f);
        Assert.AreEqual(1f, f.Friction, 0.01f);
        Assert.AreEqual(0f, f.Plough, 0.001f);
    }

    [Test]
    public void SteepGroomedRunFreezesToIceOnAColdMorning()
    {
        var cold = SnowConditions.At(1f, 0f, 32f, 0.85f);
        var warm = SnowConditions.At(1f, 0f, 32f, 0.4f);
        Assert.Greater(cold.Ice, 0.5f);
        Assert.Less(cold.Grip, warm.Grip);
        Assert.Less(cold.Friction, warm.Friction);
    }

    [Test]
    public void UntrackedSnowHoldsLessAndPushesBack()
    {
        var on = SnowConditions.At(1f, 0f, 20f, 0.4f);
        var off = SnowConditions.At(0f, 0f, 20f, 0.4f);
        Assert.Less(off.Grip, on.Grip);
        Assert.Greater(off.Plough, 0f);
        Assert.Greater(off.Friction, on.Friction);
    }

    [Test]
    public void AfternoonSlushIsHeavier()
    {
        var slush = SnowConditions.At(1f, 0f, 15f, 0.15f);
        Assert.Greater(slush.Friction, 1.05f);
        Assert.Greater(slush.Soft, 0.5f);
    }

    [Test]
    public void PloughSlowsButNeverReverses()
    {
        Assert.Less(SnowConditions.Plough(15f, 0.05f, 0.02f), 15f);
        Assert.AreEqual(0f, SnowConditions.Plough(0.001f, 5f, 1f), 1e-5f);
    }

    [Test]
    public void TheDayFreezesAndThaws()
    {
        float dawn = SkyState.Compose(TimeOfDay.Sunrise, Weather.Clear).SnowHardness;
        float noon = SkyState.Compose(TimeOfDay.Day, Weather.Clear).SnowHardness;
        float dusk = SkyState.Compose(TimeOfDay.Sunset, Weather.Clear).SnowHardness;
        float fresh = SkyState.Compose(TimeOfDay.Sunrise, Weather.Snowing).SnowHardness;
        Assert.Greater(dawn, noon);
        Assert.Greater(noon, dusk);
        Assert.Less(fresh, dawn);
    }

    [Test]
    public void DeepPowderHasSofterGripThanGroomedSnow()
    {
        var groomed = SnowConditions.At(1f, 0f, 18f, 0.5f);
        var powder = SnowConditions.At(0f, 1f, 18f, 0.5f);
        Assert.Less(powder.Grip, groomed.Grip);
        Assert.Greater(powder.Plough, groomed.Plough);
        Assert.Greater(powder.Soft, 0.9f);
        Assert.AreEqual(0f, groomed.Depth, 1e-5f);
        Assert.Greater(powder.Depth, 0.5f);
    }

    [Test]
    public void SnowpackDepthScalesWithPowderAndHardness()
    {
        Assert.AreEqual(0f, SnowConditions.PackDepth(0f, 0.5f), 1e-5f);
        float offPiste = SnowConditions.PackDepth(MountainShape.OffPistePowder, 0.5f);
        float backcountry = SnowConditions.PackDepth(1f, 0.5f);
        float coldSoft = SnowConditions.PackDepth(1f, 0.1f);
        float hardCrust = SnowConditions.PackDepth(1f, 0.9f);
        Assert.Greater(offPiste, 0.4f);
        Assert.Greater(backcountry, offPiste);
        Assert.Greater(coldSoft, hardCrust);
    }

    [Test]
    public void ColourGradingAdaptsToTimeOfDayAndWeather()
    {
        var sunrise = SkyState.Compose(TimeOfDay.Sunrise, Weather.Clear);
        var day = SkyState.Compose(TimeOfDay.Day, Weather.Clear);
        var sunset = SkyState.Compose(TimeOfDay.Sunset, Weather.Clear);
        var night = SkyState.Compose(TimeOfDay.Night, Weather.Clear);
        var storm = SkyState.Compose(TimeOfDay.Sunset, Weather.Blizzard);
        Assert.Greater(sunrise.Temperature, day.Temperature);
        Assert.Greater(sunset.Temperature, day.Temperature);
        Assert.Less(night.Temperature, day.Temperature);
        Assert.Greater(night.BloomIntensity, day.BloomIntensity);
        Assert.Less(storm.Saturation, sunset.Saturation);
    }
}
