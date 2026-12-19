using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class VillageTests
    {
        [Test]
        public void ClassicSlotPaysThreeAlikeAndTwoCherries()
        {
            var bear = SlotMachine.All[0];
            Assert.AreEqual(1500, bear.Payout(new[] { 4, 4, 4 }, 10));
            Assert.AreEqual(50, bear.Payout(new[] { 0, 0, 0 }, 10));
            Assert.AreEqual(10, bear.Payout(new[] { 0, 3, 0 }, 10));
            Assert.AreEqual(0, bear.Payout(new[] { 1, 2, 1 }, 10));
        }

        [Test]
        public void EverySlotMachineIsDifferentAndFavoursTheHouseAFewPercent()
        {
            Assert.AreEqual(4, SlotMachine.All.Length);
            var names = new System.Collections.Generic.HashSet<string>();
            foreach (var machine in SlotMachine.All)
            {
                Assert.IsTrue(names.Add(machine.Name));
                Assert.That(machine.Return(), Is.InRange(0.9, 0.98), machine.Name);
                var random = new System.Random(3);
                for (int i = 0; i < 200; i++)
                    foreach (int reel in machine.Spin(random)) Assert.That(reel, Is.InRange(0, machine.Symbols.Length - 1));
            }
        }

        static int Card(string text)        // such as "As" or "Td"
        {
            int rank = "23456789TJQKA".IndexOf(text[0]), suit = "cdhs".IndexOf(text[1]);
            return suit * 13 + rank;
        }

        static int Score(string cards) => PokerHand.Evaluate(System.Array.ConvertAll(cards.Split(' '), Card));

        [Test]
        public void PokerHandsRankInTheRightOrder()
        {
            string[] ascending =
            {
                "Ah Kd 9c 7s 4d 3h 2c",     // high card
                "Ah Ad 9c 7s 4d 3h 2c",     // pair
                "Ah Ad 9c 9s 4d 3h 2c",     // two pair
                "Ah Ad Ac 9s 4d 3h 2c",     // three of a kind
                "6h 5d 4c 3s 2d Kh Kc",     // straight
                "Ah Th 7h 4h 2h Kd Kc",     // flush
                "Ah Ad Ac 9s 9d 3h 2c",     // full house
                "9h 9d 9c 9s 4d 3h 2c",     // four of a kind
                "9h 8h 7h 6h 5h Ad Ac"      // straight flush
            };
            for (int i = 1; i < ascending.Length; i++)
            {
                Assert.Greater(Score(ascending[i]), Score(ascending[i - 1]), ascending[i]);
                Assert.AreEqual(i, PokerHand.Category(Score(ascending[i])));
            }
        }

        [Test]
        public void PokerBreaksTiesByTheRightCards()
        {
            Assert.Greater(Score("Ah Ad Kc 7s 4d 3h 2c"), Score("Ah Ad Qc 7s 4d 3h 2c"), "kicker");
            Assert.Greater(Score("6h 5d 4c 3s 2d Kh 9c"), Score("Ah 2d 3c 4s 5d Kh 9c"), "the wheel is the lowest straight");
            Assert.AreEqual(4, PokerHand.Category(Score("Ah 2d 3c 4s 5d Kh 9c")));
            Assert.AreEqual(Score("Ah Kd Qc Js 9d 3h 2c"), Score("As Kh Qd Jc 9s 4h 2d"), "only the best five count");
            Assert.Greater(Score("Kh Kd Kc 2s 2d 3h 4c"), Score("Qh Qd Qc As Ad 3h 4c"), "full house goes by the three");
        }

        [Test]
        public void EveryPokerHandEndsWithThePotPaidOutAndTheExposureCapped()
        {
            var random = new System.Random(11);
            var game = new PokerGame(random);
            int showdowns = 0, folds = 0;
            for (int i = 0; i < 600; i++)
            {
                game.Deal(10);
                int guard = 0;
                while (!game.Over && guard++ < 20)
                {
                    int choice = random.Next(10);
                    if (game.ToCall > 0) { if (choice < 7) game.Call(); else game.Fold(); }
                    else if (choice < 6) game.Check();
                    else game.Bet();
                }
                Assert.IsTrue(game.Over, "every hand finishes");
                Assert.LessOrEqual(game.PlayerPaid, PokerGame.MostExposure(10));
                Assert.That(game.Payout, Is.InRange(0, game.Pot));
                if (game.Folded) { Assert.AreEqual(0, game.Payout); folds++; }
                else if (game.Showdown)
                {
                    showdowns++;
                    Assert.AreEqual(5, game.Board.Count);
                }
                else Assert.AreEqual(game.Pot, game.Payout, "everyone else gave up");
            }
            Assert.Greater(showdowns, 50);
            Assert.Greater(folds, 30);
        }

        [Test]
        public void FoldingCostsNothingBeyondWhatIsAlreadyIn()
        {
            var game = new PokerGame(new System.Random(8));
            for (int i = 0; i < 100; i++)
            {
                game.Deal(20);
                if (game.ToCall > 0) game.Call(); else game.Bet();
                if (game.Over) continue;
                int paid = game.PlayerPaid;
                game.Fold();
                Assert.AreEqual(paid, game.PlayerPaid);
                Assert.AreEqual(0, game.Payout);
            }
        }

        [Test]
        public void PokerDealsNoCardTwice()
        {
            var game = new PokerGame(new System.Random(4));
            for (int i = 0; i < 200; i++)
            {
                game.Deal(10);
                while (!game.Over)
                    if (game.ToCall > 0) game.Call(); else game.Check();
                var seen = new System.Collections.Generic.HashSet<int>(game.Board);
                foreach (var hand in game.Hands)
                    foreach (int card in hand) Assert.IsTrue(seen.Add(card));
                Assert.AreEqual(5 + 2 * PokerGame.Seats, seen.Count);
            }
        }

        [Test]
        public void ChipsAreBoughtAndSoldOneForOne()
        {
            int coins = Wallet.Coins, chips = Wallet.Chips;
            int before = coins + chips;
            Wallet.CashOut();
            Assert.AreEqual(before, Wallet.Coins);
            Assert.IsFalse(Wallet.CashIn(Wallet.Coins + 1), "you cannot buy more than you have");
            Assert.IsTrue(Wallet.CashIn(Wallet.Coins));
            Assert.AreEqual(0, Wallet.Coins);
            Assert.IsFalse(Wallet.SpendChips(before + 1));
            Assert.AreEqual(before, Wallet.CashOut());
            Assert.AreEqual(before, Wallet.Coins);
            if (chips > 0) Wallet.CashIn(chips);      // leave the player's money as it was
        }

        [Test]
        public void RouletteWithOneZeroReturnsAboutThirtySixOfThirtySeven([Values] CasinoGames.Bet bet)
        {
            int total = 0;
            for (int n = 0; n <= 36; n++) total += CasinoGames.RoulettePayout(bet, n, 1);
            Assert.AreEqual(36, total);
        }

        [Test]
        public void AcesCountElevenOnlyWhenTheyFit()
        {
            Assert.AreEqual(21, CasinoGames.HandValue(new[] { 1, 13 }));
            Assert.AreEqual(12, CasinoGames.HandValue(new[] { 1, 1 }));
            Assert.AreEqual(13, CasinoGames.HandValue(new[] { 1, 9, 3 }));
        }

        [Test]
        public void EveryBlackjackHandEndsWithAFairPayout()
        {
            var game = new Blackjack(new System.Random(5));
            for (int i = 0; i < 500; i++)
            {
                game.Deal(10);
                while (!game.Over)
                    if (CasinoGames.HandValue(game.Player) < 15) game.Hit();
                    else game.Stand();
                CollectionAssert.Contains(new[] { 0, 10, 20, 25 }, game.Payout);
                if (CasinoGames.HandValue(game.Player) > 21) Assert.AreEqual(0, game.Payout);
            }
        }

        [Test]
        public void HandLiftsToTheMouthAndComesDownAgain()
        {
            Assert.AreEqual(0f, EmoteInfo.Raise(0.2f));
            Assert.AreEqual(1f, EmoteInfo.Raise(2f), 1e-4f);
            Assert.AreEqual(0f, EmoteInfo.Raise(3.8f), 1e-4f);
            var low = RiderPoser.Compute(new PoseInput { Hold = 1f, Sip = 0f });
            var high = RiderPoser.Compute(new PoseInput { Hold = 1f, Sip = 1f });
            Assert.Greater(high.HandR.y, low.HandR.y + 0.2f);
            Assert.Less(Vector3.Distance(high.HandR, high.Head + high.Gaze * 0.17f), 0.2f);
            Assert.AreEqual(RiderPoser.UpperArm, Vector3.Distance(high.ShoulderR, high.ElbowR), 0.01f);
        }
    }
}
