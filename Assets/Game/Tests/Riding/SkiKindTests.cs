using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class SkiKindTests
    {
        /// <summary>The speed a straight run settles at, from the same forces the ski mode uses.</summary>
        static float Settles(SkiKind kind, float powder)
        {
            var s = SkiKinds.Settings(kind, new SkiSettings());
            float v = 5f;
            const float slope = 18f * Mathf.Deg2Rad;
            float width = s.skiWidth * Mathf.Clamp(s.powderFloat, 0.5f, 2f), resistance = s.Resistance(powder);
            float drag = SkiPhysics.EffectiveDragCoeff(s, s.cdaMid, 1.05f) * resistance;
            for (int i = 0; i < 3000; i++)
            {
                float mu = s.snowFriction * SkiPhysics.PowderDragScale(v, powder, width) * resistance;
                float sink = SkiPhysics.PowderTargetSink(0.55f * powder, v, width, 0f, 0f);
                v += (9.81f * Mathf.Sin(slope) - mu * 9.81f * Mathf.Cos(slope) - drag * v * v - SkiPhysics.PowderSinkDecel(v, sink, powder)) * 0.02f;
                v = Mathf.Max(v, 0.1f);
            }
            return v;
        }

        [Test]
        public void PisteSkisWinOnThePisteAndPowderSkisInPowder()
        {
            float all = Settles(SkiKind.AllMountain, 0f), allSoft = Settles(SkiKind.AllMountain, 1f);
            Assert.Greater(Settles(SkiKind.Piste, 0f), all * 1.07f);
            Assert.Less(Settles(SkiKind.Piste, 1f), allSoft);
            Assert.Greater(Settles(SkiKind.Powder, 1f), allSoft * 1.12f);
            Assert.Less(Settles(SkiKind.Powder, 0f), all * 0.92f);
            Assert.Greater(Settles(SkiKind.Race, 0f), Settles(SkiKind.Piste, 0f));
            // Narrow skis lose the most by leaving the piste, but nobody crawls there: about eight tenths of their own pace.
            float Kept(SkiKind kind) => Settles(kind, 1f) / Settles(kind, 0f);
            Assert.Less(Kept(SkiKind.Race), Kept(SkiKind.Piste));
            Assert.Less(Kept(SkiKind.Piste), Kept(SkiKind.AllMountain));
            foreach (var kind in new[] { SkiKind.Race, SkiKind.Piste }) Assert.That(Kept(kind), Is.InRange(0.78f, 0.95f), kind + " in powder");
            Assert.That(Kept(SkiKind.AllMountain), Is.InRange(0.9f, 1f));
        }

        [Test]
        public void EveryKindIsBestAtSomethingAndWorseAtSomethingElse()
        {
            var all = SkiKinds.Marks(SkiKind.AllMountain);
            foreach (float m in all) Assert.AreEqual(3f, m, 0.01f);
            for (int k = 1; k < SkiKinds.Count; k++)
            {
                var marks = SkiKinds.Marks((SkiKind)k);
                Assert.Greater(Mathf.Max(marks), 3.5f, $"{(SkiKind)k} is good at something");
                Assert.Less(Mathf.Min(marks), 2.8f, $"{(SkiKind)k} gives something up");
            }
        }

        [Test]
        public void TheKindTravelsWithTheOutfit()
        {
            for (int k = 0; k < SkiKinds.Count; k++)
            {
                var s = RiderStyle.Default;
                s.Skis = (SkiKind)k; s.PantsPrint = 7;
                s.Pack(out uint bits, out byte body, out byte extras);
                var back = RiderStyle.Unpack(bits, body, extras);
                Assert.AreEqual((SkiKind)k, back.Skis);
                Assert.AreEqual(7, back.PantsPrint);
            }
            Assert.AreEqual(SkiKind.AllMountain, RiderStyle.Unpack(0, 0).Skis);
        }

        [Test]
        public void ChangingSkisNeverPilesUpNumbers()
        {
            var basis = new SkiSettings();
            for (int i = 0; i < 5; i++) SkiKinds.Settings(SkiKind.Race, basis);
            Assert.AreEqual(new SkiSettings().edgeGrip, basis.edgeGrip);
            Assert.AreEqual(new SkiSettings().hardPace, SkiKinds.Settings(SkiKind.AllMountain, basis).hardPace);
        }
    }
}
