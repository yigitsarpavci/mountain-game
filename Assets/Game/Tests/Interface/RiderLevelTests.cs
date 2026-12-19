using System.Collections.Generic;
using NUnit.Framework;

namespace Mountain.Tests
{
    /// <summary>Points make levels, and levels open things.</summary>
    public class RiderLevelTests
    {
        [Test]
        public void Levels_Come_With_Points_And_Take_Longer_Each_Time()
        {
            Assert.AreEqual(1, RiderLevel.LevelAt(0));
            Assert.AreEqual(1, RiderLevel.LevelAt(499));
            Assert.AreEqual(2, RiderLevel.LevelAt(500));
            for (int level = 2; level < RiderLevel.Most; level++)
            {
                Assert.AreEqual(level, RiderLevel.LevelAt(RiderLevel.StartOf(level)));
                Assert.Greater(RiderLevel.StartOf(level + 1) - RiderLevel.StartOf(level), RiderLevel.StartOf(level) - RiderLevel.StartOf(level - 1));
            }
            Assert.AreEqual(RiderLevel.Most, RiderLevel.LevelAt(int.MaxValue));
            Assert.AreEqual(1f, RiderLevel.ProgressAt(int.MaxValue));
            Assert.AreEqual(0.5f, RiderLevel.ProgressAt(1000), 0.01f);
        }

        [Test]
        public void Everyone_Starts_With_Skis_And_Every_Early_Level_Opens_Something()
        {
            Assert.AreEqual(1, RiderLevel.ForSkis(SkiKind.AllMountain));
            for (int level = 2; level <= 6; level++)
            {
                var opened = new List<string>();
                RiderLevel.Opens(level, opened);
                Assert.IsNotEmpty(opened, "level " + level);
            }
        }
    }
}
