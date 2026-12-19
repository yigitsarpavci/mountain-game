using System;
using System.Collections.Generic;

namespace Mountain
{
    /// <summary>
    /// Ranking poker hands. A card is 0..51: rank = card % 13 (0 is a two, 12 an ace),
    /// suit = card / 13. A bigger score is a better hand; equal scores split the pot.
    /// </summary>
    public static class PokerHand
    {
        public static string[] Names => GameSettings.Lang == GameSettings.Language.English ? NamesEn : NamesTr;

        static readonly string[] NamesTr =
            { "Yüksek kart", "Per", "İki per", "Üçlü", "Kent", "Renk", "Full", "Kare", "Sıralı renk" };
        static readonly string[] NamesEn =
            { "High card", "Pair", "Two pair", "Three of a kind", "Straight", "Flush", "Full house", "Four of a kind", "Straight flush" };

        const int Shift = 20;

        public static int Category(int score) => score >> Shift;

        static readonly string[] RankNames = { "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K", "A" };

        public static string RankName(int card) => RankNames[card % 13];

        static int Pack(int category, int r0, int r1 = -1, int r2 = -1, int r3 = -1, int r4 = -1)
        {
            int value = r0 + 1;
            value = value * 14 + (r1 + 1);
            value = value * 14 + (r2 + 1);
            value = value * 14 + (r3 + 1);
            value = value * 14 + (r4 + 1);
            return (category << Shift) + value;
        }

        /// <summary>The highest card of five in a row among the ranks present, or -1.</summary>
        static int StraightTop(int mask)
        {
            for (int top = 12; top >= 4; top--)
            {
                int run = 0x1F << (top - 4);
                if ((mask & run) == run) return top;
            }
            const int wheel = (1 << 12) | 0xF;          // A 2 3 4 5, where the ace is low
            return (mask & wheel) == wheel ? 3 : -1;
        }

        /// <summary>The score of the best five cards among those given (five to seven).</summary>
        public static int Evaluate(IReadOnlyList<int> cards)
        {
            if (cards == null || cards.Count == 0) return 0;
            if (cards.Count <= 16)
            {
                Span<int> copy = stackalloc int[cards.Count];
                for (int i = 0; i < cards.Count; i++) copy[i] = cards[i];
                return EvaluateSpan(copy);
            }
            var fallback = new int[cards.Count];
            for (int i = 0; i < cards.Count; i++) fallback[i] = cards[i];
            return EvaluateSpan(fallback);
        }

        /// <summary>Zero-allocation score of the best five cards among those given (five to seven).</summary>
        public static int EvaluateSpan(ReadOnlySpan<int> cards)
        {
            if (cards.Length == 0) return 0;
            Span<int> count = stackalloc int[13];
            Span<int> suits = stackalloc int[4];
            Span<int> suited = stackalloc int[4];
            int all = 0;
            for (int i = 0; i < cards.Length; i++)
            {
                int card = cards[i];
                int rank = card % 13, suit = card / 13;
                count[rank]++;
                suits[suit]++;
                suited[suit] |= 1 << rank;
                all |= 1 << rank;
            }
            int flush = -1;
            for (int s = 0; s < 4; s++)
                if (suits[s] >= 5) flush = s;
            if (flush >= 0)
            {
                int top = StraightTop(suited[flush]);
                if (top >= 0) return Pack(8, top);
            }

            // Ranks ordered by how many there are, then by height.
            Span<int> ranks = stackalloc int[13];
            int rankCount = 0;
            for (int r = 12; r >= 0; r--)
            {
                if (count[r] <= 0) continue;
                int pos = rankCount++;
                while (pos > 0 && (count[ranks[pos - 1]] < count[r] || (count[ranks[pos - 1]] == count[r] && ranks[pos - 1] < r)))
                {
                    ranks[pos] = ranks[pos - 1];
                    pos--;
                }
                ranks[pos] = r;
            }

            static int HighestIn(ReadOnlySpan<int> count, int skip0, int skip1 = -1)
            {
                for (int r = 12; r >= 0; r--)
                    if (count[r] > 0 && r != skip0 && r != skip1) return r;
                return -1;
            }

            if (count[ranks[0]] == 4) return Pack(7, ranks[0], HighestIn(count, ranks[0]));
            if (count[ranks[0]] == 3 && rankCount > 1 && count[ranks[1]] >= 2) return Pack(6, ranks[0], ranks[1]);
            if (flush >= 0)
            {
                Span<int> five = stackalloc int[5];
                for (int i = 0; i < 5; i++) five[i] = -1;
                int f = 0;
                for (int r = 12; r >= 0 && f < 5; r--)
                    if ((suited[flush] & (1 << r)) != 0) five[f++] = r;
                return Pack(5, five[0], five[1], five[2], five[3], five[4]);
            }
            int straight = StraightTop(all);
            if (straight >= 0) return Pack(4, straight);

            if (count[ranks[0]] == 2 && rankCount > 1 && count[ranks[1]] == 2)
                return Pack(2, ranks[0], ranks[1], HighestIn(count, ranks[0], ranks[1]));

            int category = count[ranks[0]] == 3 ? 3 : count[ranks[0]] == 2 ? 1 : 0;
            int kickers = category == 3 ? 2 : category == 1 ? 3 : 4;
            Span<int> best = stackalloc int[5];
            for (int i = 0; i < 5; i++) best[i] = -1;
            best[0] = ranks[0];
            int b = 1;
            for (int r = 12; r >= 0 && kickers > 0; r--)
                if (count[r] > 0 && r != ranks[0]) { best[b++] = r; kickers--; }
            return Pack(category, best[0], best[1], best[2], best[3], best[4]);
        }
    }

