using NUnit.Framework;

namespace Mountain.Tests
{
    public class CasinoRulesTests
    {
        // ----- roulette -----
        [Test]
        public void StraightBetPaysThirtySixTimesOnlyOnItsNumber()
        {
            var bet = RouletteBet.Straight(17);
            Assert.AreEqual(360, CasinoRules.RoulettePayout(bet, 17, 10));
            Assert.AreEqual(0, CasinoRules.RoulettePayout(bet, 18, 10));
            Assert.AreEqual(360, CasinoRules.RoulettePayout(RouletteBet.Straight(0), 0, 10));
        }

        [Test]
        public void ColourAndParityBetsLoseOnZero()
        {
            foreach (var kind in new[] { RouletteKind.Red, RouletteKind.Black, RouletteKind.Even, RouletteKind.Low })
                Assert.AreEqual(0, CasinoRules.RoulettePayout(RouletteBet.Of(kind), 0, 10), kind.ToString());
            Assert.AreEqual(20, CasinoRules.RoulettePayout(RouletteBet.Of(RouletteKind.Red), 1, 10));
            Assert.AreEqual(0, CasinoRules.RoulettePayout(RouletteBet.Of(RouletteKind.Red), 2, 10));
            Assert.AreEqual(20, CasinoRules.RoulettePayout(RouletteBet.Of(RouletteKind.Black), 2, 10));
            Assert.AreEqual(20, CasinoRules.RoulettePayout(RouletteBet.Of(RouletteKind.Odd), 1, 10));
            Assert.AreEqual(20, CasinoRules.RoulettePayout(RouletteBet.Of(RouletteKind.Even), 36, 10));
        }

        [Test]
        public void LowAndHighSplitTheNumbersAtEighteen()
        {
            var low = RouletteBet.Of(RouletteKind.Low);
            var high = RouletteBet.Of(RouletteKind.High);
            Assert.IsTrue(low.Wins(1));
            Assert.IsTrue(low.Wins(18));
            Assert.IsFalse(low.Wins(19));
            Assert.IsTrue(high.Wins(19));
            Assert.IsTrue(high.Wins(36));
            Assert.IsFalse(high.Wins(18));
            Assert.IsFalse(high.Wins(0));
        }

        [Test]
        public void DozensAndColumnsPayThreeTimesTheStake()
        {
            Assert.AreEqual(30, CasinoRules.RoulettePayout(RouletteBet.Dozen(0), 12, 10));
            Assert.AreEqual(0, CasinoRules.RoulettePayout(RouletteBet.Dozen(0), 13, 10));
            Assert.AreEqual(30, CasinoRules.RoulettePayout(RouletteBet.Dozen(1), 13, 10));
            Assert.AreEqual(30, CasinoRules.RoulettePayout(RouletteBet.Dozen(2), 36, 10));
            Assert.AreEqual(0, CasinoRules.RoulettePayout(RouletteBet.Dozen(2), 0, 10));
            // The first column holds 1, 4, 7 ... 34; the third 3, 6 ... 36.
            Assert.AreEqual(30, CasinoRules.RoulettePayout(RouletteBet.Column(0), 34, 10));
            Assert.AreEqual(0, CasinoRules.RoulettePayout(RouletteBet.Column(0), 35, 10));
            Assert.AreEqual(30, CasinoRules.RoulettePayout(RouletteBet.Column(1), 35, 10));
            Assert.AreEqual(30, CasinoRules.RoulettePayout(RouletteBet.Column(2), 36, 10));
            Assert.AreEqual(0, CasinoRules.RoulettePayout(RouletteBet.Column(2), 0, 10));
        }

        [Test]
        public void EveryRouletteBetReturnsThirtySixOfThirtySevenOverAFullWheel()
        {
            var bets = new System.Collections.Generic.List<RouletteBet>(CasinoRules.Outside);
            for (int n = 0; n <= 36; n++) bets.Add(RouletteBet.Straight(n));
            foreach (var bet in bets)
            {
                int total = 0;
                for (int n = 0; n <= 36; n++) total += CasinoRules.RoulettePayout(bet, n, 1);
                Assert.AreEqual(36, total, bet.Label);
            }
        }

        [Test]
        public void EveryBetHasItsOwnPlaceOnTheCloth()
        {
            var seen = new System.Collections.Generic.HashSet<int>();
            var bets = new System.Collections.Generic.List<RouletteBet>(CasinoRules.Outside);
            for (int n = 0; n <= 36; n++) bets.Add(RouletteBet.Straight(n));
            foreach (var bet in bets)
            {
                Assert.That(bet.Spot, Is.InRange(0, CasinoRules.SpotCount - 1));
                Assert.IsTrue(seen.Add(bet.Spot), bet.Label);
            }
            Assert.AreEqual(CasinoRules.SpotCount, seen.Count);
        }

