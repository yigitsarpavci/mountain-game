using System;
using System.Collections.Generic;

namespace Mountain
{
    /// <summary>
    /// One slot machine: five symbols, how often each comes up, and what three alike pay
    /// (times the stake). Some also give the stake back for exactly two of the first symbol.
    /// </summary>
    public class SlotMachine
    {
        readonly string nameTr, nameEn, styleTr, styleEn;
        readonly string[] symbolsTr, symbolsEn;
        public string Name => GameSettings.T(nameTr, nameEn);
        public string Style => GameSettings.T(styleTr, styleEn);
        public string[] Symbols => GameSettings.Lang == GameSettings.Language.English ? symbolsEn : symbolsTr;
        /// <summary>The Turkish name and symbols (what the casino builder bakes into the map).</summary>
        public string NameTr => nameTr;
        public string[] SymbolsTr => symbolsTr;
        public readonly int PairPay;
        readonly int[] weights, triple;

        SlotMachine(string name, string nameEn, string style, string styleEn, string[] symbols, string[] symbolsEn, int[] weights, int[] triple, int pairPay)
        {
            nameTr = name; this.nameEn = nameEn; styleTr = style; this.styleEn = styleEn;
            symbolsTr = symbols; this.symbolsEn = symbolsEn; PairPay = pairPay;
            this.weights = weights; this.triple = triple;
        }

        public static readonly SlotMachine[] All =
        {
            new("Ayı Altını", "Bear Gold", "klasik", "classic", new[] { "KİRAZ", "ÇAN", "KAYAK", "AYI", "7" }, new[] { "CHERRY", "BELL", "SKI", "BEAR", "7" },
                new[] { 36, 27, 19, 12, 6 }, new[] { 5, 10, 22, 55, 150 }, 1),
            new("Meyve Bahçesi", "Fruit Orchard", "sık ve küçük kazanç", "frequent small wins", new[] { "KİRAZ", "LİMON", "ERİK", "KARPUZ", "YILDIZ" }, new[] { "CHERRY", "LEMON", "PLUM", "MELON", "STAR" },
                new[] { 40, 28, 18, 10, 4 }, new[] { 4, 10, 20, 40, 150 }, 1),
            new("Kar Fırtınası", "Snowstorm", "seyrek ama dolgun", "rare but rich", new[] { "KAR", "ÇAM", "ZİRVE", "KURT", "ÇIĞ" }, new[] { "SNOW", "PINE", "PEAK", "WOLF", "AVALANCHE" },
                new[] { 34, 28, 20, 12, 6 }, new[] { 7, 12, 26, 80, 250 }, 0),
            new("Yeti Hazinesi", "Yeti Treasure", "büyük ikramiye", "big jackpot", new[] { "İZ", "BUZ", "FENER", "SANDIK", "YETİ" }, new[] { "TRACK", "ICE", "LANTERN", "CHEST", "YETI" },
                new[] { 35, 29, 20, 12, 4 }, new[] { 6, 12, 27, 75, 900 }, 0)
        };

        public int Top => triple[triple.Length - 1];
        public int Lowest => triple[0];

        int Pick(Random random)
        {
            int total = 0;
            foreach (int w in weights) total += w;
            int roll = random.Next(total);
            for (int i = 0; ; i++)
            {
                if (roll < weights[i]) return i;
                roll -= weights[i];
            }
        }

        public int[] Spin(Random random) => new[] { Pick(random), Pick(random), Pick(random) };

        /// <summary>What a spin pays back, stake included.</summary>
        public int Payout(int[] reels, int stake)
        {
            if (reels[0] == reels[1] && reels[1] == reels[2]) return stake * triple[reels[0]];
            int first = 0;
            foreach (int r in reels) first += r == 0 ? 1 : 0;
            return first == 2 ? stake * PairPay : 0;
        }