    /// <summary>
    /// Texas hold'em against three others, played simply: everyone puts in the ante, and on
    /// each of the four rounds there is at most one bet of that same size, which the others
    /// call or fold to. You speak first. Pure rules with no scene, so it can be tested.
    /// </summary>
    public class PokerGame
    {
        public const int Seats = 4;                 // you, then three others
        public static string[] SeatNames => GameSettings.Lang == GameSettings.Language.English ? SeatNamesEn : SeatNamesTr;
        static readonly string[] SeatNamesTr = { "Sen", "Mira", "Kaya", "Deniz" }, SeatNamesEn = { "You", "Mira", "Kaya", "Deniz" };
        static readonly float[] Boldness = { 0f, 0.5f, 0.35f, 0.65f };

        public enum Street { PreFlop, Flop, Turn, River }

        readonly Random random;
        readonly List<int> deck = new();

        public readonly List<int>[] Hands = { new(), new(), new(), new() };
        public readonly List<int> Board = new();            // the cards face up in the middle
        public readonly bool[] In = new bool[Seats];
        public readonly string[] Said = new string[Seats];  // what each last did, for the table
        public Street Round { get; private set; }
        public int Stake { get; private set; }
        public int Pot { get; private set; }
        public int PlayerPaid { get; private set; }
        public int ToCall { get; private set; }
        public bool Over { get; private set; } = true;
        public bool Folded { get; private set; }
        public bool Showdown { get; private set; }
        public int Payout { get; private set; }
        /// <summary>The seat that took the pot, or -1 while nobody has (or you passed).</summary>
        public int Winner { get; private set; } = -1;
        public string Result { get; private set; } = "";

        int bettor = -1;

        public PokerGame(Random random) => this.random = random;

        /// <summary>The most one hand can cost you: the ante and a bet on each of four rounds.</summary>
        public static int MostExposure(int stake) => stake * 5;

        int Draw()
        {
            int card = deck[deck.Count - 1];
            deck.RemoveAt(deck.Count - 1);
            return card;
        }

        public void Deal(int stake)
        {
            Stake = stake;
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
            Round = Street.PreFlop;
            Pot = stake * Seats;
            PlayerPaid = stake;
            ToCall = 0;
            bettor = -1;
            Winner = -1;
            Over = Folded = Showdown = false;
            Payout = 0;
            Result = "";
        }

