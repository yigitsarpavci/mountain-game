using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class GaitTests
    {
        [Test]
        public void AHorseDoesNotDitherAtTheEdgeOfAGait()
        {
            var gaits = new GaitBlend();
            int changes = 0;
            var last = Gait.Halt;
            for (int i = 0; i < 1200; i++)
            {
                // Settled at a walk first, then hovering right on the line between walk and trot.
                float speed = i < 200 ? 1.9f : 2.7f + Mathf.Sin(i * 0.7f) * 0.15f;
                gaits.Step(speed, 1f / 60f);
                if (gaits.To != last) { changes++; last = gaits.To; }
            }
            Assert.LessOrEqual(changes, 1);
        }

        [Test]
        public void GaitsChangeOneAtATimeAndLegsNeverJump()
        {
            var gaits = new GaitBlend();
            var before = new float[4];
            var at = Gait.Halt;
            for (int i = 0; i < 600; i++)
            {
                gaits.Step(i < 300 ? 11f : 0f, 1f / 60f);       // straight to a gallop, then pulled up
                Assert.LessOrEqual(Mathf.Abs((int)gaits.To - (int)at), 1);
                at = gaits.To;
                Gait from = gaits.From == Gait.Halt ? Gait.Walk : gaits.From, to = gaits.To == Gait.Halt ? Gait.Walk : gaits.To;
                for (int leg = 0; leg < 4; leg++)
                {
                    float lands = GaitBlend.Around(HorseVisual.LandsAt(from, leg), HorseVisual.LandsAt(to, leg), gaits.Weight);
                    if (i > 0) Assert.Less(Mathf.Abs(Mathf.DeltaAngle(before[leg] * 360f, lands * 360f)) / 360f, 0.08f, $"leg {leg} frame {i}");
                    before[leg] = lands;
                }
                if (i == 299) Assert.AreEqual(Gait.Gallop, gaits.To);
            }
            Assert.AreEqual(Gait.Halt, gaits.To);
        }
    }
}