        /// <summary>The share of stakes the machine returns in the long run.</summary>
        public double Return()
        {
            double total = 0;
            foreach (int w in weights) total += w;
            double value = 0;
            for (int a = 0; a < 5; a++)
            for (int b = 0; b < 5; b++)
            for (int c = 0; c < 5; c++)
                value += weights[a] / total * weights[b] / total * weights[c] / total * Payout(new[] { a, b, c }, 1);
            return value;
        }
    }

    /// <summary>
    /// The casino's games, with play money only. Pure rules with no scene, so the odds can
    /// be tested. Nothing here can be bought with, or turned into, real money.
    /// </summary>
    public static class CasinoGames
    {
        // ----- roulette: one zero -----
        public enum Bet { Red, Black, Even, Odd, Zero }

        static readonly HashSet<int> Reds = new() { 1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36 };

        public static bool IsRed(int number) => Reds.Contains(number);

        public static int RoulettePayout(Bet bet, int number, int stake) => bet switch
        {
            Bet.Zero => number == 0 ? stake * 36 : 0,
            Bet.Red => number != 0 && IsRed(number) ? stake * 2 : 0,
            Bet.Black => number != 0 && !IsRed(number) ? stake * 2 : 0,
            Bet.Even => number != 0 && number % 2 == 0 ? stake * 2 : 0,
            _ => number % 2 == 1 ? stake * 2 : 0
        };

        // ----- blackjack -----
        /// <summary>Cards are 1 (ace) to 13 (king).</summary>
        public static int HandValue(IReadOnlyList<int> hand)
        {
            int total = 0, aces = 0;
            foreach (int card in hand)
            {
                total += Math.Min(card, 10);
                if (card == 1) aces++;
            }
            // One ace may count eleven if that doesn't go over.
            if (aces > 0 && total + 10 <= 21) total += 10;
            return total;
        }

        public static string CardName(int card) => card switch { 1 => "A", 11 => "J", 12 => "Q", 13 => "K", _ => card.ToString() };
    }

    /// <summary>One hand of blackjack from the deal to the payout.</summary>
    public class Blackjack
    {
        readonly Random random;

        public readonly List<int> Player = new(), Dealer = new();
        public int Stake { get; private set; }
        public bool Over { get; private set; } = true;
        public int Payout { get; private set; }
        public string Result { get; private set; } = "";

        public Blackjack(Random random) => this.random = random;

        int Draw() => random.Next(1, 14);

        public void Deal(int stake)
        {
            Stake = stake;
            Player.Clear();
            Dealer.Clear();
            Player.Add(Draw()); Dealer.Add(Draw()); Player.Add(Draw()); Dealer.Add(Draw());
            Over = false;
            Payout = 0;
            Result = "";
            if (CasinoGames.HandValue(Player) == 21) Stand();
        }

        public void Hit()
        {
            if (Over) return;
            Player.Add(Draw());
            if (CasinoGames.HandValue(Player) > 21) Finish(0, GameSettings.T("21 aşıldı", "Bust"));
            else if (CasinoGames.HandValue(Player) == 21) Stand();
        }

        public void Stand()
        {
            if (Over) return;
            while (CasinoGames.HandValue(Dealer) < 17) Dealer.Add(Draw());
            int mine = CasinoGames.HandValue(Player), theirs = CasinoGames.HandValue(Dealer);
            bool natural = mine == 21 && Player.Count == 2;
            bool dealerNatural = theirs == 21 && Dealer.Count == 2;
            if (natural && !dealerNatural) Finish(Stake * 5 / 2, "Blackjack!");
            else if (theirs > 21 || mine > theirs) Finish(Stake * 2, GameSettings.T("Kazandın", "You win"));
            else if (mine == theirs && natural == dealerNatural) Finish(Stake, GameSettings.T("Berabere", "Push"));
            else Finish(0, GameSettings.T("Kasa kazandı", "Dealer wins"));
        }

        void Finish(int payout, string result)
        {
            Payout = payout;
            Result = result;
            Over = true;
        }
    }
}
