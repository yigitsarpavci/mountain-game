using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>
    /// EditMode tests for deep-powder video details (toz-detay):
    /// ski tip poke-out and over-tip snow wash, rolling sluff clumps beside the rider,
    /// long-hanging lit cold-smoke wake, and face-shot camera whiteout + clearing droplets.
    /// </summary>
    public class PowderDetailTests
    {
        [Test]
        public void PowderTipRise_KeepsBootBuriedAndPokesTipAboveSnowWhenPlaning()
        {
            // Zero when not sunk or anywhere underfoot/tail (boot & binding completely unaffected).
            Assert.AreEqual(0f, SkiShape.PowderTipRise(1f, 0f, 0f), 1e-6f);
            Assert.AreEqual(0f, SkiShape.PowderTipRise(1f, 0.015f, 0f), 1e-6f);
            Assert.AreEqual(0f, SkiShape.PowderTipRise(-0.14f, 0.35f, 0f), 1e-6f);
            Assert.AreEqual(0f, SkiShape.PowderTipRise(0.22f, 0.35f, 0f), 1e-6f);

            // In 35 cm powder, planing lifts the upturned tip (tipRise 0.13 + PowderTipRise) above snow surface (0.35).
            float planingLift = SkiShape.PowderTipRise(1f, 0.35f, 0f);
            float divingLift = SkiShape.PowderTipRise(1f, 0.35f, 1f);
            Assert.Greater(planingLift + 0.13f, 0.42f, "Planing ski tip should poke clearly above the 35 cm snow surface");
            Assert.Less(divingLift + 0.13f, 0.35f, "Compression dive should dip tip down into the snow veil");
            Assert.Greater(planingLift, divingLift + 0.12f, "Planing vs diving should create clear porpoising range");

            // Snowboard nose also planes upward smoothly.
            float boardPlane = SkiShape.PowderTipRise(1f, 0.35f, 0f, isBoard: true);
            float boardDive = SkiShape.PowderTipRise(1f, 0.35f, 1f, isBoard: true);
            Assert.Greater(boardPlane, boardDive + 0.10f);
        }

        [Test]
        public void PowderTipPhysics_DivesOnCompressionPoursOverTipAndShedsOnRebound()
        {
            // Groomed snow produces zero tip dive, zero wash, zero shed.
            Assert.AreEqual(0f, PowderTipPhysics.EvaluateTipDive(0f, 0.4f, 0.8f, 0f, 12f, 0f), 1e-6f);
            Assert.AreEqual(0f, PowderTipPhysics.OverTipFlowRate(12f, 0f, 0f, 0f), 1e-6f);
            Assert.AreEqual(0, PowderTipPhysics.TipShedBurstCount(-0.8f, 0.6f, 0f, 0f, 12f));

            // Sinking into a loaded powder carve dives tips; rebounding pops them proud.
            float dive = PowderTipPhysics.EvaluateTipDive(0.32f, 0.65f, 0.8f, 0.2f, 10f, 0.85f);
            float rebound = PowderTipPhysics.EvaluateTipDive(0.24f, -0.65f, 0.1f, 0f, 12f, 0.85f);
            Assert.Greater(dive, 0.45f, "Loaded downward dive should submerge tips into snow veil");
            Assert.Less(rebound, dive * 0.35f, "Buoyant rebound should raise tips cleanly out of snow");

            // Snow pours faster over submerged tips at speed.
            float flowPlane = PowderTipPhysics.OverTipFlowRate(11f, 0.28f, 0.85f, 0.1f);
            float flowDive = PowderTipPhysics.OverTipFlowRate(11f, 0.28f, 0.85f, 0.85f);
            Assert.Greater(flowPlane, 5f);
            Assert.Greater(flowDive, flowPlane * 1.4f);

            // Rebounding out of a submerged dive sheds clinging clumps; diving does not.
            Assert.Greater(PowderTipPhysics.TipShedBurstCount(-0.6f, 0.65f, 0.28f, 0.85f, 10f), 0);
            Assert.AreEqual(0, PowderTipPhysics.TipShedBurstCount(0.4f, 0.65f, 0.28f, 0.85f, 10f));

            // Clinging shovel load builds in submerged powder and shakes off cleanly when airborne.
            float load = 0f;
            for (int i = 0; i < 20; i++)
                load = PowderTipPhysics.StepShovelLoad(load, 0.8f, 0.30f, 0.9f, 9f, true, 0.05f);
            Assert.Greater(load, 0.55f);
            for (int i = 0; i < 20; i++)
                load = PowderTipPhysics.StepShovelLoad(load, 0f, 0f, 0f, 9f, false, 0.05f);
            Assert.AreEqual(0f, load, 1e-4f);
        }

        [Test]
        public void PowderSluffPhysics_SpawnsBesideRiderAndRollsDownSteepSlope()
        {
            // Groomed or flat snow triggers no sluff clumps.
            Assert.AreEqual(0f, PowderSluffPhysics.TurnClumpRate(12f, 25f, 0.8f, 0f, 0f, 0f), 1e-6f);
            Assert.AreEqual(0f, PowderSluffPhysics.TurnClumpRate(12f, 6f, 0.8f, 0f, 0.30f, 0.9f), 1e-6f);

            // Steep powder turns dislodge rolling clumps.
            float turnRate = PowderSluffPhysics.TurnClumpRate(11f, 26f, 0.85f, 0f, 0.28f, 0.85f);
            Assert.Greater(turnRate, 1.5f);

            // Turning right (turnSign > 0) spawns clumps on the left/outside flank beside the rider.
            var slopeNormal = Quaternion.Euler(26f, 0f, 0f) * Vector3.up;
            PowderSluffPhysics.ComputeBesideSpawn(
                Vector3.zero, Vector3.forward, Vector3.right, slopeNormal,
                turnSign: 1f, sideMagnitude: 0.6f, aheadOffset: 0.5f, riderVel: Vector3.forward * 10f,
                out var spawnPos, out var initVel);
            Assert.Less(spawnPos.x, -0.7f, "Right turn should shed sluff clumps on the outside left flank");
            Assert.Greater(initVel.z, 2.0f, "Initial clump velocity should carry downhill along the fall line");

            // Stepping on a 28-deg slope accelerates downhill and spins the clump continuously.
            var steepNormal = Quaternion.Euler(28f, 0f, 0f) * Vector3.up;
            var clump = new PowderSluffPhysics.RollingClump
            {
                Active = true,
                Position = new Vector3(0f, 0.1f, 0f),
                Velocity = new Vector3(0f, 0f, 2.5f),
                SpinAxis = Vector3.right,
                Radius = 0.10f,
                Lifetime = 3.2f
            };
            float startSpin = clump.SpinAngle;
            float startZ = clump.Position.z;
            for (int i = 0; i < 40; i++)
            {
                float groundY = -Mathf.Tan(28f * Mathf.Deg2Rad) * clump.Position.z;
                bool alive = PowderSluffPhysics.StepClump(ref clump, groundY, steepNormal, 0.03f, out _, out float scale);
                Assert.IsTrue(alive, "Rolling clump on a steep slope should stay alive through mid-roll");
                if (i >= 2) Assert.Greater(scale, 0.95f, "Clump should be full-sized during mid-roll");
                else Assert.GreaterOrEqual(scale, 0.49f);
            }
            Assert.Greater(clump.Position.z, startZ + 3.0f, "Clump should travel down the fall line");
            Assert.Greater(clump.SpinAngle, startSpin + 180f, "Rolling clump should tumble as it moves");

            // On flat snow, a clump decelerates and settles cleanly.
            var flatClump = new PowderSluffPhysics.RollingClump
            {
                Active = true,
                Position = new Vector3(0f, 0.08f, 0f),
                Velocity = new Vector3(0f, 0f, 1.5f),
                SpinAxis = Vector3.right,
                Radius = 0.10f,
                Lifetime = 4.0f
            };
            bool stillAlive = true;
            for (int i = 0; i < 60 && stillAlive; i++)
                stillAlive = PowderSluffPhysics.StepClump(ref flatClump, 0f, Vector3.up, 0.05f, out _, out _);
            Assert.IsFalse(stillAlive, "Clump on flat snow should slow and expire");
        }

        [Test]
        public void PowderCloudPhysics_HangsLongInPowderShadesCoolInShadowAndTracksVolume()
        {
            Assert.AreEqual(0f, PowderCloudPhysics.WakeRate(14f, 0.8f, 0.8f, 0f, 0f, 0f), 1e-6f);
            float wake = PowderCloudPhysics.WakeRate(14f, 0.75f, 0.7f, 0f, 0.30f, 0.9f);
            Assert.Greater(wake, 12f, "Deep powder carving should emit a lush hanging wake");

            float life = PowderCloudPhysics.WakeLifetime(0.9f, 0.8f);
            Assert.GreaterOrEqual(life, 3.5f, "Cold smoke should hang for 2.6-4.8 s behind the rider");
            Assert.LessOrEqual(life, 5.0f);

            // Critical lighting rule: shaded clouds are cool slate-blue, clearly darker than sunlit clouds.
            var sunlit = PowderCloudPhysics.CloudShadeColor(1f, 0f, 0f, 0.3f);
            var shaded = PowderCloudPhysics.CloudShadeColor(0f, 0f, 0f, 0.3f);
            var night = PowderCloudPhysics.CloudShadeColor(1f, 1f, 0f, 0.3f);
            Assert.Greater(sunlit.r, shaded.r + 0.25f);
            Assert.Greater(shaded.b, shaded.r + 0.12f, "Shaded cold smoke must carry cool blue tint, not neutral grey");
            Assert.Less(night.r, 0.55f);

            // Wake volume detects camera inside active cloud and clears after lifetime.
            var vol = new CloudWakeVolume();
            vol.Record(new Vector3(10f, 2f, 10f), 3.0f, now: 1f, lifetime: 3.0f, strength: 0.9f);
            Assert.Greater(vol.SampleDensity(new Vector3(10.5f, 2.1f, 10.2f), now: 1.6f), 0.4f);
            Assert.AreEqual(0f, vol.SampleDensity(new Vector3(30f, 2f, 10f), now: 1.6f), 1e-5f);
            Assert.AreEqual(0f, vol.SampleDensity(new Vector3(10f, 2f, 10f), now: 5.0f), 1e-5f);
            vol.Clear();
            Assert.AreEqual(0f, vol.SampleDensity(new Vector3(10f, 2f, 10f), now: 1.6f), 1e-5f);
        }

        [Test]
        public void PowderWhiteoutState_SurgesOnDeepLandingClearsQuicklyAndRespectsSuppression()
        {
            var st = new PowderWhiteoutState();

            // Groomed landing does not trigger whiteout.
            st.TriggerLanding(8f, 0f, 0f, firstPerson: true);
            st.Step(0f, 0f, firstPerson: true, suppressed: false, dt: 0.05f);
            Assert.AreEqual(0f, st.VeilOpacity, 1e-5f);

            // Deep powder landing triggers strong FPV whiteout (bounded below 1.0) and droplets.
            st.TriggerLanding(8.5f, 0.9f, 0.34f, firstPerson: true);
            for (int i = 0; i < 4; i++)
                st.Step(0f, 0f, firstPerson: true, suppressed: false, dt: 0.04f);
            Assert.Greater(st.VeilOpacity, 0.2f, "a deep landing clouds the view for a moment");
            Assert.LessOrEqual(st.VeilOpacity, PowderWhiteoutState.MaxAlphaFpv + 1e-4f);
            Assert.Greater(st.DropletOpacity, 0.4f);

            // Chase cam whiteout is subtler than FPV so rider stays readable.
            var chase = new PowderWhiteoutState();
            chase.TriggerLanding(8.5f, 0.9f, 0.34f, firstPerson: false);
            for (int i = 0; i < 4; i++)
                chase.Step(0f, 0f, firstPerson: false, suppressed: false, dt: 0.04f);
            Assert.Less(chase.VeilOpacity, st.VeilOpacity);
            Assert.LessOrEqual(chase.VeilOpacity, PowderWhiteoutState.MaxAlphaChase + 1e-4f);

            // Clears cleanly within ~0.7 s while lens droplets linger briefly then evaporate.
            for (int i = 0; i < 16; i++)
                st.Step(0f, 0f, firstPerson: true, suppressed: false, dt: 0.05f);
            Assert.Less(st.VeilOpacity, 0.05f, "Whiteout veil should clear crisply within ~0.65 s");
            Assert.Greater(st.DropletOpacity, 0.1f, "Lens droplets should linger briefly after veil clears");

            for (int i = 0; i < 70; i++)
                st.Step(0f, 0f, firstPerson: true, suppressed: false, dt: 0.05f);
            Assert.AreEqual(0f, st.DropletOpacity, 1e-4f, "Lens droplets should evaporate cleanly");

            // Suppression (menu open / indoors) immediately clears any active whiteout.
            st.TriggerLanding(9f, 0.95f, 0.35f, firstPerson: true);
            st.Step(0f, 0f, firstPerson: true, suppressed: false, dt: 0.05f);
            Assert.Greater(st.VeilOpacity, 0.1f);
            st.Step(0f, 0f, firstPerson: true, suppressed: true, dt: 0.02f);
            Assert.AreEqual(0f, st.VeilOpacity, 1e-5f);
            Assert.AreEqual(0f, st.DropletOpacity, 1e-5f);

            // A fast run through deep snow is a steady mist, not a flash every second.
            var run = new PowderWhiteoutState();
            float lowest = 1f, highest = 0f;
            for (int i = 0; i < 1200; i++)
            {
                run.Step(0.7f + 0.3f * Mathf.Sin(i * 0.7f), 0f, firstPerson: true, suppressed: false, dt: 0.02f);
                if (i > 500) { lowest = Mathf.Min(lowest, run.VeilOpacity); highest = Mathf.Max(highest, run.VeilOpacity); }
            }
            Assert.Less(highest - lowest, 0.04f, "the mist holds steady");
            Assert.Less(highest, 0.16f, "and light");

            // Procedural droplet mask keeps center sightline crystal clear.
            Assert.AreEqual(0f, PowderWhiteoutEffect.DropletAlpha(0f, 0f), 1e-5f);
            Assert.AreEqual(0f, PowderWhiteoutEffect.DropletAlpha(0.15f, -0.15f), 1e-5f);
            float veilCenter = PowderWhiteoutEffect.VeilAlpha(0.5f, 0.5f);
            Assert.Greater(veilCenter, 0.5f);
            Assert.LessOrEqual(veilCenter, 1f);
        }
    }
}
