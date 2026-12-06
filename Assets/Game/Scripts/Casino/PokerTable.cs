using System;
using System.Collections.Generic;

namespace Mountain
{
    /// <summary>
    /// How the other players at the poker table think: how strong their hand really is
    /// (found by dealing out the unseen cards many times), what the pot offers for a call,
    /// and now and then a bluff. Pure, so it can be tested.
    /// </summary>
    public static class PokerBrain
    {
        public enum Move { Fold, Call, Raise }

        public readonly struct Decision
        {
            public readonly Move Move;
            /// <summary>For a bet or raise: its size as a share of the pot.</summary>
            public readonly float Size;

            public Decision(Move move, float size = 0f)
            {
                Move = move;
                Size = size;
            }
        }

        /// <summary>
        /// The chance of winning (a tie counts as its share) against that many players holding
        /// unknown cards, with the rest of the board still to come.
        /// </summary>
        public static float Equity(IReadOnlyList<int> hole, IReadOnlyList<int> board, int opponents, Random random, int trials = 70)
        {
            if (opponents <= 0) return 1f;
            var seen = new bool[52];
            foreach (int card in hole) seen[card] = true;
            foreach (int card in board) seen[card] = true;
            var rest = new List<int>();
            for (int c = 0; c < 52; c++)
                if (!seen[c]) rest.Add(c);
            int need = 5 - board.Count, draw = need + opponents * 2;
            var full = new List<int>(7);
            var mine = new List<int>(7);
            var theirs = new List<int>(7);
            double total = 0;
            for (int t = 0; t < trials; t++)
            {
                for (int i = 0; i < draw; i++)
                {
                    int j = i + random.Next(rest.Count - i);
                    (rest[i], rest[j]) = (rest[j], rest[i]);
                }
                full.Clear();
                full.AddRange(board);
                for (int i = 0; i < need; i++) full.Add(rest[i]);
                mine.Clear();
                mine.AddRange(full);
                mine.AddRange(hole);
                int score = PokerHand.Evaluate(mine), ties = 1;
                bool beaten = false;
                for (int o = 0; o < opponents && !beaten; o++)
                {
                    theirs.Clear();
                    theirs.AddRange(full);
                    theirs.Add(rest[need + o * 2]);
                    theirs.Add(rest[need + o * 2 + 1]);
                    int other = PokerHand.Evaluate(theirs);
                    if (other > score) beaten = true;
                    else if (other == score) ties++;
                }
                if (!beaten) total += 1.0 / ties;
            }
            return (float)(total / trials);
        }

        /// <summary>What to do with a hand of that strength.</summary>
        /// <param name="toCall">What it costs to stay in; 0 when nobody has bet (a call is then a check).</param>
        /// <param name="aggression">0..1: how readily it bets and raises.</param>
        /// <param name="bluff">0..1: how often it bets with nothing.</param>
        public static Decision Decide(float equity, int pot, int toCall, float aggression, float bluff, bool canRaise, Random random)
        {
            float e = equity + ((float)random.NextDouble() - 0.5f) * 0.1f;
            double roll = random.NextDouble();
            if (toCall <= 0)
            {
                if (!canRaise) return new Decision(Move.Call);
                if (e > 0.6f - aggression * 0.08f)
                {
                    // A very strong hand is sometimes kept quiet, to draw the others in.
                    if (e > 0.85f && roll < 0.2) return new Decision(Move.Call);
                    float size = Math.Min(1f, Math.Max(0.33f, 0.4f + (e - 0.55f) * 1.4f + aggression * 0.15f));
                    return new Decision(Move.Raise, size);
                }
                // A bluff: a poor hand bet as if it were a good one.
                if (e < 0.4f && roll < bluff) return new Decision(Move.Raise, 0.5f + (float)random.NextDouble() * 0.3f);
                return new Decision(Move.Call);
            }
            // What the call must win back to be worth it: the pot odds.
            float needed = toCall / (float)(pot + toCall);
            if (canRaise && e > 0.78f && roll < 0.45 + aggression * 0.4)
                return new Decision(Move.Raise, Math.Min(1f, 0.6f + (e - 0.78f) * 1.5f));
            if (canRaise && e < 0.3f && roll < bluff * 0.35) return new Decision(Move.Raise, 0.7f);
            return e >= needed + 0.02f - aggression * 0.05f ? new Decision(Move.Call) : new Decision(Move.Fold);
        }
    }

