using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class SaveTests
    {
        [Test]
        public void ASpotSurvivesBeingWrittenAndReadBack()
        {
            var spot = new GameSave.Spot { placed = true, position = new Vector3(12.5f, 840f, -33f), heading = 140f, score = 1250, time = 2, weather = 3 };
            Assert.IsTrue(GameSave.TryRead(GameSave.Write(spot), out var back));
            Assert.AreEqual(spot.position, back.position);
            Assert.AreEqual(spot.heading, back.heading);
            Assert.AreEqual(spot.score, back.score);
            Assert.AreEqual(spot.time, back.time);
            Assert.AreEqual(spot.weather, back.weather);
            Assert.IsTrue(back.placed);
        }

        [Test]
        public void ADesignIsPaidForOnceAndRemembered()
        {
            int index = 2;
            var keys = new[] { "mountain.gear.ski", "mountain.gear.ski.owned" };
            int chosen = PlayerPrefs.GetInt(keys[0], 0), owned = PlayerPrefs.GetInt(keys[1], 0), coins = Wallet.Coins;
            try
            {
                PlayerPrefs.DeleteKey(keys[0]);
                PlayerPrefs.DeleteKey(keys[1]);
                Wallet.Earn(GearDesigns.All[index].price);
                int rich = Wallet.Coins;
                Assert.IsTrue(GearDesigns.Take(index, false));
                Assert.AreEqual(rich - GearDesigns.All[index].price, Wallet.Coins);
                Assert.IsTrue(GearDesigns.Take(0, false));
                Assert.IsTrue(GearDesigns.Take(index, false));
                Assert.AreEqual(rich - GearDesigns.All[index].price, Wallet.Coins, "paid twice");
                Assert.AreEqual(index, GearDesigns.Saved(false));
                Assert.IsFalse(GearDesigns.Owns(index, true), "the board is sold separately");
            }
            finally
            {
                PlayerPrefs.SetInt(keys[0], chosen);
                PlayerPrefs.SetInt(keys[1], owned);
                if (Wallet.Coins > coins) Wallet.Spend(Wallet.Coins - coins);
                else Wallet.Earn(coins - Wallet.Coins);
            }
        }

        [Test]
        public void EverySheetHasADesignOfItsOwn()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            for (int i = 1; i < GearDesigns.All.Length; i++)
            {
                var print = new System.Text.StringBuilder();
                for (int k = 0; k < 40; k++)
                    print.Append((Color32)GearDesigns.Colour(GearDesigns.All[i], (k * 7 % 10) / 10f + 0.05f, k / 40f, false));
                Assert.IsTrue(seen.Add(print.ToString()), GearDesigns.All[i].name);
            }
        }

        [Test]
        public void RubbishAndPlacesOffTheGroundAreRefused()
        {
            Assert.IsFalse(GameSave.TryRead("", out _));
            Assert.IsFalse(GameSave.TryRead("not a save", out _));
            Assert.IsTrue(GameSave.Sound(new Vector3(0f, 100.2f, 0f), 100f));
            Assert.IsFalse(GameSave.Sound(new Vector3(0f, 90f, 0f), 100f), "under the snow");
            Assert.IsFalse(GameSave.Sound(new Vector3(0f, 130f, 0f), 100f), "in mid-air");
            Assert.IsFalse(GameSave.Sound(new Vector3(float.NaN, 100f, 0f), 100f));
        }
    }
}