        // ----- blackjack -----
        // Cards are drawn: you, dealer, you, dealer (so the dealer's first is the one showing), then the rest in order.
        static BlackjackRound Round(int stake, params int[] cards)
        {
            var round = new BlackjackRound(new System.Random(1));
            round.Rig(cards);
            round.Deal(stake);
            return round;
        }

        [Test]
        public void DoublingDownDoublesTheBetTakesOneCardAndPaysTwiceTheNewBet()
        {
            var round = Round(20, 5, 10, 6, 7, 10);         // you 11 against 17
            Assert.IsTrue(round.CanDouble);
            Assert.AreEqual(20, round.DoubleCost);
            Assert.IsTrue(round.DoubleDown());
            Assert.IsTrue(round.Over);
            Assert.AreEqual(3, round.Player.Count);
            Assert.AreEqual(40, round.Bets[0]);
            Assert.AreEqual(80, round.Payout);              // 21 beats 17, and it is not a blackjack
        }

        [Test]
        public void DoublingDownAndLosingLosesBothBets()
        {
            var round = Round(20, 5, 10, 6, 7, 2);          // 13 against 17
            round.DoubleDown();
            Assert.AreEqual(0, round.Payout);
            Assert.AreEqual(40, round.Invested);
        }

        [Test]
        public void YouCannotDoubleAfterTakingACard()
        {
            var round = Round(20, 2, 10, 3, 7, 2);
            round.Hit();
            Assert.IsFalse(round.CanDouble);
            Assert.IsFalse(round.DoubleDown());
        }

        [Test]
        public void SplittingMakesTwoHandsEachWithTheFirstBet()
        {
            var round = Round(20, 8, 10, 8, 7, 3, 10);      // 8 and 8 against 17
            Assert.IsTrue(round.CanSplit);
            Assert.AreEqual(20, round.SplitCost);
            Assert.IsTrue(round.SplitHand());
            Assert.AreEqual(2, round.HandCount);
            Assert.AreEqual(11, CasinoGames.HandValue(round.Hands[0]));
            Assert.AreEqual(18, CasinoGames.HandValue(round.Hands[1]));
            Assert.AreEqual(40, round.Invested);
            round.Stand();
            Assert.AreEqual(1, round.Active);
            round.Stand();
            Assert.IsTrue(round.Over);
            Assert.AreEqual(0, round.HandPayout[0]);
            Assert.AreEqual(40, round.HandPayout[1]);
            Assert.AreEqual(40, round.Payout);
        }

        [Test]
        public void ASplitHandCanBeDoubledAndOnlyOneSplitIsAllowed()
        {
            var round = Round(20, 8, 10, 8, 7, 3, 10, 10);
            round.SplitHand();
            Assert.IsFalse(round.CanSplit);
            Assert.IsTrue(round.DoubleDown());              // 8 3 and a ten: 21
            Assert.AreEqual(40, round.Bets[0]);
            round.Stand();                                  // the other hand, 18
            Assert.AreEqual(120, round.Payout);             // 80 and 40
            Assert.AreEqual(60, round.Invested);
        }

        [Test]
        public void SplitAcesTakeOneCardEachAndTwentyOneIsNotABlackjack()
        {
            var round = Round(20, 1, 10, 1, 7, 13, 5);
            Assert.IsTrue(round.SplitHand());
            Assert.IsTrue(round.Over);                      // no more cards for split aces
            Assert.AreEqual(40, round.HandPayout[0]);       // A K is 21 but pays only even money
            Assert.AreEqual(0, round.HandPayout[1]);        // A 5 loses to 17
        }

        [Test]
        public void AnyTwoTenCountCardsMayBeSplitButOtherPairsMustMatch()
        {
            Assert.IsTrue(Round(20, 13, 10, 12, 7).CanSplit);
            Assert.IsFalse(Round(20, 9, 10, 8, 7).CanSplit);
        }

        [Test]
        public void InsuranceIsOfferedAgainstAnAceAndPaysTwoToOne()
        {
            var round = Round(20, 5, 1, 6, 10);             // the dealer has an ace and a ten
            Assert.IsTrue(round.InsuranceOffered);
            Assert.IsFalse(round.Playing);
            round.Hit();                                    // nothing happens until it is answered
            Assert.AreEqual(2, round.Player.Count);
            Assert.AreEqual(10, round.InsuranceCostNow);
            Assert.IsTrue(round.TakeInsurance());
            Assert.IsTrue(round.Over);
            Assert.AreEqual(30, round.InsurancePayout);     // the 10 back and 20 more
            Assert.AreEqual(30, round.Payout);
            Assert.AreEqual(30, round.Invested);            // so the lost bet is made up for
        }