    /// <summary>
    /// Texas hold'em against three others with free bet sizes. Everyone puts in the ante; on
    /// each of the four rounds you speak first and may check or bet any amount from the
    /// ante up to the pot (or all the chips you have). Against a bet you may call, raise or
    /// fold; there are at most three bets or raises a round. The others work out their
    /// hands, count the pot odds and sometimes bluff (see PokerBrain). Pure rules with no
    /// scene, so they can be tested.
    /// </summary>
    public class PokerTable
    {
        public const int Seats = PokerGame.Seats;
        public const int MaxRaises = 3;
        public static string[] SeatNames => PokerGame.SeatNames;
        static readonly float[] Aggression = { 0f, 0.5f, 0.3f, 0.7f };
        static readonly float[] Bluffing = { 0f, 0.1f, 0.04f, 0.18f };

        readonly Random random;
        readonly List<int> deck = new();
        readonly bool[] acted = new bool[Seats];

        public readonly List<int>[] Hands = { new(), new(), new(), new() };
        public readonly List<int> Board = new();
        public readonly bool[] In = new bool[Seats];
        public readonly string[] Said = new string[Seats];
        /// <summary>What each seat has put in on this round.</summary>
        public readonly int[] Put = new int[Seats];

        public PokerGame.Street Round { get; private set; }
        public int Stake { get; private set; }
        public int Pot { get; private set; }
        public int PlayerPaid { get; private set; }
        public bool Over { get; private set; } = true;
        public bool Folded { get; private set; }
        public bool Showdown { get; private set; }
        public int Payout { get; private set; }
        public int Winner { get; private set; } = -1;
        public string Result { get; private set; } = "";

        int turn, streetBet, lastRaise, raises, playerChips;

        public PokerTable(Random random) => this.random = random;

        /// <summary>The fewest chips that may sit down: the ante and a bet or two.</summary>
        public static int MostExposure(int stake) => stake * 5;

        int Draw()
        {
            int card = deck[deck.Count - 1];
            deck.RemoveAt(deck.Count - 1);
            return card;
        }

        /// <param name="playerChips">The chips you have when the cards are dealt, the ante included.</param>
        public void Deal(int stake, int playerChips)
        {
            Stake = stake;
            this.playerChips = playerChips;
            deck.Clear();
            for (int c = 0; c < 52; c++) deck.Add(c);
            for (int i = deck.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (deck[i], deck[j]) = (deck[j], deck[i]);
            }
            Board.Clear();
            for (int s = 0; s < Seats; s++)
            {
                Hands[s].Clear();
                Hands[s].Add(Draw());
                Hands[s].Add(Draw());
                In[s] = true;
                Said[s] = "";
            }
            Round = PokerGame.Street.PreFlop;
            Pot = stake * Seats;
            PlayerPaid = stake;
            Over = Folded = Showdown = false;
            Payout = 0;
            Winner = -1;
            Result = "";
            ResetStreet();
        }

        /// <summary>For tests: puts cards in the hands and on the board, and takes them out of the deck.</summary>
        public void Rig(IReadOnlyList<int[]> hands, IReadOnlyList<int> nextBoard)
        {
            for (int s = 0; s < hands.Count; s++)
            {
                Hands[s].Clear();
                Hands[s].AddRange(hands[s]);
            }
            var used = new HashSet<int>();
            foreach (var hand in Hands) foreach (int c in hand) used.Add(c);
            foreach (int c in nextBoard) used.Add(c);
            deck.RemoveAll(c => used.Contains(c));
            // The next board cards come off the end of the deck, the first one last.
            for (int i = nextBoard.Count - 1; i >= 0; i--) deck.Add(nextBoard[i]);
        }

