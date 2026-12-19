using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>Jumpable cliffs, the piste-versus-powder snow surface and heli pickup pads, on every map.</summary>
    [TestFixture(MapId.Zirve)]
    public class CliffTests
    {
        readonly MapId id;
        public CliffTests(MapId id) => this.id = id;

        [SetUp]
        public void Setup() => MountainShape.Use(id);

        static Vector2 At(in Cliff c, float s, float u = 0f) => c.Position + c.Direction * s + c.Right * u;
        static float H(Vector2 p) => MountainShape.Height(p.x, p.y);

        [Test]
        public void Table_HasEveryDropSizeWithTurkishNames()
        {
            var seen = new HashSet<int>();
            var names = new HashSet<string>();
            foreach (var c in Cliffs.For(id))
            {
                seen.Add(Mathf.RoundToInt(c.Height));
                Assert.IsTrue(names.Add(c.Name), $"duplicate cliff name {c.Name}");
                Assert.IsTrue(c.Name.EndsWith($" {Mathf.RoundToInt(c.Height)} m"), $"{c.Name} should end with its drop");
                Assert.AreEqual(1f, c.Direction.magnitude, 1e-3f);
                Assert.Greater(c.HalfWidth, 6f);
            }
            foreach (int h in new[] { 4, 8, 15, 25 })
                Assert.IsTrue(seen.Contains(h), $"{id} needs a {h} m cliff");
            Assert.AreSame(Cliffs.For(id), Cliffs.Current);
        }

        [Test]
        public void Cliffs_AreInsideThePlayableAreaAndOffTheRuns()
        {
            var map = MountainShape.Map;
            foreach (var c in Cliffs.Current)
            {
                Assert.Less(map.EdgeDistance(c.Position.x, c.Position.y), map.Boundary - 8f, $"{c.Name} inside the boundary");
                for (float s = -20f; s <= 40f; s += 10f)
                {
                    var p = At(c, s);
                    MountainShape.PisteAt(p.x, p.y, out float onPiste);
                    Assert.Less(onPiste, 0.6f, $"{c.Name} must be off-piste at s={s}");
                }
                Assert.AreEqual(0f, MountainShape.VillageGround(c.Position.x, c.Position.y), 0.001f, $"{c.Name} outside the village");
            }
        }

        [Test]
        public void EveryCliff_HasARunInASharpDropAndASteepPowderLanding()
        {
            foreach (var c in Cliffs.Current)
            {
                float face = Cliffs.FaceSpan(c), land = Cliffs.LandingSpan(c);
                float lip = H(At(c, -0.3f));
                float foot = H(At(c, face + 1.2f));
                Assert.GreaterOrEqual(lip - foot, c.Height * 0.6f, $"{c.Name}: drop {lip - foot:0.0} m");

                // Run-in: terrain keeps falling toward the lip from well above it.
                Assert.Greater(H(At(c, -34f)), lip + 0.4f, $"{c.Name}: run-in must slope down to the lip");

                // The drop itself is steep (a face), not a ramp.
                Assert.Greater((lip - foot) / (face + 1.5f), 1.0f, $"{c.Name}: face steepness");

                // Landing: steep, deep powder, no flat landing.
                float a = H(At(c, face + 2f)), b = H(At(c, face + 2f + land * 0.45f));
                float angle = Mathf.Atan2(a - b, land * 0.45f) * Mathf.Rad2Deg;
                Assert.Greater(angle, 24f, $"{c.Name}: landing angle {angle:0.0} deg");
                var mid = At(c, face + land * 0.4f);
                Assert.Greater(MountainShape.Powder(mid.x, mid.y), 0.5f, $"{c.Name}: landing must be deep powder");
            }
        }

        [Test]
        public void Landings_RunOutSmoothlyWithoutWalls()
        {
            foreach (var c in Cliffs.Current)
            {
                float face = Cliffs.FaceSpan(c), land = Cliffs.LandingSpan(c);
                float prev = H(At(c, face + 1.5f));
                for (float s = face + 2.5f; s <= face + land + 30f; s += 1f)
                {
                    float y = H(At(c, s));
                    Assert.Less(Mathf.Abs(prev - y), 1.5f, $"{c.Name}: step at s={s:0}");
                    prev = y;
                }
            }
        }

        [Test]
        public void ClearZone_CoversTheApproachAndLandingOnly()
        {
            foreach (var c in Cliffs.Current)
            {
                var lip = c.Position;
                Assert.IsTrue(Cliffs.InClearZone(lip.x, lip.y), $"{c.Name} lip");
                var far = At(c, 400f);
                Assert.IsFalse(Cliffs.InClearZone(far.x, far.y), $"{c.Name} far down the hill");
                var lipPoint = Cliffs.LipPoint(c, c.HalfWidth * 0.5f);
                Assert.Less(Vector2.Distance(lipPoint, c.Position + c.Right * c.HalfWidth * 0.5f), 2f);
            }
        }

        // ------------------------------------------------------------------ pistes vs powder

        [Test]
        public void GroomedRuns_HaveNoPowderAndNoSinkOnTheRunOrAtItsEdges()
        {
            int tested = 0;
            foreach (var run in MountainShape.Pistes)
            {
                for (float s = 10f; s < run.Length - 10f; s += 15f)
                {
                    var middle = run.PointAt(s);
                    var d = run.DirectionAt(s);
                    var across = new Vector2(d.y, -d.x);
                    float hw = run.HalfWidthAt(s);
                    foreach (float k in new[] { 0f, -0.9f, 0.9f, -1f, 1f })
                    {
                        var p = middle + across * (hw * k);
                        MountainShape.PisteAt(p.x, p.y, out float w);
                        if (w < 0.999f) continue;     // another run may cross; only judge points fully on this one
                        Assert.AreEqual(1f, MountainShape.GroomedCover(p.x, p.y), 1e-3f, $"{run.Name} cover at {s:0} m k={k}");
                        float powder = MountainShape.Powder(p.x, p.y);
                        Assert.AreEqual(0f, powder, 1e-4f, $"{run.Name} powder at {s:0} m k={k}");
                        foreach (float hardness in new[] { 0f, 0.5f, 1f })
                        {
                            var feel = SnowConditions.At(MountainShape.Grooming(p.x, p.y).y, powder, 20f, hardness);
                            Assert.AreEqual(0f, feel.Depth, 1e-5f, $"{run.Name} sink depth");
                        }
                        tested++;
                    }
                }
            }
            Assert.Greater(tested, 100);
        }

        [Test]
        public void PowderRise_IsZeroOnRunsRoundedAtTheEdgeAndFullFurtherOut()
        {
            Assert.AreEqual(0f, MountainShape.PowderRise(1f), 1e-6f);
            Assert.Less(MountainShape.PowderRise(0.999f), 0.02f, "soft rounded shoulder, no knife edge");
            Assert.AreEqual(MountainShape.PowderRiseFull, MountainShape.PowderRise(0f), 1e-5f);
            Assert.GreaterOrEqual(MountainShape.PowderRiseFull, 0.3f);
            Assert.LessOrEqual(MountainShape.PowderRiseFull, 0.6f + 1e-4f);
            float last = -1f;
            for (float w = 1f; w >= 0f; w -= 0.02f)
            {
                float r = MountainShape.PowderRise(w);
                Assert.GreaterOrEqual(r, last - 1e-5f, "rise grows steadily away from the run");
                last = r;
            }
        }

        [Test]
        public void UngroomedSnowBesideRuns_SitsHigherThanTheRun()
        {
            // Compare the surface a few metres beyond a run's edge with the groomed surface at its edge,
            // measured against the plain mountain shape so slope and noise cancel on average.
            var map = MountainShape.Map;
            float sum = 0f; int n = 0;
            foreach (var run in MountainShape.Pistes)
            {
                if (run.Grade is Grade.Road or Grade.Park) continue;
                for (float s = 80f; s < run.Length - 60f; s += 40f)
                {
                    var middle = run.PointAt(s);
                    var d = run.DirectionAt(s);
                    var across = new Vector2(d.y, -d.x);
                    float hw = run.HalfWidthAt(s);
                    var on = middle + across * (hw * 0.5f);
                    var off = middle + across * (hw + 18f);
                    MountainShape.PisteAt(off.x, off.y, out float woff);
                    if (woff > 0.5f || MountainShape.VillageGround(off.x, off.y) > 0f) continue;
                    if (map.Heli != null && map.Heli.Wild(off.x, off.y) > 0f) continue;
                    sum += (H(off) - map.Base(off.x, off.y)) - (H(on) - map.Base(on.x, on.y));
                    n++;
                }
            }
            Assert.Greater(n, 20);
            Assert.Greater(sum / n, 0.15f, "ungroomed snow should stand visibly higher than the packed runs");
        }

        // ------------------------------------------------------------------ heli massif cliffs

        [Test]
        public void HeliCliffs_AreOnTheMassifAndLandInPowder()
        {
            var heli = MountainShape.Map.Heli;
            Assert.IsNotNull(heli);
            int n = 0;
            foreach (var c in Cliffs.Current)
            {
                if (!c.OnHeli) continue;
                n++;
                Assert.Greater(heli.Wild(c.Position.x, c.Position.y), 0.5f, $"{c.Name} in wild terrain");
                var land = At(c, Cliffs.FaceSpan(c) + 6f);
                Assert.Greater(MountainShape.Powder(land.x, land.y), 0.9f);
            }
            Assert.GreaterOrEqual(n, 2, "heli massif needs several cliffs");
        }
    }
}
