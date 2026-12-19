using System;

namespace Mountain
{
    public enum RouletteKind { Straight, Red, Black, Even, Odd, Low, High, Dozen, Column }

    /// <summary>
    /// One bet on the roulette cloth: a single number (0..36), a colour, odd or even, the
    /// low or high half, one of the three dozens or one of the three columns.
    /// </summary>
    public readonly struct RouletteBet : IEquatable<RouletteBet>
    {
        public readonly RouletteKind Kind;
        /// <summary>The number for a straight bet; 0..2 for a dozen or a column; otherwise 0.</summary>
        public readonly int Index;

        public RouletteBet(RouletteKind kind, int index = 0)
        {
            Kind = kind;
            Index = index;
        }

        public static RouletteBet Straight(int number) => new(RouletteKind.Straight, number);
        public static RouletteBet Dozen(int which) => new(RouletteKind.Dozen, which);
        public static RouletteBet Column(int which) => new(RouletteKind.Column, which);

        /// <summary>The same for each bet that has no number: Red, Black, Even, Odd, Low, High.</summary>
        public static RouletteBet Of(RouletteKind kind) => new(kind);

        /// <summary>Times the stake paid back (the stake included) when it wins.</summary>
        public int Multiplier => Kind switch
        {
            RouletteKind.Straight => 36,
            RouletteKind.Dozen or RouletteKind.Column => 3,
            _ => 2
        };

        public bool Wins(int number)
        {
            if (number < 0 || number > 36) return false;
            switch (Kind)
            {
                case RouletteKind.Straight: return number == Index;
                case RouletteKind.Red: return number != 0 && CasinoGames.IsRed(number);
                case RouletteKind.Black: return number != 0 && !CasinoGames.IsRed(number);
                case RouletteKind.Even: return number != 0 && number % 2 == 0;
                case RouletteKind.Odd: return number % 2 == 1;
                case RouletteKind.Low: return number >= 1 && number <= 18;
                case RouletteKind.High: return number >= 19;
                case RouletteKind.Dozen: return number != 0 && (number - 1) / 12 == Index;
                default: return number != 0 && (number - 1) % 3 == Index;       // column 0 holds 1, 4, 7 ...
            }
        }

        public string Label => Kind switch
        {
            RouletteKind.Straight => $"{Index}",
            RouletteKind.Red => GameSettings.T("Kırmızı", "Red"),
            RouletteKind.Black => GameSettings.T("Siyah", "Black"),
            RouletteKind.Even => GameSettings.T("Çift", "Even"),
            RouletteKind.Odd => GameSettings.T("Tek", "Odd"),
            RouletteKind.Low => "1-18",
            RouletteKind.High => "19-36",
            RouletteKind.Dozen => GameSettings.T($"{Index + 1}. düzine", $"Dozen {Index + 1}"),
            _ => GameSettings.T($"{Index + 1}. sütun", $"Column {Index + 1}")
        };

        /// <summary>Which place on the cloth holds the stake: see CasinoRules.SpotCount.</summary>
        public int Spot => Kind switch
        {
            RouletteKind.Straight => Index,
            RouletteKind.Dozen => 37 + Index,
            RouletteKind.Column => 40 + Index,
            RouletteKind.Low => 43,
            RouletteKind.Even => 44,
            RouletteKind.Red => 45,
            RouletteKind.Black => 46,
            RouletteKind.Odd => 47,
            _ => 48
        };

        public bool Equals(RouletteBet other) => Kind == other.Kind && Index == other.Index;
        public override bool Equals(object obj) => obj is RouletteBet other && Equals(other);
        public override int GetHashCode() => (int)Kind * 64 + Index;
    }

    /// <summary>
    /// The casino's rules that do not need a scene: roulette bets and what they pay, the
    /// blackjack and poker arithmetic. All of it is play money.
    /// </summary>
    public static class CasinoRules
    {
        /// <summary>How many places on the roulette cloth hold a stake: 37 numbers, 3 dozens, 3 columns, 6 outside bets.</summary>
        public const int SpotCount = 49;

        /// <summary>What a spin pays on a bet (stake included), or 0.</summary>
        public static int RoulettePayout(RouletteBet bet, int number, int stake) => bet.Wins(number) ? stake * bet.Multiplier : 0;

        /// <summary>The bets that are not a single number, in the order the panel lists them.</summary>
        public static readonly RouletteBet[] Outside =
        {
            RouletteBet.Of(RouletteKind.Red), RouletteBet.Of(RouletteKind.Black), RouletteBet.Of(RouletteKind.Odd),
            RouletteBet.Of(RouletteKind.Even), RouletteBet.Of(RouletteKind.Low), RouletteBet.Of(RouletteKind.High),
            RouletteBet.Dozen(0), RouletteBet.Dozen(1), RouletteBet.Dozen(2),
            RouletteBet.Column(0), RouletteBet.Column(1), RouletteBet.Column(2)
        };

        public static string RouletteWords(int number)
        {
            string colour = number == 0 ? GameSettings.T("yeşil", "green") : CasinoGames.IsRed(number) ? GameSettings.T("kırmızı", "red") : GameSettings.T("siyah", "black");
            return $"{number} {colour}";
        }

        // ----- blackjack -----
        /// <summary>Ten, jack, queen and king all count ten: two cards of the same count may be split.</summary>
        public static int CardCount(int card) => Math.Min(card, 10);

        public static bool IsPair(int a, int b) => CardCount(a) == CardCount(b);

        /// <summary>What insurance costs: half the stake. It pays 2 to 1 when the dealer has blackjack.</summary>
        public static int InsuranceCost(int stake) => stake / 2;
    }
}
