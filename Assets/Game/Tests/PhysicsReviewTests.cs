using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>Checks that the riding numbers stay where real skiers, boarders and rails are.</summary>
    public class PhysicsReviewTests
    {
        const float Dt = 0.02f;

        /// <summary>Straight down a slope until the speed stops changing, km/h.</summary>
        static float SettledSpeedKmh(SkiSettings s, float slopeDegrees, bool tuck)
        {
            float rad = slopeDegrees * Mathf.Deg2Rad, g = 9.81f, v = 0f;
            float drag = tuck ? s.dragTuck : s.dragUpright;
            for (int i = 0; i < 6000; i++)
            {
                v += g * Mathf.Sin(rad) * Dt;
                v = SkiPhysics.ApplyResistance(v, s.snowFriction, g * Mathf.Cos(rad), drag, 0f, Dt);
            }
            return v * 3.6f;
        }

        [Test]
        public void SkierSpeedsArePlausible()
        {
            var ski = new SkiSettings();
            Assert.That(SettledSpeedKmh(ski, 15f, false), Is.InRange(35f, 65f), "blue run, standing");
            Assert.That(SettledSpeedKmh(ski, 25f, true), Is.InRange(70f, 115f), "red run, tucked");
            Assert.Greater(SettledSpeedKmh(ski, 35f, true), 95f, "a racer's pitch goes past 100 km/h");
        }

        [Test]
        public void SnowboardIsALittleSlowerThanSkis()
        {
            var ski = new SkiSettings();
            var board = SkiSettings.Snowboard();
            Assert.Less(SettledSpeedKmh(board, 4f, false), SettledSpeedKmh(ski, 4f, false), "on the flats");
            Assert.Less(SettledSpeedKmh(board, 25f, true), SettledSpeedKmh(ski, 25f, true));
        }

        [Test]
        public void RailFrictionSlowsALevelSlideGently()
        {
            var path = new LiftPath(new[] { Vector3.zero, new Vector3(0f, 0f, 10f), new Vector3(0f, 0f, 20f) });
            var grind = GrindState.TryCatch(path, RailKind.Straight, path.PointAt(2f), Vector3.forward * 5f);
            Assert.NotNull(grind);
            for (int i = 0; i < 50; i++) grind.Step(Vector3.forward, Dt);
            // Steel under a base: roughly 0.08 g of slowing, about 0.8 m/s in a second.
            Assert.That(grind.Speed, Is.InRange(4.0f, 4.4f));
        }
    }
}
