using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The panel along the bottom of the screen at a casino table or at the cashier. The
    /// table itself stays in view above it. Everything is play money.
    /// </summary>
    [RequireComponent(typeof(InteractionSystem))]
    public class CasinoMenu : MonoBehaviour
    {
        const float PanelHeight = 292f, PanelWidth = 1180f;
        static readonly int[] Stakes = { 10, 20, 50, 100 };
        // Drinks are on the house, as they are in a casino.
        static readonly (string name, Emote emote)[] Drinks =
        {
            ("Bira", Emote.Beer), ("Sıcak şarap", Emote.HotDrink), ("Rakiya", Emote.Beer), ("Limonata", Emote.Beer)
        };

        /// <summary>What the waiter's list says, one button for each drink.</summary>
        public static readonly string[] DrinkLabels = System.Array.ConvertAll(Drinks, d => d.name + "\nücretsiz");

        static readonly string[] StakeLabels = System.Array.ConvertAll(Stakes, s => s.ToString());
        static readonly int[] Amounts = { 100, 250, 500 };          // and a last button for everything
        static readonly string[] AmountLabels = { "100", "250", "500", "Hepsi" };

        static readonly (string label, CasinoGames.Bet bet)[] Bets =
        {
            ("Kırmızı 2x", CasinoGames.Bet.Red), ("Siyah 2x", CasinoGames.Bet.Black), ("Çift 2x", CasinoGames.Bet.Even),
            ("Tek 2x", CasinoGames.Bet.Odd), ("Sıfır 36x", CasinoGames.Bet.Zero)
        };

        readonly UiKit ui = new();
        InteractionSystem system;
        System.Random random;
        Blackjack blackjack;
        PokerGame poker;
        GUIStyle button;
        int stake = 20;
        bool drinks;
        float shownChips;
        string outcome = "";
        CasinoStation played;           // the table the last action was at

        // A win is handed over only once the table has finished showing it.
        CasinoStation owedAt;
        int owed;
        string owedWords;
        System.Action settle;

        // Words that are drawn every frame but change only now and then.
        CachedText<(int chips, int coins)> money;
        CachedText<int> machineTitle, machineRule, needText, cashOutText, betText, callText, potText, openText;
        string blackjackHidden = "", blackjackOpen = "", pokerLine = "";

        void Awake()
        {
            useGUILayout = false;
            system = GetComponent<InteractionSystem>();
            random = new System.Random();
            blackjack = new Blackjack(random);
            poker = new PokerGame(random);
        }

        void Start() => shownChips = Wallet.Chips;

        bool Waiting => owedAt || settle != null;

        public int Stake { get => stake; set => stake = value; }
        public string Outcome => outcome;
        public Blackjack Blackjack => blackjack;
        public PokerGame Poker => poker;
        /// <summary>True while a stake is on a table: a hand being played, or a win not yet handed over.</summary>
        public bool StakeInPlay => Waiting || !blackjack.Over || !poker.Over;

        /// <summary>True when the table can take a new bet.</summary>
        public bool Ready => !Waiting && (!CasinoStation.Active || !CasinoStation.Active.Busy) && blackjack.Over && poker.Over;

        // ----- what the buttons do -----
        public bool SpinSlot()
        {
            if (CasinoStation.Active is not SlotStation station || !Ready || !Wallet.SpendChips(stake)) return false;
            played = station;
            var reels = station.Machine.Spin(random);
            int paid = station.Machine.Payout(reels, stake);
            station.Spin(reels, paid);
            outcome = "";
            Owe(station, paid, paid > 0 ? $"Kazandın: {paid}!" : "Bu sefer olmadı");
            return true;
        }

        public bool SpinRoulette(CasinoGames.Bet bet)
        {
            if (CasinoStation.Active is not RouletteStation station || !Ready || !Wallet.SpendChips(stake)) return false;
            played = station;
            int number = random.Next(37);
            int paid = CasinoGames.RoulettePayout(bet, number, stake);
            station.Spin(number, paid, bet, stake);
            if (station.floor) station.floor.Gesture(0);
            string colour = number == 0 ? "yeşil" : CasinoGames.IsRed(number) ? "kırmızı" : "siyah";
            outcome = "Top dönüyor...";
            Owe(station, paid, $"{number} {colour}  —  " + (paid > 0 ? $"kazandın: {paid}" : "kasa aldı"));
            return true;
        }

        public bool DealBlackjack()
        {
            if (CasinoStation.Active is not CardStation { game: CasinoGame.Blackjack } table || !Ready || !Wallet.SpendChips(stake)) return false;
            played = table;
            table.Clear();
            blackjack.Deal(stake);
            outcome = "";
            table.Chips(0, stake);
            ShowBlackjack(table);
            return true;
        }

        public void BlackjackMove(bool hit)
        {
            if (blackjack.Over || CasinoStation.Active is not CardStation { game: CasinoGame.Blackjack } table) return;
            if (hit) blackjack.Hit();
            else blackjack.Stand();
            ShowBlackjack(table);
        }

        public bool DealPoker()
        {
            if (CasinoStation.Active is not CardStation { game: CasinoGame.Poker } table || !Ready
                || Wallet.Chips < PokerGame.MostExposure(stake)) return false;
            played = table;
            table.Clear();
            poker.Deal(stake);
            outcome = "";
            if (table.floor) table.floor.Gesture(1);
            ShowPoker(table, 0);
            return true;
        }

        public enum PokerAction { Fold, Check, Bet, Call }

        public void PokerMove(PokerAction action)
        {
            if (poker.Over || CasinoStation.Active is not CardStation { game: CasinoGame.Poker } table) return;
            int before = poker.PlayerPaid;
            if (action == PokerAction.Fold) poker.Fold();
            else if (action == PokerAction.Check) poker.Check();
            else if (action == PokerAction.Bet) poker.Bet();
            else poker.Call();
            ShowPoker(table, before);
        }

        /// <summary>Has the waiter bring one of the drinks on the list (0..3) to your seat. It is free.</summary>
        public bool OrderDrink(int which)
        {
            var station = CasinoStation.Active;
            if (!station || !station.floor || which < 0 || which >= Drinks.Length) return false;
            var (name, emote) = Drinks[which];
            return Order(station.floor, name, emote);
        }

        /// <summary>
        /// Changing mountain (or quitting) with a stake on a table: what has been won is still
        /// paid, and a blackjack hand is settled as it stands. The chips are cashed out on arrival.
        /// </summary>
        void OnDisable()
        {
            if (blackjack == null) return;
            if (!blackjack.Over)
            {
                blackjack.Stand();
                Wallet.WinChips(blackjack.Payout);
            }
            Wallet.WinChips(owed);
            owed = 0;
            owedAt = null;
            owedWords = null;
            settle = null;
            Wallet.Save();
        }

        void Update()
        {
            shownChips = Mathf.MoveTowards(shownChips, Wallet.Chips, Mathf.Max(40f, Mathf.Abs(Wallet.Chips - shownChips) * 2.5f) * Time.deltaTime);
            if (Waiting && (!owedAt || !owedAt.Busy)) PayOut();
            // A hand left on the table is settled as it stands.
            if (played && CasinoStation.Active != played)
            {
                if (played.game == CasinoGame.Blackjack && !blackjack.Over) { blackjack.Stand(); ShowBlackjack((CardStation)played); }
                if (played.game == CasinoGame.Poker && !poker.Over)
                {
                    int already = poker.PlayerPaid;          // leaving the hand costs nothing more
                    poker.Fold();
                    ShowPoker((CardStation)played, already);
                }
                played = null;
                outcome = "";
                drinks = false;
            }
        }

        void PayOut()
        {
            Wallet.WinChips(owed);
            // Won after you had already walked out: it goes straight into your wallet.
            var floor = owedAt ? owedAt.floor : null;
            if (floor && floor.room && !floor.room.Contains(system.rider.transform.position, 0.3f)) Wallet.CashOut();
            if (!string.IsNullOrEmpty(owedWords)) outcome = owedWords;
            settle?.Invoke();
            owed = 0;
            owedAt = null;
            owedWords = null;
            settle = null;
        }

        void Owe(CasinoStation at, int amount, string words, System.Action then = null)
        {
            if (Waiting) PayOut();
            owedAt = at;
            owed = amount;
            owedWords = words;
            settle = then;
        }

        bool Button(Rect rect, string text, bool enabled = true, bool chosen = false, int size = 22)
        {
            button ??= new GUIStyle { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            button.fontSize = size;
            bool over = enabled && rect.Contains(Event.current.mousePosition);
            ui.Panel(rect, chosen || over ? UiKit.Accent : !enabled ? new Color(0.3f, 0.32f, 0.38f, 0.65f) : new Color(0.18f, 0.24f, 0.36f, 0.96f));
            button.normal.textColor = chosen || over ? new Color(0.1f, 0.05f, 0f) : enabled ? Color.white : new Color(1f, 1f, 1f, 0.55f);
            GUI.Label(rect, text, button);
            return enabled && GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }

        void OnGUI()
        {
            if (system.Open != InteractionSystem.Screen_.Casino || MapView.IsOpen || !UiKit.Wanted(Event.current.type)) return;
            var station = CasinoStation.Active;
            var counter = system.Counter;
            if (!station && !counter) return;
            GUI.depth = -5;
            // On a narrow screen the whole panel is drawn smaller, so nothing is cut off.
            ui.Begin(PanelWidth + 30f);
            var card = new Rect(ui.Width * 0.5f - PanelWidth * 0.5f, ui.Height - PanelHeight - 18f, PanelWidth, PanelHeight);
            ui.Panel(card, new Color(0.03f, 0.05f, 0.1f, 0.88f));

            if (station is SlotStation slot && machineTitle.Stale(slot.machine))
                machineTitle.Text = $"{slot.Machine.Name}  •  {slot.Machine.Style}";
            string title = !station ? "Kasa" : station.game switch
            {
                CasinoGame.Slot => machineTitle.Text,
                CasinoGame.Roulette => "Rulet", CasinoGame.Blackjack => "Blackjack (21)", _ => "Poker (Texas Hold'em)"
            };
            ui.Label(new Rect(card.x + 30, card.y + 10, 640, 40), title, 29, Color.white, TextAnchor.MiddleLeft, true);
            var held = (Mathf.RoundToInt(shownChips), Wallet.Coins);
            if (money.Stale(held)) money.Text = $"Fiş: {held.Item1:N0}     Cüzdan: {held.Item2:N0}";
            ui.Label(new Rect(card.xMax - 520, card.y + 10, 490, 40), money.Text, 25, UiKit.Accent, TextAnchor.MiddleRight, true);
            var body = new Rect(card.x + 30, card.y + 58, card.width - 60, card.height - 124);

            if (!station) Cashier(body, counter);
            else
            {
                bool idle = !Waiting && !station.Busy && blackjack.Over && poker.Over;
                ui.Label(new Rect(body.x, body.y, 90, 40), "Bahis:", 23, Color.white, TextAnchor.MiddleLeft, true);
                for (int i = 0; i < Stakes.Length; i++)
                    if (Button(new Rect(body.x + 90 + i * 84, body.y, 76, 40), StakeLabels[i], idle || stake == Stakes[i], stake == Stakes[i]))
                        stake = Stakes[i];
                var play = new Rect(body.x, body.y + 52, body.width, body.height - 52);
                switch (station.game)
                {
                    case CasinoGame.Slot: Slot(play, (SlotStation)station, idle); break;
                    case CasinoGame.Roulette: Roulette(play, (RouletteStation)station, idle); break;
                    case CasinoGame.Blackjack: BlackjackRow(play, (CardStation)station); break;
                    default: PokerRow(play, (CardStation)station); break;
                }
                int needed = station.game == CasinoGame.Poker ? PokerGame.MostExposure(stake) : stake;
                if (idle && Wallet.Chips < needed)
                {
                    if (needText.Stale(needed)) needText.Text = $"En az {needed} fiş gerekir: girişteki kasadan fiş al.";
                    ui.Label(new Rect(body.x + 450, body.y, 700, 40), needText.Text, 21, UiKit.Soft);
                }
            }
            Footer(new Rect(card.x + 30, card.yMax - 58, card.width - 60, 44), station);
        }

        void Footer(Rect row, CasinoStation station)
        {
            if (station)
            {
                var floor = station.floor;
                bool free = floor && floor.Waiter == CasinoFloor.Errand.Waiting;
                if (drinks)
                {
                    for (int i = 0; i < Drinks.Length; i++)
                    {
                        // Two lines on each button, so in smaller lettering.
                        if (!Button(new Rect(row.x + i * 200, row.y, 190, row.height), DrinkLabels[i], free, size: 17)) continue;
                        OrderDrink(i);
                        drinks = false;
                    }
                    if (Button(new Rect(row.x + Drinks.Length * 200, row.y, 90, row.height), "Geri")) drinks = false;
                }
                else if (Button(new Rect(row.x, row.y, 300, row.height), free ? "Ücretsiz içki söyle" : "Garson yolda...", free)) drinks = true;
                // F and Esc close the panel but leave you at the table; Boşluk then gets up.
                if (!drinks) ui.Label(new Rect(row.x + 320, row.y, row.width - 540, row.height), "F / Esc: paneli kapat", 20, UiKit.Soft, TextAnchor.MiddleCenter);
                if (Button(new Rect(row.xMax - 190, row.y, 190, row.height), "Kalk")) system.rider.StandUp();
            }
            else if (Button(new Rect(row.xMax - 190, row.y, 190, row.height), "Kapat (F / Esc)")) system.Show(InteractionSystem.Screen_.None);
        }

        bool Order(CasinoFloor floor, string name, Emote emote)
        {
            var rider = system.rider;
            if (!floor.CallWaiter(rider.transform.position, rider.Heading, () =>
                {
                    if (!floor.room || !floor.room.Contains(rider.transform.position)) return;
                    rider.StartEmote(emote);
                    system.Say($"{name} geldi. Afiyet olsun!");
                })) return false;
            system.Say($"{name} sipariş edildi  (ücretsiz)");
            return true;
        }

        void Cashier(Rect body, CashierStation counter)
        {
            bool free = !counter.Busy;
            ui.Label(new Rect(body.x, body.y, 400, 44), "Fiş al (cüzdandan)", 24, Color.white, TextAnchor.MiddleLeft, true);
            int coins = Wallet.Coins, chips = Wallet.Chips;
            for (int i = 0; i < AmountLabels.Length; i++)
            {
                int amount = i < Amounts.Length ? Amounts[i] : coins;
                if (Button(new Rect(body.x + i * 190, body.y + 48, 180, 52), AmountLabels[i], free && amount > 0 && coins >= amount) && Wallet.CashIn(amount))
                    counter.Exchange(amount, true);
            }
            if (cashOutText.Stale(chips)) cashOutText.Text = $"Fişleri bozdur  (+{chips:N0})";
            if (Button(new Rect(body.xMax - 330, body.y + 48, 330, 52), cashOutText.Text, free && chips > 0))
            {
                int amount = Wallet.CashOut();
                counter.Exchange(amount, false);
                system.Say($"{amount:N0} kar parası cüzdanına döndü");
            }
            ui.Label(new Rect(body.x, body.y + 112, body.width, 36), "Yalnızca oyun parası: gerçek parayla alınmaz ve paraya çevrilmez.", 19, UiKit.Soft, TextAnchor.MiddleCenter);
        }

        void Result(Rect area, string words)
        {
            if (words.Length > 0) ui.Label(new Rect(area.x + 330, area.y, area.width - 330, 40), words, 25, UiKit.Accent, TextAnchor.MiddleLeft, true);
        }

        void Slot(Rect area, SlotStation station, bool idle)
        {
            var machine = station.Machine;
            if (Button(new Rect(area.x, area.y, 300, 62), station.Busy ? "Dönüyor..." : "ÇEVİR", idle && Wallet.Chips >= stake)) SpinSlot();
            Result(new Rect(area.x, area.y + 10, area.width, 40), outcome);
            if (machineRule.Stale(station.machine))
                machineRule.Text = $"Üç aynı: {machine.Lowest}x – {machine.Top}x" + (machine.PairPay > 0 ? $"   •   İki {machine.Symbols[0]}: bahsin geri" : "");
            ui.Label(new Rect(area.x, area.y + 70, area.width, 32), machineRule.Text, 20, UiKit.Soft);
        }

        void Roulette(Rect area, RouletteStation station, bool idle)
        {
            for (int i = 0; i < Bets.Length; i++)
                if (Button(new Rect(area.x + i * 226, area.y, 214, 56), Bets[i].label, idle && Wallet.Chips >= stake)) SpinRoulette(Bets[i].bet);
            if (outcome.Length > 0) ui.Label(new Rect(area.x, area.y + 68, area.width, 36), outcome, 26, UiKit.Accent, TextAnchor.MiddleCenter, true);
        }

        // ----- blackjack -----
        static string Hand(IReadOnlyList<int> hand, bool hideSecond)
        {
            var parts = new List<string>();
            for (int i = 0; i < hand.Count; i++) parts.Add(hideSecond && i == 1 ? "?" : CasinoGames.CardName(hand[i]));
            return string.Join("  ", parts);
        }

        /// <summary>A blackjack card (1..13) as one of the 52 on the table, with a suit that stays put.</summary>
        static int TableCard(int card, int hand, int place) => ((hand * 5 + place * 3 + card) % 4) * 13 + (card == 1 ? 12 : card - 2);

        void ShowBlackjack(CardStation table)
        {
            for (int i = 0; i < blackjack.Player.Count; i++) table.Put(0, i, blackjack.Player.Count, TableCard(blackjack.Player[i], 0, i), true);
            for (int i = 0; i < blackjack.Dealer.Count; i++) table.Put(1, i, blackjack.Dealer.Count, TableCard(blackjack.Dealer[i], 1, i), blackjack.Over || i != 1);
            if (table.floor) table.floor.Gesture(1);
            // The dealer's second card stays secret until the table has shown the end of the hand.
            string mine = $"Sen: {Hand(blackjack.Player, false)}  = {CasinoGames.HandValue(blackjack.Player)}          Kasa: ";
            blackjackHidden = mine + Hand(blackjack.Dealer, true);
            blackjackOpen = blackjack.Over ? $"{mine}{Hand(blackjack.Dealer, false)}  = {CasinoGames.HandValue(blackjack.Dealer)}" : blackjackHidden;
            if (!blackjack.Over) return;
            var at = table;
            int paid = blackjack.Payout;
            Owe(table, paid, blackjack.Result + (paid > 0 ? $"  (+{paid})" : ""),
                () => at.Collect(0, paid > 0 ? at.hands[0].position : at.shoe.position));      // yours again, or the house's
        }

        void BlackjackRow(Rect area, CardStation table)
        {
            if (blackjack.Over)
            {
                if (Button(new Rect(area.x, area.y, 300, 56), "KART DAĞIT", Ready && Wallet.Chips >= stake)) DealBlackjack();
                Result(new Rect(area.x, area.y + 8, area.width, 40), outcome);
            }
            else
            {
                if (Button(new Rect(area.x, area.y, 220, 56), "KART İSTE", !table.Busy)) BlackjackMove(true);
                else if (Button(new Rect(area.x + 232, area.y, 220, 56), "DUR", !table.Busy)) BlackjackMove(false);
            }
            if (blackjack.Player.Count == 0) return;
            bool open = blackjack.Over && !Waiting;
            ui.Label(new Rect(area.x, area.y + 68, area.width, 36), open ? blackjackOpen : blackjackHidden, 24, Color.white);
        }

        // ----- poker -----
        void ShowPoker(CardStation table, int paidBefore)
        {
            Wallet.SpendChips(poker.PlayerPaid - paidBefore);
            for (int s = 0; s < PokerGame.Seats; s++)
                for (int i = 0; i < 2; i++)
                    table.Put(s, i, 2, poker.Hands[s][i], s == 0 || (poker.Showdown && poker.In[s]), 0.158f);
            for (int i = 0; i < poker.Board.Count; i++) table.Put(PokerGame.Seats, i, 5, poker.Board[i], true, 0.162f);
            table.Chips(0, poker.Pot);
            pokerLine = PokerWords();
            if (!poker.Over) return;
            var at = table;
            bool won = poker.Payout > 0;
            // Otherwise the pot slides to the winning opponent (or whoever stayed in the hand).
            int taker = poker.Winner > 0 ? poker.Winner : 2;
            if (poker.Winner <= 0)
                for (int s = PokerGame.Seats - 1; s > 0; s--)
                    if (poker.In[s]) taker = s;
            Owe(table, poker.Payout, poker.Result + (won ? $"  (+{poker.Payout})" : ""),
                () => at.Collect(0, won ? at.hands[0].position : at.hands[taker].position));
        }

        /// <summary>Your hand so far and what the others last did.</summary>
        string PokerWords()
        {
            var words = new List<string>();
            for (int s = 1; s < PokerGame.Seats; s++) words.Add($"{PokerGame.SeatNames[s]}: {poker.Said[s]}");
            var mine = new List<int>(poker.Board) { poker.Hands[0][0], poker.Hands[0][1] };
            if (poker.Board.Count >= 3) words.Insert(0, $"Elin: {PokerHand.Names[PokerHand.Category(PokerHand.Evaluate(mine))]}");
            return string.Join("      ", words);
        }

        void PokerRow(Rect area, CardStation table)
        {
            if (poker.Over)
            {
                bool can = Ready && Wallet.Chips >= PokerGame.MostExposure(stake);
                if (Button(new Rect(area.x, area.y, 300, 56), "KART DAĞIT", can)) DealPoker();
                if (outcome.Length > 0) Result(new Rect(area.x, area.y + 8, area.width, 40), outcome);
                else
                {
                    if (openText.Stale(stake)) openText.Text = $"El açmak için en az {PokerGame.MostExposure(stake)} fiş gerekir.";
                    ui.Label(new Rect(area.x + 330, area.y + 8, 800, 40), openText.Text, 20, UiKit.Soft);
                }
            }
            else
            {
                bool ready = !table.Busy;
                if (Button(new Rect(area.x, area.y, 150, 56), "PAS", ready)) PokerMove(PokerAction.Fold);
                else if (poker.ToCall > 0)
                {
                    if (callText.Stale(poker.ToCall)) callText.Text = $"GÖR  ({poker.ToCall})";
                    if (Button(new Rect(area.x + 162, area.y, 230, 56), callText.Text, ready)) PokerMove(PokerAction.Call);
                }
                else
                {
                    if (Button(new Rect(area.x + 162, area.y, 170, 56), "BEKLE", ready)) PokerMove(PokerAction.Check);
                    else
                    {
                        if (betText.Stale(poker.Stake)) betText.Text = $"BAHİS  ({poker.Stake})";
                        if (Button(new Rect(area.x + 344, area.y, 230, 56), betText.Text, ready)) PokerMove(PokerAction.Bet);
                    }
                }
                if (potText.Stale(poker.Pot)) potText.Text = $"Pot: {poker.Pot}";
                ui.Label(new Rect(area.x + 600, area.y + 8, 500, 40), potText.Text, 26, UiKit.Accent, TextAnchor.MiddleLeft, true);
            }
            if (poker.Hands[0].Count == 0) return;
            ui.Label(new Rect(area.x, area.y + 68, area.width, 36), pokerLine, 23, Color.white);
        }
    }
}
