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

        /// <summary>Rounds a 0..1 ratio to thousandths so tiny float differences across platforms cannot flip a decision.</summary>
        public static int Milli(double value) => (int)Math.Round(value * 1000.0, MidpointRounding.AwayFromZero);

        /// <summary>
        /// The chance of winning (a tie counts as its share) against that many players holding
        /// unknown cards, with the rest of the board still to come.
        /// </summary>
        public static float Equity(IReadOnlyList<int> hole, IReadOnlyList<int> board, int opponents, Random random, int trials = 70)
        {
            if (opponents <= 0) return 1f;
            Span<bool> seen = stackalloc bool[52];
            for (int i = 0; i < hole.Count; i++) seen[hole[i]] = true;
            for (int i = 0; i < board.Count; i++) seen[board[i]] = true;
            Span<int> rest = stackalloc int[52];
            int restCount = 0;
            for (int c = 0; c < 52; c++)
                if (!seen[c]) rest[restCount++] = c;
            int boardCount = board.Count;
            int need = 5 - boardCount, draw = need + opponents * 2;
            Span<int> mine = stackalloc int[5 + hole.Count];
            Span<int> theirs = stackalloc int[7];
            for (int i = 0; i < boardCount; i++) mine[i] = theirs[i] = board[i];
            for (int i = 0; i < hole.Count; i++) mine[5 + i] = hole[i];
            // Exact 1/12 sums for 1..4-way ties (all 4-seat tables); double fallback only for larger tests.
            long exact = 0;
            double extra = 0;
            for (int t = 0; t < trials; t++)
            {
                for (int i = 0; i < draw; i++)
                {
                    int j = i + random.Next(restCount - i);
                    (rest[i], rest[j]) = (rest[j], rest[i]);
                }
                for (int i = 0; i < need; i++) mine[boardCount + i] = theirs[boardCount + i] = rest[i];
                int score = PokerHand.EvaluateSpan(mine), ties = 1;
                bool beaten = false;
                for (int o = 0; o < opponents && !beaten; o++)
                {
                    theirs[5] = rest[need + o * 2];
                    theirs[6] = rest[need + o * 2 + 1];
                    int other = PokerHand.EvaluateSpan(theirs);
                    if (other > score) beaten = true;
                    else if (other == score) ties++;
                }
                if (!beaten)
                {
                    if (ties <= 4) exact += 12 / ties;
                    else extra += 1.0 / ties;
                }
            }
            return Milli((exact / 12.0 + extra) / trials) / 1000f;
        }

        /// <summary>What to do with a hand of that strength.</summary>
        /// <param name="toCall">What it costs to stay in; 0 when nobody has bet (a call is then a check).</param>
        /// <param name="aggression">0..1: how readily it bets and raises.</param>
        /// <param name="bluff">0..1: how often it bets with nothing.</param>
        public static Decision Decide(float equity, int pot, int toCall, float aggression, float bluff, bool canRaise, Random random)
        {
            // Compare in rounded thousandths so Mac/Windows float differences never diverge.
            int eq = Milli(equity);
            int agg = Milli(aggression);
            int blf = Milli(bluff);
            int e = eq + (Milli(random.NextDouble()) - 500) / 10;
            int roll = Math.Min(999, Milli(random.NextDouble()));
            if (toCall <= 0)
            {
                if (!canRaise) return new Decision(Move.Call);
                if (e > 600 - (agg * 80) / 1000)
                {
                    // A very strong hand is sometimes kept quiet, to draw the others in.
                    if (e > 850 && roll < 200) return new Decision(Move.Call);
                    int size = Math.Min(1000, Math.Max(330, 400 + ((e - 550) * 1400) / 1000 + (agg * 150) / 1000));
                    return new Decision(Move.Raise, size / 1000f);
                }
                // A bluff: a poor hand bet as if it were a good one.
                if (e < 400 && roll < blf)
                    return new Decision(Move.Raise, (500 + (Milli(random.NextDouble()) * 300) / 1000) / 1000f);
                return new Decision(Move.Call);
            }
            // What the call must win back to be worth it: the pot odds.
            long totalPot = Math.Max(1L, (long)pot + toCall);
            int needed = (int)((toCall * 1000L + totalPot / 2L) / totalPot);
            if (canRaise && e > 780 && roll < 450 + (agg * 400) / 1000)
                return new Decision(Move.Raise, Math.Min(1000, 600 + ((e - 780) * 1500) / 1000) / 1000f);
            if (canRaise && e < 300 && roll < (blf * 350) / 1000) return new Decision(Move.Raise, 0.7f);
            return e >= needed + 20 - (agg * 50) / 1000 ? new Decision(Move.Call) : new Decision(Move.Fold);
        }
    }

    /// <summary>
    /// Texas hold'em at a table of four seats: friends take the seats they sit in and the
    /// others are played by the table. Everyone puts in the ante; on each of the four rounds
    /// the seats speak in turn and may check or bet any amount from the ante up to the pot
    /// (or all the chips they have). Against a bet they may call, raise or fold; there are at
    /// most three bets or raises a round. The table's own players work out their hands, count
    /// the pot odds and sometimes bluff (see PokerBrain). Pure rules with no scene, so they
    /// can be tested.
    /// 
    /// Every machine runs the same table from the same seed and is told each friend's move in
    /// turn, so all of them stay in step. Seats are numbered the same everywhere inside; what
    /// a machine reads (Hands, In, Said, Put, Winner) is turned so that its own seat is 0.
    /// </summary>
    public class PokerTable
    {
        public const int Seats = PokerGame.Seats;
        public const int MaxRaises = 3;
        public static string[] SeatNames => PokerGame.SeatNames;
        static readonly string[] BotNames = { "Ada", "Mira", "Kaya", "Deniz" };
        static readonly float[] Aggression = { 0.4f, 0.5f, 0.3f, 0.7f };
        static readonly float[] Bluffing = { 0.08f, 0.1f, 0.04f, 0.18f };

        public enum Act { Fold, Check, Bet, Call, Raise }

        Random random;
        readonly List<int> deck = new();
        readonly bool[] acted = new bool[Seats];
        // A fold told out of turn waits for that seat's turn, so every machine does it at the same moment.
        readonly bool[] pending = new bool[Seats];
        // Inside, seats are the same on every machine.
        readonly List<int>[] cards = { new(), new(), new(), new() };
        readonly bool[] inHand = new bool[Seats];
        readonly bool[] human = new bool[Seats];
        readonly int[] stack = new int[Seats], paid = new int[Seats], put = new int[Seats], won = new int[Seats];
        readonly string[] said = new string[Seats], names = new string[Seats];
        int me;

        // What this machine reads, with its own seat as 0.
        public readonly List<int>[] Hands = { new(), new(), new(), new() };
        public readonly List<int> Board = new();
        public readonly bool[] In = new bool[Seats];
        public readonly string[] Said = new string[Seats];
        /// <summary>What each seat has put in on this round.</summary>
        public readonly int[] Put = new int[Seats];

        public PokerGame.Street Round { get; private set; }
        public int Stake { get; private set; }
        public int Pot { get; private set; }
        public int PlayerPaid => paid[me];
        public bool Over { get; private set; } = true;
        public bool Folded { get; private set; }
        public bool Showdown { get; private set; }
        public int Payout => won[me];
        public int Winner { get; private set; } = -1;
        public string Result { get; private set; } = "";
        /// <summary>True while friends sit at this hand.</summary>
        public bool Shared { get; private set; }

        /// <summary>Followed from outside, by somebody who is not dealt in: nobody at the table is called "you".</summary>
        public bool Watched { get; set; }
        int You => Watched ? -1 : me;

        int turn, streetBet, lastRaise, raises;

        public PokerTable(Random random) => this.random = random;

        /// <summary>The fewest chips that may sit down: the ante and a bet or two.</summary>
        public static int MostExposure(int stake) => stake * 5;

        int Seat(int shown) => (me + shown) % Seats;
        int Shown(int seat) => (seat - me + Seats) % Seats;
        public string NameAt(int shown) => shown == 0 && !Watched ? SeatNames[0] : names[Seat(shown)];
        public bool IsPlayer(int shown) => human[Seat(shown)];

        int Draw()
        {
            int card = deck[deck.Count - 1];
            deck.RemoveAt(deck.Count - 1);
            return card;
        }

        /// <param name="playerChips">The chips you have when the cards are dealt, the ante included.</param>
        public void Deal(int stake, int playerChips) =>
            DealTable(stake, null, 0, new[] { playerChips, 0, 0, 0 }, new string[Seats]);

        /// <param name="seed">The shuffle and the table's decisions: the same on every machine. Null: this machine's own.</param>
        /// <param name="mySeat">Where this machine sits.</param>
        /// <param name="chips">For each seat: a friend's chips (the ante included), or 0 for a seat the table plays.</param>
        /// <param name="friendNames">What each friend is called.</param>
        public void DealTable(int stake, int? seed, int mySeat, int[] chips, string[] friendNames)
        {
            if (seed.HasValue) random = new Random(seed.Value);
            me = mySeat;
            Stake = stake;
            Shared = false;
            int friends = 0;
            for (int s = 0; s < Seats; s++)
            {
                human[s] = chips[s] > 0;
                stack[s] = chips[s];
                paid[s] = human[s] ? stake : 0;
                names[s] = human[s] ? (friendNames != null && friendNames[s] != null ? friendNames[s] : GameSettings.T("Oyuncu", "Player")) : BotNames[s];
                if (human[s]) friends++;
            }
            Shared = friends > 1;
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
                cards[s].Clear();
                cards[s].Add(Draw());
                cards[s].Add(Draw());
                inHand[s] = true;
                said[s] = "";
                won[s] = 0;
                pending[s] = false;
            }
            Round = PokerGame.Street.PreFlop;
            Pot = stake * Seats;
            Over = Folded = Showdown = false;
            Winner = -1;
            Result = "";
            ResetStreet();
            Advance();
            TurnStep++;
            Mirror();
        }

        /// <summary>For tests: puts cards in the hands and on the board, and takes them out of the deck.</summary>
        public void Rig(IReadOnlyList<int[]> hands, IReadOnlyList<int> nextBoard)
        {
            for (int s = 0; s < hands.Count; s++)
            {
                cards[s].Clear();
                cards[s].AddRange(hands[s]);
            }
            var used = new HashSet<int>();
            foreach (var hand in cards) foreach (int c in hand) used.Add(c);
            foreach (int c in nextBoard) used.Add(c);
            deck.RemoveAll(c => used.Contains(c));
            // The next board cards come off the end of the deck, the first one last.
            for (int i = nextBoard.Count - 1; i >= 0; i--) deck.Add(nextBoard[i]);
            Mirror();
        }

        void Mirror()
        {
            for (int d = 0; d < Seats; d++)
            {
                int s = Seat(d);
                Hands[d].Clear();
                Hands[d].AddRange(cards[s]);
                In[d] = inHand[s];
                Said[d] = said[s];
                Put[d] = put[s];
            }
        }

        void ResetStreet()
        {
            Array.Clear(put, 0, put.Length);
            Array.Clear(acted, 0, acted.Length);
            streetBet = 0;
            lastRaise = 0;
            raises = 0;
            turn = 0;
        }

        // ----- what you may do -----
        int Left(int seat) => Math.Max(0, stack[seat] - paid[seat]);
        /// <summary>The most a seat's total in this round may come to: every friend still in must be able to meet it.</summary>
        int MaxTotalFor(int seat)
        {
            int most = int.MaxValue;
            for (int s = 0; s < Seats; s++)
                if (human[s] && inHand[s]) most = Math.Min(most, put[s] + Left(s));
            if (most == int.MaxValue) most = put[seat] + Left(seat);
            return most;
        }

        public int PlayerLeft => Left(me);
        public int ToCall => Over ? 0 : Math.Max(0, streetBet - put[me]);
        public int MinBet => Stake;
        public int MaxBet => Math.Min(MaxTotalFor(me), Pot);
        public int MinRaiseTo => streetBet + Math.Max(lastRaise, Stake);
        public int MaxRaiseTo => Math.Min(MaxTotalFor(me), streetBet + Pot + ToCall);
        public bool Waiting => !Over && human[me] && inHand[me] && turn == me;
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
            int pay = total - put[seat];
            if (pay <= 0) return;
            put[seat] = total;
            Pot += pay;
            if (human[seat]) paid[seat] += pay;
        }

        void Aggress(int seat, int total, string words)
        {
            Commit(seat, total);
            lastRaise = total - streetBet;
            streetBet = total;
            raises++;
            Array.Clear(acted, 0, acted.Length);
            acted[seat] = true;
            said[seat] = $"{words} ({total})";
        }

        // ----- moves: your own, and a friend's as it is told -----
        public bool Bet(int amount) => Apply(me, Act.Bet, amount);
        public bool Raise(int to) => Apply(me, Act.Raise, to);
        public void Check() => Apply(me, Act.Check, 0);
        public void Call() => Apply(me, Act.Call, 0);
        public void Fold() => Apply(me, Act.Fold, 0);

        /// <summary>The seat a friend sits in, in this machine's own numbering.</summary>
        public int ShownSeat(int seat) => Shown(seat);
        public int MySeat => me;
        /// <summary>Whose turn it is, in this machine's own numbering (for tests).</summary>
        public int TurnSeat => turn;
        /// <summary>Name of the player whose turn it is, or empty once the hand is over.</summary>
        public string TurnName => !Over && turn >= 0 && turn < Seats ? names[turn] : "";
        /// <summary>Counts each change of turn so the table UI can restart the turn timer.</summary>
        public int TurnStep { get; private set; }

        /// <summary>A seat does something. A fold may come at any time (getting up); the rest only in turn.</summary>
        public bool Apply(int seat, Act act, int amount)
        {
            if (Over || seat < 0 || seat >= Seats || !human[seat] || !inHand[seat]) return false;
            if (act == Act.Fold && turn != seat && !(seat == me && !Shared))
            {
                pending[seat] = true;
                Mirror();
                return true;
            }
            if (act == Act.Fold)
            {
                inHand[seat] = false;
                said[seat] = GameSettings.T("Pas", "Folded");
                if (seat == me) Folded = true;
                acted[seat] = true;
                FinishIfNoFriends();
                if (!Over) Advance();
                TurnStep++;
                Mirror();
                return true;
            }
            if (turn != seat) return false;
            int toCall = Math.Max(0, streetBet - put[seat]);
            int maxTotal = MaxTotalFor(seat);
            int maxBet = Math.Min(maxTotal, Pot), maxRaiseTo = Math.Min(maxTotal, streetBet + Pot + toCall);
            switch (act)
            {
                case Act.Bet:
                    if (!(streetBet == 0 && raises < MaxRaises && maxBet >= Stake)) return false;
                    Aggress(seat, Math.Max(Stake, Math.Min(maxBet, amount)), GameSettings.T(seat == You ? "Bahis açtın" : "Bahis açtı", seat == You ? "You opened" : "Opened"));
                    break;
                case Act.Raise:
                    int low = streetBet + Math.Max(lastRaise, Stake);
                    if (!(streetBet > 0 && raises < MaxRaises && maxRaiseTo >= low)) return false;
                    Aggress(seat, Math.Max(low, Math.Min(maxRaiseTo, amount)), GameSettings.T(seat == You ? "Artırdın" : "Artırdı", seat == You ? "You raised" : "Raised"));
                    break;
                case Act.Check:
                    if (toCall > 0) return false;
                    acted[seat] = true;
                    said[seat] = seat == You ? GameSettings.T("Bekledin", "You checked") : GameSettings.T("Bekledi", "Checked");
                    break;
                default:
                    if (toCall <= 0) return false;
                    Commit(seat, streetBet);
                    acted[seat] = true;
                    said[seat] = GameSettings.T(seat == You ? "Gördün" : "Gördü", seat == You ? "You called" : "Called");
                    break;
            }
            turn = (seat + 1) % Seats;
            Advance();
            TurnStep++;
            Mirror();
            return true;
        }

        /// <summary>This machine's player has left the table: the hand is over for them whatever the others do.</summary>
        public void Abandon()
        {
            if (Over) return;
            Over = true;
            Result = "";
        }

        /// <summary>The online session ended: immediately folds every remote human seat so the hand finishes cleanly offline.</summary>
        public void DropRemotes()
        {
            if (Over) return;
            bool changed = false;
            for (int s = 0; s < Seats; s++)
            {
                if (s == me || !human[s]) continue;
                pending[s] = false;
                if (!inHand[s]) continue;
                inHand[s] = false;
                acted[s] = true;
                said[s] = GameSettings.T("Pas", "Folded");
                changed = true;
            }
            Shared = false;
            if (!changed) return;
            FinishIfNoFriends();
            if (!Over) Advance();
            TurnStep++;
            Mirror();
        }

        void FinishIfNoFriends()
        {
            for (int s = 0; s < Seats; s++)
                if (human[s] && inHand[s]) return;
            // Nobody who was dealt in is left: what is in the pot stays on the table.
            Finish(inHand[me] ? "" : (Shared || Watched ? GameSettings.T("Eller pas geçti", "All hands folded") : GameSettings.T("Pas geçtin", "You folded")));
        }

        // ----- the others -----
        int CountIn()
        {
            int n = 0;
            for (int s = 0; s < Seats; s++)
                if (inHand[s]) n++;
            return n;
        }

        bool Owes(int seat) => inHand[seat] && (!acted[seat] || put[seat] < streetBet);

        void Advance()
        {
            for (int guard = 0; guard < 200 && !Over; guard++)
            {
                if (CountIn() == 1)
                {
                    int last = Array.FindIndex(inHand, x => x);
                    won[last] = Pot;
                    Winner = Shown(last);
                    string by = GameSettings.T(last == You ? "Herkes pas geçti: pot senin" : $"Herkes pas geçti: {names[last]} aldı", last == You ? "Everyone folded: the pot is yours" : $"Everyone folded: {names[last]} takes it");
                    if (!human[last]) for (int s = 0; s < Seats; s++) won[s] = 0;
                    Finish(by);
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
                if (human[seat] && pending[seat])
                {
                    pending[seat] = false;
                    inHand[seat] = false;
                    acted[seat] = true;
                    said[seat] = GameSettings.T("Pas", "Folded");
                    if (seat == me) Folded = true;
                    turn = (seat + 1) % Seats;
                    FinishIfNoFriends();
                    continue;
                }
                if (human[seat])
                {
                    // With no chips left there is nothing to decide: the cards just run out.
                    if (Left(seat) == 0 && streetBet - put[seat] <= 0) { acted[seat] = true; turn = (seat + 1) % Seats; continue; }
                    return;
                }
                BotActs(seat);
                turn = (seat + 1) % Seats;
            }
        }

        void BotActs(int seat)
        {
            int toCall = streetBet - put[seat];
            bool opening = streetBet == 0;
            int total = MaxTotalFor(seat);
            int low = opening ? Stake : MinRaiseTo;
            int high = opening ? Math.Min(total, Pot) : Math.Min(total, streetBet + Pot + toCall);
            bool canRaise = raises < MaxRaises && high >= low;
            float equity = PokerBrain.Equity(cards[seat], Board, CountIn() - 1, random);
            var choice = PokerBrain.Decide(equity, Pot, toCall, Aggression[seat], Bluffing[seat], canRaise, random);
            if (choice.Move == PokerBrain.Move.Raise && canRaise)
            {
                int share = PokerBrain.Milli(choice.Size);
                long basis = opening ? Pot : Pot + toCall;
                long milliWanted = (opening ? 0L : streetBet * 1000L) + basis * share;
                int to = (int)(((milliWanted + 2500L) / 5000L) * 5L);
                Aggress(seat, Math.Max(low, Math.Min(high, to)), GameSettings.T(opening ? "Bahis açtı" : "Artırdı", opening ? "Opened" : "Raised"));
            }
            else if (choice.Move == PokerBrain.Move.Fold && toCall > 0)
            {
                inHand[seat] = false;
                acted[seat] = true;
                said[seat] = GameSettings.T("Pas", "Folded");
            }
            else
            {
                if (toCall > 0) { Commit(seat, streetBet); said[seat] = GameSettings.T("Gördü", "Called"); }
                else said[seat] = GameSettings.T("Bekledi", "Checked");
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
            int dealt = Round == PokerGame.Street.Flop ? 3 : 1;
            for (int i = 0; i < dealt; i++) Board.Add(Draw());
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
                if (!inHand[s]) continue;
                var all = new List<int>(Board) { cards[s][0], cards[s][1] };
                scores[s] = PokerHand.Evaluate(all);
                if (scores[s] > best) { best = scores[s]; winners = 1; }
                else if (scores[s] == best) winners++;
            }
            string name = PokerHand.Names[PokerHand.Category(best)];
            int first = -1;
            bool mine = false;
            for (int s = 0; s < Seats; s++)
            {
                won[s] = 0;
                if (!inHand[s] || scores[s] != best) continue;
                if (first < 0) first = s;
                if (human[s]) won[s] = Pot / winners;
                if (s == You) mine = true;
            }
            Winner = mine ? 0 : Shown(first);
            if (mine) Finish(GameSettings.T(winners > 1 ? $"Berabere ({name}): pot bölündü" : $"{name} ile kazandın", winners > 1 ? $"Tie ({name}): pot split" : $"You win with {name}"));
            else Finish(GameSettings.T($"{names[first]} kazandı: {name}", $"{names[first]} wins: {name}"));
        }

        void Finish(string result)
        {
            Result = result;
            Over = true;
        }
    }
}
