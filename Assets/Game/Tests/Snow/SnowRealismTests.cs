using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>
    /// Section B snow realism tests: fizik.md friction table, snow types (wind crust, ice, slush,
    /// moguls, tree wells), diurnal corduroy/mogul/night-grooming cycle, SnowDeformField snowfall
    /// refill & tree wells & snowcat smoothing, MountainShape additive helpers, sluffs & cornices.
    /// </summary>
    public class SnowRealismTests
    {
        [Test]
        public void FizikFrictionTableMatchesResearchValues()
        {
            Assert.AreEqual(0.045f, SnowConditions.FrictionMu(SnowType.Groomed), 1e-4f);
            Assert.AreEqual(0.030f, SnowConditions.FrictionMu(SnowType.Ice), 1e-4f);
            Assert.AreEqual(0.065f, SnowConditions.FrictionMu(SnowType.Powder), 1e-4f);
            Assert.GreaterOrEqual(SnowConditions.FrictionMu(SnowType.Slush), 0.070f);
            Assert.Greater(SnowConditions.FrictionMu(SnowType.WindCrust), SnowConditions.FrictionMu(SnowType.Groomed));
            Assert.Greater(SnowConditions.FrictionMu(SnowType.TreeWell), SnowConditions.FrictionMu(SnowType.Slush));

            // Ice has lowest sliding friction AND much lower edge grip than groomed corduroy (fizik.md §3).
            Assert.Less(SnowConditions.GripCoefficient(SnowType.Ice), SnowConditions.GripCoefficient(SnowType.Groomed) * 0.55f);

            // Speed dependence (fizik.md §1): stickier below 5 m/s, flat above 5 m/s.
            float slowMu = SnowConditions.KineticFriction(0.045f, 1f);
            float fastMu = SnowConditions.KineticFriction(0.045f, 10f);
            Assert.AreEqual(0.045f + 0.012f * 4f, slowMu, 1e-4f);
            Assert.AreEqual(0.045f, fastMu, 1e-4f);
        }

        [Test]
        public void TemperatureFrictionCurveMatchesFizik()
        {
            float springDry = SnowConditions.TemperatureFrictionMultiplier(-1.5f);
            float winterMid = SnowConditions.TemperatureFrictionMultiplier(-9f);
            float coldSandy = SnowConditions.TemperatureFrictionMultiplier(-18f);
            float wetAboveZero = SnowConditions.TemperatureFrictionMultiplier(3.5f);

            Assert.Less(springDry, winterMid, "dry spring snow (-2..0 C) is fastest");
            Assert.Greater(coldSandy, winterMid, "very cold sandy snow (-18 C) slows skis");
            Assert.Greater(wetAboveZero, coldSandy, "warm wet snow above 0 C creates strong suction");
        }

        [Test]
        public void ExtendedSnowConditionsClassifiesAllSnowTypes()
        {
            var crust = SnowConditions.At(0f, 0.7f, 22f, 0.85f, windExposure: 0.9f, sunExposure: 0.3f, mogulIntensity: 0f, airTempC: -10f);
            Assert.AreEqual(SnowType.WindCrust, crust.Type);
            Assert.Greater(crust.WindCrust, 0.6f);

            var slush = SnowConditions.At(1f, 0f, 14f, 0.14f, windExposure: 0.1f, sunExposure: 0.9f, mogulIntensity: 0f, airTempC: 2.5f);
            Assert.AreEqual(SnowType.Slush, slush.Type);
            Assert.Greater(slush.Slush, 0.6f);
            Assert.Greater(slush.FrictionMu, 0.068f);

            var ice = SnowConditions.At(1f, 0f, 33f, 0.90f, windExposure: 0.2f, sunExposure: 0.1f, mogulIntensity: 0f, airTempC: -12f);
            Assert.AreEqual(SnowType.Ice, ice.Type);
            Assert.Less(ice.Grip, 0.65f);
            Assert.Less(ice.FrictionMu, SnowConditions.MuGroomed);

            var moguls = SnowConditions.At(1f, 0f, 24f, 0.45f, windExposure: 0.1f, sunExposure: 0.4f, mogulIntensity: 0.85f, airTempC: -5f);
            Assert.AreEqual(SnowType.Mogul, moguls.Type);
            Assert.Greater(moguls.Mogul, 0.8f);

            var well = SnowConditions.At(0f, 0.75f, 16f, 0.5f, windExposure: 0f, sunExposure: 0.2f, mogulIntensity: 0f, airTempC: -6f, treeWell: 0.85f);
            Assert.AreEqual(SnowType.TreeWell, well.Type);
            Assert.Greater(well.Depth, 0.65f);
            Assert.Greater(well.Plough, 0.25f);
        }

        [Test]
        public void DiurnalCorduroyMogulsAndNightGroomingCycle()
        {
            float dawnCord = SnowConditions.CorduroyFreshness(7.5f, 0f, 22f);
            float afternoonCord = SnowConditions.CorduroyFreshness(15.5f, 0f, 22f);
            float snowCoveredCord = SnowConditions.CorduroyFreshness(7.5f, 0.9f, 22f);
            float nightResetCord = SnowConditions.CorduroyFreshness(5.0f, 0f, 22f);

            Assert.Greater(dawnCord, 0.95f);
            Assert.Less(afternoonCord, 0.30f, "corduroy fades through the day");
            Assert.Less(snowCoveredCord, 0.35f, "fresh snowfall blankets corduroy");
            Assert.Greater(nightResetCord, 0.95f, "night grooming restores crisp corduroy");

            float morningMogul = SnowConditions.AfternoonMogulBuild(7.5f);
            float afternoonMogul = SnowConditions.AfternoonMogulBuild(16.2f);
            float lateNightMogul = SnowConditions.AfternoonMogulBuild(23.2f);
            Assert.AreEqual(0f, morningMogul, 1e-4f);
            Assert.Greater(afternoonMogul, 0.85f);
            Assert.Less(lateNightMogul, 0.1f);
            Assert.IsTrue(SnowConditions.IsNightGroomingWindow(22f));
            Assert.IsFalse(SnowConditions.IsNightGroomingWindow(13f));
        }

        [Test]
        public void SnowDeformFieldRefillsTracksDuringSnowfall()
        {
            var f = new SnowDeformField(128, 0.25f, (x, z) => 0.6f);
            f.Follow(0f, 0f);
            f.Stamp(new Vector3(-2f, 0f, 0f), new Vector3(2f, 0f, 0f), 0.25f, 0.30f);
            float initial = f.Depth(0f, 0f);
            Assert.Greater(initial, 0.25f);
            Assert.IsTrue(f.HasMarks);

            // Synchronous refill partially fills the track.
            f.RefillSnowfall(0.12f);
            Assert.Less(f.Depth(0f, 0f), initial - 0.10f);
            Assert.IsTrue(f.HasMarks);

            // Incremental row-sliced refill over simulated blizzard minutes fills it completely.
            float rate = SnowConditions.SnowfallFillRate(1500f);
            Assert.Greater(rate, 0.001f);
            for (int step = 0; step < 300; step++)
                f.StepSnowfallRefill(rate, 0.6f, rowsPerStep: 32);

            Assert.AreEqual(0f, f.Depth(0f, 0f), 1e-4f);
            Assert.IsFalse(f.HasMarks, "completely refilled field turns off deform keyword");
        }

        [Test]
        public void SnowDeformFieldTreeWellMoundAndNightGroomSmoothing()
        {
            // x < 0 is groomed (pack 0), x >= 0 is forest powder (pack 0.6).
            var f = new SnowDeformField(128, 0.25f, (x, z) => x < 0f ? 0f : 0.6f);
            f.Follow(0f, 0f);

            // Tree well digs deep rimless funnel in forest snow, leaves groomed run untouched.
            f.StampTreeWell(new Vector3(4f, 0f, 4f), 1.6f, 0.82f);
            Assert.Greater(f.Depth(4f, 4f), 0.75f, "tree well digs deeper than surface pack");
            Assert.LessOrEqual(f.Offset(5.8f, 4f), 0.001f, "tree well creates no raised outer rim");

            f.StampTreeWell(new Vector3(-4f, 0f, 4f), 1.6f, 0.82f);
            Assert.AreEqual(0f, f.Depth(-4f, 4f), 1e-4f, "tree well never punches groomed piste");

            // Snow-bomb / sluff mound raises snow cleanly up to MaxMound.
            f.StampMound(new Vector3(8f, 0f, 0f), 1.2f, 0.50f);
            Assert.Greater(f.Offset(8f, 0f), 0.20f);
            Assert.LessOrEqual(f.Offset(8f, 0f), SnowDeformField.MaxMound + 1e-4f);

            // Night snowcat smoothing flattens existing trench & rims along its pass.
            f.Stamp(new Vector3(2f, 0f, -4f), new Vector3(10f, 0f, -4f), 0.3f, 0.35f);
            float beforeSmooth = f.Depth(6f, -4f);
            f.SmoothCapsule(new Vector3(1f, 0f, -4f), new Vector3(11f, 0f, -4f), 2.5f, 0.90f);
            Assert.Less(f.Depth(6f, -4f), beforeSmooth * 0.25f, "snowcat tiller smooths tracks");
        }

        [Test]
        public void MountainShapeAdditiveHelpersWorkWithoutChangingHeight()
        {
            MountainShape.Use(MapId.Zirve);
            var sunNormal = new Vector3(MountainShape.NoonSunDirectionXZ.x, 0.7f, MountainShape.NoonSunDirectionXZ.y).normalized;
            var northNormal = new Vector3(-MountainShape.NoonSunDirectionXZ.x, 0.7f, -MountainShape.NoonSunDirectionXZ.y).normalized;
            Assert.Greater(MountainShape.SouthFaceExposure(sunNormal), MountainShape.SouthFaceExposure(northNormal) + 0.4f);

            // Steep piste produces afternoon moguls while mogul offset stays bounded.
            var p = MountainShape.PistePoint(0, 220f);
            float mog = MountainShape.MogulIntensity(p.x, p.z, 28f, 1f);
            Assert.Greater(mog, 0.1f);
            float off = MountainShape.MogulOffset(p.x, p.z, 1f);
            Assert.LessOrEqual(Mathf.Abs(off), 0.30f);

            // Piste edge pile peaks near the margin (not centreline).
            float centerPile = MountainShape.PisteEdgePile(p.x, p.z);
            Assert.AreEqual(0f, centerPile, 1e-3f);
            float wind = MountainShape.WindExposure(p.x + 120f, p.z + 80f);
            Assert.That(wind, Is.InRange(0f, 1f));
        }

        [Test]
        public void SpruceGridSluffsCornicesAndAudioAreValid()
        {
            var grid = new SnowHazardPhysics.SpruceSpatialGrid();
            grid.Add(10f, 0f, 10f, 1.2f);
            grid.Add(40f, 0f, 40f, 1.0f);
            var found = new List<SnowHazardPhysics.SpruceEntry>();
            grid.QueryWithin(11f, 10f, 5f, found);
            Assert.AreEqual(1, found.Count);
            Assert.IsTrue(grid.Nearest(11f, 10f, 3f, out var best, out float dist));
            Assert.AreEqual(1f, dist, 1e-3f);

            float tw = SnowConditions.TreeWellAt(0.4f, best.Scale, 0.75f, out float r, out float d);
            Assert.Greater(tw, 0.4f);
            Assert.Greater(r, 1.1f);
            Assert.Greater(d, 0.45f);

            // Sluff accelerates on steep 34 deg slope and stops on flat ground.
            var sl = new SnowHazardPhysics.SluffState
            {
                Active = true,
                Position = Vector3.zero,
                Velocity = Vector3.forward * 4f,
                Width = 1.4f,
                Strength = 0.8f,
                MaxDistance = 35f
            };
            var steepNormal = Quaternion.Euler(34f, 0f, 0f) * Vector3.up;
            Assert.IsTrue(SnowHazardPhysics.StepSluff(ref sl, steepNormal, 0.5f));
            Assert.Greater(sl.Velocity.magnitude, 4f);
            Assert.Greater(sl.Width, 1.4f);

            // On flat terrain, sluff decelerates to a halt.
            bool alive = true;
            for (int i = 0; i < 40 && alive; i++)
                alive = SnowHazardPhysics.StepSluff(ref sl, Vector3.up, 0.2f);
            Assert.IsFalse(alive);

            // Cornice mesh and collapse rule.
            var mesh = SnowHazardPhysics.BuildCorniceMesh();
            Assert.Greater(mesh.vertexCount, 20);
            Assert.Greater(mesh.triangles.Length, 30);
            Object.DestroyImmediate(mesh);

            Assert.IsTrue(SnowConditions.CorniceShouldCollapse(1.2f, 0.4f, 6f, 0.2f));
            Assert.IsFalse(SnowConditions.CorniceShouldCollapse(1.2f, 4.0f, 6f, 0.2f));

            // Procedural audio clips are non-empty and valid.
            Assert.Greater(SnowHazardPhysics.CorniceCrackClip().samples, 1000);
            Assert.Greater(SnowHazardPhysics.SnowBombThumpClip().samples, 1000);
            Assert.Greater(SnowHazardPhysics.SluffRushClip().samples, 1000);
        }
    }
}
