using System.Collections.Generic;
using NUnit.Framework;

namespace Mountain.Tests
{
    public class StrokeTests
    {
        // Holding forward on flat snow for a minute, with friction, at different step rates.
        [TestCase(30), TestCase(60), TestCase(144), TestCase(50)]
        public void HoldingForwardOnTheFlatOnlyEverMakesWholeStrokes(int rate)
        {
            const float cap = 6f, accel = 4f, friction = 0.55f;
            float dt = 1f / rate, speed = 0f, last = 0f, furthest = 0f, glide = 0f;
            var stroke = new PushStroker();
            stroke.Reset();
            bool was = false;
            var reached = new List<float>();
            var glides = new List<float>();
            float fastest = 0f;
            for (int i = 0; i < 60 * rate; i++)
            {
                stroke.Step(true, true, false, false, speed, cap, 0f, true, dt);
                speed += (accel * stroke.Thrust - friction) * dt;
                if (speed < 0f) speed = 0f;
                if (i > 20 * rate) fastest = System.Math.Max(fastest, speed);
                if (stroke.Active)
                {
                    if (!was && i > rate) glides.Add(glide);
                    Assert.GreaterOrEqual(stroke.Phase, last - 1e-4f, "a stroke started over before finishing");
                    last = stroke.Phase;
                    furthest = System.Math.Max(furthest, stroke.Phase);
                    glide = 0f;
                }
                else
                {
                    if (was) { reached.Add(furthest); furthest = 0f; last = 0f; }
                    glide += dt;
                }
                was = stroke.Active;
            }
            Assert.AreEqual(0, stroke.TruncatedStrokes);
            Assert.Greater(reached.Count, 10, "the rider keeps pushing");
            foreach (float end in reached) Assert.Greater(end, 1f - 1.6f * dt / PushStroker.FastDuration, "cut short");
            foreach (float pause in glides) Assert.GreaterOrEqual(pause, PushStroker.MinGlideSlow - 1.5f * dt, "no glide between pushes");
            Assert.That(fastest, Is.InRange(cap * 0.55f, cap * 1.25f), "pushing still carries the rider near its old top speed");
        }
    }
}