        void ResetStreet()
        {
            Array.Clear(Put, 0, Put.Length);
            Array.Clear(acted, 0, acted.Length);
            streetBet = 0;
            lastRaise = 0;
            raises = 0;
            turn = 0;
        }

        // ----- what you may do -----
        public int PlayerLeft => Math.Max(0, playerChips - PlayerPaid);
        public int ToCall => Over ? 0 : Math.Max(0, streetBet - Put[0]);
        /// <summary>The most any bet this round may come to: you must always be able to meet it.</summary>
        int MaxTotal => Put[0] + PlayerLeft;
        public int MinBet => Stake;
        public int MaxBet => Math.Min(MaxTotal, Pot);
        public int MinRaiseTo => streetBet + Math.Max(lastRaise, Stake);
        public int MaxRaiseTo => Math.Min(MaxTotal, streetBet + Pot + ToCall);
        public bool Waiting => !Over && turn == 0;
        public bool CanBet => Waiting && streetBet == 0 && raises < MaxRaises && MaxBet >= MinBet;
        public bool CanRaise => Waiting && streetBet > 0 && raises < MaxRaises && MaxRaiseTo >= MinRaiseTo;

        public int ClampBet(int amount) => Math.Max(MinBet, Math.Min(MaxBet, amount));
        public int ClampRaise(int to) => Math.Max(MinRaiseTo, Math.Min(MaxRaiseTo, to));

        /// <summary>A bet (or a raise, as the whole amount in this round) of a share of the pot, within the limits.</summary>
        public int SizedBet(float share)
        {
            double wanted = streetBet == 0 ? Pot * share : streetBet + (Pot + ToCall) * share;
            int total = (int)(Math.Round(wanted / 5.0) * 5.0);
            return streetBet == 0 ? ClampBet(total) : ClampRaise(total);
        }

        void Commit(int seat, int total)
        {
            int pay = total - Put[seat];
            if (pay <= 0) return;
            Put[seat] = total;
            Pot += pay;
            if (seat == 0) PlayerPaid += pay;
        }

        void Aggress(int seat, int total, string words)
        {
            Commit(seat, total);
            lastRaise = total - streetBet;
            streetBet = total;
            raises++;
            Array.Clear(acted, 0, acted.Length);
            acted[seat] = true;
            Said[seat] = $"{words} ({total})";
        }

        /// <summary>Open the betting with any amount from the ante up to the pot (or all your chips).</summary>
        public bool Bet(int amount)
        {
            if (!CanBet) return false;
            Aggress(0, ClampBet(amount), "Bahis açtınız");
            turn = 1;
            Advance();
            return true;
        }

        /// <summary>Raise a bet: the whole amount you will have put in this round, within the limits.</summary>
        public bool Raise(int to)
        {
            if (!CanRaise) return false;
            Aggress(0, ClampRaise(to), "Artırdınız");
            turn = 1;
            Advance();
            return true;
        }

        /// <summary>Say nothing this round, and let the others speak.</summary>
        public void Check()
        {
            if (!Waiting || ToCall > 0) return;
            acted[0] = true;
            Said[0] = "Beklediniz";
            turn = 1;
            Advance();
        }

        public void Call()
        {
            if (!Waiting || ToCall <= 0) return;
            Commit(0, streetBet);
            acted[0] = true;
            Said[0] = "Gördünüz";
            turn = 1;
            Advance();
        }

        public void Fold()
        {
            if (Over) return;
            In[0] = false;
            Folded = true;
            Said[0] = "Pas";
            Finish(0, "Pas geçtiniz");
        }

