using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class WingsuitTests
    {
        /// <summary>Flies straight for a while from a dive-off and returns the settled velocity.</summary>
        static Vector3 Settle(float pitch, float bank = 0f, float seconds = 40f)
        {
            var v = new Vector3(0f, -2f, 12f);
            const float dt = 0.02f;
            for (float t = 0f; t < seconds; t += dt) v = WingsuitPhysics.Step(v, Vector3.zero, pitch, bank, dt);
            return v;
        }

        static float Glide(Vector3 v) => new Vector2(v.x, v.z).magnitude / Mathf.Max(0.01f, -v.y);

        [Test]
        public void CruisesAboutAsRealSuitsDo()
        {
            var v = Settle(0f);
            float kmh = v.magnitude * 3.6f;
            Assert.That(kmh, Is.InRange(120f, 175f), "speed");
            Assert.That(Glide(v), Is.InRange(2.3f, 3.1f), "glide");
        }

        [Test]
        public void DivingIsFasterAndSteeperThanCruising()
        {
            var cruise = Settle(0f);
            var dive = Settle(1f);
            Assert.Greater(dive.magnitude, cruise.magnitude + 5f);
            Assert.Less(Glide(dive), Glide(cruise));
        }

        [Test]
        public void AFlareTradesSpeedForAMomentOfClimb()
        {
            var v = Settle(1f, 0f, 20f);
            float lowest = v.y;
            for (int i = 0; i < 40; i++) v = WingsuitPhysics.Step(v, Vector3.zero, -1f, 0f, 0.02f);
            Assert.Greater(v.y, lowest, "the flare lifts the nose and slows the fall");
        }

        [Test]
        public void BankingRightTurnsRight()
        {
            var v = Settle(0f, 0f, 10f);
            var start = new Vector2(v.x, v.z).normalized;
            for (int i = 0; i < 100; i++) v = WingsuitPhysics.Step(v, Vector3.zero, 0f, 40f, 0.02f);
            var end = new Vector2(v.x, v.z).normalized;
            float turned = Vector2.SignedAngle(start, end);
            Assert.Less(turned, -10f, "a turn to the right (clockwise seen from above)");
        }

        [Test]
        public void TheRocketWingClimbsOrSpeedsUpOnTheSameLine()
        {
            var v = Settle(0f, 0f, 20f);
            var glide = v; var rocket = v;
            for (int i = 0; i < 200; i++)
            {
                glide = WingsuitPhysics.Step(glide, Vector3.zero, 0f, 0f, 0.02f);
                rocket = WingsuitPhysics.Step(rocket, Vector3.zero, 0f, 0f, 0.02f);
                rocket += WingsuitPhysics.Rocket(rocket, 0.02f);
            }
            Assert.Greater(rocket.magnitude, glide.magnitude + 3f);
            Assert.Greater(Glide(rocket), Glide(glide), "the motor flattens the glide");
        }

        [Test]
        public void TheSuitAnswersQuicklyAndTurnsFarHarderThanTheCanopy()
        {
            float bank = 0f, rate = 0f, t = 0f;
            while (bank < WingsuitPhysics.MostBank * 0.8f && t < 2f) { WingsuitPhysics.Roll(ref bank, ref rate, WingsuitPhysics.MostBank, 0.02f); t += 0.02f; }
            Assert.Less(t, 0.4f, "over on its side in under half a second");
            Assert.Greater(WingsuitPhysics.TurnRateAt(38f, WingsuitPhysics.MostBank), 90f, "degrees a second at cruise");
            Assert.Less(WingsuitPhysics.TurnRateAt(70f, WingsuitPhysics.MostBank), 70f, "a fast suit needs more room");
            Assert.Greater(WingsuitPhysics.TurnRateAt(38f, WingsuitPhysics.MostBank, 1f), WingsuitPhysics.TurnRateAt(38f, WingsuitPhysics.MostBank) * 1.2f, "pulling tightens it");
        }

        [Test]
        public void TheNoseGoesWhereItIsPointedAndAClimbIsPaidForWithSpeed()
        {
            Vector3 Fly(Vector3 v, float pitch, float seconds)
            {
                for (float t = 0f; t < seconds; t += 0.02f) v = WingsuitPhysics.Nose(WingsuitPhysics.Step(v, Vector3.zero, pitch, 0f, 0.02f), pitch, 0.02f);
                return v;
            }
            float Path(Vector3 v) => Mathf.Asin(v.normalized.y) * Mathf.Rad2Deg;
            var cruise = Settle(0f);
            var dive = Fly(cruise, 1f, 1f);
            Assert.Less(Path(dive), Path(cruise) - 25f, "a second of W points it well down");
            var fast = Fly(cruise, 1f, 4f);
            var zoom = Fly(fast, -1f, 2.5f);
            Assert.Greater(Path(zoom), 5f, "a pull out of a dive climbs");
            Assert.Less(zoom.magnitude, fast.magnitude);
        }

        [Test]
        public void LandingFastIsAFallButASlowTouchIsNot()
        {
            Assert.IsFalse(WingsuitPhysics.Survivable(new Vector3(0f, -8f, 40f), Vector3.up));
            Assert.IsTrue(WingsuitPhysics.Survivable(new Vector3(0f, -2f, 8f), Vector3.up));
        }
    }
}