        [Test]
        public void InsuranceLosesWhenTheDealerHasNoBlackjack()
        {
            var round = Round(20, 10, 1, 9, 5, 10, 6);      // dealer A 5, then 10 and 6: 22
            round.TakeInsurance();
            Assert.IsFalse(round.Over);
            Assert.AreEqual(10, round.Insurance);
            round.Stand();
            Assert.AreEqual(0, round.InsurancePayout);
            Assert.AreEqual(40, round.Payout);              // the hand wins, the insurance is gone
            StringAssert.Contains("Sigorta", round.Result);
        }

        [Test]
        public void DecliningInsuranceCostsNothingAndPlayContinues()
        {
            var round = Round(20, 10, 1, 9, 5, 10, 6);
            round.DeclineInsurance();
            Assert.IsTrue(round.Playing);
            Assert.AreEqual(0, round.Insurance);
            Assert.AreEqual(20, round.Invested);
        }

        [Test]
        public void ADealerBlackjackUnderATenEndsTheRoundAtOnce()
        {
            var lost = Round(20, 5, 10, 6, 1);
            Assert.IsTrue(lost.Over);
            Assert.AreEqual(0, lost.Payout);
            var push = Round(20, 1, 10, 13, 1);             // both have blackjack
            Assert.IsTrue(push.Over);
            Assert.AreEqual(20, push.Payout);
        }

        [Test]
        public void ABlackjackPaysThreeToTwo()
        {
            var round = Round(20, 1, 6, 13, 10, 10);
            Assert.IsTrue(round.Over);
            Assert.AreEqual(50, round.Payout);
        }

        [Test]
        public void LeavingTheTableSettlesEveryHand()
        {
            var round = Round(20, 8, 10, 8, 7, 3, 10);
            round.SplitHand();
            round.StandAll();
            Assert.IsTrue(round.Over);
            var asked = Round(20, 5, 1, 6, 5, 10, 6);
            asked.StandAll();
            Assert.IsTrue(asked.Over);
            Assert.AreEqual(0, asked.Insurance);
        }

        // ----- poker -----
        [Test]
        public void PocketAcesAreStrongAndSevenTwoIsWeak()
        {
            var random = new System.Random(5);
            var none = new int[0];
            float aces = PokerBrain.Equity(new[] { 12, 25 }, none, 1, random, 400);
            float junk = PokerBrain.Equity(new[] { 5, 13 }, none, 1, random, 400);
            Assert.Greater(aces, 0.7f);
            Assert.Less(junk, 0.45f);
            Assert.Greater(aces, PokerBrain.Equity(new[] { 12, 25 }, none, 3, random, 400));      // more opponents, less chance
        }

        [Test]
        public void OpponentsFoldWeakHandsToBigBetsAndNeverFoldStrongOnes()
        {
            for (int seed = 0; seed < 40; seed++)
            {
                var random = new System.Random(seed);
                Assert.AreEqual(PokerBrain.Move.Fold, PokerBrain.Decide(0.1f, 100, 100, 0.5f, 0f, false, random).Move);
                Assert.AreNotEqual(PokerBrain.Move.Fold, PokerBrain.Decide(0.9f, 100, 100, 0.5f, 0f, true, random).Move);
            }
        }

        [Test]
        public void OpponentsCallWhenThePotOddsAreGood()
        {
            for (int seed = 0; seed < 40; seed++)
                Assert.AreEqual(PokerBrain.Move.Call, PokerBrain.Decide(0.3f, 190, 10, 0.3f, 0f, false, new System.Random(seed)).Move);
        }

        [Test]
        public void OnlyBluffingOpponentsBetWithNothing()
        {
            int bluffs = 0;
            for (int seed = 0; seed < 40; seed++)
            {
                Assert.AreNotEqual(PokerBrain.Move.Raise, PokerBrain.Decide(0.1f, 100, 0, 0.5f, 0f, true, new System.Random(seed)).Move);
                if (PokerBrain.Decide(0.1f, 100, 0, 0.5f, 1f, true, new System.Random(seed)).Move == PokerBrain.Move.Raise) bluffs++;
            }
            Assert.Greater(bluffs, 20);
        }

        [Test]
        public void ABetMayBeAnyAmountFromTheAnteUpToThePot()
        {
            var game = new PokerTable(new System.Random(2));
            game.Deal(20, 1000);
            Assert.AreEqual(80, game.Pot);
            Assert.AreEqual(20, game.MinBet);
            Assert.AreEqual(80, game.MaxBet);
            Assert.IsTrue(game.CanBet);
            Assert.IsTrue(game.Bet(1000));                  // too much: the pot
            Assert.AreEqual(20 + 80, game.PlayerPaid);
        }

