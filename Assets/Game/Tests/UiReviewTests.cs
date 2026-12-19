using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class UiReviewTests
    {
        /// <summary>A point on a placed name, part way from its middle toward one end, along its tilt.</summary>
        static Vector2 TowardEnd(in MapLabelPlacement label, float share)
        {
            float rad = label.AngleDeg * Mathf.Deg2Rad;
            return label.Center + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * (label.Width * 0.5f * share);
        }

        static bool NearLandmark(MapCatalog catalog, Vector2 point, Rect view, MapViewport vp)
        {
            for (int i = 0; i < catalog.Landmarks.Length; i++)
                if (Vector2.Distance(point, catalog.LandmarkLocalPosition(i, view, MapData.Aspect, vp)) < 22f) return true;
            return false;
        }

        [Test]
        public void MapNamesAnswerThePointerAlongTheirWholeLength()
        {
            try
            {
                foreach (MapId id in new[] { MapId.Zirve })
                {
                    MountainShape.Use(id);
                    var catalog = MapCatalog.Build();
                    var view = new Rect(0f, 0f, 1280f, 840f);
                    var vp = MapViewport.CreateDefault();
                    vp.FocusOn(new Vector2(0.5f, 0.5f), 2f, view, MapData.Aspect);     // runs and lifts are named once it is seen closer
                    catalog.EnsureLayout(view, MapData.Aspect, vp);
                    int checkedNames = 0;

                    for (int l = 0; l < catalog.LiftLabels.Length; l++)
                    {
                        var label = catalog.LiftLabels[l];
                        if (!label.Visible) continue;
                        var point = TowardEnd(label, 0.85f);
                        if (NearLandmark(catalog, point, view, vp)) continue;
                        var hit = catalog.FindHover(point, view, MapData.Aspect, vp);
                        Assert.AreEqual(MapHoverKind.Lift, hit.Kind, $"{id}: end of {catalog.Lifts[l].Name}");
                        Assert.AreEqual(l, hit.Index, $"{id}: end of {catalog.Lifts[l].Name}");
                        checkedNames++;
                    }
                    for (int p = 0; p < catalog.PisteLabels.Length; p++)
                    {
                        var label = catalog.PisteLabels[p];
                        if (!label.Visible) continue;
                        var point = TowardEnd(label, -0.85f);
                        if (NearLandmark(catalog, point, view, vp)) continue;
                        var hit = catalog.FindHover(point, view, MapData.Aspect, vp);
                        Assert.AreEqual(MapHoverKind.Piste, hit.Kind, $"{id}: end of {catalog.Pistes[p].Name}");
                        Assert.AreEqual(p, hit.Index, $"{id}: end of {catalog.Pistes[p].Name}");
                        checkedNames++;
                    }
                    Assert.Greater(checkedNames, 0, $"{id}: no names were checked");
                }
            }
            finally
            {
                MountainShape.Use(MapId.Zirve);
            }
        }

        [Test]
        public void EveryPoseNumberSurvivesTheTripOverTheNetwork()
        {
            var sent = new float[PoseWire.FloatCount];
            for (int i = 0; i < sent.Length; i++) sent[i] = 0.01f * (i + 1);
            sent[PoseWire.FloatCount - 4] = (float)GrabKind.Daffy;      // a kind, not an amount: only whole numbers
            var pose = new PoseInput();
            PoseWire.SetFloats(ref pose, sent);
            var back = new float[PoseWire.FloatCount];
            PoseWire.Floats(pose, back);
            CollectionAssert.AreEqual(sent, back, "every number lands in its own field and comes back in order");
            // The animation inputs that were missing before: the gesture's progress, the turn and the speed.
            Assert.AreEqual(sent[PoseWire.FloatCount - 3], pose.Act);
            Assert.AreEqual(sent[PoseWire.FloatCount - 2], pose.Turn);
            Assert.AreEqual(sent[PoseWire.FloatCount - 1], pose.Speed);
        }

        [Test]
        public void PosesInBetweenGoTheShortWayRoundAndKeepTheNearerGesture()
        {
            var a = new PoseInput { WalkPhase = 6.2f, Tuck = 0f, Gesture = Gesture.Wave, Act = 0.8f, Lag = Vector3.zero };
            var b = new PoseInput { WalkPhase = 0.1f, Tuck = 1f, Gesture = Gesture.None, Act = 0f, Lag = Vector3.one };
            var mid = PoseWire.Blend(a, b, 0.5f, b);
            // 6.2 to 0.1 radians is a small step forward over the wrap, not most of a turn back.
            Assert.That(mid.WalkPhase < 0.1f || mid.WalkPhase > 6.2f, $"walk phase {mid.WalkPhase}");
            Assert.AreEqual(0.5f, mid.Tuck, 1e-5f);
            Assert.AreEqual(0.5f, mid.Lag.x, 1e-5f);
            var early = PoseWire.Blend(a, b, 0.3f, a);
            Assert.AreEqual(Gesture.Wave, early.Gesture);
            Assert.AreEqual(0.8f, early.Act, 1e-5f, "a gesture is not blended with another one");
        }

        [Test]
        public void RemoteClockFollowsTheQuickestPacketAndDrawsBehindIt()
        {
            var clock = new SnapshotClock();
            Assert.IsFalse(clock.Known);
            // Sent every 50 ms, arriving 80 to 140 ms later, unevenly.
            float[] lag = { 0.12f, 0.08f, 0.14f, 0.09f, 0.11f, 0.08f, 0.13f };
            for (int i = 0; i < lag.Length; i++) clock.Hear(10f + i * 0.05f, 100f + i * 0.05f + lag[i]);
            Assert.IsTrue(clock.Known);
            Assert.AreEqual(90.08f, clock.Offset, 0.01f, "the quickest arrival sets the clock");
            // Drawn 100 ms behind what the quickest packet would have brought.
            float now = 100.5f;
            Assert.AreEqual(now - 90.08f - RemoteRider.Delay, clock.DrawAt(now, RemoteRider.Delay), 0.01f);
            // A connection that becomes slower for good is followed, slowly.
            for (int i = 0; i < 400; i++) clock.Hear(20f + i * 0.05f, 110.3f + i * 0.05f);
            Assert.AreEqual(90.3f, clock.Offset, 0.05f);
            clock.Reset();
            Assert.IsFalse(clock.Known);
        }

        // The game speaks to the player as "sen", as games do (Kazandın, Önce yavaşla); key and button labels are bare
        // commands. Signs on the mountain speak to the public and may say "çıkmayın".
        static readonly Regex Formal = new(
            @"\b(siz|sizi|sizin|sizde)\b|\w+(ınız|iniz|unuz|ünüz)\b|\w+(abilirsiniz|ebilirsiniz|malısınız|melisiniz)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Literal = new("\"(?:[^\"\\\\]|\\\\.)*\"");

        [Test]
        public void PlayerFacingTurkishSpeaksToThePlayerTheSameWayEverywhere()
        {
            string root = Path.Combine(Application.dataPath, "Game", "Scripts");
            int strings = 0;
            // Every runtime script, so a new folder cannot slip back to "siz".
            foreach (var file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(file) == "SignTranslations.cs") continue;      // words on the signs
                var lines = File.ReadAllLines(file);
                for (int n = 0; n < lines.Length; n++)
                {
                    string line = lines[n].TrimStart();
                    if (line.StartsWith("//")) continue;
                    foreach (Match literal in Literal.Matches(lines[n]))
                    {
                        strings++;
                        Assert.IsFalse(Formal.IsMatch(literal.Value),
                            $"{Path.GetFileName(file)}:{n + 1} speaks as \"siz\": {literal.Value}");
                    }
                }
            }
            Assert.Greater(strings, 200, "the sources were not found");
        }

        [Test]
        public void CardGamesAnnounceResultsTheSameWay()
        {
            var poker = new PokerGame(new System.Random(5));
            poker.Deal(10);
            poker.Fold();
            Assert.AreEqual("Pas geçtin", poker.Result);
            Assert.AreEqual("Sen", PokerGame.SeatNames[0]);
            var table = new PokerTable(new System.Random(5));
            table.Deal(10, 1000);
            table.Fold();
            Assert.AreEqual(poker.Result, table.Result);
        }

        [Test]
        public void PokerCheckIsSaidLikeTheOtherMoves()
        {
            var table = new PokerTable(new System.Random(3));
            table.Deal(10, 1000);
            table.Check();
            Assert.AreEqual("Bekledin", table.Said[0]);
        }
    }
}
