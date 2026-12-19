using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>EditMode tests for Section D resort-life logic: lift safety stops/bars, snowcats, ski school, and audio.</summary>
    public class ResortLifeTests
    {
        [TearDown]
        public void RestoreDefaultMap() => MountainShape.Use(MapId.Zirve);

        [Test]
        public void EveryRunSaysWhereItComesOut()
        {
            MountainShape.Use(MapId.Zirve);
            Assert.AreEqual("1", ResortCatalog.RunNumber(0));
            foreach (var run in MountainShape.Pistes) Assert.IsNotEmpty(ResortCatalog.DestinationFor(run), run.Name);
            var road = System.Array.Find(MountainShape.Pistes, p => p.Name == "Köy Yolu");
            StringAssert.Contains(SignTranslations.Localize(ZirveMap.OldTownName), ResortCatalog.DestinationFor(road));
            foreach (var site in MountainShape.Map.Sites) StringAssert.Contains(SignTranslations.Localize(site.Name), ResortCatalog.HubName(site.At));
        }

        [Test]
        public void DistanceTimeEstimatesArePositiveAndFormattedCleanly()
        {
            Assert.GreaterOrEqual(ResortCatalog.EstimateSkiMinutes(50f, Grade.Blue), 1);
            Assert.Greater(ResortCatalog.EstimateSkiMinutes(1200f, Grade.Black),
                           ResortCatalog.EstimateSkiMinutes(1200f, Grade.Red), "steep black runs take longer per metre");
            string meters = ResortCatalog.FormatDistanceTime(640f, Grade.Red);
            StringAssert.Contains("m •", meters);
            StringAssert.Contains("dk", meters);
            string km = ResortCatalog.FormatDistanceTime(1450f, Grade.Blue);
            StringAssert.Contains("km •", km);
        }

        [TestCase(MapId.Zirve)]
        public void JunctionDiscoveryFindsSpacedJunctionsOnBothMaps(MapId mapId)
        {
            MountainShape.Use(mapId);
            var junctions = ResortCatalog.FindJunctions(MountainShape.Pistes, minSpacing: 60f, maxCount: 14);
            Assert.Greater(junctions.Count, 0, $"expected at least one junction on {mapId}");
            for (int i = 0; i < junctions.Count; i++)
                for (int j = i + 1; j < junctions.Count; j++)
                    Assert.GreaterOrEqual(Vector2.Distance(junctions[i].Position, junctions[j].Position), 59.9f);
        }

        [Test]
        public void AvalancheDangerRisesWithWorseWeather()
        {
            var clear = ResortCatalog.AvalancheFor(Weather.Clear);
            var snowing = ResortCatalog.AvalancheFor(Weather.Snowing);
            var blizzard = ResortCatalog.AvalancheFor(Weather.Blizzard);
            Assert.AreEqual(2, clear.Level);
            Assert.AreEqual(3, snowing.Level);
            Assert.AreEqual(4, blizzard.Level);
            Assert.Greater(blizzard.Level, snowing.Level);
            Assert.Greater(snowing.Level, clear.Level);
        }

        [Test]
        public void GroomingAndApresSkiSchedulesFollowMountainHours()
        {
            Assert.IsFalse(ResortCatalog.IsGroomingTime(12f, 0f), "midday is for skiers, not groomers");
            Assert.IsTrue(ResortCatalog.IsGroomingTime(17.2f, 0.3f), "dusk starts grooming");
            Assert.IsTrue(ResortCatalog.IsGroomingTime(22f, 1f), "night is grooming time");
            Assert.IsTrue(ResortCatalog.IsGroomingTime(6.5f, 0.4f), "early dawn finishes grooming");

            Assert.Greater(ResortCatalog.ApresSkiLevel(17.5f), ResortCatalog.ApresSkiLevel(10.5f),
                           "apres-ski music is livelier in the late afternoon than mid-morning");
        }

        [Test]
        public void ChairBarRespectsManualOverrideMidSpanButAlwaysRaisesAtStations()
        {
            MountainShape.Use(MapId.Zirve);
            int chairIndex = -1;
            for (int i = 0; i < MountainShape.Lifts.Length; i++)
                if (MountainShape.Lifts[i].Kind == LiftKind.Chair) { chairIndex = i; break; }
            Assert.GreaterOrEqual(chairIndex, 0);

            var loop = new LiftLoop(chairIndex);
            float midSpan = loop.UpLength * 0.5f;
            float nearTop = loop.LeaveUp;

            // Default auto behaviour: down mid-span, up at stations
            Assert.IsTrue(LiftLine.BarDown(loop, midSpan, occupied: true, playerOverride: false, playerWanted: false));
            Assert.IsFalse(LiftLine.BarDown(loop, nearTop, occupied: true, playerOverride: false, playerWanted: true));

            // Manual toggle mid-span: player can raise or lower
            Assert.IsFalse(LiftLine.BarDown(loop, midSpan, occupied: true, playerOverride: true, playerWanted: false));
            Assert.IsTrue(LiftLine.BarDown(loop, midSpan, occupied: true, playerOverride: true, playerWanted: true));

            // Approaching station: ALWAYS raises even if player manually lowered it
            Assert.IsFalse(LiftLine.BarDown(loop, nearTop, occupied: true, playerOverride: true, playerWanted: true));
        }

        [Test]
        public void LiftEmergencyStopDeceleratesSmoothlyToHaltAndRestarts()
        {
            float factor = 1f;
            for (int i = 0; i < 40; i++) factor = LiftLine.StepStopFactor(factor, stopped: true, 0.05f);
            Assert.AreEqual(0f, factor, 1e-4f, "lift should reach full stop within 2 seconds");

            float mid = LiftLine.StepStopFactor(1f, stopped: true, 0.5f);
            Assert.That(mid, Is.InRange(0.1f, 0.9f), "deceleration must be smooth, not instantaneous");

            for (int i = 0; i < 60; i++) factor = LiftLine.StepStopFactor(factor, stopped: false, 0.05f);
            Assert.AreEqual(1f, factor, 1e-4f, "lift should smoothly resume full speed");
        }

        [Test]
        public void SnowcatPatrolBouncesCleanlyBetweenTurnarounds()
        {
            float dist = 95f, dir = 1f;
            bool turned = SnowcatPatrol.StepTrack(ref dist, ref dir, 5f, 20f, 100f, 2f);
            Assert.IsTrue(turned);
            Assert.AreEqual(100f, dist, 1e-4f);
            Assert.AreEqual(-1f, dir, 1e-4f);

            turned = SnowcatPatrol.StepTrack(ref dist, ref dir, 5f, 20f, 100f, 20f);
            Assert.IsTrue(turned);
            Assert.AreEqual(20f, dist, 1e-4f);
            Assert.AreEqual(1f, dir, 1e-4f);
        }

        [Test]
        public void SkiSchoolSnakeKeepsKidsSpacedBehindInstructorOnSameCurve()
        {
            ResortLifeNpc.SnakePosition(120f, 0, 3.6f, 6f, 48f, 400f, out float leadAlong, out float leadSide, out _);
            ResortLifeNpc.SnakePosition(120f, 1, 3.6f, 6f, 48f, 400f, out float kid1Along, out float kid1Side, out _);
            ResortLifeNpc.SnakePosition(120f, 2, 3.6f, 6f, 48f, 400f, out float kid2Along, out _, out _);

            Assert.AreEqual(3.6f, leadAlong - kid1Along, 1e-3f);
            Assert.AreEqual(3.6f, kid1Along - kid2Along, 1e-3f);

            // When the instructor was at kid1Along earlier, they had the exact same lateral side position.
            ResortLifeNpc.SnakePosition(kid1Along, 0, 3.6f, 6f, 48f, 400f, out _, out float earlierLeadSide, out _);
            Assert.AreEqual(earlierLeadSide, kid1Side, 1e-4f);
            Assert.LessOrEqual(Mathf.Abs(leadSide), 6.01f);
        }

        [Test]
        public void ProceduralResortAudioClipsGenerateValidFiniteSamples()
        {
            AudioClip[] clips =
            {
                ResortAudioKit.GateBeep(),
                ResortAudioKit.LiftStopHorn(),
                ResortAudioKit.LiftStartChime(),
                ResortAudioKit.BarLatch(),
                ResortAudioKit.SnowcatBeep(),
                ResortAudioKit.SnowCannonLoop(),
                ResortAudioKit.BootStomp(),
                ResortAudioKit.ApresSkiMusic()
            };

            foreach (var clip in clips)
            {
                Assert.IsNotNull(clip);
                Assert.Greater(clip.samples, 1000, clip.name);
                var data = new float[Mathf.Min(clip.samples, 4096)];
                Assert.IsTrue(clip.GetData(data, 0), clip.name);
                float peak = 0f;
                for (int i = 0; i < data.Length; i++)
                {
                    Assert.IsTrue(float.IsFinite(data[i]), $"{clip.name}[{i}]");
                    peak = Mathf.Max(peak, Mathf.Abs(data[i]));
                }
                Assert.Greater(peak, 0.05f, $"{clip.name} should not be silent");
            }
        }
    }
}
