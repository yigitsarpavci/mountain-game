using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>The deformable deep-powder field: continuous strokes, groomed runs untouched, max-combine, world-anchored ring buffer.</summary>
    public class SnowDeformTests
    {
        const float Pack = 0.6f;

        static SnowDeformField Deep(float pack = Pack)
        {
            var f = new SnowDeformField(512, 0.125f, (x, z) => pack);
            f.Follow(0f, 0f);
            return f;
        }

        [Test]
        public void ConsecutiveCapsuleStepsJoinIntoOneTrench()
        {
            var f = Deep();
            // A fast rider: 0.9 m per step, far wider than the trench.
            var prev = new Vector3(-10f, 0f, 0f);
            for (int k = 1; k <= 20; k++)
            {
                var at = new Vector3(-10f + k * 0.9f, 0f, 0.3f * Mathf.Sin(k * 0.4f));
                f.Stamp(prev, at, 0.15f, 0.35f);
                prev = at;
            }
            for (float x = -9.5f; x < 7.5f; x += 0.05f)
            {
                float t = (x + 10f) / 0.9f;
                int k = Mathf.FloorToInt(t);
                float z = Mathf.Lerp(0.3f * Mathf.Sin(k * 0.4f), 0.3f * Mathf.Sin((k + 1) * 0.4f), t - k);
                Assert.Greater(f.Depth(x, z), 0.25f, "gap in the trench at x=" + x);
            }
        }

        [Test]
        public void GroomedRunsStayUndeformed()
        {
            // Groomed for x < 0, deep powder beyond.
            var f = new SnowDeformField(512, 0.125f, (x, z) => x < 0f ? 0f : Pack);
            f.Follow(0f, 0f);
            f.Stamp(new Vector3(-8f, 0f, 2f), new Vector3(8f, 0f, 2f), 0.3f, 0.4f);
            Assert.AreEqual(0f, f.Offset(-5f, 2f), 1e-5f, "no hollow on the run");
            Assert.AreEqual(0f, f.Offset(-5f, 2.45f), 1e-5f, "no rim on the run");
            Assert.Greater(f.Depth(5f, 2f), 0.35f);
        }

        [Test]
        public void GroomedRunOnRealMapIsNotPressed()
        {
            MountainShape.Use(MapId.Zirve);
            var p = MountainShape.PistePoint(0, 200f);
            var f = new SnowDeformField(512, 0.125f, (x, z) => SnowConditions.PackDepth(MountainShape.Powder(x, z), 0.5f));
            f.Follow(p.x, p.z);
            f.Stamp(p, p + Vector3.forward * 0.5f, 0.2f, 0.4f);
            Assert.AreEqual(0f, f.Offset(p.x, p.z + 0.25f), 1e-4f);
        }

        [Test]
        public void DepthCombinesByMaxAndNeverExceedsPack()
        {
            var f = Deep();
            var a = new Vector3(1f, 0f, 1f);
            f.Stamp(a, a, 0.3f, 0.3f);
            f.Stamp(a, a, 0.3f, 0.1f);
            Assert.AreEqual(0.3f, f.Depth(1f, 1f), 1e-3f, "shallower stamp leaves the deeper one");
            f.Stamp(a, a, 0.3f, 0.5f);
            Assert.AreEqual(0.5f, f.Depth(1f, 1f), 1e-3f);
            f.Stamp(a, a, 0.3f, 2f);
            Assert.AreEqual(Pack, f.Depth(1f, 1f), 1e-3f, "never below the snowpack");
        }

        [Test]
        public void RimIsLowRoundedAndOutsideTheStamp()
        {
            float max = 0f, at = 0f;
            for (float r = 0f; r < 1.2f; r += 0.01f)
            {
                SnowDeformField.Profile(r, 0.2f, 0.6f, out float down, out float lip);
                float o = lip * (1f - Mathf.Clamp01(down / 0.03f)) - down;
                if (o > max) { max = o; at = r; }
            }
            Assert.LessOrEqual(max, SnowDeformField.MaxRim + 1e-4f);
            Assert.Greater(max, 0.05f);
            Assert.Greater(at, 0.2f, "rim stands outside the hollow");
        }

        [Test]
        public void CrossingTracksLeaveNoRimInsideEachOther()
        {
            var f = Deep();
            f.Stamp(new Vector3(-3f, 0f, 0f), new Vector3(3f, 0f, 0f), 0.2f, 0.4f);
            f.Stamp(new Vector3(0f, 0f, -3f), new Vector3(0f, 0f, 3f), 0.2f, 0.4f);
            Assert.Less(f.Offset(0f, 0f), -0.35f);
            Assert.Less(f.Offset(0f, 1.5f), -0.35f, "second trench floor not raised by the first one's rim");
        }

        [Test]
        public void ScrollingKeepsMarksWorldAnchored()
        {
            var f = Deep();
            f.Stamp(new Vector3(10f, 0f, 10f), new Vector3(10f, 0f, 10f), 0.3f, 0.4f);
            float before = f.Depth(10f, 10f);
            f.Follow(20f, 5f);      // window moves 20 m: the mark is still inside
            Assert.AreEqual(before, f.Depth(10f, 10f), 1e-5f, "mark stays at its world place");
            Assert.IsTrue(f.HasMarks);
            // The slot (10 + 64, 10) shares with the old mark's slot; it is a new cell and empty.
            f.Follow(60f, 10f);
            Assert.AreEqual(0f, f.Depth(74f, 10f), 1e-5f);
            Assert.AreEqual(0f, f.Depth(10f, 10f), 1e-5f, "left the window: gone");
            Assert.IsFalse(f.HasMarks);
            f.Follow(0f, 0f);
            Assert.AreEqual(0f, f.Depth(10f, 10f), 1e-5f, "coming back does not bring it back");
        }

        [Test]
        public void TheBaseUnderATrackFollowsCoarseAndFineTerrainTriangles()
        {
            // Two squares a side; the middle corner stands up, so every triangle slopes its own way.
            var v = new UnityEngine.Vector3[9]; var n = new UnityEngine.Vector3[9]; var g = new UnityEngine.Vector2[9];
            for (int k = 0; k < 9; k++) { v[k] = new UnityEngine.Vector3(k % 3, k == 4 ? 1f : 0f, k / 3); n[k] = UnityEngine.Vector3.up; g[k] = new UnityEngine.Vector2(0f, k == 4 ? 1f : 0f); }
            float At(float u, float w) { SnowDeformation.OnMesh(v, n, g, 2, u, w, out float h, out _, out float groom); Assert.AreEqual(h, groom, 1e-5f); return h; }
            Assert.AreEqual(1f, At(1f, 1f), 1e-5f);
            Assert.AreEqual(0f, At(2f, 2f), 1e-5f);
            Assert.AreEqual(0f, At(0.5f, 0.5f), 1e-5f, "on the cut from the upper left to the lower right");
            Assert.AreEqual(0.5f, At(0.75f, 0.75f), 1e-5f);
            Assert.AreEqual(0.5f, At(1.25f, 1.25f), 1e-5f);
            Assert.AreEqual(0.5f, At(1.5f, 1f), 1e-5f);
        }
    }
}
