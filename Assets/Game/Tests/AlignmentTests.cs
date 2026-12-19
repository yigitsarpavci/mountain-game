using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>
    /// hizalama: things must sit where they should. Seat, handlebar, stirrup and bar anchors are built at 1 m while
    /// RiderStyle height scales the drawn body (0.92..1.08), so a pose that ignores the scale has hands off the bar,
    /// boots off the footrest and a pelvis hovering over the seat. Runtime props go on the real snow collider.
    /// </summary>
    public class AlignmentTests
    {
        const float FarX = 62000f, FarZ = 62000f;
        static readonly float[] Scales = { 0.92f, 1f, 1.08f };

        static PoseInput ChairInput(float scale) => new PoseInput { Sit = 1f, Chair = true, Bar = 1f, BodyScale = scale };

        [Test]
        public void ChairLift_PelvisFeetAndHandsStayOnTheSeatFootrestAndBar_AtEveryBodyHeight()
        {
            foreach (float s in Scales)
            {
                var p = RiderPoser.Compute(ChairInput(s));
                // World (feet-origin) positions: the local pose times the body's scale.
                Assert.AreEqual(RiderPoser.SeatHeight + 0.1f * s, p.Hip.y * s, 0.01f, $"pelvis on the seat at {s}");
                Assert.AreEqual(RiderPoser.FootrestTop + RiderPoser.BootSole * s, p.FootL.y * s, 0.012f, $"left boot on the footrest at {s}");
                Assert.AreEqual(RiderPoser.FootrestForward, p.FootR.z * s, 0.012f, $"boots at the footrest at {s}");
                Assert.AreEqual(RiderPoser.BarGrip.y, p.HandR.y * s, 0.04f, $"right hand on the bar at {s}");
                Assert.AreEqual(RiderPoser.BarGrip.z, p.HandR.z * s, 0.04f, $"right hand on the bar at {s}");
            }
        }

        [Test]
        public void Seat_WithoutAScaleIsUnchanged()
        {
            var plain = RiderPoser.Compute(new PoseInput { Sit = 1f, Chair = true, Bar = 1f });
            var one = RiderPoser.Compute(ChairInput(1f));
            Assert.AreEqual(plain.Hip.y, one.Hip.y, 1e-5f);
            Assert.AreEqual(plain.HandR.y, one.HandR.y, 1e-5f);
            Assert.AreEqual(RiderPoser.SeatHeight + 0.1f, plain.Hip.y, 1e-4f);
        }

        [Test]
        public void Atv_HandsStayOnTheHandlebar_AtEveryBodyHeight()
        {
            foreach (float s in Scales)
            {
                var p = RiderPoser.Compute(new PoseInput { Atv = true, BodyScale = s });
                var grip = RiderPoser.HandlebarGrip(1f, 0f);
                Assert.AreEqual(grip.y, p.HandR.y * s, 0.04f, $"hand height at {s}");
                Assert.AreEqual(grip.z, p.HandR.z * s, 0.04f, $"hand reach at {s}");
            }
        }

        [Test]
        public void Horse_BootsStayInTheStirrups_AtEveryBodyHeight()
        {
            foreach (float s in Scales)
            {
                var p = RiderPoser.Compute(new PoseInput { Mounted = true, BodyScale = s });
                Assert.AreEqual(0.98f, p.FootL.y * s, 0.02f, $"stirrup height at {s}");
                Assert.AreEqual(1.69f, p.Hip.y * s, 0.02f, $"saddle at {s}");
            }
        }

        [Test]
        public void Sledge_PelvisStaysOnTheSled_AtEveryBodyHeight()
        {
            foreach (float s in Scales)
            {
                var p = RiderPoser.Compute(new PoseInput { Sledging = true, BodyScale = s });
                Assert.AreEqual(RiderPoser.SledgeHip, p.Hip.y * s, 0.02f, $"sled seat at {s}");
                Assert.Greater(p.Hip.y * s, 0.325f + 0.18f, "the seat of the trousers clears the slats");
            }
        }

        [Test]
        public void Fit_IgnoresAMissingOrAbsurdScale()
        {
            Assert.AreEqual(1f, RiderPoser.Fit(new PoseInput()), 1e-6f);
            Assert.AreEqual(1f / 1.08f, RiderPoser.Fit(new PoseInput { BodyScale = 1.08f }), 1e-5f);
            Assert.AreEqual(1f, RiderPoser.Fit(new PoseInput { BodyScale = 0.01f }), 1e-6f);
        }

        [Test]
        public void OnSnow_FollowsTheColliderNotTheFormula()
        {
            int layer = LayerMask.NameToLayer(SnowSurface.LayerName);
            if (layer < 0) Assert.Ignore("the Terrain layer is missing from this project");
            float formula = MountainShape.Height(FarX, FarZ);
            var slab = new GameObject("test snow") { layer = layer };
            try
            {
                var box = slab.AddComponent<BoxCollider>();
                box.size = new Vector3(60f, 2f, 60f);
                slab.transform.position = new Vector3(FarX, formula - 3f - 1f, FarZ);
                Physics.SyncTransforms();
                var spot = SnowSurface.OnSnow(new Vector2(FarX, FarZ));
                Assert.AreEqual(formula - 3f, spot.y, 0.01f, "a sign, pole or NPC put 3 m above the real snow floats");
                Assert.AreEqual(formula - 3f, SnowSurface.Ground(new Vector3(FarX, 999f, FarZ)).y, 0.01f);
                Assert.AreEqual(FarX, spot.x, 1e-3f);
            }
            finally { Object.DestroyImmediate(slab); }
        }

        [Test]
        public void OnSnow_FallsBackToTheFormulaWhereNoSnowIsBuilt()
        {
            var at = new Vector2(FarX + 5000f, FarZ + 5000f);
            Assert.AreEqual(MountainShape.Height(at.x, at.y), SnowSurface.OnSnow(at).y, 1e-4f);
        }
    }
}