        /// <summary>How good a seat's hand looks to it right now, 0..1.</summary>
        public float Strength(int seat)
        {
            var hand = Hands[seat];
            int a = hand[0] % 13, b = hand[1] % 13;
            if (Board.Count == 0)
            {
                float value = (Math.Max(a, b) * 2f + Math.Min(a, b)) / 36f * 0.55f;
                if (a == b) value = 0.5f + a / 12f * 0.5f;
                else
                {
                    if (hand[0] / 13 == hand[1] / 13) value += 0.1f;
                    if (Math.Abs(a - b) == 1) value += 0.08f;
                }
                return Math.Min(1f, value);
            }
            var seen = new List<int>(Board) { hand[0], hand[1] };
            int score = PokerHand.Evaluate(seen);
            int category = PokerHand.Category(score);
            // What the middle already gives everyone doesn't count for much.
            int shared = Board.Count >= 5 ? PokerHand.Category(PokerHand.Evaluate(Board)) : 0;
            float made = category switch { 0 => 0.15f, 1 => 0.45f, 2 => 0.65f, 3 => 0.75f, 4 => 0.84f, 5 => 0.88f, _ => 0.97f };
            if (category > 0 && category <= shared) made = 0.22f;
            else if (category == 1)
            {
                // A pair using the highest card on the table is worth more than a small one.
                int top = 0;
                foreach (int card in Board) top = Math.Max(top, card % 13);
                bool strong = a == top || b == top || (a == b && a > top);
                made = strong ? 0.58f : (a == b || Pairs(a) || Pairs(b)) ? 0.4f : 0.22f;
            }
            else if (category == 0) made += Math.Max(a, b) / 12f * 0.1f;
            return made;

            bool Pairs(int rank) => Board.Exists(card => card % 13 == rank);
        }

        bool WillCall(int seat) =>
            Strength(seat) + Boldness[seat] * 0.18f + (float)random.NextDouble() * 0.28f > 0.5f + (int)Round * 0.025f;

        bool WillBet(int seat) =>
            Strength(seat) + (float)random.NextDouble() * 0.2f > 0.78f || random.NextDouble() < Boldness[seat] * 0.07f;

        void Pay(int seat)
        {
            Pot += Stake;
            if (seat == 0) PlayerPaid += Stake;
        }

        void OthersAnswer(int except)
        {
            for (int s = 1; s < Seats; s++)
            {
                if (s == except || !In[s]) continue;
                if (WillCall(s)) { Pay(s); Said[s] = GameSettings.T("Gördü", "Called"); }
                else { In[s] = false; Said[s] = GameSettings.T("Pas", "Folded"); }
            }
        }

        /// <summary>Say nothing this round, and let the others speak.</summary>
        public void Check()
        {
            if (Over || ToCall > 0) return;
            Said[0] = GameSettings.T("Bekledin", "You checked");
            for (int s = 1; s < Seats; s++)
            {
                if (!In[s]) continue;
                if (!WillBet(s)) { Said[s] = GameSettings.T("Bekledi", "Checked"); continue; }
                Pay(s);
                Said[s] = GameSettings.T("Bahis açtı", "Opened");
                bettor = s;
                ToCall = Stake;
                return;                 // now it is back to you
            }
            NextRound();
        }

        public void Bet()
        {
            if (Over || ToCall > 0) return;
            Pay(0);
            Said[0] = GameSettings.T("Bahis açtın", "You opened");
            OthersAnswer(0);
            NextRound();
        }

        public void Call()
        {
            if (Over || ToCall <= 0) return;
            Pay(0);
            Said[0] = GameSettings.T("Gördün", "You called");
            ToCall = 0;
            OthersAnswer(bettor);
            NextRound();
        }

        public void Fold()
        {
            if (Over) return;
            In[0] = false;
            Folded = true;
            Said[0] = GameSettings.T("Pas", "Folded");
            Finish(0, GameSettings.T("Pas geçtin", "You folded"));
        }

        void NextRound()
        {
            ToCall = 0;
            bettor = -1;
            int left = 0;
            for (int s = 1; s < Seats; s++)
                if (In[s]) left++;
            if (left == 0)
            {
                Winner = 0;
                Finish(Pot, GameSettings.T("Herkes pas geçti: pot senin", "Everyone folded: the pot is yours"));
                return;
            }
            if (Round == Street.River)
            {
                Settle();
                return;
            }
            Round++;
            int cards = Round == Street.Flop ? 3 : 1;
            for (int i = 0; i < cards; i++) Board.Add(Draw());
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
            if (scores[0] == best)
            {
                Winner = 0;
                Finish(Pot / winners, GameSettings.T(winners > 1 ? $"Berabere ({name}): pot bölündü" : $"{name} ile kazandın", winners > 1 ? $"Tie ({name}): pot split" : $"You win with {name}"));
            }
            else
            {
                int who = Array.FindIndex(scores, x => x == best);
                Winner = who;
                Finish(0, GameSettings.T($"{SeatNames[who]} kazandı: {name}", $"{SeatNames[who]} wins: {name}"));
            }
        }

        void Finish(int payout, string result)
        {
            Payout = payout;
            Result = result;
            ToCall = 0;
            Over = true;
        }
    }
}
