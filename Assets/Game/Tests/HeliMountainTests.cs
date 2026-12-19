using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    [TestFixture(MapId.Zirve)]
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
        public void SteepestDescents_EndAtTheResortOrAtAFlaggedPickupPad_NeverAStrayTrap()
        {
            var heli = MountainShape.Map.Heli;
            int tested = 0, resort = 0, pickup = 0, stray = 0;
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
                    if (heli.NearestPickup(p.x, p.y, HeliMountain.PickupPadRadius + 8f) >= 0) break;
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
                if (arrived) resort++;
                else if (heli.NearestPickup(p.x, p.y, HeliMountain.PickupBasinFloor + 8f) >= 0) pickup++;
                else stray++;
            }

            Assert.Greater(tested, 30);
            Assert.Greater(resort, 0, "Some lines should still run home to the resort");
            Assert.Greater(pickup, 0, $"Some lines should end at a heli pickup pad on {id}");
            Assert.AreEqual(0, stray, $"{stray}/{tested} descent lines ended in a stray trap on {id}");
        }

        [Test]
        public void PickupPads_AreFlatInsideTheBowlAndAwayFromTheResort()
        {
            var map = MountainShape.Map;
            var heli = map.Heli;
            Assert.GreaterOrEqual(heli.Pickups.Length, 2, "Heli mountain should offer pickup pads");
            foreach (var pk in heli.Pickups)
            {
                Assert.Less(map.EdgeDistance(pk.At.x, pk.At.y), map.Boundary - 10f, $"{pk.Name} must be playable");
                Assert.Greater((pk.At - heli.Outlet).magnitude, 150f, $"{pk.Name} must be far from the village");
                float y0 = MountainShape.Height(pk.At.x, pk.At.y);
                Assert.AreEqual(pk.FloorY, y0, 0.05f, $"{pk.Name} floor level");
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4f;
                    float y = MountainShape.Height(pk.At.x + Mathf.Cos(a) * 6f, pk.At.y + Mathf.Sin(a) * 6f);
                    Assert.AreEqual(y0, y, 0.12f, $"{pk.Name} pad should be flat");
                }
                Assert.Less(MountainShape.Powder(pk.At.x, pk.At.y), 0.01f, "boots stand on the pad, not in it");
                Assert.Greater(MountainShape.Powder(pk.At.x + HeliMountain.PickupPadRadius * 1.6f, pk.At.y), 0.9f, "deep snow begins right beside it");
            }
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

        [Test]
        public void FullMassif_HasMultiFaceReliefAndGroundedValleyBase()
        {
            var map = MountainShape.Map;
            var heli = map.Heli;
            float baseY = heli.BaseO;

            // Main summit horn and flanking sub-peaks must stand well above the valley outlet.
            Assert.Greater(MountainShape.Height(heli.PeakAt.x, heli.PeakAt.y) - baseY, 220f, "Main summit horn");
            Assert.Greater(MountainShape.Height(heli.NorthPeak.x, heli.NorthPeak.y) - baseY, 140f, "North shoulder peak");
            Assert.Greater(MountainShape.Height(heli.SouthPeak.x, heli.SouthPeak.y) - baseY, 140f, "South shoulder peak");
            Assert.Greater(MountainShape.Height(heli.EastButtress.x, heli.EastButtress.y) - baseY, 120f, "East rear buttress");

            // Outer faces descend substantially from the summit ridge toward the valley floor.
            float peakY = MountainShape.Height(heli.PeakAt.x, heli.PeakAt.y);
            var eastFoot = heli.PeakAt + heli.Axis * 620f;
            Assert.Less(MountainShape.Height(eastFoot.x, eastFoot.y), peakY - 120f, "East back face must descend toward the valley");
            Assert.AreEqual(0f, heli.MassifWeight(map.Village.x, map.Village.y), 1e-4f, "Massif footprint must not intrude on village");
        }
    }
}
