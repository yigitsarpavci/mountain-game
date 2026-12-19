using System;
using System.Collections.Generic;

namespace Mountain
{
    /// <summary>
    /// One round of blackjack with doubling down, one split and insurance. Pure rules with no
    /// scene, so they can be tested. The caller takes the chips for a stake, a double, a split
    /// or insurance out of the wallet: see DoubleCost, SplitCost and InsuranceCost.
    /// The dealer stands on every 17. Blackjack pays 3 to 2 (not after a split).
    /// </summary>
    public class BlackjackRound
    {
        public const int MaxHands = 2;

        readonly Random random;
        readonly Queue<int> rigged = new();

        public readonly List<int>[] Hands = { new(), new() };
        public readonly List<int> Dealer = new();
        public readonly int[] Bets = new int[MaxHands];
        public readonly int[] HandPayout = new int[MaxHands];
        public readonly bool[] Doubled = new bool[MaxHands];
        public readonly bool[] Finished = new bool[MaxHands];
        public readonly string[] HandResult = new string[MaxHands];

        public int Stake { get; private set; }
        public int HandCount { get; private set; } = 1;
        /// <summary>The hand being played.</summary>
        public int Active { get; private set; }
        public int Insurance { get; private set; }
        public int InsurancePayout { get; private set; }
        /// <summary>True while the dealer shows an ace and asks whether you want insurance.</summary>
        public bool InsuranceOffered { get; private set; }
        public bool Over { get; private set; } = true;
        public int Payout { get; private set; }
        public string Result { get; private set; } = "";

        public BlackjackRound(Random random) => this.random = random;

        public List<int> Player => Hands[0];
        /// <summary>True when the hands can be played (the round is on and insurance is settled).</summary>
        public bool Playing => !Over && !InsuranceOffered;
        public bool Split => HandCount > 1;
        /// <summary>Everything put on the table this round.</summary>
        public int Invested
        {
            get
            {
                int total = Insurance;
                for (int i = 0; i < HandCount; i++) total += Bets[i];
                return total;
            }
        }

        /// <summary>The next cards drawn, in order, before any random ones. For tests.</summary>
        public void Rig(params int[] cards)
        {
            foreach (int card in cards) rigged.Enqueue(card);
        }

        int Draw() => rigged.Count > 0 ? rigged.Dequeue() : random.Next(1, 14);

        static int Value(List<int> hand) => CasinoGames.HandValue(hand);

        bool DealerNatural => Dealer.Count == 2 && Value(Dealer) == 21;

        public void Deal(int stake)
        {
            Stake = stake;
            HandCount = 1;
            Active = 0;
            Insurance = 0;
            InsurancePayout = 0;
            InsuranceOffered = false;
            Payout = 0;
            Result = "";
            for (int i = 0; i < MaxHands; i++)
            {
                Hands[i].Clear();
                Bets[i] = 0;
                HandPayout[i] = 0;
                Doubled[i] = false;
                Finished[i] = false;
                HandResult[i] = "";
            }
            Dealer.Clear();
            Bets[0] = stake;
            Hands[0].Add(Draw()); Dealer.Add(Draw()); Hands[0].Add(Draw()); Dealer.Add(Draw());
            Over = false;
            if (Dealer[0] == 1) { InsuranceOffered = true; return; }
            // A ten showing: the dealer looks at the hole card at once.
            AfterInsurance();
        }

        // ----- insurance -----
        public int InsuranceCostNow => CasinoRules.InsuranceCost(Stake);

        /// <summary>Take insurance (the caller has taken its cost). It is settled when the dealer looks.</summary>
        public bool TakeInsurance()
        {
            if (!InsuranceOffered) return false;
            Insurance = InsuranceCostNow;
            InsuranceOffered = false;
            AfterInsurance();
            return true;
        }

        public void DeclineInsurance()
        {
            if (!InsuranceOffered) return;
            InsuranceOffered = false;
            AfterInsurance();
        }

        /// <summary>The dealer looks under an ace or a ten: a blackjack ends the round, and so does yours.</summary>
        void AfterInsurance()
        {
            int up = Dealer[0];
            bool peeks = up == 1 || up >= 10;
            if (peeks && DealerNatural) { Settle(); return; }
            if (Value(Hands[0]) == 21 && Hands[0].Count == 2)
            {
                Finished[0] = true;
                Settle();
            }
        }

