using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>
    /// Section G physics realism tests calibrated against devir/ajan/duet/research/fizik.md:
    /// stance CdA & baggy clothing drag, altitude air density, wind direction effects,
    /// sidecut radius vs edge angle, over-edging washout skid on ice, wet snow suction vs
    /// cold dry fast snow, and flat-light bump surprise reaction.
    /// </summary>
    public class PhysicsRealismTests
    {
        const float Dt = 0.02f;

        [Test]
        public void AirDensityDropsWithAltitudeAndMatchesStandardAtmosphere()
        {
            float sea = SkiPhysics.AirDensity(0f);
            float mid = SkiPhysics.AirDensity(2000f);
            float summit = SkiPhysics.AirDensity(3000f);

            Assert.AreEqual(1.225f, sea, 0.005f, "sea-level rho = 1.225 kg/m^3");
            Assert.AreEqual(1.00f, mid, 0.02f, "2000 m alpine rho ~ 1.0 kg/m^3 (fizik.md)");
            Assert.Less(summit, mid);
            Assert.Less(mid, sea);

            // Thinner air at high altitude produces slightly less drag -> slightly higher terminal speed.
            var ski = new SkiSettings();
            float kLow = SkiPhysics.EffectiveDragCoeff(ski, ski.cdaUpright, SkiPhysics.AirDensity(900f));
            float kHigh = SkiPhysics.EffectiveDragCoeff(ski, ski.cdaUpright, SkiPhysics.AirDensity(2800f));
            Assert.Less(kHigh, kLow);
        }

        [Test]
        public void DragCdAByStanceAndBaggyClothingMatchesFizik()
        {
            var ski = new SkiSettings();
            var board = SkiSettings.Snowboard();

            float tuck = SkiPhysics.StanceCdA(ski, tuck: 1f, athleticCrouch: 1f);
            float mid = SkiPhysics.StanceCdA(ski, tuck: 0f, athleticCrouch: 1f);
            float upright = SkiPhysics.StanceCdA(ski, tuck: 0f, athleticCrouch: 0f);
            float braking = SkiPhysics.StanceCdA(ski, tuck: 0f, athleticCrouch: 1f, braking: 1f);
            float airOpen = SkiPhysics.StanceCdA(ski, tuck: 0f, athleticCrouch: 0f, airborne: true, grabbing: false);
            float airGrab = SkiPhysics.StanceCdA(ski, tuck: 0.4f, athleticCrouch: 0f, airborne: true, grabbing: true);

            Assert.AreEqual(0.24f, tuck, 0.01f, "tuck CdA ~ 0.24 m^2");
            Assert.AreEqual(0.53f, mid, 0.01f, "mid stance CdA ~ 0.53 m^2");
            Assert.AreEqual(0.65f, upright, 0.01f, "upright CdA ~ 0.65 m^2");
            Assert.Greater(braking, mid + 0.08f, "braking stands taller into the wind");
            Assert.Greater(airOpen, upright, "arms-out airborne CdA exceeds standing");
            Assert.Less(airGrab, airOpen - 0.15f, "grabbing/tucking compacts airborne drag");

            // Snowboard stands sideways (smaller upright CdA) while ski egg-tuck is sleeker.
            Assert.Less(SkiPhysics.StanceCdA(board, 0f, 0f), upright);
            Assert.Less(tuck, SkiPhysics.StanceCdA(board, 1f, 1f));

            // Baggy / oversized clothing increases CdA by +10..20% (fizik.md §2).
            float regular = SkiPhysics.ClothingDragMultiplier(ClothingFit.Regular, ClothingFit.Regular);
            float baggy = SkiPhysics.ClothingDragMultiplier(ClothingFit.Baggy, ClothingFit.Baggy);
            float oversized = SkiPhysics.ClothingDragMultiplier(ClothingFit.Oversized, ClothingFit.Oversized);
            Assert.AreEqual(1.0f, regular, 1e-4f);
            Assert.That(baggy, Is.InRange(1.10f, 1.15f));
            Assert.That(oversized, Is.InRange(1.18f, 1.22f));
            Assert.Greater(SkiPhysics.StanceCdA(ski, 0f, 0f, clothingScale: baggy), upright * 1.09f);
        }

        [Test]
        public void WindDirectionAffectsSpeedAndCrosswindPushesLaterally()
        {
            var ski = new SkiSettings();
            float rho = SkiPhysics.AirDensity(2000f);
            float cdaUp = SkiPhysics.StanceCdA(ski, 0f, 0f);
            float cdaTuck = SkiPhysics.StanceCdA(ski, 1f, 1f);
            float kUp = SkiPhysics.EffectiveDragCoeff(ski, cdaUp, rho);
            float kPhysUp = SkiPhysics.PhysicalDragCoeff(cdaUp, rho, ski.riderMass);
            float kTuck = SkiPhysics.EffectiveDragCoeff(ski, cdaTuck, rho);
            float kPhysTuck = SkiPhysics.PhysicalDragCoeff(cdaTuck, rho, ski.riderMass);

            float RunSlope(Vector2 wind, float kEff, float kPhys)
            {
                var v = new Vector2(0f, 10f);
                float slopeAccel = 9.81f * Mathf.Sin(18f * Mathf.Deg2Rad);
                float normalAccel = 9.81f * Mathf.Cos(18f * Mathf.Deg2Rad);
                for (int i = 0; i < 400; i++)
                {
                    v.y += slopeAccel * Dt;
                    v.y = SkiPhysics.ApplyResistance(v.y, 0.045f, normalAccel, 0f, 0f, Dt);
                    v = SkiPhysics.ApplyAeroDrag(v, wind, kEff, kPhys, Dt);
                }
                return v.y;
            }

            float still = RunSlope(Vector2.zero, kUp, kPhysUp);
            float headwind = RunSlope(new Vector2(0f, -10f), kUp, kPhysUp);
            float tailwind = RunSlope(new Vector2(0f, 10f), kUp, kPhysUp);
            float headwindTuck = RunSlope(new Vector2(0f, -10f), kTuck, kPhysTuck);

            Assert.Less(headwind, still - 2.5f, "headwind markedly reduces speed");
            Assert.Greater(tailwind, still + 2.5f, "tailwind markedly increases speed");
            Assert.Greater(headwindTuck, headwind + 4f, "tucking into a headwind recovers substantial speed");

            // Crosswind pushes laterally in the wind's direction and adds induced forward drag.
            var afterCross = SkiPhysics.ApplyAeroDrag(new Vector2(0f, 15f), new Vector2(10f, 0f), kUp, kPhysUp, 0.1f);
            var afterStill = SkiPhysics.ApplyAeroDrag(new Vector2(0f, 15f), Vector2.zero, kUp, kPhysUp, 0.1f);
            Assert.Greater(afterCross.x, 0.02f, "crosswind pushes rider downwind");
            Assert.Less(afterCross.y, afterStill.y, "crosswind increases induced forward drag");
        }

        [Test]
        public void SidecutRadiusAndEdgeAngleSetCarveRadius()
        {
            // Geometric approximation R_sc = L_c^2 / (8 * d) from fizik.md §3.
            float rGeom = SkiPhysics.SidecutRadiusFromGeometry(0.122f, 0.096f, 0.112f, 1.62f);
            Assert.That(rGeom, Is.InRange(14.5f, 16.5f));

            // Exact R_turn = R_sc * cos(edgeAngle) example from fizik.md §3 (15 m at 60 deg -> 7.5 m).
            Assert.AreEqual(7.5f, SkiPhysics.CarveRadius(15f, 60f), 0.01f);
            Assert.Less(SkiPhysics.CarveRadius(16f, 55f), SkiPhysics.CarveRadius(16f, 25f));

            var ski = new SkiSettings();
            var board = SkiSettings.Snowboard();
            var groomed = SnowConditions.At(1f, 0f, 18f, 0.6f, 0.1f, 0.3f, 0f, -8f);
            var slush = SnowConditions.At(1f, 0f, 14f, 0.12f, 0.1f, 0.9f, 0f, 3f);

            var skiGentle = SkiPhysics.EvaluateCarve(ski, 11f, 0.4f, 9.3f, groomed);
            var skiSteep = SkiPhysics.EvaluateCarve(ski, 11f, 0.9f, 9.3f, groomed);
            var boardSteep = SkiPhysics.EvaluateCarve(board, 11f, 0.9f, 9.3f, groomed);
            var skiSlush = SkiPhysics.EvaluateCarve(ski, 11f, 0.7f, 9.3f, slush);
            var skiGroom = SkiPhysics.EvaluateCarve(ski, 11f, 0.7f, 9.3f, groomed);

            Assert.Less(skiSteep.CarveRadius, skiGentle.CarveRadius, "steeper edge angle tightens carve radius");
            Assert.Less(boardSteep.CarveRadius, skiSteep.CarveRadius, "snowboard sidecut (8 m) carves tighter than piste ski (16 m)");
            Assert.Greater(skiSlush.CarveRadius, skiGroom.CarveRadius, "soft wet snow widens effective carve radius");
        }

        [Test]
        public void OverEdgingOnIceWashesOutIntoSkidWhileGentleEdgeHolds()
        {
            var ski = new SkiSettings();
            float normalAccel = 9.81f * Mathf.Cos(28f * Mathf.Deg2Rad);
            var groomed = SnowConditions.At(1f, 0f, 20f, 0.6f, 0.1f, 0.3f, 0f, -8f);
            var ice = SnowConditions.At(1f, 0f, 33f, 0.92f, 0.2f, 0.1f, 0f, -12f);
            Assert.Greater(ice.Ice, 0.6f);

            // Moderate carve on groomed holds cleanly without washing out.
            var cleanGroom = SkiPhysics.EvaluateCarve(ski, 11f, 0.55f, normalAccel, groomed);
            Assert.Less(cleanGroom.SkidFactor, 0.15f, "groomed corduroy holds a clean carve");

            // Gentle edge on ice holds much better than slamming a steep edge at speed.
            var gentleIce = SkiPhysics.EvaluateCarve(ski, 10f, 0.22f, normalAccel, ice);
            var overEdgedIce = SkiPhysics.EvaluateCarve(ski, 16f, 0.95f, normalAccel, ice);
            Assert.Less(gentleIce.SkidFactor, 0.15f, "gentle edge angle holds on ice");
            Assert.Greater(overEdgedIce.SkidFactor, 0.85f, "over-edging at speed on ice breaks grip into a skid");
            Assert.Less(overEdgedIce.LateralGrip, cleanGroom.LateralGrip * 0.30f, "washed-out ice grip drops toward mu_skid*N (~0.2*N)");
            Assert.That(overEdgedIce.LateralGrip / normalAccel, Is.InRange(0.15f, 0.35f));

            // Multi-step integration: a hard edge on ice leaves real sideways slip (grip only mu_skid*N).
            float Slip(in SnowConditions.Feel snow)
            {
                var vel = new Vector2(0f, 16f);
                for (int i = 0; i < 30; i++)
                {
                    var c = SkiPhysics.EvaluateCarve(ski, vel.magnitude, 0.95f, normalAccel, snow);
                    float dYaw = c.YawRateDeg * Mathf.Deg2Rad * Dt;
                    float cos = Mathf.Cos(dYaw), sin = Mathf.Sin(dYaw);
                    vel = new Vector2(vel.x * cos - vel.y * sin, vel.x * sin + vel.y * cos);
                    vel = SkiPhysics.ApplyEdgeGrip(vel, c.LateralGrip, ski.skidRetention, Dt);
                }
                return Mathf.Abs(vel.x);
            }
            Assert.Greater(Slip(ice), 1.0f, "over-edging on ice washes out with real sideways slip");
        }

        [Test]
        public void FastCarveOnCorduroyHoldsWithoutWashingOut()
        {
            // User report: above a certain speed a full carve fell into a skid and slowed down.
            var ski = new SkiSettings();
            float normalAccel = 9.81f * Mathf.Cos(22f * Mathf.Deg2Rad);
            var groomed = SnowConditions.At(1f, 0f, 20f, 0.6f, 0.1f, 0.3f, 0f, -8f);
            foreach (float speed in new[] { 14f, 20f, 26f })
            {
                var c = SkiPhysics.EvaluateCarve(ski, speed, 1f, normalAccel, groomed);
                Assert.Less(c.SkidFactor, 0.15f, $"full carve at {speed} m/s on corduroy should hold, skid={c.SkidFactor:F2}");
                Assert.Greater(c.YawRateDeg, 8f, $"still turning at {speed} m/s");
            }
        }

        [Test]
        public void WetSnowSuctionSlowsSkisWhileColdDrySnowGlidesFast()
        {
            var ski = new SkiSettings();
            var coldDry = SnowConditions.At(1f, 0f, 10f, 0.65f, 0.1f, 0.2f, 0f, -8f);
            var wetSlush = SnowConditions.At(1f, 0f, 10f, 0.12f, 0.1f, 0.9f, 0f, 3.2f);
            Assert.Greater(wetSlush.Slush, 0.65f);
            Assert.AreEqual(0f, coldDry.Slush, 1e-4f);

            // Wet snow capillary suction is zero on cold dry snow and decreases when tipped onto an edge.
            Assert.AreEqual(0f, SkiPhysics.WetSnowSuctionDecel(12f, coldDry.Slush, 0f), 1e-5f);
            float flatSuction = SkiPhysics.WetSnowSuctionDecel(12f, wetSlush.Slush, 0f);
            float edgedSuction = SkiPhysics.WetSnowSuctionDecel(12f, wetSlush.Slush, 0.9f);
            Assert.Greater(flatSuction, 0.25f);
            Assert.Less(edgedSuction, flatSuction, "edging cuts wet-snow base contact area and suction");

            // Low-speed friction increases below 5 m/s per fizik.md §1.
            float slowMu = SkiPhysics.KineticSnowFriction(0.045f, 1f, -8f);
            float fastMu = SkiPhysics.KineticSnowFriction(0.045f, 10f, -8f);
            Assert.Greater(slowMu, fastMu + 0.04f);

            // Gliding down a gentle 10-deg piste: cold dry snow runs fast, wet slush bogs down.
            float GlideFinal(in SnowConditions.Feel feel)
            {
                float v = 10f;
                float slopeAccel = 9.81f * Mathf.Sin(10f * Mathf.Deg2Rad);
                float normalAccel = 9.81f * Mathf.Cos(10f * Mathf.Deg2Rad);
                float rho = SkiPhysics.AirDensity(2000f);
                float cda = SkiPhysics.StanceCdA(ski, 0f, 0.5f);
                float kEff = SkiPhysics.EffectiveDragCoeff(ski, cda, rho);
                float kPhys = SkiPhysics.PhysicalDragCoeff(cda, rho, ski.riderMass);
                for (int i = 0; i < 300; i++)
                {
                    v += slopeAccel * Dt;
                    float mu = SnowConditions.KineticFriction(feel.FrictionMu, v);
                    float suction = SkiPhysics.WetSnowSuctionDecel(v, feel.Slush, 0f);
                    v = SkiPhysics.ApplyResistance(v, mu, normalAccel, 0f, suction, Dt);
                    v = SnowConditions.Plough(v, feel.Plough, Dt);
                    v = SkiPhysics.ApplyAeroDrag(new Vector2(0f, v), Vector2.zero, kEff, kPhys, Dt).y;
                }
                return v;
            }

            float vColdDry = GlideFinal(coldDry);
            float vWetSlush = GlideFinal(wetSlush);
            Assert.Greater(vColdDry, vWetSlush + 3.5f, "cold dry snow glides substantially faster than sticky wet slush");
        }

        [Test]
        public void FlatLightHidesBumpsAndTintedLensSoftensReaction()
        {
            // Clear sunny sky -> bumps are anticipated smoothly (zero surprise shock).
            float sunny = SkiPhysics.FlatLightBumpShock(0f, 70f, 0.45f, 15f, out float g0, out float s0, out float y0);
            Assert.AreEqual(0f, sunny, 1e-5f);
            Assert.AreEqual(0f, g0, 1e-5f);
            Assert.AreEqual(0f, s0, 1e-5f);
            Assert.AreEqual(0f, y0, 1e-5f);

            // Flat light on smooth groomed terrain -> still zero shock.
            float smooth = SkiPhysics.FlatLightBumpShock(0.9f, 5f, 0.05f, 15f, out _, out _, out _);
            Assert.AreEqual(0f, smooth, 1e-5f);

            // Flat light hitting an unexpected roller at speed -> grip dip, speed scrub, and yaw jitter.
            float clearLensFlat = SkiPhysics.EffectiveFlatLight(0.9f, contrastLens: false);
            float amberLensFlat = SkiPhysics.EffectiveFlatLight(0.9f, contrastLens: true);
            Assert.Less(amberLensFlat, clearLensFlat);

            float shockClear = SkiPhysics.FlatLightBumpShock(clearLensFlat, 75f, 0.45f, 16f, out float g1, out float s1, out float y1);
            float shockAmber = SkiPhysics.FlatLightBumpShock(amberLensFlat, 75f, 0.45f, 16f, out float g2, out float s2, out float y2);
            Assert.Greater(shockClear, 0.45f);
            Assert.Greater(g1, 0.10f);
            Assert.Greater(s1, 0.25f);
            Assert.Greater(y1, 2.5f);
            Assert.Less(shockAmber, shockClear, "contrast goggle lens softens flat-light bump surprise");
            Assert.Less(g2, g1);
            Assert.Less(s2, s1);
            Assert.Less(y2, y1);
        }
    }
}
