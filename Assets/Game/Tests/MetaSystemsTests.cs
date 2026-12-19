using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class MetaSystemsTests
    {
        const int TestDayKey = 20261218;

        // ---------- 1. Daily Conditions ----------

        [TestCase(MapId.Zirve)]
        public void DailyConditions_AreDeterministicPerDateAndMapAndPickValidPistes(MapId mapId)
        {
            MountainShape.Use(mapId);
            try
            {
                var map = MountainShape.Map;
                var a = DailyConditions.ForDayKey(TestDayKey, map);
                var b = DailyConditions.ForDayKey(TestDayKey, map);
                Assert.AreEqual(a.PresetIndex, b.PresetIndex);
                Assert.AreEqual(a.FreshSnowCm, b.FreshSnowCm);
                Assert.AreEqual(a.SummitTempC, b.SummitTempC);
                Assert.AreEqual(a.WindKmh, b.WindKmh);
                Assert.AreEqual(a.FeaturedPisteIndex, b.FeaturedPisteIndex);
                Assert.AreEqual(a.FeaturedPisteName, b.FeaturedPisteName);

                var seenPresets = new HashSet<int>();
                var start = new DateTime(2026, 1, 1);
                for (int d = 0; d < 45; d++)
                {
                    var rep = DailyConditions.ForDate(start.AddDays(d), map);
                    seenPresets.Add(rep.PresetIndex);
                    Assert.That(rep.FeaturedPisteIndex, Is.InRange(0, map.Pistes.Length - 1));
                    Assert.AreNotEqual(Grade.Road, map.Pistes[rep.FeaturedPisteIndex].Grade,
                        $"{mapId}: featured piste should prefer ski runs over connecting roads");
                    Assert.GreaterOrEqual(rep.FreshSnowCm, 0);
                    Assert.Greater(rep.WindKmh, 0);
                }
                Assert.AreEqual(DailyConditions.PresetCount, seenPresets.Count,
                    "45 calendar days should exercise every alpine condition preset");
            }
            finally
            {
                MountainShape.Use(MapId.Zirve);
            }
        }

        // ---------- 2. Run Challenges & Daily Goals ----------

        [Test]
        public void RunChallenges_StepLiveTracksMetricsAndResetsCleanStreaksOnCrash()
        {
            var snap = new RunGoalSnapshot();
            // Carve fast on groomed piste, descend, surf powder, grind a rail, score tricks, land a clean jump.
            RunChallenges.StepLive(ref snap, 1.0f, 88f, 45f, 120f, true, false, false, false, false, 650);
            RunChallenges.StepLive(ref snap, 2.0f, 52f, 30f, 90f, false, true, false, false, false, 0);
            RunChallenges.StepLive(ref snap, 1.5f, 40f, 5f, 30f, false, false, true, false, false, 0);
            RunChallenges.StepLive(ref snap, 1.8f, 65f, 10f, 40f, false, false, false, true, false, 0);
            RunChallenges.StepLive(ref snap, 0.1f, 62f, 1f, 5f, true, false, false, false, false, 200);

            Assert.AreEqual(88f, snap.TopSpeedKmh, 1e-3f);
            Assert.AreEqual(91f, snap.CleanVerticalM, 1e-3f);
            Assert.AreEqual(850f, snap.RunTrickPoints, 1e-3f);
            Assert.AreEqual(1.8f, snap.BestCleanAirSeconds, 1e-3f);
            Assert.AreEqual(2.0f, snap.PowderSurfSeconds, 1e-3f);
            Assert.AreEqual(1.5f, snap.RailGrindSeconds, 1e-3f);
            Assert.AreEqual(125f, snap.CleanPisteDistanceM, 1e-3f);

            // Crash resets clean streak metrics but keeps already-recorded peak speed and clean airtime.
            RunChallenges.StepLive(ref snap, 0.1f, 30f, 0f, 0f, true, true, false, false, true, 0);
            Assert.AreEqual(0f, snap.CleanVerticalM, 1e-4f);
            Assert.AreEqual(0f, snap.CleanPisteDistanceM, 1e-4f);
            Assert.AreEqual(0f, snap.PowderSurfSeconds, 1e-4f);
            Assert.AreEqual(88f, snap.TopSpeedKmh, 1e-3f);
            Assert.AreEqual(1.8f, snap.BestCleanAirSeconds, 1e-3f);
        }

        [Test]
        public void RunChallenges_EvaluatesMedalsDailyGoalsAndPersistsCleanly()
        {
            const MapId testMap = MapId.Zirve;
            const int testDay = 20990105; // isolated future key so real player prefs stay untouched
            int coinsBefore = Wallet.Coins;
            RunChallenges.ClearFor(testMap, testDay);
            try
            {
                var goals = RunChallenges.GoalsForDay(testDay);
                Assert.AreEqual(3, goals.Length);
                Assert.AreNotEqual(goals[0].Id, goals[1].Id);
                Assert.AreNotEqual(goals[1].Id, goals[2].Id);

                // Push live snapshot past Bronze speed (72) and Gold big air (2.8) + Silver race (40s).
                var snap = new RunGoalSnapshot
                {
                    TopSpeedKmh = 95f,          // Silver (>= 92)
                    BestCleanAirSeconds = 3.1f, // Gold (>= 2.8)
                    BestRaceSeconds = 40f       // Silver (<= 44, > 34)
                };
                RunChallenges.SetLiveSnapshot(snap);
                RunChallenges.CommitSnapshot(testMap, testDay, notify: false);

                Assert.AreEqual(MedalTier.Silver, RunChallenges.EarnedMedal(testMap, "speed_sprint"));
                Assert.AreEqual(MedalTier.Gold, RunChallenges.EarnedMedal(testMap, "big_air"));
                Assert.AreEqual(MedalTier.Silver, RunChallenges.EarnedMedal(testMap, "race_medal"));
                Assert.AreEqual(95f, RunChallenges.BestValue(testMap, "speed_sprint"), 1e-3f);
                Assert.AreEqual(40f, RunChallenges.BestValue(testMap, "race_medal"), 1e-3f);
                Assert.Greater(Wallet.Coins, coinsBefore, "earning new medals should grant modest coin rewards");

                int coinsAfterFirst = Wallet.Coins;
                // Committing the exact same snapshot again must never double-award.
                RunChallenges.CommitSnapshot(testMap, testDay, notify: false);
                Assert.AreEqual(coinsAfterFirst, Wallet.Coins, "repeating an already earned medal must not double-award");
            }
            finally
            {
                RunChallenges.ClearFor(testMap, testDay);
                int diff = Wallet.Coins - coinsBefore;
                if (diff > 0) Wallet.Spend(diff);
            }
        }

        // ---------- 3. Lift Pass Progression ----------

        [Test]
        public void LiftPassProgression_TracksDiscoveryAndUpgradesTiersMonotonically()
        {
            MountainShape.Use(MapId.Zirve);
            var map = MountainShape.Map;
            LiftPassProgression.ClearFor(map);
            RunChallenges.ClearFor(map.Id, 20990106);
            try
            {
                var start = LiftPassProgression.Evaluate(map, careerDescentM: 0f);
                Assert.AreEqual(LiftPassTier.DayPass, start.Tier);
                Assert.AreEqual(0, start.DiscoveredPistes);
                Assert.AreEqual(0, start.RiddenLifts);

                // Discovering pistes is idempotent (second call returns false).
                Assert.IsTrue(LiftPassProgression.DiscoverPiste(map.Id, 0, map.Pistes[0].Name, notify: false));
                Assert.IsFalse(LiftPassProgression.DiscoverPiste(map.Id, 0, map.Pistes[0].Name, notify: false));

                for (int i = 1; i < 6; i++)
                    LiftPassProgression.DiscoverPiste(map.Id, i, map.Pistes[i].Name, notify: false);
                for (int l = 0; l < 3; l++)
                    Assert.IsTrue(LiftPassProgression.RecordLiftRide(map.Id, l, map.Lifts[l].Name, notify: false));
                Assert.IsFalse(LiftPassProgression.RecordLiftRide(map.Id, 0, map.Lifts[0].Name, notify: false));

                var mid = LiftPassProgression.Evaluate(map, careerDescentM: 1200f);
                Assert.AreEqual(6, mid.DiscoveredPistes);
                Assert.AreEqual(3, mid.RiddenLifts);
                Assert.GreaterOrEqual(mid.Tier, LiftPassTier.ValleyPass);
                Assert.That(mid.Progress01, Is.InRange(0f, 1f));

                Assert.AreEqual(LiftPassTier.MountainMaster,
                    LiftPassProgression.TierForPoints(LiftPassProgression.TierThresholds[LiftPassProgression.TierThresholds.Length - 1]));
            }
            finally
            {
                LiftPassProgression.ClearFor(map);
                RunChallenges.ClearFor(map.Id, 20990106);
                MountainShape.Use(MapId.Zirve);
            }
        }

        // ---------- 4. Ghost Recorder, Playback & Portable JSON ----------

        [Test]
        public void GhostRun_RecordsInterpolatesWrapsHeadingEstimatesSplitAndRoundTripsJson()
        {
            var recorder = new GhostRecorder();
            recorder.Begin(new Vector3(0f, 100f, 0f), 350f, -0.5f, 0.2f, false);
            for (int i = 1; i <= 20; i++)
            {
                float t = i * 0.1f;
                float yaw = (350f + i * 2f) % 360f; // wraps across 360 -> 0 smoothly
                recorder.Step(0.1f, new Vector3(0f, 100f - t * 2f, t * 10f), yaw, 0.4f, 0.8f, false);
            }
            var data = recorder.Finish("Zirve", "Vadi Slalomu", 2.0f, 0,
                new Vector3(0f, 96f, 20f), 30f, 0.4f, 0.8f, false);

            Assert.IsNotNull(data);
            Assert.IsTrue(data.Valid);
            Assert.GreaterOrEqual(data.samples.Length, 18);

            // Midpoint interpolation checks position and shortest-way angle wrap.
            var mid = data.SampleAt(0.55f);
            Assert.AreEqual(5.5f, mid.z, 0.2f);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(mid.heading, 1f)), Is.LessThan(5f),
                $"heading should wrap smoothly past 0 deg, got {mid.heading}");

            // Split estimation at z = 10 m should match t ~ 1.0 s.
            float est = data.EstimateTimeAtPosition(new Vector3(0f, 98f, 10f), 0, out int idx);
            Assert.AreEqual(1.0f, est, 0.15f);
            Assert.Greater(idx, 0);

            // JSON round-trip and invalid JSON rejection.
            string json = data.ToJson();
            Assert.IsTrue(GhostRunData.TryFromJson(json, out var parsed));
            Assert.AreEqual(data.courseName, parsed.courseName);
            Assert.AreEqual(data.totalSeconds, parsed.totalSeconds, 1e-4f);
            Assert.AreEqual(data.samples.Length, parsed.samples.Length);
            Assert.IsFalse(GhostRunData.TryFromJson("", out _));
            Assert.IsFalse(GhostRunData.TryFromJson("{not json", out _));
        }

        // ---------- 5. Route Markers & High-Contrast Guidance ----------

        [Test]
        public void GhostRun_SmoothPathPassesItsSamplesAndTurnsWithoutCorners()
        {
            var data = new GhostRunData { totalSeconds = 6f, samples = new GhostSample[61] };
            for (int i = 0; i <= 60; i++)
            {
                float t = i * 0.1f;
                data.samples[i] = new GhostSample { t = t, x = Mathf.Sin(t) * 12f, z = -t * 15f, heading = 350f + t * 8f };
            }
            for (int i = 1; i < 60; i++)
                Assert.Less(Vector3.Distance(data.SmoothAt(i * 0.1f, out _).Position, data.samples[i].Position), 0.01f);
            float Corner(System.Func<float, Vector3> at)
            {
                float worst = 0f;
                for (float t = 0.5f; t < 5.5f; t += 0.01f)
                    worst = Mathf.Max(worst, (at(t + 0.01f) - 2f * at(t) + at(t - 0.01f)).magnitude);
                return worst;
            }
            Assert.Less(Corner(t => data.SmoothAt(t, out _).Position), Corner(t => data.SampleAt(t).Position) * 0.4f);
            data.SmoothAt(3f, out var v);
            Assert.AreEqual(15f, -v.z, 0.5f, "its speed comes with it");
        }

        [Test]
        public void RouteArrows_CurveMeetsTheGatesAndFadesNearAndFar()
        {
            var a = new Vector2(0f, 0f); var b = new Vector2(10f, -30f);
            Assert.Less(Vector2.Distance(a, RouteArrows.Curve(a, b, b, b, 0f)), 1e-4f);
            Assert.Less(Vector2.Distance(b, RouteArrows.Curve(a, b, b, b, 1f)), 1e-4f);
            Assert.AreEqual(0f, RouteArrows.Seen(1f), 1e-4f, "not under the skis");
            Assert.AreEqual(1f, RouteArrows.Seen(20f), 1e-3f);
            Assert.AreEqual(0f, RouteArrows.Seen(RouteArrows.Reach), 1e-4f);
        }

        [Test]
        public void RouteMarker_HighContrastGateColorsRemainDistinctInEveryColorBlindMode()
        {
            foreach (GameSettings.ColorBlindMode mode in Enum.GetValues(typeof(GameSettings.ColorBlindMode)))
            {
                var red = RouteMarkerSystem.HighContrastGateColor(true, mode);
                var blue = RouteMarkerSystem.HighContrastGateColor(false, mode);
                float dist = Vector3.Distance(new Vector3(red.r, red.g, red.b), new Vector3(blue.r, blue.g, blue.b));
                Assert.Greater(dist, 0.5f, $"red vs blue gate color must stay high-contrast in {mode}");
            }
        }

        [Test]
        public void RouteMarker_SessionWarpCancelsFallAndPreservesScore()
        {
            var go = new GameObject("rider marker test");
            var markerGo = new GameObject("route marker test");
            RiderMotor rider = null;
            try
            {
                rider = go.AddComponent<RiderMotor>();
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(RiderMotor).GetMethod("Awake", flags).Invoke(rider, null);
                var award = typeof(RiderMotor).GetMethod("Award", flags);

                rider.ResetScore();
                award.Invoke(rider, new object[] { new TrickResult("360", 250) });

                var sys = markerGo.AddComponent<RouteMarkerSystem>();
                typeof(RouteMarkerSystem).GetField("rider", flags).SetValue(sys, rider);

                var spot = MountainShape.OnSnow(new Vector2(20f, 35f)) + Vector3.up * 0.1f;
                sys.SetSessionMarker(spot, 135f);
                Assert.IsTrue(RouteMarkerSystem.HasSessionMarker);

                rider.Crash(FallCause.LostBalance);
                Assert.IsTrue(rider.Crashed);

                Assert.IsTrue(sys.WarpToSessionMarker());
                Assert.IsFalse(rider.Crashed, "warping to session marker must cancel active fall");
                Assert.AreEqual(250, rider.Score, "warping to session marker must preserve score");
                Assert.AreEqual(135f, rider.Heading, 1e-3f);
                Assert.Less(Vector2.Distance(new Vector2(rider.transform.position.x, rider.transform.position.z),
                                             new Vector2(spot.x, spot.z)), 0.1f);
            }
            finally
            {
                if (rider) rider.ResetScore();
                UnityEngine.Object.DestroyImmediate(markerGo);
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // ---------- 6. Photo Studio ----------

        [Test]
        public void PhotoStudio_ClampsCameraAboveSnowAndWithinMaxRadius()
        {
            var anchor = new Vector3(10f, 50f, 20f);
            // Below snow gets lifted cleanly above snowHeight + MinHeightAboveSnow.
            var low = PhotoStudio.ClampPhotoPosition(new Vector3(12f, 40f, 22f), anchor, snowHeight: 49f);
            Assert.AreEqual(49f + PhotoStudio.MinHeightAboveSnow, low.y, 1e-4f);

            // Far away gets clamped back inside MaxRadiusFromRider.
            var far = PhotoStudio.ClampPhotoPosition(anchor + new Vector3(300f, 10f, 0f), anchor, snowHeight: 0f);
            Assert.LessOrEqual(Vector3.Distance(far, anchor), PhotoStudio.MaxRadiusFromRider + 1e-3f);
        }
    }
}
