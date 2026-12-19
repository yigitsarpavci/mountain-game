using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>Section A rider realism: stance, fatigue, goggles, snow on clothes, breath, fabric prints.</summary>
    public class RiderRealismTests
    {
        static float Reach(Vector3 hip, Vector3 foot) => Vector3.Distance(hip, foot);

        [Test]
        public void Carve_OutsideLegLongerThanInsideAndKneesStayModest()
        {
            var p = RiderPoser.Compute(new PoseInput { Skiing = true, Speed = 0.7f, Lean = 40f, Edge = 0.8f, CarveL = 0.8f, CarveR = 0.8f, Turn = 0.6f });
            // Right turn: the left leg is the outside one.
            float outside = Reach(p.HipL, p.FootL), inside = Reach(p.HipR, p.FootR);
            Assert.Greater(outside, inside - 0.005f, "outside leg must not be shorter");
            Assert.Greater(outside / (RiderPoser.Thigh + RiderPoser.Shin), 0.88f, "outside leg stays long (modest knee bend)");
        }

        [Test]
        public void Fatigue_RaisesStanceUpright()
        {
            var fresh = RiderPoser.Compute(new PoseInput { Skiing = true, Speed = 0.5f });
            var tired = RiderPoser.Compute(new PoseInput { Skiing = true, Speed = 0.5f, Fatigue = 1f });
            Assert.Greater(tired.Hip.y, fresh.Hip.y + 0.01f);
        }

        [Test]
        public void Fatigue_BuildsInPowderAndRecoversAtRest()
        {
            var f = new RiderFatigue();
            for (int i = 0; i < 600; i++) f.Step(12f, 0.8f, 0.3f, false, false, false, false, false, 2000f, 0.1f);
            Assert.Greater(f.Level, 0.5f);
            Assert.Greater(f.StanceUpright, 0.3f);
            float tired = f.Level;
            for (int i = 0; i < 300; i++) f.Step(0f, 0f, 0f, false, false, false, true, true, 2000f, 0.1f);
            Assert.Less(f.Level, tired);
        }

        [Test]
        public void Goggles_LongPowderRunHoldsASteadyLightLevel()
        {
            var g = new GoggleSnowState();
            float most = 0f;
            float jump = 0f;
            // Five minutes of steady face shots at 15 m/s with wiping allowed (riding along).
            for (int i = 0; i < 6000; i++)
            {
                float before = g.Buildup;
                g.Step(15f, 0.8f, 0.35f, 0f, false, true, true, 0.05f);
                jump = Mathf.Max(jump, Mathf.Abs(g.Buildup - before));
                most = Mathf.Max(most, g.Buildup);
            }
            Assert.That(most, Is.InRange(0.08f, 0.2f), "a light dusting");
            Assert.Less(jump, 0.004f, "which neither flashes up nor is wiped off again and again");
        }

        [Test]
        public void Goggles_FaceShotBuildsUpAndHandWipeClears()
        {
            var g = new GoggleSnowState();
            for (int i = 0; i < 40; i++) g.Step(12f, 0.8f, 0.3f, 0f, false, true, false, 0.1f);
            Assert.Greater(g.Buildup, 0.08f);
            g.AddSplash(0.3f);      // a fall on top
            Assert.Greater(g.Buildup, 0.3f);
            Assert.IsTrue(g.StartWipe());
            for (int i = 0; i < 40; i++) g.Step(3f, 0f, 0f, 0f, false, true, false, 0.05f);
            Assert.Less(g.Buildup, 0.05f);
            Assert.IsFalse(g.Wiping);
        }

        [Test]
        public void SnowCover_IsSubtleMonotonicAndNeverFullWhite()
        {
            Assert.AreEqual(0f, RiderRealismEffects.CoverFor(0f), 1e-6f);
            float prev = 0f;
            for (float a = 0.1f; a <= 1.001f; a += 0.1f)
            {
                float c = RiderRealismEffects.CoverFor(a);
                Assert.GreaterOrEqual(c, prev, "more snow never shows less");
                Assert.LessOrEqual(c, 0.88f + 1e-4f);
                prev = c;
            }
            Assert.Less(RiderRealismEffects.CoverFor(0.3f), 0.25f, "a light dusting stays light");
            Assert.AreEqual(0f, RiderRealismEffects.TintFor(-1f), 1e-6f);
            Assert.LessOrEqual(RiderRealismEffects.TintFor(5f), 0.42f + 1e-4f);
        }

        [Test]
        public void SnowCoat_StaysAfterFallThenFades()
        {
            var c = new SnowCoatState();
            c.OnFall(0.8f, 0.5f);
            Assert.Greater(c.Jacket, 0.5f);
            c.Step(10f, 0f, false, 5f);
            Assert.Greater(c.MaxAmount, 0.3f);
            for (int i = 0; i < 200; i++) c.Step(10f, 0f, false, 1f);
            Assert.Less(c.MaxAmount, 0.01f);
        }

        [Test]
        public void SnowCoat_IsBrushedOffSoonAfterGettingUp()
        {
            var c = new SnowCoatState();
            c.OnFall(1f, 1f);
            for (int i = 0; i < 36; i++) { c.Shake(0.05f); c.Step(0f, 0f, false, 0.05f); }
            Assert.Less(c.MaxAmount, 0.3f, "most of it falls off while getting up");
            for (int i = 0; i < 200; i++) c.Step(8f, 0f, false, 0.05f);
            Assert.AreEqual(0f, c.MaxAmount, 1e-4f, "and ten seconds later it is gone");
        }

        [Test]
        public void Breath_ColdShowsWarmAndIndoorsDoNot()
        {
            float cold = RiderBreathModel.VapourStrength(-12f, 7f, 0f, 0f, 0f, false);
            float warm = RiderBreathModel.VapourStrength(10f, 12f, 0f, 0f, 0f, false);
            Assert.Greater(cold, 0.5f);
            Assert.AreEqual(0f, warm, 1e-4f);
            Assert.AreEqual(0f, RiderBreathModel.VapourStrength(-12f, 7f, 0f, 0f, 0f, true), 1e-4f);
            Assert.Greater(cold, RiderBreathModel.VapourStrength(-12f, 7f, 0f, 20f, 0f, false), "speed disperses it");
        }

        [Test]
        public void SkiBootWalk_LocksAnkles()
        {
            var normal = RiderPoser.Compute(new PoseInput { Walk = 1f, WalkPhase = 1f });
            var boots = RiderPoser.Compute(new PoseInput { Walk = 1f, WalkPhase = 1f, SkiBoots = 1f });
            Assert.Greater(Mathf.Abs(normal.Hip.y - boots.Hip.y) + Mathf.Abs(normal.FootL.z - boots.FootL.z), 1e-4f);
        }

        [Test]
        public void FabricPrints_TwelveWithTexturesAndStylePacksAdditively()
        {
            Assert.AreEqual(12, FabricPrints.PrintCount);
            Assert.AreEqual(13, FabricPrints.All.Length);
            for (int i = 1; i <= 12; i++)
            {
                Assert.IsNotNull(FabricPrints.Albedo(i), "albedo " + FabricPrints.All[i].Key);
                Assert.IsNotNull(FabricPrints.Normal(i), "normal " + FabricPrints.All[i].Key);
            }
            var plain = RiderStyle.Default;
            plain.Pack(out uint plainBits, out byte plainBody);
            Assert.AreEqual(0u, plainBits >> 28, "no print: top nibble clear, old packets unchanged");
            for (int print = 0; print <= 12; print++)
            {
                var s = RiderStyle.Default;
                s.JacketPrint = (byte)print;
                s.Pack(out uint bits, out byte body);
                Assert.AreEqual(plainBits & 0x0FFFFFFFu, bits & 0x0FFFFFFFu, "other bits untouched");
                Assert.AreEqual(print, RiderStyle.Unpack(bits, body).JacketPrint);
            }
        }
    }
}
