using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class FeatureTests
    {
        // -------------------- 1. Night warm snow light pools --------------------

        [TestCase(MapId.Zirve)]
        public void WarmSnowLightsCoverVillageLampsWindowsAndSummitHuts(MapId id)
        {
            MountainShape.Use(id);
            Texture2D baked = null;
            try
            {
                var map = MountainShape.Map;
                foreach (var site in map.Sites)
                {
                if (baked) Object.DestroyImmediate(baked);
                var lampWorld = WarmSnowLights.VillageToWorld(site, VillagePlan.Of(site).Lamps[0].At);
                WarmSnowLights.EvaluateVillage(site, lampWorld, out float underLamp, out _);
                Assert.Greater(underLamp, 0.7f, $"{id}: snow under street lamp should glow warmly");

                var cafe = VillagePlan.Of(site).Cafe;
                var windowWorld = WarmSnowLights.VillageToWorld(site, cafe.Out(cafe.Width * 0.31f, cafe.Depth * 0.5f + 2.2f));
                WarmSnowLights.EvaluateVillage(site, windowWorld, out _, out float outsideWindow);
                Assert.Greater(outsideWindow, 0.5f, $"{id}: snow outside chalet window should catch warm spill");

                // Far away from the village there is zero village glow.
                WarmSnowLights.EvaluateVillage(site, site.At + new Vector2(400f, 400f), out float farLamp, out float farWindow);
                Assert.AreEqual(0f, farLamp, 1e-4f);
                Assert.AreEqual(0f, farWindow, 1e-4f);

                // Summit huts exist outside the village .
                var huts = new List<WarmSnowLights.Pool>();
                WarmSnowLights.CollectSummitPools(map, huts, includeSceneHuts: false);
                Assert.GreaterOrEqual(huts.Count, 2, $"{id}: summit huts should have warm snow pools");

                // Village texture bakes cleanly with valid rect and dimensions.
                baked = WarmSnowLights.BakeVillageTexture(site, out var rect);
                Assert.IsNotNull(baked);
                Assert.AreEqual(WarmSnowLights.TextureSize, baked.width);
                Assert.AreEqual(WarmSnowLights.TextureSize, baked.height);
                Assert.Greater(rect.z, 0f);
                Assert.Greater(rect.w, 0f);
                }
            }
            finally
            {
                if (baked) Object.DestroyImmediate(baked);
                MountainShape.Use(MapId.Zirve);
            }
        }

        // -------------------- 2A. Multiplayer ping --------------------

        [Test]
        public void PingBoardKeepsOnePingPerSenderForEightSecondsOnMatchingMap()
        {
            var board = new PingBoard();
            var active = new List<PingEntry>();

            board.Place(1, "Zirve", new Vector3(10f, 20f, 30f), 100f);
            board.Place(2, "Akdoruk", new Vector3(-5f, 12f, 8f), 101f);

            Assert.AreEqual(1, board.GetActive("Zirve", 102f, active));
            Assert.AreEqual(1UL, active[0].Sender);
            Assert.AreEqual(6f, PingBoard.Remaining(active[0], 102f), 1e-4f);

            // Replacing a sender's ping overwrites the previous spot and refreshes the 8 s timer.
            board.Place(1, "Zirve", new Vector3(50f, 25f, 60f), 105f);
            Assert.AreEqual(1, board.GetActive("Zirve", 109f, active));
            Assert.AreEqual(new Vector3(50f, 25f, 60f), active[0].Position);
            Assert.AreEqual(4f, PingBoard.Remaining(active[0], 109f), 1e-4f);

            // Expires after 8 seconds.
            board.Prune(113.1f);
            Assert.AreEqual(0, board.GetActive("Zirve", 113.1f, active));
            Assert.AreEqual(0, board.Count);
        }

        [Test]
        public void PingBoardRemoveAndClearDropSenderPings()
        {
            var board = new PingBoard();
            var active = new List<PingEntry>();
            board.Place(1, "Zirve", Vector3.zero, 10f);
            board.Place(2, "Zirve", Vector3.one, 10f);
            board.Remove(1);
            Assert.AreEqual(1, board.GetActive("Zirve", 11f, active));
            Assert.AreEqual(2UL, active[0].Sender);
            board.Clear();
            Assert.AreEqual(0, board.GetActive("Zirve", 11f, active));
        }

        // -------------------- 2B. Multiplayer friend race --------------------

        [Test]
        public void FriendRaceMatchesWithinTenSecondsAndOrdersFinishersAndLiveTimes()
        {
            var board = new RaceHeatBoard();
            var rows = new List<RaceStandingRow>();

            // Solo player produces no multiplayer standings.
            board.Start(1, "Zirve", 0, startTime: 100.0, now: 100.0);
            Assert.AreEqual(0, board.FillStandings(1, 104.0, -1f, rows));

            // Friend 2 starts 6 s later on same course (within 10 s window); friend 3 starts 15 s later (outside window).
            board.Start(2, "Zirve", 0, startTime: 106.0, now: 106.0);
            board.Start(3, "Zirve", 0, startTime: 115.0, now: 115.0);
            // Friend 4 starts on a different course within 2 s (must not join).
            board.Start(4, "Zirve", 1, startTime: 102.0, now: 102.0);

            Assert.AreEqual(2, board.FillStandings(1, 112.0, 12.0f, rows));
            Assert.IsTrue(board.HasRunningFriends(1, 112.0));
            // Both racing: friend 2 has live time 6 s, local has 12 s.
            Assert.AreEqual(2UL, rows[0].Id);
            Assert.AreEqual(6f, rows[0].TimeSeconds, 1e-3f);
            Assert.AreEqual(1UL, rows[1].Id);
            Assert.AreEqual(12f, rows[1].TimeSeconds, 1e-3f);

            // Friend 2 misses a gate (+3 s penalty).
            board.Progress(2, "Zirve", 0, missed: 1, now: 114.0);
            Assert.AreEqual(2, board.FillStandings(1, 115.0, 15.0f, rows));
            // Friend 2 live time = (115 - 106) + 3 = 12 s.
            Assert.AreEqual(2UL, rows[0].Id);
            Assert.AreEqual(12f, rows[0].TimeSeconds, 1e-3f);

            // Local finishes at 25.4 s; friend 2 is still racing -> local is 1st, friend 2 follows live.
            board.Finish(1, "Zirve", 0, 100.0, missed: 0, finalTotal: 25.4f, now: 125.4);
            Assert.IsTrue(board.HasRunningFriends(1, 126.0));
            Assert.AreEqual(2, board.FillStandings(1, 126.0, -1f, rows));
            Assert.AreEqual(1UL, rows[0].Id);
            Assert.AreEqual(RacerStatus.Finished, rows[0].Status);
            Assert.AreEqual(1, rows[0].Rank);
            Assert.AreEqual(2UL, rows[1].Id);
            Assert.AreEqual(RacerStatus.Racing, rows[1].Status);
            Assert.AreEqual(0, rows[1].Rank);

            // Friend 2 finishes faster overall (23.1 s including penalty) -> friend 2 takes 1st, local 2nd.
            board.Finish(2, "Zirve", 0, 106.0, missed: 1, finalTotal: 23.1f, now: 129.1);
            Assert.IsFalse(board.HasRunningFriends(1, 130.0));
            Assert.AreEqual(2, board.FillStandings(1, 130.0, -1f, rows));
            Assert.AreEqual(2UL, rows[0].Id);
            Assert.AreEqual(1, rows[0].Rank);
            Assert.AreEqual(23.1f, rows[0].TimeSeconds, 1e-3f);
            Assert.AreEqual(1UL, rows[1].Id);
            Assert.AreEqual(2, rows[1].Rank);
            Assert.AreEqual(25.4f, rows[1].TimeSeconds, 1e-3f);
        }

        // -------------------- 3A. Consistent wind on wingsuit & speed wing --------------------

        [Test]
        public void WingsuitFlightBrakeTurnAndRocketAreGalileanInvariantInWind()
        {
            var wind = new Vector3(11f, 0f, -6f);
            var startAir = new Vector3(0f, -6f, 34f);
            var still = startAir;
            var windy = startAir + wind;
            const float dt = 0.02f;

            for (int i = 0; i < 60; i++)
            {
                float pitch = i < 20 ? 0.5f : i < 40 ? 0f : -0.7f;
                float bank = i < 30 ? 32f : -25f;
                float flare = Mathf.Max(0f, -pitch);

                still = WingsuitPhysics.Step(still, Vector3.zero, pitch, bank, dt);
                still = WingsuitPhysics.Brake(still, flare, dt);
                still = WingsuitPhysics.Turn(still, bank, dt);
                if (i < 15) still += WingsuitPhysics.Rocket(still, dt);

                windy = WingsuitPhysics.Step(windy, wind, pitch, bank, dt);
                windy = WingsuitPhysics.Brake(windy, flare, dt, wind);
                windy = WingsuitPhysics.Turn(windy, bank, dt, wind);
                if (i < 15) windy += WingsuitPhysics.Rocket(windy, dt, wind);
            }

            var recoveredAir = windy - wind;
            Assert.AreEqual(still.x, recoveredAir.x, 1e-2f, "wingsuit crosswind airspeed must match still air");
            Assert.AreEqual(still.y, recoveredAir.y, 1e-2f, "wingsuit sink rate must match still air");
            Assert.AreEqual(still.z, recoveredAir.z, 1e-2f, "wingsuit head/tail airspeed must match still air");
        }

        [Test]
        public void SpeedWingFlightIsGalileanInvariantAndMatchesFullWind()
        {
            var wind = new Vector3(-8f, 0f, 5f);
            var heading = Vector3.forward;
            var startAir = new Vector3(0f, -3.5f, 14f);
            var still = startAir;
            var windy = startAir + wind;
            const float dt = 0.02f;

            for (int i = 0; i < 120; i++)
            {
                float control = i < 40 ? 0f : i < 80 ? 0.8f : -0.6f;
                float bank = i < 60 ? 22f : -18f;
                still = GlidePhysics.Step(still, Vector3.zero, heading, control, dt, bank);
                windy = GlidePhysics.Step(windy, wind, heading, control, dt, bank);
            }

            var recoveredAir = windy - wind;
            Assert.AreEqual(still.x, recoveredAir.x, 1e-2f, "wing crosswind airspeed must match still air");
            Assert.AreEqual(still.y, recoveredAir.y, 1e-2f, "wing sink rate must match still air");
            Assert.AreEqual(still.z, recoveredAir.z, 1e-2f, "wing head/tail airspeed must match still air");

            // Headwind lowers ground speed while tailwind raises it by the full wind speed.
            var headwind = new Vector3(0f, 0f, -6f);
            var tailwind = new Vector3(0f, 0f, 6f);
            var into = new Vector3(0f, -3.9f, 14.5f) + headwind;
            var with = new Vector3(0f, -3.9f, 14.5f) + tailwind;
            for (int i = 0; i < 100; i++)
            {
                into = GlidePhysics.Step(into, headwind, Vector3.forward, 0f, dt);
                with = GlidePhysics.Step(with, tailwind, Vector3.forward, 0f, dt);
            }
            Assert.AreEqual(12f, with.z - into.z, 0.2f, "tailwind minus headwind ground speed equals 2x wind speed");
        }

        // -------------------- 3B. Harmless friend collisions --------------------

        [Test]
        public void MakeHarmlessStripsEveryColliderRigidbodyAndBlockerFromRemoteFigure()
        {
            var root = new GameObject("RemoteFriendTest");
            try
            {
                root.AddComponent<CapsuleCollider>();
                root.AddComponent<Rigidbody>();
                root.AddComponent<KeyboardInputReader>();

                var mount = new GameObject("HiddenMount");
                mount.transform.SetParent(root.transform, false);
                mount.AddComponent<BoxCollider>();
                mount.AddComponent<Obstacle>();
                mount.AddComponent<Barrier>();
                mount.AddComponent<CameraBlocker>();
                mount.SetActive(false);

                RemoteRider.MakeHarmless(root);

                Assert.AreEqual(0, root.GetComponentsInChildren<Collider>(true).Length);
                Assert.AreEqual(0, root.GetComponentsInChildren<Rigidbody>(true).Length);
                Assert.AreEqual(0, root.GetComponentsInChildren<Obstacle>(true).Length);
                Assert.AreEqual(0, root.GetComponentsInChildren<Barrier>(true).Length);
                Assert.AreEqual(0, root.GetComponentsInChildren<CameraBlocker>(true).Length);
                Assert.AreEqual(0, root.GetComponentsInChildren<KeyboardInputReader>(true).Length);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // -------------------- glyph check on new hint strings --------------------

        [Test]
        public void NewControlAndMapHintsAvoidMissingWebGlGlyphs()
        {
            char[] forbidden = { '\u2022', '\u2014', '\u2013', '\u25BA', '\u2715', '\u2192' };
            void Check(string text, string context)
            {
                if (string.IsNullOrEmpty(text)) return;
                foreach (char bad in forbidden)
                    Assert.Less(text.IndexOf(bad), 0, $"{context} contains unsupported glyph U+{(int)bad:X4}: \"{text}\"");
            }

            foreach (var (_, title, keys) in ControlHints.PadHelp)
            {
                Check(title, "ControlHints.PadHelp.Title");
                foreach (var (k, a) in keys)
                {
                    Check(k, "ControlHints.PadHelp.Key");
                    Check(a, "ControlHints.PadHelp.Action");
                }
            }

            var flags = BindingFlags.Static | BindingFlags.NonPublic;
            foreach (var field in new[] { "MouseHint", "PadHint", "PadHintOneMap" })
                Check(typeof(MapView).GetField(field, flags)?.GetValue(null) as string, "MapView." + field);
        }
    }
}