        // ----- playing the hands -----
        public bool CanHit => Playing && !Finished[Active];
        public bool CanDouble => Playing && !Finished[Active] && Hands[Active].Count == 2;
        public int DoubleCost => Bets[Active];
        public bool CanSplit => Playing && HandCount == 1 && Hands[0].Count == 2 && CasinoRules.IsPair(Hands[0][0], Hands[0][1]);
        public int SplitCost => Bets[0];

        public void Hit()
        {
            if (!CanHit) return;
            Hands[Active].Add(Draw());
            int value = Value(Hands[Active]);
            if (value >= 21) Finished[Active] = true;
            Advance();
        }

        public void Stand()
        {
            if (!Playing) return;
            Finished[Active] = true;
            Advance();
        }

        /// <summary>Double the bet on the hand, take one more card and stand.</summary>
        public bool DoubleDown()
        {
            if (!CanDouble) return false;
            Bets[Active] *= 2;
            Doubled[Active] = true;
            Hands[Active].Add(Draw());
            Finished[Active] = true;
            Advance();
            return true;
        }

        /// <summary>Two cards of the same count become two hands, each with the first bet. Aces get one card each.</summary>
        public bool SplitHand()
        {
            if (!CanSplit) return false;
            Hands[1].Add(Hands[0][1]);
            Hands[0].RemoveAt(1);
            Bets[1] = Bets[0];
            HandCount = 2;
            Hands[0].Add(Draw());
            Hands[1].Add(Draw());
            bool aces = Hands[0][0] == 1;
            for (int i = 0; i < 2; i++)
                if (aces || Value(Hands[i]) == 21) Finished[i] = true;
            Active = 0;
            Advance();
            return true;
        }

        /// <summary>The table gets up: insurance is declined and every hand stands.</summary>
        public void StandAll()
        {
            if (Over) return;
            if (InsuranceOffered) DeclineInsurance();
            int guard = 0;
            while (!Over && guard++ < 8) Stand();
        }

        void Advance()
        {
            for (int i = 0; i < HandCount; i++)
                if (!Finished[i]) { Active = i; return; }
            Settle();
        }

        // ----- the end -----
        void Settle()
        {
            bool live = false;
            for (int i = 0; i < HandCount; i++)
                if (Value(Hands[i]) <= 21) live = true;
            // The dealer draws only if there is a hand to beat.
            if (live) while (Value(Dealer) < 17) Dealer.Add(Draw());
            int theirs = Value(Dealer);
            bool dealerNatural = DealerNatural;

            Payout = 0;
            for (int i = 0; i < HandCount; i++)
            {
                int mine = Value(Hands[i]);
                bool natural = HandCount == 1 && Hands[i].Count == 2 && mine == 21;
                int paid;
                string words;
                if (mine > 21) { paid = 0; words = GameSettings.T("21 aşıldı", "Bust"); }
                else if (natural && !dealerNatural) { paid = Bets[i] * 5 / 2; words = "Blackjack!"; }
                else if (dealerNatural && !natural) { paid = 0; words = GameSettings.T("Kasa blackjack yaptı", "Dealer has blackjack"); }
                else if (theirs > 21 || mine > theirs) { paid = Bets[i] * 2; words = GameSettings.T("Kazandın", "You win"); }
                else if (mine == theirs) { paid = Bets[i]; words = GameSettings.T("Berabere", "Push"); }
                else { paid = 0; words = GameSettings.T("Kasa kazandı", "Dealer wins"); }
                HandPayout[i] = paid;
                HandResult[i] = words;
                Payout += paid;
            }
            InsurancePayout = Insurance > 0 && dealerNatural ? Insurance * 3 : 0;
            Payout += InsurancePayout;
            Over = true;
            InsuranceOffered = false;

            string text = HandCount == 1 ? HandResult[0] : GameSettings.T($"El 1: {HandResult[0]}  |  El 2: {HandResult[1]}", $"Hand 1: {HandResult[0]}  |  Hand 2: {HandResult[1]}");
            if (Insurance > 0) text += dealerNatural ? GameSettings.T("  |  Sigorta ödedi", "  |  Insurance paid") : GameSettings.T("  |  Sigorta kaybetti", "  |  Insurance lost");
            Result = text;
        }
    }
}
