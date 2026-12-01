using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class UiTests
    {
        [Test]
        public void TheWaitersListSaysEveryDrinkIsFree()
        {
            Assert.AreEqual(4, CasinoMenu.DrinkLabels.Length);
            foreach (var label in CasinoMenu.DrinkLabels)
            {
                StringAssert.Contains("ücretsiz", label);
                foreach (char c in label) Assert.IsFalse(char.IsDigit(c), "no price on " + label);
            }
        }

        [Test]
        public void AMenuLineShowsThePriceOrSaysFree()
        {
            Assert.AreEqual("Bira   -   35", VillageMenu.OrderLabel("Bira", 35));
            Assert.AreEqual("Bira   -   ücretsiz", VillageMenu.OrderLabel("Bira", 0));
        }

        [Test]
        public void OnlyTheBarInsideTheCasinoPoursForFree()
        {
            var root = new GameObject("casino test");
            try
            {
                var floor = root.AddComponent<CasinoFloor>();
                floor.room = root.AddComponent<IndoorArea>();
                root.transform.SetPositionAndRotation(new Vector3(100f, 20f, -40f), Quaternion.Euler(0f, 35f, 0f));

                Interactable Place(PlaceKind kind, Vector3 local)
                {
                    var place = new GameObject("place").AddComponent<Interactable>();
                    place.transform.SetParent(root.transform, false);
                    place.transform.localPosition = local;
                    place.kind = kind;
                    place.title = "Bar";
                    return place;
                }
                var inside = Place(PlaceKind.Bar, new Vector3(3f, 0f, 2f));
                var village = Place(PlaceKind.Bar, new Vector3(40f, 0f, 0f));
                var stall = Place(PlaceKind.FoodStand, new Vector3(1f, 0f, 1f));

                Assert.IsTrue(InteractionSystem.IsCasinoBar(inside, floor));
                Assert.IsFalse(InteractionSystem.IsCasinoBar(village, floor), "the village bar stays paid");
                Assert.IsFalse(InteractionSystem.IsCasinoBar(stall, floor), "only a bar");
                Assert.IsFalse(InteractionSystem.IsCasinoBar(inside, null));
                StringAssert.Contains("ücretsiz", InteractionSystem.PromptAt(inside, true));
                StringAssert.DoesNotContain("ücretsiz", InteractionSystem.PromptAt(village, false));

                var system = root.AddComponent<InteractionSystem>();
                typeof(InteractionSystem).GetField("casino", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(system, floor);
                system.Use(inside);
                Assert.IsTrue(system.FreeDrinks);
                Assert.AreEqual(0, system.PriceHere(45));
                system.Show(InteractionSystem.Screen_.Cafe);
                Assert.AreEqual(45, system.PriceHere(45), "free only at the casino's bar");
                system.Use(village);
                Assert.IsFalse(system.FreeDrinks);
                Assert.AreEqual(45, system.PriceHere(45));
                system.Show(InteractionSystem.Screen_.None);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ThePokerWinnerIsForgottenWithEveryNewHand()
        {
            var game = new PokerGame(new System.Random(21));
            bool someoneElseWon = false;
            for (int i = 0; i < 300; i++)
            {
                game.Deal(10);
                Assert.AreEqual(-1, game.Winner);
                while (!game.Over)
                    if (game.ToCall > 0) game.Call(); else if (i % 2 == 0) game.Check(); else game.Bet();
                if (game.Payout > 0) Assert.AreEqual(0, game.Winner);
                else
                {
                    Assert.IsTrue(game.In[game.Winner], "the pot goes to somebody still in");
                    someoneElseWon = true;
                }
                game.Deal(10);
                game.Fold();
                Assert.AreEqual(-1, game.Winner, "passing names nobody");
            }
            Assert.IsTrue(someoneElseWon);
        }

        [Test]
        public void APromptIsTakenApartIntoKeysAndWords()
        {
            var lines = PrototypeHud.Parse("F veya Boşluk: kalk  •  Pervane hızlanıyor...  •  Kar Kafe: binmek için in");
            Assert.AreEqual(3, lines.Count);
            CollectionAssert.AreEqual(new[] { "F", "Boşluk" }, lines[0].Keys);
            Assert.AreEqual("kalk", lines[0].Action);
            Assert.IsNull(lines[1].Keys);
            Assert.IsNull(lines[2].Keys, "words before a colon are not always keys");
            Assert.AreEqual("Kar Kafe: binmek için in", lines[2].Action);
        }

        [Test]
        public void ANarrowWindowIsScaledByItsWidth()
        {
            Assert.AreEqual(1f, UiKit.Scale(1920f, 1080f, 1280f), 1e-5f);
            float narrow = UiKit.Scale(600f, 900f, 1200f);
            Assert.AreEqual(0.5f, narrow, 1e-5f);
            Assert.GreaterOrEqual(600f / narrow, 1200f - 1e-3f);
        }

        [Test]
        public void KeptTextIsRebuiltOnlyWhenItsValueChanges()
        {
            var cache = new CachedText<int>();
            Assert.IsTrue(cache.Stale(0), "nothing is kept at first, even for zero");
            cache.Text = "0";
            Assert.IsFalse(cache.Stale(0));
            Assert.IsTrue(cache.Stale(5));
        }

        [Test]
        public void OnlyDrawingAndTheMouseReachTheInterface()
        {
            Assert.IsTrue(UiKit.Wanted(EventType.Repaint));
            Assert.IsTrue(UiKit.Wanted(EventType.MouseUp));
            Assert.IsFalse(UiKit.Wanted(EventType.Layout));
            Assert.IsFalse(UiKit.Wanted(EventType.MouseMove));
        }

        [Test]
        public void ScoreSurvivesRespawnAndTravelWhileInProgressTricksAreCancelled()
        {
            var go = new GameObject("rider score test");
            RiderMotor motor = null;
            try
            {
                motor = go.AddComponent<RiderMotor>();
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(RiderMotor).GetMethod("Awake", flags).Invoke(motor, null);
                var award = typeof(RiderMotor).GetMethod("Award", flags);

                motor.ResetScore();
                award.Invoke(motor, new object[] { new TrickResult("360", 200) });
                Assert.AreEqual(200, motor.Score);

                // Mid-air trick in progress before R (Respawn) must be cancelled without awarding points,
                // while existing Score is preserved.
                motor.Tricks.AddSpin(360f);
                motor.Tricks.AddFlip(360f);
                motor.Tricks.AddGrab(0.8f);
                typeof(RiderMotor).GetField("takeOffSpeed", flags).SetValue(motor, 15f);
                motor.Respawn();

                Assert.AreEqual(200, motor.Score, "R / Respawn must preserve score");
                Assert.AreEqual(0f, motor.Tricks.Spin, "in-progress spin must be cancelled");
                Assert.AreEqual(0f, motor.Tricks.Flip, "in-progress flip must be cancelled");
                Assert.AreEqual(0f, motor.Tricks.GrabTime, "in-progress grab must be cancelled");
                Assert.AreEqual(0f, motor.LaunchSpeed, "take-off speed must be cleared on respawn");
                Assert.IsFalse(motor.Jumped);

                // Teleporting to another station (1-9 or map click) must also preserve score and cancel in-progress tricks.
                motor.Tricks.AddSpin(540f);
                motor.TravelTo(1);
                Assert.AreEqual(200, motor.Score, "TravelTo must preserve score");
                Assert.AreEqual(0f, motor.Tricks.Spin, "in-progress trick must be cancelled on TravelTo");

                // Explicit ResetScore clears score when intended (e.g. new game).
                motor.ResetScore();
                Assert.AreEqual(0, motor.Score);
            }
            finally
            {
                if (motor) motor.ResetScore();
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void UiStringsAvoidMissingWebGlGlyphs()
        {
            char[] forbidden = { '\u2022', '\u2014', '\u2013', '\u25BA', '\u2715', '\u2192' };
            void Check(string text, string context)
            {
                if (string.IsNullOrEmpty(text)) return;
                foreach (char bad in forbidden)
                    Assert.Less(text.IndexOf(bad), 0, $"{context} contains unsupported WebGL glyph U+{(int)bad:X4}: \"{text}\"");
            }

            try
            {
                foreach (MapId id in new[] { MapId.Zirve, MapId.Bansko })
                {
                    MountainShape.Use(id);
                    var catalog = MapCatalog.Build();
                    Check(catalog.HeaderTitle, $"{id}.HeaderTitle");
                    Check(catalog.SwitchButtonText, $"{id}.SwitchButtonText");
                    Check(catalog.ElevationRangeText, $"{id}.ElevationRangeText");
                    Check(catalog.PisteSummaryText, $"{id}.PisteSummaryText");
                    foreach (var p in catalog.Pistes)
                    {
                        Check(p.Name, $"{id}.Piste.{p.Name}");
                        Check(p.BadgeText, $"{id}.Piste.Badge");
                        Check(p.GradeLabel, $"{id}.Piste.GradeLabel");
                        Check(p.AltitudeText, $"{id}.Piste.AltitudeText");
                    }
                    foreach (var l in catalog.Lifts)
                    {
                        Check(l.Name, $"{id}.Lift.{l.Name}");
                        Check(l.SubtitleText, $"{id}.Lift.Subtitle");
                        Check(l.AltitudeText, $"{id}.Lift.Altitude");
                    }
                    foreach (var lm in catalog.Landmarks)
                    {
                        Check(lm.Name, $"{id}.Landmark.{lm.Name}");
                        Check(lm.ShortLabel, $"{id}.Landmark.ShortLabel");
                        Check(lm.Subtitle, $"{id}.Landmark.Subtitle");
                        Check(lm.Metric2Value, $"{id}.Landmark.Metric2");
                        Check(lm.AltitudeText, $"{id}.Landmark.Altitude");
                    }
                }
            }
            finally
            {
                MountainShape.Use(MapId.Zirve);
            }

            Check(VillageMenu.OrderLabel("Bira", 35), "VillageMenu.OrderLabel");
            Check(ControlHints.HelpNote, "ControlHints.HelpNote");
            foreach (var (_, title, keys) in ControlHints.Help)
            {
                Check(title, "ControlHints.Help.Title");
                foreach (var (k, a) in keys)
                {
                    Check(k, "ControlHints.Help.Key");
                    Check(a, "ControlHints.Help.Action");
                }
            }
            foreach (var (k, a) in ControlHints.Current(new HintState { Kind = MoveKind.Horse, Grounded = true }))
            {
                Check(k, "ControlHints.Horse.Key");
                Check(a, "ControlHints.Horse.Action");
            }
        }

        [Test]
        public void MapLabelsOmitDisabledNumberKeyPrefixes()
        {
            try
            {
                foreach (MapId id in new[] { MapId.Zirve, MapId.Bansko })
                {
                    MountainShape.Use(id);
                    var catalog = MapCatalog.Build();
                    foreach (var lm in catalog.Landmarks)
                        Assert.IsFalse(lm.ShortLabel.Length >= 2 && char.IsDigit(lm.ShortLabel[0]) && lm.ShortLabel[1] == ' ',
                                       $"{id} landmark label still shows key number: {lm.ShortLabel}");
                    foreach (var p in catalog.Pistes)
                        Assert.AreEqual(p.Name, p.BadgeText, $"{id} piste badge should not prepend a number key");
                    foreach (var l in catalog.Lifts)
                        Assert.AreEqual(l.Name, l.BadgeText, $"{id} lift badge should not prepend a number key");
                }
            }
            finally
            {
                MountainShape.Use(MapId.Zirve);
            }
        }

        [Test]
        public void GamepadStartDoesNotOpenMapWhileClosingAnotherMenu()
        {
            Assert.IsTrue(MapView.ShouldStartToggleMap(mapOpen: false, menuOpen: false, helpOpen: false, closedOtherThisFrame: false));
            Assert.IsTrue(MapView.ShouldStartToggleMap(mapOpen: true, menuOpen: false, helpOpen: false, closedOtherThisFrame: false));
            Assert.IsFalse(MapView.ShouldStartToggleMap(mapOpen: false, menuOpen: true, helpOpen: false, closedOtherThisFrame: false));
            Assert.IsFalse(MapView.ShouldStartToggleMap(mapOpen: false, menuOpen: false, helpOpen: true, closedOtherThisFrame: false));
            Assert.IsFalse(MapView.ShouldStartToggleMap(mapOpen: false, menuOpen: false, helpOpen: false, closedOtherThisFrame: true));
        }

        [Test]
        public void HelpCardExplainsScoreBehaviorForTeleportAndReturnKeys()
        {
            string rText = null, mText = null, numText = null;
            foreach (var (_, _, keys) in ControlHints.Help)
                foreach (var (k, a) in keys)
                {
                    if (k == "R") rText = a;
                    else if (k == "M") mText = a;
                    else if (k == "1 - 9") numText = a;
                }
            StringAssert.Contains("puan", rText);
            StringAssert.Contains("puan", mText);
            StringAssert.Contains("puan", numText);
        }
    }
}