        [Test]
        public void ABetBelowTheAnteIsRaisedToIt()
        {
            var game = new PokerTable(new System.Random(2));
            game.Deal(20, 1000);
            game.Bet(1);
            Assert.AreEqual(40, game.PlayerPaid);
        }

        [Test]
        public void ABetCannotBeMoreThanTheChipsYouHave()
        {
            var game = new PokerTable(new System.Random(2));
            game.Deal(20, 50);
            Assert.AreEqual(30, game.MaxBet);
            game.Bet(500);
            Assert.AreEqual(50, game.PlayerPaid);
            Assert.AreEqual(0, game.PlayerLeft);
        }

        [Test]
        public void WithNoChipsLeftTheHandRunsOutToTheEnd()
        {
            var game = new PokerTable(new System.Random(7));
            game.Deal(20, 40);
            game.Bet(20);
            Assert.IsTrue(game.Over);
            Assert.AreEqual(40, game.PlayerPaid);
        }

        [Test]
        public void FoldingEndsTheHandAndWinsNothing()
        {
            var game = new PokerTable(new System.Random(3));
            game.Deal(10, 500);
            game.Fold();
            Assert.IsTrue(game.Over);
            Assert.IsTrue(game.Folded);
            Assert.AreEqual(0, game.Payout);
        }

        [Test]
        public void HandsAlwaysEndAndNeverCostMoreThanYouHaveOrPayMoreThanThePot()
        {
            var random = new System.Random(11);
            for (int hand = 0; hand < 120; hand++)
            {
                var game = new PokerTable(random);
                int chips = 100 + random.Next(900);
                game.Deal(10, chips);
                for (int step = 0; step < 40 && !game.Over; step++)
                {
                    int pick = random.Next(4);
                    if (pick == 0 && game.CanBet) game.Bet(game.SizedBet(0.5f));
                    else if (pick == 1 && game.CanRaise) game.Raise(game.MaxRaiseTo);
                    else if (pick == 2 && game.ToCall > 0 && random.Next(3) == 0) game.Fold();
                    else if (game.ToCall > 0) game.Call();
                    else game.Check();
                    Assert.LessOrEqual(game.PlayerPaid, chips);
                    Assert.GreaterOrEqual(game.PlayerLeft, 0);
                }
                Assert.IsTrue(game.Over, $"hand {hand} did not end");
                Assert.LessOrEqual(game.Payout, game.Pot);
                Assert.GreaterOrEqual(game.Pot, game.PlayerPaid);
            }
        }

        // ----- poker with friends -----
        [Test]
        public void TwoMachinesAtOnePokerTableStayInStep()
        {
            for (int seed = 1; seed <= 25; seed++)
            {
                var a = new PokerTable(new System.Random(1));
                var b = new PokerTable(new System.Random(2));
                var chips = new[] { 400, 400, 0, 0 };
                var names = new[] { "A", "B", null, null };
                a.DealTable(20, seed, 0, chips, names);
                b.DealTable(20, seed, 1, chips, names);
                var chooser = new System.Random(seed);
                for (int guard = 0; guard < 80 && !a.Over; guard++)
                {
                    int seat = a.TurnSeat;                    // a's numbering is the shared one (it sits at 0)
                    var table = seat == 0 ? a : b;
                    var act = chooser.Next(10) == 0 ? PokerTable.Act.Fold : table.ToCall > 0 ? PokerTable.Act.Call : PokerTable.Act.Check;
                    if (chooser.Next(6) == 0 && table.CanBet) act = PokerTable.Act.Bet;
                    int amount = 40;
                    Assert.IsTrue(a.Apply(seat, act, amount), "a applies seed " + seed);
                    Assert.IsTrue(b.Apply(seat, act, amount), "b applies seed " + seed);
                }
                Assert.AreEqual(a.Over, b.Over, "over " + seed);
                Assert.AreEqual(a.Pot, b.Pot, "pot " + seed);
                CollectionAssert.AreEqual(a.Board, b.Board, "board " + seed);
                CollectionAssert.AreEqual(a.Hands[1], b.Hands[0], "hands " + seed);
                Assert.LessOrEqual(a.Payout + b.Payout, a.Pot, "never pays out more than the pot " + seed);
                if (a.Winner >= 0 && b.Winner >= 0) Assert.AreEqual((a.Winner + 3) % 4 == b.Winner || a.Winner == b.Winner, true, "winner " + seed + " " + a.Winner + "/" + b.Winner);
            }
        }
    }
}
