using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>kalan-hatalar: pole basket seat, hair under hats, ski keep-out, goggle snowfall, deck chair tilt.</summary>
    public class KalanHatalarTests
    {
        [Test]
        public void PlantedPole_BasketRestsOnTheSnow_InPowderAndOnHardSnow()
        {
            // Hard snow: a few cm of spike, basket well above... in powder the tip goes down until the basket sits on the surface.
            Assert.Less(RiderPoser.SnowLine, 0f, "the tip bites into the snow");
            Assert.AreEqual(RiderPoser.SnowLine, RiderPoser.PlantFloor(0f), 1e-5f);
            Assert.AreEqual(-RiderPoser.BasketRise, RiderPoser.PlantFloor(0.5f), 1e-5f, "deep powder: basket on the surface");
            Assert.Less(RiderPoser.PlantFloor(0.08f), RiderPoser.PlantFloor(0.02f), "deeper sink, deeper tip");
            Assert.GreaterOrEqual(RiderPoser.PlantFloor(10f) + RiderPoser.BasketRise, 0f, "the basket never goes under the surface");
            Assert.LessOrEqual(RiderPoser.SnowLine + RiderPoser.BasketRise, 0.11f, "hard snow: basket within ~10 cm of the surface");
        }

        [Test]
        public void Hair_OnTheSkullHidesUnderHeadwear_NapeAndPonytailStay()
        {
            Assert.IsTrue(HeadwearBuilder.HidesUnderHat("Hair"));
            Assert.IsTrue(HeadwearBuilder.HidesUnderHat("HairTop"));
            Assert.IsFalse(HeadwearBuilder.HidesUnderHat("Ponytail"));
            Assert.IsFalse(HeadwearBuilder.HidesUnderHat("Nape"));
            var group = new GameObject("head");
            try
            {
                var hair = new GameObject("Hair").transform; hair.SetParent(group.transform, false);
                var tail = new GameObject("Ponytail").transform; tail.SetParent(group.transform, false);
                Material beanie = null;
                HeadwearBuilder.Apply(group, HeadwearStyle.Helmet, false, null, ref beanie);
                Assert.IsFalse(hair.gameObject.activeSelf, "hair hidden under the helmet");
                Assert.IsTrue(tail.gameObject.activeSelf);
                HeadwearBuilder.Apply(group, HeadwearStyle.None, false, null, ref beanie);
                Assert.IsTrue(hair.gameObject.activeSelf, "bare head shows its hair");
            }
            finally { Object.DestroyImmediate(group); }
        }

        [Test]
        public void CrossingGrabs_KeepTheSkisOutOfTheLegsAndTorso([Values(GrabKind.Japan, GrabKind.Critical, GrabKind.Mute, GrabKind.Nose, GrabKind.Tail, GrabKind.Safety)] GrabKind style)
        {
            var p = RiderPoser.Compute(new PoseInput { Skiing = true, Air = 1f, Grab = 1f, GrabStyle = style });
            var chest = p.Hip + Vector3.up * RiderPoser.Torso;
            foreach (bool left in new[] { true, false })
            {
                float yaw = left ? p.SkiYawL : p.SkiYawR;
                var along = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                Assert.AreEqual(0f, RiderPoser.SkiPenetration(p, left ? p.FootL : p.FootR, along, chest), 0.005f, $"{style} {(left ? "left" : "right")} ski");
            }
        }

        [Test]
        public void KeepSkiClear_TurnsASkiThatCutsTheThighAndLeavesAClearOneAlone()
        {
            var p = new RiderPose
            {
                Hip = new Vector3(0f, 0.9f, 0f), HipL = new Vector3(-0.1f, 0.9f, 0f), HipR = new Vector3(0.1f, 0.9f, 0f),
                KneeL = new Vector3(-0.1f, 0.5f, 0.3f), KneeR = new Vector3(0.1f, 0.5f, 0.3f),
                FootL = new Vector3(-0.1f, 0.1f, 0f), FootR = new Vector3(0.1f, 0.1f, 0f)
            };
            var chest = p.Hip + Vector3.up * 0.5f;
            var clear = Vector3.forward;
            Assert.AreEqual(clear, RiderPoser.KeepSkiClear(p, p.FootL, clear, Vector3.up, chest));
            // A knee drawn up in front of the boot at ski height: the ski is across it.
            p.KneeL = new Vector3(-0.1f, 0.1f, 0.6f);
            Assert.Greater(RiderPoser.SkiPenetration(p, p.FootL, clear, chest), 0f);
            var turned = RiderPoser.KeepSkiClear(p, p.FootL, clear, Vector3.up, chest);
            Assert.AreEqual(0f, RiderPoser.SkiPenetration(p, p.FootL, turned, chest), 1e-4f);
        }

        [Test]
        public void GoggleSnowfall_ScalesWithTheSkyAndRespectsScreenSnow()
        {
            Assert.AreEqual(0f, RiderAnimator.GoggleSnowfall(1500f, 1f, false));
            Assert.AreEqual(0f, RiderAnimator.GoggleSnowfall(0f, 1f, true));
            float heavy = RiderAnimator.GoggleSnowfall(1500f, 1f, true);
            Assert.Greater(heavy, RiderAnimator.GoggleSnowfall(800f, 1f, true));
            // Heavy snow at a steady 12 m/s: time from clean to the auto-wipe level (0.34) is about 40-60 s.
            var state = new GoggleSnowState();
            float t = 0f;
            while (state.Buildup < 0.34f && t < 300f)
            {
                state.Step(12f, 0f, 0f, heavy, false, true, false, 0.02f);
                t += 0.02f;
            }
            Assert.That(t, Is.InRange(35f, 65f), "heavy snowfall needs a wipe about every 40-60 s");
        }

        [Test]
        public void DeckChair_TiltsToTheSlopeSoEveryLegRestsOnTheGround()
        {
            int checkedSlopes = 0;
            foreach (var piste in MountainShape.Pistes)
                for (int k = 0; k < piste.Points.Length && checkedSlopes < 4; k += 3)
                {
                    var at = piste.Points[k];
                    var yaw = Quaternion.Euler(0f, 37f, 0f);
                    float h0 = SnowSurface.HeightAt(at.x, at.y), h1 = SnowSurface.HeightAt(at.x + 0.5f, at.y + 0.5f);
                    if (Mathf.Abs(h1 - h0) < 0.12f) continue;
                    checkedSlopes++;
                    var pos = new Vector3(at.x, 0f, at.y);
                    var rot = ApresSkiLife.TiltToGround(ref pos, yaw, 0.34f, 0.6f);
                    foreach (var corner in new[] { new Vector3(-0.34f, 0f, 0.6f), new Vector3(0.34f, 0f, 0.6f), new Vector3(-0.34f, 0f, -0.6f), new Vector3(0.34f, 0f, -0.6f) })
                    {
                        var w = pos + rot * corner;
                        float tilted = Mathf.Abs(w.y - SnowSurface.HeightAt(w.x, w.z));
                        var flat = pos + yaw * corner;
                        float yawOnly = Mathf.Abs(flat.y - SnowSurface.HeightAt(flat.x, flat.z));
                        Assert.Less(tilted, 0.06f, "leg rests on the ground");
                        Assert.LessOrEqual(tilted, yawOnly + 0.02f);
                    }
                }
            Assert.Greater(checkedSlopes, 0, "no sloped spot found to test");
        }
    }
}
