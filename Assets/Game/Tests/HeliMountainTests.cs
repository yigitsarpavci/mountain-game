using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    [TestFixture(MapId.Zirve)]
    [TestFixture(MapId.Bansko)]
    public class HeliMountainTests
    {
        readonly MapId id;
        public HeliMountainTests(MapId id) => this.id = id;

        [SetUp]
        public void Setup() => MountainShape.Use(id);

        [Test]
        public void HeliDrop_IsHighGentleOffPisteAndInsideBoundary()
        {
            var map = MountainShape.Map;
            var heli = map.Heli;
            Assert.IsNotNull(heli, "Map should define a heli-ski backcountry mountain");

            var drop = map.HeliDrop;
            Assert.Greater(drop.x, map.HalfSize + 300f, "Heli drop should be on the new eastern mountain");
            Assert.Less(map.EdgeDistance(drop.x, drop.y), map.Boundary - 30f, "Heli drop must be inside boundary");
            Assert.Less(drop.x, map.MaxX - 200f, "Terrain must extend well past the heli drop");

            MountainShape.PisteAt(drop.x, drop.y, out float onPiste);
            Assert.AreEqual(0f, onPiste, 0.001f, "Heli mountain has no pistes");

            var n = MountainShape.Normal(drop.x, drop.y);
            Assert.Greater(n.y, 0.9f, "Landing pad should be gently graded");

            float dropY = MountainShape.Height(drop.x, drop.y);
            float outletY = MountainShape.Height(heli.Outlet.x, heli.Outlet.y);
            Assert.Greater(dropY - outletY, 200f, "Heli mountain should have substantial vertical drop");
        }

        [Test]
        public void SteepestDescents_FromAcrossTheFace_ReachTheResortWithoutTraps()
        {
            var heli = MountainShape.Map.Heli;
            int tested = 0, failed = 0;
            const float step = 5f, eps = 1f;

            for (float d = 160f; d < heli.Crest - 10f; d += 80f)
            for (int k = 0; k < 7; k++)
            {
                float phi = Mathf.Lerp(-heli.Beta + 0.03f, heli.Beta - 0.03f, k / 6f);
                var p = heli.Outlet + heli.Axis * (d * Mathf.Cos(phi)) + heli.Side * (d * Mathf.Sin(phi));
                float lowest = MountainShape.Height(p.x, p.y);
                bool arrived = false;

                for (int s = 0; s < 1200; s++)
                {
                    if ((p - heli.Outlet).magnitude < 125f) { arrived = true; break; }
                    float gx = (MountainShape.Height(p.x + eps, p.y) - MountainShape.Height(p.x - eps, p.y)) / (2f * eps);
                    float gz = (MountainShape.Height(p.x, p.y + eps) - MountainShape.Height(p.x, p.y - eps)) / (2f * eps);
                    float g = Mathf.Sqrt(gx * gx + gz * gz);
                    if (g < 1e-3f) break;
                    p.x -= gx / g * step;
                    p.y -= gz / g * step;
                    float y = MountainShape.Height(p.x, p.y);
                    if (y > lowest + 1.8f) break;
                    if (y < lowest) lowest = y;
                }
                tested++;
                if (!arrived) failed++;
            }

            Assert.Greater(tested, 30);
            Assert.AreEqual(0, failed, $"{failed}/{tested} descent lines failed to reach the resort on {id}");
        }

        [Test]
        public void Powder_IsDeepOnHeliMountainAndZeroInResort()
        {
            var map = MountainShape.Map;
            Assert.Greater(MountainShape.Powder(map.HeliDrop.x, map.HeliDrop.y), 0.9f, "Heli drop should be deep powder");
            Assert.Less(MountainShape.Powder(map.Village.x, map.Village.y), 0.01f, "Village should not have backcountry powder");
            Assert.Less(MountainShape.Powder(map.Spawn.x, map.Spawn.y), 0.01f, "Resort spawn should not have backcountry powder");
        }

        [Test]
        public void Boundary_IncludesHeliMountainAndClampsOutside()
        {
            var map = MountainShape.Map;
            var inside = map.Inside(map.HeliDrop);
            Assert.Less(Vector2.Distance(inside, map.HeliDrop), 0.01f, "HeliDrop should not be clamped");

            var farEast = map.HeliDrop + map.Heli.Axis * 600f;
            var clamped = map.Inside(farEast);
            Assert.LessOrEqual(map.EdgeDistance(clamped.x, clamped.y), map.Boundary + 0.05f);
        }
    }
}
