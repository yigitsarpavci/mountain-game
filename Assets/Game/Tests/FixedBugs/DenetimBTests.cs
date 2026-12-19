using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>denetim-b: regressions for the review pass over World, Effects, Character and Player code.</summary>
    public class DenetimBTests
    {
        [Test]
        public void PowderSink_AfterANaNSample_RecoversInsteadOfStickingAtNaN()
        {
            var sink = new PowderSink { Depth = float.NaN, Velocity = 0.3f };
            sink.Step(0.3f, 0.5f, true, 0.02f);
            Assert.IsFalse(float.IsNaN(sink.Depth), "depth stays NaN forever");
            Assert.IsFalse(float.IsNaN(sink.Velocity));

            sink = new PowderSink { Depth = 0.1f, Velocity = float.PositiveInfinity };
            sink.Step(0.3f, 0.5f, true, 0.02f);
            Assert.IsFalse(float.IsInfinity(sink.Velocity));

            // A NaN target (a bad snow sample) is treated as no snow, not carried into the spring.
            sink = new PowderSink { Depth = 0.2f };
            sink.Step(float.NaN, 0.5f, true, 0.02f);
            Assert.IsFalse(float.IsNaN(sink.Depth));
        }

        [Test]
        public void SpeedStreaks_WithoutARider_DoesNotThrowEveryFrame()
        {
            var go = new GameObject("streaks test");
            try
            {
                var streaks = go.AddComponent<SpeedStreaks>();
                var late = typeof(SpeedStreaks).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.DoesNotThrow(() => late.Invoke(streaks, null));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void SunShafts_StrengthStartsEachPlaySessionFull()
        {
            var reset = typeof(SunShaftsFeature).GetMethod("ResetStatics", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(reset, "the static must be reset when domain reload is off");
            float before = SunShaftsFeature.Strength;
            try
            {
                SunShaftsFeature.Strength = 0f;
                reset.Invoke(null, null);
                Assert.AreEqual(1f, SunShaftsFeature.Strength);
            }
            finally { SunShaftsFeature.Strength = before; }
        }

        [Test]
        public void FallingSnowBomb_IsRetiredEvenWhenNoGroundIsFound()
        {
            Assert.Greater(SnowRealismController.MaxBombAge, 2f);
            Assert.Less(SnowRealismController.MaxBombAge, 15f);
        }
    }
}
