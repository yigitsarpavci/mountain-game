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
            Assert.AreEqual("Bira   —   35", VillageMenu.OrderLabel("Bira", 35));
            Assert.AreEqual("Bira   —   ücretsiz", VillageMenu.OrderLabel("Bira", 0));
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
    }
}
