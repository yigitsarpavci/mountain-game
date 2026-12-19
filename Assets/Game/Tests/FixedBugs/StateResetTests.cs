using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>
    /// hata-avi: state that must come back after a fall, a respawn, a pause or a wheel: the rider is put on the
    /// snow that is really there (not the formula's), a cancelled fall leaves nothing behind, the goggle splatter
    /// never veils a fallen rider, and the slow-motion wheel always hands the time scale back.
    /// </summary>
    public class StateResetTests
    {
        // Far from the real map, so a test collider never meets a built one.
        const float FarX = 61000f, FarZ = 61000f;

        // ----- the snow that is really there -----

        [Test]
        public void SettledHeight_StandsOnTheColliderWhereverTheFormulaThinksTheSnowIs()
        {
            // Stale scene: the formula is 10 m above the built snow, then 6 m below it.
            Assert.AreEqual(100.1f, SnowSurface.SettledHeight(110.1f, 110f, true, 100f), 1e-4f);
            Assert.AreEqual(106.1f, SnowSurface.SettledHeight(100.1f, 100f, true, 106f), 1e-4f);
            // No collider built (a bare edit-mode scene): the formula will do.
            Assert.AreEqual(50.1f, SnowSurface.SettledHeight(50.1f, 50f, false, 0f), 1e-4f);
        }

        [Test]
        public void SettledHeight_LeavesADeckOrFloorAlone()
        {
            Assert.AreEqual(54f, SnowSurface.SettledHeight(54f, 50f, true, 49f), 1e-4f, "4 m above the snow is a platform");
            Assert.AreEqual(49.1f, SnowSurface.SettledHeight(51.1f, 50f, true, 49f), 1e-4f, "within the window it is snow, so onto the collider");
        }

        static GameObject SnowSlab(float x, float z, float topY)
        {
            int layer = LayerMask.NameToLayer(SnowSurface.LayerName);
            if (layer < 0) Assert.Ignore("the Terrain layer is missing from this project");
            var slab = new GameObject("test snow") { layer = layer };
            var box = slab.AddComponent<BoxCollider>();
            box.size = new Vector3(60f, 2f, 60f);
            slab.transform.position = new Vector3(x, topY - 1f, z);
            Physics.SyncTransforms();
            return slab;
        }

        [Test]
        public void Settle_PutsAStationPointOnTheBuiltSnowNotInTheAir()
        {
            float formula = MountainShape.Height(FarX, FarZ);
            var slab = SnowSlab(FarX, FarZ, formula - 7f);
            try
            {
                var station = new Vector3(FarX, formula + 0.1f, FarZ);       // as Stations.Get gives it
                var settled = SnowSurface.Settle(station);
                Assert.AreEqual(formula - 7f + 0.1f, settled.y, 0.01f, "7 m of air under a respawn is the bug");
                Assert.AreEqual(formula - 7f, SnowSurface.HeightAt(FarX, FarZ), 0.01f);
                // A point on a deck above the snow stays where it is.
                var deck = new Vector3(FarX, formula + 3f, FarZ);
                Assert.AreEqual(deck.y, SnowSurface.Settle(deck).y, 1e-4f);
            }
            finally { Object.DestroyImmediate(slab); }
        }

        [Test]
        public void Settle_AlsoLiftsAPointThatSitsInsideSnowBuiltAboveTheFormula()
        {
            float formula = MountainShape.Height(FarX, FarZ);
            var slab = SnowSlab(FarX, FarZ, formula + 5f);
            try
            {
                var settled = SnowSurface.Settle(new Vector3(FarX, formula + 0.1f, FarZ));
                Assert.AreEqual(formula + 5f + 0.1f, settled.y, 0.01f);
            }
            finally { Object.DestroyImmediate(slab); }
        }

        // ----- fall and respawn -----

        [Test]
        public void Respawn_AfterAFall_StandsOnTheRealSnowWithGravityBackAndNoFallLeft()
        {
            float formula = MountainShape.Height(FarX, FarZ);
            var slab = SnowSlab(FarX, FarZ, formula - 4f);
            var go = new GameObject("Rider");
            try
            {
                go.transform.position = new Vector3(FarX, formula + 0.1f, FarZ);
                var rider = go.AddComponent<RiderMotor>();
                typeof(RiderMotor).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(rider, null);
                rider.Crash(FallCause.LostBalance);
                Assert.IsTrue(rider.Crashed);
                Assert.IsFalse(rider.Body.useGravity, "a fall moves the body itself");

                rider.Respawn();

                Assert.IsFalse(rider.Crashed);
                Assert.IsFalse(rider.Fall.GettingUp, "no fall may linger as a get-up");
                Assert.IsTrue(rider.Body.useGravity);
                Assert.AreEqual(formula - 4f + 0.1f, rider.Body.position.y, 0.02f, "put on the built snow, not 4 m up");
                Assert.AreEqual(rider.Body.position.y, rider.transform.position.y, 1e-4f);
                Assert.IsNull(rider.GroundCollider);
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(slab); }
        }

        [Test]
        public void CancellingAFallPartWayThroughGettingUpClearsTheGetUp()
        {
            var ground = new FallTests.Slope(10f);
            var fall = FallTests.Begin(FallTests.Start(FallCause.CaughtEdge, 12f, 3), ground);
            int steps = 0;
            while (fall.Active && !fall.GettingUp && steps++ < 1600) fall.Step(0.02f);
            Assert.IsTrue(fall.GettingUp, "the test needs a rider on the way up");
            fall.Cancel();
            Assert.IsFalse(fall.Active);
            Assert.IsFalse(fall.GettingUp, "put somewhere else mid-rise: not getting up any more");
            Assert.AreEqual(0f, fall.GetUpProgress);
        }

        // ----- the transparent-looking body -----

        [Test]
        public void GoggleSplatter_IsLightAndNeverCoversAMenu()
        {
            Assert.AreEqual(0.22f, RiderRealismEffects.GoggleOverlayAlpha(1f, false, 1f), 1e-4f, "a hint from outside");
            Assert.AreEqual(0.5f, RiderRealismEffects.GoggleOverlayAlpha(1f, true, 1f), 1e-4f, "full through your own eyes");
            Assert.AreEqual(0f, RiderRealismEffects.GoggleOverlayAlpha(1f, true, 0f), "hidden in a menu");
            Assert.AreEqual(0f, RiderRealismEffects.GoggleOverlayAlpha(0f, false, 1f));
        }

        [Test]
        public void ClearedGoggleAndCoatStateStartsClean()
        {
            var goggles = new GoggleSnowState();
            goggles.AddSplash(1f);
            goggles.Clear();
            Assert.AreEqual(0f, goggles.Buildup);
            var coat = new SnowCoatState();
            coat.OnFall(1f, 1f);
            Assert.Greater(coat.MaxAmount, 0.5f);
            coat.Clear();
            Assert.AreEqual(0f, coat.MaxAmount);
        }

        // ----- time -----

        [Test]
        public void ThePauseMenuOpenedDuringTheWheelsSlowMotionStillResumesAtFullSpeed()
        {
            var lease = new TimeScaleLease();
            Assert.IsTrue(lease.Begin(1f));
            float scale = 1f;
            for (int i = 0; i < 12; i++) scale = lease.Step(scale, TimeScaleLease.Slow, 1f / 60f);   // part way down
            Assert.Less(scale, 1f);
            // The menu stores the time without the wheel's slowing, then stops the clock.
            float stored = lease.Unslowed(scale);
            Assert.AreEqual(1f, stored, 1e-4f);
            scale = 0f;
            // The wheel notices (or is closed in the same frame): it must not touch the paused clock.
            Assert.AreEqual(0f, lease.End(scale), "paused stays paused");
            Assert.IsFalse(lease.Active);
            // The menu closes.
            Assert.AreEqual(1f, stored);
        }

        [Test]
        public void TheWheelClosedOnItsOwnAlwaysGivesTheSavedTimeBack()
        {
            foreach (float before in new[] { 1f, 0.5f, 2f })
            {
                var lease = new TimeScaleLease();
                Assert.IsTrue(lease.Begin(before));
                float scale = before;
                for (int i = 0; i < 90; i++) scale = lease.Step(scale, TimeScaleLease.Slow, 1f / 60f);
                Assert.AreEqual(Mathf.Min(before, TimeScaleLease.Slow), scale, 1e-3f);
                Assert.AreEqual(before, lease.End(scale), 1e-6f, "back exactly as it was");
            }
        }
    }
}