        // ----- the others -----
        int CountIn()
        {
            int n = 0;
            for (int s = 0; s < Seats; s++)
                if (In[s]) n++;
            return n;
        }

        bool Owes(int seat) => In[seat] && (!acted[seat] || Put[seat] < streetBet);

        void Advance()
        {
            for (int guard = 0; guard < 200 && !Over; guard++)
            {
                if (CountIn() == 1)
                {
                    Winner = 0;
                    Finish(Pot, "Herkes pas geçti: pot sizin");
                    return;
                }
                bool open = false;
                for (int s = 0; s < Seats; s++) open |= Owes(s);
                if (!open)
                {
                    if (!NextRound()) return;
                    continue;
                }
                int seat = turn;
                if (!Owes(seat)) { turn = (seat + 1) % Seats; continue; }
                if (seat == 0)
                {
                    // With no chips left there is nothing to decide: the cards just run out.
                    if (PlayerLeft == 0 && ToCall == 0) { acted[0] = true; continue; }
                    return;
                }
                Act(seat);
                turn = (seat + 1) % Seats;
            }
        }

        void Act(int seat)
        {
            int toCall = streetBet - Put[seat];
            bool opening = streetBet == 0;
            int low = opening ? Stake : MinRaiseTo;
            int high = opening ? Math.Min(MaxTotal, Pot) : Math.Min(MaxTotal, streetBet + Pot + toCall);
            bool canRaise = raises < MaxRaises && high >= low;
            float equity = PokerBrain.Equity(Hands[seat], Board, CountIn() - 1, random);
            var choice = PokerBrain.Decide(equity, Pot, toCall, Aggression[seat], Bluffing[seat], canRaise, random);
            if (choice.Move == PokerBrain.Move.Raise && canRaise)
            {
                double wanted = opening ? Pot * choice.Size : streetBet + (Pot + toCall) * choice.Size;
                int total = (int)(Math.Round(wanted / 5.0) * 5.0);
                Aggress(seat, Math.Max(low, Math.Min(high, total)), opening ? "Bahis açtı" : "Artırdı");
            }
            else if (choice.Move == PokerBrain.Move.Fold && toCall > 0)
            {
                In[seat] = false;
                acted[seat] = true;
                Said[seat] = "Pas";
            }
            else
            {
                if (toCall > 0) { Commit(seat, streetBet); Said[seat] = "Gördü"; }
                else Said[seat] = "Bekledi";
                acted[seat] = true;
            }
        }

        bool NextRound()
        {
            if (Round == PokerGame.Street.River)
            {
                Settle();
                return false;
            }
            Round++;
            int cards = Round == PokerGame.Street.Flop ? 3 : 1;
            for (int i = 0; i < cards; i++) Board.Add(Draw());
            ResetStreet();
            return true;
        }

        void Settle()
        {
            Showdown = true;
            int best = -1, winners = 0;
            var scores = new int[Seats];
            for (int s = 0; s < Seats; s++)
            {
                if (!In[s]) continue;
                var cards = new List<int>(Board) { Hands[s][0], Hands[s][1] };
                scores[s] = PokerHand.Evaluate(cards);
                if (scores[s] > best) { best = scores[s]; winners = 1; }
                else if (scores[s] == best) winners++;
            }
            string name = PokerHand.Names[PokerHand.Category(best)];
            if (In[0] && scores[0] == best)
            {
                Winner = 0;
                Finish(Pot / winners, winners > 1 ? $"Berabere ({name}): pot bölündü" : $"{name} ile kazandınız");
            }
            else
            {
                int who = Array.FindIndex(scores, x => x == best);
                Winner = who;
                Finish(0, $"{SeatNames[who]} kazandı: {name}");
            }
        }

        void Finish(int payout, string result)
        {
            Payout = payout;
            Result = result;
            Over = true;
        }
    }
}
