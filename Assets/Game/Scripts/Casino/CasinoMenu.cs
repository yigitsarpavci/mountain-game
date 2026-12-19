using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The panel along the bottom of the screen at a casino table or at the cashier. The
    /// table itself stays in view above it. Everything is play money.
    /// </summary>
    [RequireComponent(typeof(InteractionSystem))]
    public partial class CasinoMenu : MonoBehaviour
    {
        const float PanelHeight = 292f, RoulettePanelHeight = 344f, PanelWidth = 1180f;
        const float TurnSeconds = 45f;
        static readonly int[] Stakes = { 10, 20, 50, 100 };
        // Drinks are on the house, as they are in a casino.
        static readonly (string name, Emote emote)[] Drinks =
        {
            ("Bira", Emote.Beer), ("Sıcak şarap", Emote.HotDrink), ("Rakiya", Emote.Beer), ("Limonata", Emote.Beer)
        };

        /// <summary>What the waiter's list says, one button for each drink.</summary>
        public static string[] DrinkLabels
        {
            get
            {
                if (drinkLabels == null || drinkLabelsLang != GameSettings.Lang)
                {
                    drinkLabelsLang = GameSettings.Lang;
                    drinkLabels = System.Array.ConvertAll(Drinks, d => SignTranslations.Localize(d.name) + "\n" + GameSettings.T("ücretsiz", "free"));
                }
                return drinkLabels;
            }
        }
        static string[] drinkLabels;
        static GameSettings.Language drinkLabelsLang;

        static readonly string[] StakeLabels = System.Array.ConvertAll(Stakes, s => s.ToString());
        static readonly int[] Amounts = { 100, 250, 500 };          // and a last button for everything
        static string[] AmountLabels => new[] { "100", "250", "500", GameSettings.T("Hepsi", "All") };

        // What each of the roulette's group bets is called, with its payout.
        static string[] OutsideLabels => System.Array.ConvertAll(CasinoRules.Outside, b => $"{b.Label} {b.Multiplier}x");     // a property: labels follow the language and PlayerPrefs may not be read in a static initializer

        readonly UiKit ui = new();
        InteractionSystem system;
        System.Random random;
        BlackjackRound blackjack;
        PokerTable poker;
        int stake = 20;
        int number = 17;                // the number a straight roulette bet is on
        int raiseAmount;                // what the poker bet or raise buttons would put in
        (int round, bool facing) raiseFor = (-1, false);
        bool drinks;
        float shownChips;
        string outcome = "";
        CasinoStation played;           // the table the last action was at
        // Friends at the poker table: who is dealt in (in seat order), and where we have said we sit.
        long[] handIds;
        int handSeed, lastTurnStep = -1;
        float turnWaited, lastBeat;
        PendingDeal pendingAsk;
        CasinoStation sitAt;
        int sitId, sitChips;
        bool waitingDealer;
        ulong waitingForDealer;
        Dictionary<int, CasinoStation> stationLookup;
        UnityEngine.SceneManagement.Scene stationScene;
        CasinoFloor cachedFloor;
        UnityEngine.SceneManagement.Scene floorScene;
        readonly Dictionary<CardStation, (bool anyPaid, bool firstWon, bool secondWon, bool insuredWon)> watchedCollect = new();

        // A win is handed over only once the table has finished showing it.
        CasinoStation owedAt;
        int owed;
        string owedWords;
        System.Action settle;

        // Words that are drawn every frame but change only now and then.
        CachedText<(int chips, int coins)> money;
        CachedText<int> machineTitle, machineRule, needText, cashOutText, callText, potText, openText, amountText, straightText, insureText, splitText;
        CachedText<(int, bool)> raiseText;
        CachedText<(string, int)> turnText;
        string blackjackHidden = "", blackjackOpen = "", pokerLine = "";

        void Awake()
        {
            useGUILayout = false;
            system = GetComponent<InteractionSystem>();
            random = new System.Random();
            blackjack = new BlackjackRound(random);
            poker = new PokerTable(random);
        }

        void Start() => shownChips = Wallet.Chips;

        void OnEnable()
        {
            PokerNet.Heard += OnPokerWord;
            PokerNet.Dropped += OnFriendGone;
            PokerNet.Cleared += OnSessionEnded;
            NetSession.PeerHere += OnPeerHere;
        }


        bool Waiting => owedAt || settle != null;

        public int Stake { get => stake; set => stake = value; }
        public string Outcome => outcome;
        public BlackjackRound Blackjack => blackjack;
        public PokerTable Poker => poker;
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
            PokerNet.Send(new PokerMsg
            {
                Kind = PokerMsg.Kinds.Slot,
                Table = PokerNet.TableId(station),
                A = paid,
                Chips = new[] { reels[0], reels[1], reels[2], stake }
            });
            outcome = "";
            Owe(station, paid, paid > 0 ? GameSettings.T($"Kazandın: {paid}", $"You won: {paid}") : GameSettings.T("Kaybettin", "You lost"));
            return true;
        }

        public bool SpinRoulette(RouletteBet bet)
        {
            if (CasinoStation.Active is not RouletteStation station || !Ready || !Wallet.SpendChips(stake)) return false;
            played = station;
            int result = random.Next(37);
            int paid = CasinoRules.RoulettePayout(bet, result, stake);
            station.Spin(result, paid, bet, stake);
            if (station.floor) station.floor.Gesture(0);
            PokerNet.Send(new PokerMsg
            {
                Kind = PokerMsg.Kinds.Roulette,
                Table = PokerNet.TableId(station),
                A = result,
                B = paid,
                Chips = new[] { (int)bet.Kind, bet.Index, stake, 0 }
            });
            outcome = GameSettings.T($"{bet.Label}: top dönüyor...", $"{bet.Label}: the ball is rolling...");
            Owe(station, paid, $"{CasinoRules.RouletteWords(result)}  -  " + (paid > 0 ? GameSettings.T($"Kazandın: {paid}", $"You won: {paid}") : GameSettings.T("Kasa kazandı", "The house wins")));
            return true;
        }

        public bool DealBlackjack()
        {
            if (CasinoStation.Active is not CardStation { game: CasinoGame.Blackjack } table || !Ready || !Wallet.SpendChips(stake)) return false;
            played = table;
            watchedCollect.Remove(table);
            table.Clear();
            blackjack.Deal(stake);
            outcome = "";
            table.Chips(0, stake);
            ShowBlackjack(table, fresh: true);
            return true;
        }

        public void BlackjackMove(bool hit)
        {
            if (!blackjack.Playing || CasinoStation.Active is not CardStation { game: CasinoGame.Blackjack } table) return;
            if (hit) blackjack.Hit();
            else blackjack.Stand();
            ShowBlackjack(table);
        }

        /// <summary>Doubles the bet on the hand (costing the same again), takes one card and stands.</summary>
        public bool DoubleDown()
        {
            if (CasinoStation.Active is not CardStation { game: CasinoGame.Blackjack } table || !blackjack.CanDouble) return false;
            if (!Wallet.SpendChips(blackjack.DoubleCost)) return false;
            blackjack.DoubleDown();
            ShowBlackjack(table);
            return true;
        }

        /// <summary>Two cards of one count become two hands, the second with a bet like the first.</summary>
        public bool SplitHand()
        {
            if (CasinoStation.Active is not CardStation { game: CasinoGame.Blackjack } table || !blackjack.CanSplit || table.hands.Length < 3) return false;
            if (!Wallet.SpendChips(blackjack.SplitCost)) return false;
            blackjack.SplitHand();
            ShowBlackjack(table);
            return true;
        }

        /// <summary>Answers the dealer's ace: insurance costs half the stake and pays 2 to 1 if the dealer has blackjack.</summary>
        public bool Insure(bool take)
        {
            if (CasinoStation.Active is not CardStation { game: CasinoGame.Blackjack } table || !blackjack.InsuranceOffered) return false;
            if (take)
            {
                if (!Wallet.SpendChips(blackjack.InsuranceCostNow)) return false;
                blackjack.TakeInsurance();
            }
            else blackjack.DeclineInsurance();
            ShowBlackjack(table);
            return true;
        }

        public bool DealPoker()
        {
            if (CasinoStation.Active is not CardStation { game: CasinoGame.Poker } table || !Ready
                || Wallet.Chips < PokerTable.MostExposure(stake)) return false;
            int id = PokerNet.TableId(table);
            var friends = LiveFriends(id);
            if (friends.Count > 0)
            {
                // At a table with friends the lowest-numbered one deals; the others ask.
                if (!IsDealer(friends, stake, out ulong dealerId))
                {
                    PokerNet.Send(new PokerMsg { Kind = PokerMsg.Kinds.AskDeal, Table = id, A = stake });
                    waitingDealer = true;
                    waitingForDealer = dealerId;
                    outcome = GameSettings.T($"{NetSession.NameOf(dealerId)} bekleniyor", $"Waiting for {NetSession.NameOf(dealerId)}");
                    return true;
                }
                pendingAsk.Clear();
                var all = new List<(long id, int chips)> { ((long)PokerNet.Me, Wallet.Chips) };
                foreach (var friend in friends)
                    if (friend.Value >= PokerTable.MostExposure(stake)) all.Add(((long)friend.Key, friend.Value));
                all.Sort((a, b) => a.id.CompareTo(b.id));
                if (all.Count > PokerTable.Seats) all.RemoveRange(PokerTable.Seats, all.Count - PokerTable.Seats);
                var ids = new long[] { -1, -1, -1, -1 };
                var chips = new int[4];
                for (int i = 0; i < all.Count; i++) { ids[i] = all[i].id; chips[i] = all[i].chips; }
                int seed = random.Next();
                PokerNet.Send(new PokerMsg { Kind = PokerMsg.Kinds.Deal, Table = id, A = stake, B = seed, Ids = ids, Chips = chips });
                StartHand(table, seed, ids, chips);
                return true;
            }
            pendingAsk.Clear();
            if (PokerNet.Online)
            {
                // Alone at the table, but friends may be looking on: they follow the hand from the same shuffle.
                var alone = new long[] { (long)PokerNet.Me, -1, -1, -1 };
                var held = new[] { Wallet.Chips, 0, 0, 0 };
                int shuffle = random.Next();
                PokerNet.Send(new PokerMsg { Kind = PokerMsg.Kinds.Deal, Table = id, A = stake, B = shuffle, Ids = alone, Chips = held });
                StartHand(table, shuffle, alone, held);
                return true;
            }
            handIds = null;
            played = table;
            StopWatching(id);
            table.Clear();
            poker.Deal(stake, Wallet.Chips);
            raiseFor = (-1, false);
            outcome = "";
            if (table.floor) table.floor.Gesture(1);
            ShowPoker(table, 0);
            return true;
        }

        // ----- poker with friends -----
        Dictionary<ulong, int> LiveFriends(int table)
        {
            var live = new Dictionary<ulong, int>();
            if (!PokerNet.Online || !NetSession.Instance) return live;
            var others = NetSession.Instance.Others;
            foreach (var friend in PokerNet.Friends(table))
                if (others.ContainsKey(friend.Key)) live[friend.Key] = friend.Value;
            return live;
        }

        bool IsDealer(Dictionary<ulong, int> friends, int forStake) => IsDealer(friends, forStake, out _);

        bool IsDealer(Dictionary<ulong, int> friends, int forStake, out ulong dealerId)
        {
            dealerId = PokerNet.Me;
            // Friends too poor to be dealt in cannot deal either.
            foreach (var friend in friends)
                if (friend.Key < dealerId && friend.Value >= PokerTable.MostExposure(forStake))
                    dealerId = friend.Key;
            return dealerId == PokerNet.Me;
        }

        bool TryFulfillAskDeal(int askedStake)
        {
            if (askedStake <= 0 || !Ready || sitAt is not CardStation { game: CasinoGame.Poker } || CasinoStation.Active != sitAt) return false;
            var friends = LiveFriends(sitId);
            if (friends.Count == 0 || !IsDealer(friends, askedStake)) return false;
            if (Wallet.Chips < PokerTable.MostExposure(askedStake)) return false;
            stake = askedStake;
            pendingAsk.Clear();
            return DealPoker();
        }

        /// <summary>Sits the hand down on this machine: the same shuffle as everyone else's, our own seat as 0.</summary>
        void StartHand(CardStation table, int seed, long[] ids, int[] chips)
        {
            pendingAsk.Clear();
            waitingDealer = false;
            waitingForDealer = 0;
            handIds = ids;
            handSeed = seed;
            int mine = System.Array.IndexOf(ids, (long)PokerNet.Me);
            var bySeat = new int[PokerTable.Seats];
            var names = new string[PokerTable.Seats];
            for (int i = 0; i < PokerTable.Seats; i++)
                if (ids[i] >= 0) { bySeat[i] = Mathf.Max(1, chips[i]); names[i] = NetSession.NameOf((ulong)ids[i]); }
            played = table;
            StopWatching(PokerNet.TableId(table));
            table.Clear();
            poker.DealTable(stake, seed, mine, bySeat, names);
            raiseFor = (-1, false);
            outcome = "";
            if (table.floor) table.floor.Gesture(1);
            ShowPoker(table, 0);
        }

        /// <summary>Tells the friends at the table what we just did.</summary>
        void TellMove(PokerTable.Act act, int amount)
        {
            if (handIds == null || !PokerNet.Online || sitAt is not CardStation { game: CasinoGame.Poker }) return;
            PokerNet.Send(new PokerMsg { Kind = PokerMsg.Kinds.Move, Table = sitId, A = (int)act, B = amount, Ids = new long[] { handSeed, -1, -1, -1 } });
        }

        CasinoStation FindStation(int tableId)
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (stationLookup == null || stationScene != scene)
            {
                stationScene = scene;
                stationLookup ??= new Dictionary<int, CasinoStation>();
                stationLookup.Clear();
                foreach (var station in FindObjectsByType<CasinoStation>(FindObjectsInactive.Exclude))
                    stationLookup[PokerNet.TableId(station)] = station;
            }
            return stationLookup.TryGetValue(tableId, out var found) && found ? found : null;
        }

        CasinoFloor FindFloor()
        {
            if (cachedFloor) return cachedFloor;
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (floorScene != scene) { floorScene = scene; cachedFloor = FindAnyObjectByType<CasinoFloor>(); }
            return cachedFloor;
        }

        /// <summary>Sends our current seat (and active blackjack layout) to a friend who just joined or arrived on this map.</summary>
        void OnPeerHere()
        {
            if (!PokerNet.Online) return;
            if (sitAt)
            {
                sitChips = Wallet.Chips;
                lastBeat = Time.unscaledTime;
                PokerNet.Send(new PokerMsg { Kind = PokerMsg.Kinds.Sit, Table = sitId, A = sitChips });
            }
            if (blackjack != null && !blackjack.Over && played is CardStation { game: CasinoGame.Blackjack } bjTable)
                SendBlackjack(bjTable, fresh: false, sync: true);
        }

        /// <summary>Keeps friends told where we sit and how many chips we have.</summary>
        void KeepSeat()
        {
            var station = CasinoStation.Active;
            if (station != sitAt)
            {
                pendingAsk.Clear();
                if (sitAt)
                {
                    PokerNet.Send(new PokerMsg { Kind = PokerMsg.Kinds.Leave, Table = sitId });
                    if (waitingDealer) { waitingDealer = false; waitingForDealer = 0; outcome = ""; }
                }
                sitAt = station;
                if (sitAt)
                {
                    sitId = PokerNet.TableId(sitAt);
                    sitChips = Wallet.Chips;
                    lastBeat = Time.unscaledTime;
                    PokerNet.Send(new PokerMsg { Kind = PokerMsg.Kinds.Sit, Table = sitId, A = sitChips });
                }
            }
            else if (sitAt)
            {
                bool pokerBeat = sitAt.game == CasinoGame.Poker && poker.Over && !Waiting && (Wallet.Chips != sitChips || Time.unscaledTime - lastBeat > 3f);
                bool otherBeat = sitAt.game != CasinoGame.Poker && Time.unscaledTime - lastBeat > 3f;
                if (pokerBeat || otherBeat)
                {
                    lastBeat = Time.unscaledTime;
                    sitChips = Wallet.Chips;
                    PokerNet.Send(new PokerMsg { Kind = PokerMsg.Kinds.Sit, Table = sitId, A = sitChips });
                }
            }
        }

        void OnPokerWord(PokerMsg m)
        {
            if (m.Kind == PokerMsg.Kinds.Order)
            {
                var floor = FindFloor();
                if (floor && m.Table == PokerNet.MapId() && m.Chips != null && m.Chips.Length >= 3)
                    floor.CallWaiter(new Vector3(m.Chips[0], m.Chips[1], m.Chips[2]) * 0.01f, m.A * 0.01f, null);
                return;
            }
            if (m.Kind == PokerMsg.Kinds.Slot)
            {
                if (FindStation(m.Table) is SlotStation slot && CasinoStation.Active != slot && owedAt != slot
                    && m.Chips != null && m.Chips.Length >= 3 && slot.Machine != null && slot.Machine.Symbols.Length > 0)
                {
                    int sym = slot.Machine.Symbols.Length;
                    var reels = new[] { Mathf.Clamp(m.Chips[0], 0, sym - 1), Mathf.Clamp(m.Chips[1], 0, sym - 1), Mathf.Clamp(m.Chips[2], 0, sym - 1) };
                    slot.Spin(reels, Mathf.Max(0, m.A));
                    TellSlot(m, slot);
                }
                return;
            }
            if (m.Kind == PokerMsg.Kinds.Roulette)
            {
                if (FindStation(m.Table) is RouletteStation roulette && CasinoStation.Active != roulette && owedAt != roulette
                    && m.Chips != null && m.Chips.Length >= 3)
                {
                    int result = Mathf.Clamp(m.A, 0, 36);
                    var kind = (RouletteKind)Mathf.Clamp(m.Chips[0], 0, (int)RouletteKind.Column);
                    int index = kind switch
                    {
                        RouletteKind.Straight => Mathf.Clamp(m.Chips[1], 0, 36),
                        RouletteKind.Dozen or RouletteKind.Column => Mathf.Clamp(m.Chips[1], 0, 2),
                        _ => 0
                    };
                    var bet = new RouletteBet(kind, index);
                    roulette.Spin(result, Mathf.Max(0, m.B), bet, Mathf.Max(1, m.Chips[2]));
                    TellRoulette(m, bet, result);
                    if (roulette.floor) roulette.floor.Gesture(0);
                }
                return;
            }
            if (m.Kind == PokerMsg.Kinds.Blackjack)
            {
                if (FindStation(m.Table) is CardStation { game: CasinoGame.Blackjack } table && CasinoStation.Active != table && owedAt != table
                    && m.Ids != null && m.Ids.Length >= 4 && m.Chips != null && m.Chips.Length >= 3)
                {
                    long flags = m.Ids[3];
                    bool fresh = (flags & 1L) != 0;
                    bool split = (flags & 2L) != 0;
                    bool over = (flags & 4L) != 0;
                    bool sync = (flags & 128L) != 0;
                    if (fresh) { watchedCollect.Remove(table); table.Clear(); }
                    var hand0 = PokerNet.UnpackCards(m.Ids[0]);
                    var hand1 = split ? PokerNet.UnpackCards(m.Ids[1]) : null;
                    var dealer = PokerNet.UnpackCards(m.Ids[2]);
                    if (sync && !fresh)
                    {
                        table.Trim(0, hand0.Count);
                        table.Trim(1, dealer.Count);
                        table.Trim(2, split && hand1 != null ? hand1.Count : 0);
                    }
                    LayBlackjack(table, hand0, hand1, dealer, split, over, Mathf.Max(0, m.Chips[0]), Mathf.Max(0, m.Chips[1]), Mathf.Max(0, m.Chips[2]), !sync);
                    TellBlackjack(m, hand0, hand1, dealer, over);
                    if (over) watchedCollect[table] = ((flags & 64L) != 0, (flags & 8L) != 0, (flags & 16L) != 0, (flags & 32L) != 0);
                }
                return;
            }
            if (FollowPoker(m)) return;
            if (!sitAt || m.Table != sitId) return;
            if (m.Kind == PokerMsg.Kinds.Sit)
            {
                // A friend has just sat down: say that we are here too.
                if (m.A == -1) PokerNet.Send(new PokerMsg { Kind = PokerMsg.Kinds.Sit, Table = sitId, A = Wallet.Chips });
                return;
            }
            if (sitAt is not CardStation { game: CasinoGame.Poker } pokerTable) return;
            switch (m.Kind)
            {
                case PokerMsg.Kinds.AskDeal:
                    if (m.A > 0 && !TryFulfillAskDeal(m.A))
                    {
                        if (!Ready && IsDealer(LiveFriends(sitId), m.A)) pendingAsk.Set(m.A, Time.unscaledTime);
                        else if (Wallet.Chips != sitChips)
                        {
                            sitChips = Wallet.Chips;
                            lastBeat = Time.unscaledTime;
                            PokerNet.Send(new PokerMsg { Kind = PokerMsg.Kinds.Sit, Table = sitId, A = sitChips });
                        }
                    }
                    break;
                case PokerMsg.Kinds.Deal:
                    {
                        if (m.Ids == null || m.Chips == null || m.Ids.Length < PokerTable.Seats || m.Chips.Length < PokerTable.Seats) break;
                        int mine = System.Array.IndexOf(m.Ids, (long)PokerNet.Me);
                        if (mine < 0) break;
                        // Settle any completed payout before checking chips so fast re-deals do not falsely fold us out.
                        if (Waiting && poker.Over && blackjack.Over) PayOut();
                        int agreed = m.Chips[mine];
                        if (!poker.Over || Waiting || !blackjack.Over || m.A <= 0 || agreed < PokerTable.MostExposure(m.A) || Wallet.Chips < agreed)
                        {
                            // Dealt in but not ready or short on agreed chips: fold out so no machine diverges or bets for free.
                            PokerNet.Send(new PokerMsg { Kind = PokerMsg.Kinds.Move, Table = sitId, A = (int)PokerTable.Act.Fold, Ids = new long[] { m.B, -1, -1, -1 } });
                            if (Wallet.Chips != sitChips)
                            {
                                sitChips = Wallet.Chips;
                                lastBeat = Time.unscaledTime;
                                PokerNet.Send(new PokerMsg { Kind = PokerMsg.Kinds.Sit, Table = sitId, A = sitChips });
                            }
                            break;
                        }
                        stake = m.A;
                        StartHand(pokerTable, m.B, m.Ids, m.Chips);
                        break;
                    }
                case PokerMsg.Kinds.Move:
                case PokerMsg.Kinds.Leave:
                    {
                        if (m.Kind == PokerMsg.Kinds.Leave)
                        {
                            pendingAsk.Clear();
                            if (waitingDealer && (m.From == waitingForDealer || IsDealer(LiveFriends(sitId), stake)))
                            {
                                waitingDealer = false;
                                waitingForDealer = 0;
                                outcome = "";
                            }
                        }
                        if (handIds == null || poker.Over) break;
                        // Only words about the hand being played here.
                        if (m.Kind == PokerMsg.Kinds.Move && (m.Ids == null || m.Ids.Length == 0 || m.Ids[0] != handSeed)) break;
                        int seat = System.Array.IndexOf(handIds, (long)m.From);
                        if (seat < 0) break;
                        int before = poker.PlayerPaid;
                        bool leaving = m.Kind == PokerMsg.Kinds.Leave;
                        poker.Apply(seat, leaving ? PokerTable.Act.Fold : (PokerTable.Act)m.A, m.B);
                        if (played is CardStation { game: CasinoGame.Poker } station) ShowPoker(station, before);
                        break;
                    }
            }
        }

        void OnFriendGone(ulong who)
        {
            FollowGone(who);
            pendingAsk.Clear();
            if (sitAt && sitAt.game == CasinoGame.Poker && waitingDealer
                && (who == waitingForDealer || IsDealer(LiveFriends(sitId), stake)))
            {
                waitingDealer = false;
                waitingForDealer = 0;
                outcome = "";
            }
            if (handIds == null || poker.Over) return;
            int seat = System.Array.IndexOf(handIds, (long)who);
            if (seat < 0) return;
            int before = poker.PlayerPaid;
            poker.Apply(seat, PokerTable.Act.Fold, 0);
            if (played is CardStation { game: CasinoGame.Poker } station) ShowPoker(station, before);
        }

        /// <summary>When the online session ends, fold every remote human seat so a shared poker hand never hangs.</summary>
        void OnSessionEnded()
        {
            ForgetWatched();
            pendingAsk.Clear();
            if (waitingDealer) { waitingDealer = false; waitingForDealer = 0; outcome = ""; }
            if (handIds == null || poker == null || poker.Over) { handIds = null; return; }
            int before = poker.PlayerPaid;
            poker.DropRemotes();
            handIds = null;
            if (played is CardStation { game: CasinoGame.Poker } station) ShowPoker(station, before);
        }

        public enum PokerAction { Fold, Check, Bet, Call, Raise }

        /// <param name="amount">For a bet: how much; for a raise: the whole amount in this round. 0 takes the panel's amount.</param>
        public void PokerMove(PokerAction action, int amount = 0)
        {
            if (poker.Over || CasinoStation.Active is not CardStation { game: CasinoGame.Poker } table) return;
            int before = poker.PlayerPaid;
            if (amount <= 0) amount = raiseAmount;
            var act = action switch
            {
                PokerAction.Fold => PokerTable.Act.Fold, PokerAction.Check => PokerTable.Act.Check, PokerAction.Bet => PokerTable.Act.Bet,
                PokerAction.Raise => PokerTable.Act.Raise, _ => PokerTable.Act.Call
            };
            if (!poker.Apply(poker.MySeat, act, amount)) return;
            TellMove(act, amount);
            ShowPoker(table, before);
        }

        /// <summary>Has the waiter bring one of the drinks on the list (0..3) to your seat. It is free.</summary>
        public bool OrderDrink(int which)
        {
            var station = CasinoStation.Active;
            if (!station || !station.floor || which < 0 || which >= Drinks.Length) return false;
            var (name, emote) = Drinks[which];
            return Order(station.floor, SignTranslations.Localize(name), emote);
        }

        /// <summary>
        /// Changing mountain (or quitting) with a stake on a table: what has been won is still
        /// paid, and a blackjack hand is settled as it stands. The chips are cashed out on arrival.
        /// </summary>
        void OnDisable()
        {
            PokerNet.Heard -= OnPokerWord;
            PokerNet.Dropped -= OnFriendGone;
            PokerNet.Cleared -= OnSessionEnded;
            NetSession.PeerHere -= OnPeerHere;
            pendingAsk.Clear();
            watchedCollect.Clear();
            ForgetWatched();
            waitingDealer = false;
            waitingForDealer = 0;
            if (blackjack == null) return;
            if (!blackjack.Over)
            {
                blackjack.StandAll();
                if (played is CardStation { game: CasinoGame.Blackjack } bjTable) SendBlackjack(bjTable, fresh: false);
                Wallet.WinChips(blackjack.Payout);
            }
            // A poker hand walked away from is folded, as getting up from the table does: what was bet is lost.
            if (poker != null && !poker.Over) { poker.Fold(); TellMove(PokerTable.Act.Fold, 0); poker.Abandon(); }
            handIds = null;
            if (sitAt) { PokerNet.Send(new PokerMsg { Kind = PokerMsg.Kinds.Leave, Table = sitId }); sitAt = null; }
            Wallet.WinChips(owed);
            owed = 0;
            owedAt = null;
            owedWords = null;
            settle = null;
            Wallet.Save();
        }

        void Update()
        {
            KeepSeat();
            SettleWatched();
            // Track the 45 s turn timer across shared hands; only our own turn auto-folds here.
            if (handIds != null && poker.Shared && !poker.Over && sitAt is CardStation { game: CasinoGame.Poker })
            {
                if (poker.TurnStep != lastTurnStep) { lastTurnStep = poker.TurnStep; turnWaited = 0f; }
                turnWaited += Time.unscaledDeltaTime;
                if (poker.Waiting && turnWaited > TurnSeconds) { turnWaited = 0f; PokerMove(PokerAction.Fold); }
            }
            else
            {
                turnWaited = 0f;
                lastTurnStep = -1;
            }
            shownChips = Mathf.MoveTowards(shownChips, Wallet.Chips, Mathf.Max(40f, Mathf.Abs(Wallet.Chips - shownChips) * 2.5f) * Time.deltaTime);
            if (Waiting && (!owedAt || !owedAt.Busy)) PayOut();
            if (watchedCollect.Count > 0)
            {
                List<CardStation> done = null;
                foreach (var pair in watchedCollect)
                {
                    var table = pair.Key;
                    if (!table || CasinoStation.Active == table || owedAt == table) { (done ??= new()).Add(table); continue; }
                    if (table.Busy) continue;
                    var (anyPaid, first, second, insured) = pair.Value;
                    if (anyPaid && table.floor) table.floor.Sound(CasinoSounds.Kind.Win, table.transform.position + Vector3.up * 1f, 0.8f);
                    if (table.hands != null && table.hands.Length > 0 && table.hands[0] && table.shoe)
                    {
                        table.Collect(0, first ? table.hands[0].position : table.shoe.position);
                        table.Collect(1, second ? table.hands[0].position : table.shoe.position);
                        table.Collect(2, insured ? table.hands[0].position : table.shoe.position);
                    }
                    (done ??= new()).Add(table);
                }
                if (done != null) foreach (var t in done) watchedCollect.Remove(t);
            }
            if (pendingAsk.Active)
            {
                if (!sitAt || pendingAsk.Expired(Time.unscaledTime)) pendingAsk.Clear();
                else if (Ready && CasinoStation.Active == sitAt)
                {
                    int asked = pendingAsk.Stake;
                    pendingAsk.Clear();
                    TryFulfillAskDeal(asked);
                }
            }
            // A hand left on the table is settled as it stands.
            if (played && CasinoStation.Active != played)
            {
                if (played.game == CasinoGame.Blackjack && !blackjack.Over) { blackjack.StandAll(); ShowBlackjack((CardStation)played); }
                if (played.game == CasinoGame.Poker && !poker.Over)
                {
                    int already = poker.PlayerPaid;          // leaving the hand costs nothing more
                    poker.Fold();
                    TellMove(PokerTable.Act.Fold, 0);
                    poker.Abandon();
                    ShowPoker((CardStation)played, already);
                }
                handIds = null;
                played = null;
                waitingDealer = false;
                waitingForDealer = 0;
                outcome = "";
                drinks = false;
            }
        }

        void PayOut()
        {
            Wallet.WinChips(owed);
            if (owed > 0 && owedAt is CardStation && owedAt.floor) owedAt.floor.Sound(CasinoSounds.Kind.Win, owedAt.transform.position + Vector3.up * 1f, 0.8f);
            // Won after you had already walked out: it goes straight into your wallet.
            var floor = owedAt ? owedAt.floor : null;
            if (floor && floor.room && system && system.rider && !floor.room.Contains(system.rider.transform.position, 0.3f)) Wallet.CashOut();
            if (!string.IsNullOrEmpty(owedWords))
            {
                if (CasinoStation.Active == owedAt) outcome = owedWords;
                else if (system) system.Say(owedWords);
            }
            settle?.Invoke();
            owed = 0;
            owedAt = null;
            owedWords = null;
            settle = null;
            if (sitAt && sitAt.game == CasinoGame.Poker && PokerNet.Online && Wallet.Chips != sitChips)
            {
                sitChips = Wallet.Chips;
                lastBeat = Time.unscaledTime;
                PokerNet.Send(new PokerMsg { Kind = PokerMsg.Kinds.Sit, Table = sitId, A = sitChips });
            }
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
            bool padPressed = nav.Next(rect, enabled, out bool focused);
            bool over = enabled && ((!PadNav.UsingPad && rect.Contains(Event.current.mousePosition)) || focused);
            ui.ButtonFace(rect, text, size - 1, enabled, over, chosen);
            return enabled && (GUI.Button(rect, GUIContent.none, GUIStyle.none) || padPressed);
        }

        readonly PadNav nav = new();

        void OnGUI()
        {
            if (GameMenu.IsOpen) return;
            if (CasinoStation.Watched && system.Open == InteractionSystem.Screen_.None && !MapView.IsOpen && UiKit.Wanted(Event.current.type)) WatchPanel();
            if (system.Open != InteractionSystem.Screen_.Casino || MapView.IsOpen || !UiKit.Wanted(Event.current.type)) return;
            var station = CasinoStation.Active;
            var counter = system.Counter;
            if (!station && !counter) return;
            GUI.depth = -5;
            nav.Begin();
            // On a narrow screen the whole panel is drawn smaller, so nothing is cut off.
            ui.Begin(PanelWidth + 30f);
            float height = station is RouletteStation ? RoulettePanelHeight : PanelHeight;
            var card = new Rect(ui.Width * 0.5f - PanelWidth * 0.5f, ui.Height - height - 18f, PanelWidth, height);
            ui.Sheet(card, new Color(0.045f, 0.062f, 0.095f, 0.92f));

            if (station is SlotStation slot && machineTitle.Stale(slot.machine))
                machineTitle.Text = $"{slot.Machine.Name}  |  {slot.Machine.Style}";
            string title = !station ? GameSettings.T("Kasa", "Cashier") : station.game switch
            {
                CasinoGame.Slot => machineTitle.Text,
                CasinoGame.Roulette => GameSettings.T("Rulet", "Roulette"), CasinoGame.Blackjack => "Blackjack (21)", _ => "Poker (Texas Hold'em)"
            };
            ui.Label(new Rect(card.x + 30, card.y + 10, 640, 40), title, 29, Color.white, TextAnchor.MiddleLeft, true);
            var held = (Mathf.RoundToInt(shownChips), Wallet.Coins);
            if (money.Stale(held)) money.Text = GameSettings.T($"Fiş: {UiKit.FormatNumber(held.Item1)}     Cüzdan: {UiKit.FormatNumber(held.Item2)}", $"Chips: {UiKit.FormatNumber(held.Item1)}     Wallet: {UiKit.FormatNumber(held.Item2)}");
            ui.Label(new Rect(card.xMax - 520, card.y + 10, 490, 40), money.Text, 25, UiKit.Accent, TextAnchor.MiddleRight, true);
            var body = new Rect(card.x + 30, card.y + 58, card.width - 60, card.height - 124);

            if (!station) Cashier(body, counter);
            else
            {
                bool idle = !Waiting && !station.Busy && blackjack.Over && poker.Over;
                ui.Label(new Rect(body.x, body.y, 90, 40), GameSettings.T("Bahis:", "Bet:"), 23, Color.white, TextAnchor.MiddleLeft, true);
                for (int i = 0; i < Stakes.Length; i++)
                    if (Button(new Rect(body.x + 90 + i * 84, body.y, 76, 40), StakeLabels[i], idle || stake == Stakes[i], stake == Stakes[i]))
                        stake = Stakes[i];
                if (station.game == CasinoGame.Roulette) StraightRow(body, idle);
                var play = new Rect(body.x, body.y + 52, body.width, body.height - 52);
                switch (station.game)
                {
                    case CasinoGame.Slot: Slot(play, (SlotStation)station, idle); break;
                    case CasinoGame.Roulette: Roulette(play, (RouletteStation)station, idle); break;
                    case CasinoGame.Blackjack: BlackjackRow(play, (CardStation)station); break;
                    default: PokerRow(play, (CardStation)station); break;
                }
                int needed = station.game == CasinoGame.Poker ? PokerTable.MostExposure(stake) : stake;
                if (idle && Wallet.Chips < needed && station.game != CasinoGame.Roulette)
                {
                    if (needText.Stale(needed)) needText.Text = GameSettings.T($"En az {needed} fiş lazım. Kasa girişte.", $"{needed} chips minimum. The cashier is by the door.");
                    ui.Label(new Rect(body.x + 450, body.y, body.width - 450, 40), needText.Text, 21, UiKit.Soft);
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
                    if (Button(new Rect(row.x + Drinks.Length * 200, row.y, 90, row.height), GameSettings.T("Geri", "Back"))) drinks = false;
                }
                else if (Button(new Rect(row.x, row.y, 300, row.height), free ? GameSettings.T("Ücretsiz içki söyle", "Order a free drink") : GameSettings.T("Garson yolda...", "The waiter is coming..."), free)) drinks = true;
                // F and Esc close the panel but leave you at the table; Boşluk then gets up.
                if (!drinks) ui.Label(new Rect(row.x + 320, row.y, row.width - 540, row.height), GameSettings.T("F / Esc: paneli kapat", "F / Esc: close the panel"), 20, UiKit.Soft, TextAnchor.MiddleCenter);
                if (Button(new Rect(row.xMax - 190, row.y, 190, row.height), GameSettings.T("Kalk", "Stand up")) && system && system.rider) system.rider.StandUp();
            }
            else if (Button(new Rect(row.xMax - 190, row.y, 190, row.height), GameSettings.T("Kapat (F / Esc)", "Close (F / Esc)"))) system.Show(InteractionSystem.Screen_.None);
        }

        bool Order(CasinoFloor floor, string name, Emote emote)
        {
            if (!system || !system.rider) return false;
            var rider = system.rider;
            if (!floor.CallWaiter(rider.transform.position, rider.Heading, () =>
                {
                    if (!floor || !floor.room || !rider || !floor.room.Contains(rider.transform.position)) return;
                    rider.StartEmote(emote);
                    if (system) system.Say(GameSettings.T($"{name} geldi. Afiyet olsun!", $"Your {name} is here. Enjoy!"));
                })) return false;
            system.Say(GameSettings.T($"{name} sipariş edildi  (ücretsiz)", $"{name} ordered  (free)"));
            // Friends in the room see the waiter come too.
            var at = rider.transform.position;
            PokerNet.Send(new PokerMsg
            {
                Kind = PokerMsg.Kinds.Order, Table = PokerNet.MapId(), A = Mathf.RoundToInt(rider.Heading * 100f),
                Chips = new[] { Mathf.RoundToInt(at.x * 100f), Mathf.RoundToInt(at.y * 100f), Mathf.RoundToInt(at.z * 100f), 0 }
            });
            return true;
        }

        void Cashier(Rect body, CashierStation counter)
        {
            bool free = !counter.Busy;
            ui.Label(new Rect(body.x, body.y, 400, 44), GameSettings.T("Fiş al (cüzdandan)", "Buy chips (from your wallet)"), 24, Color.white, TextAnchor.MiddleLeft, true);
            int coins = Wallet.Coins, chips = Wallet.Chips;
            for (int i = 0; i < AmountLabels.Length; i++)
            {
                int amount = i < Amounts.Length ? Amounts[i] : coins;
                if (Button(new Rect(body.x + i * 190, body.y + 48, 180, 52), AmountLabels[i], free && amount > 0 && coins >= amount) && Wallet.CashIn(amount))
                    counter.Exchange(amount, true);
            }
            if (cashOutText.Stale(chips)) cashOutText.Text = GameSettings.T($"Fişleri bozdur  (+{UiKit.FormatNumber(chips)})", $"Cash out chips  (+{UiKit.FormatNumber(chips)})");
            if (Button(new Rect(body.xMax - 330, body.y + 48, 330, 52), cashOutText.Text, free && chips > 0))
            {
                int amount = Wallet.CashOut();
                counter.Exchange(amount, false);
                system.Say(GameSettings.T($"{UiKit.FormatNumber(amount)} kar parası cüzdanında", $"{UiKit.FormatNumber(amount)} snow coins back in your wallet"));
            }
            ui.Label(new Rect(body.x, body.y + 112, body.width, 36), GameSettings.T("Sadece oyun parası. Gerçek parayla ilgisi yok.", "Play money only. No real money involved."), 19, UiKit.Soft, TextAnchor.MiddleCenter);
        }

        void Result(Rect area, string words)
        {
            if (words.Length > 0) ui.Label(new Rect(area.x + 330, area.y, area.width - 330, 40), words, 25, UiKit.Accent, TextAnchor.MiddleLeft, true);
        }

        void Slot(Rect area, SlotStation station, bool idle)
        {
            var machine = station.Machine;
            if (Button(new Rect(area.x, area.y, 300, 62), station.Busy ? GameSettings.T("Dönüyor...", "Spinning...") : GameSettings.T("ÇEVİR", "SPIN"), idle && Wallet.Chips >= stake)) SpinSlot();
            Result(new Rect(area.x, area.y + 10, area.width, 40), outcome);
            if (machineRule.Stale(station.machine))
                machineRule.Text = GameSettings.T($"Üç aynı: {machine.Lowest}x - {machine.Top}x", $"Three alike: {machine.Lowest}x - {machine.Top}x") + (machine.PairPay > 0 ? GameSettings.T($"   |   İki {machine.Symbols[0]}: bahis iade", $"   |   Two {machine.Symbols[0]}: stake back") : "");
            ui.Label(new Rect(area.x, area.y + 70, area.width, 32), machineRule.Text, 20, UiKit.Soft);
        }

        /// <summary>Beside the stakes: pick a number and bet on it alone (pays 36 to 1).</summary>
        void StraightRow(Rect body, bool idle)
        {
            bool can = idle && Wallet.Chips >= stake;
            ui.Label(new Rect(body.x + 450, body.y, 70, 40), GameSettings.T("Sayı:", "Number:"), 23, Color.white, TextAnchor.MiddleLeft, true);
            if (Button(new Rect(body.x + 520, body.y, 52, 40), "-", idle)) number = (number + 36) % 37;
            var box = new Rect(body.x + 578, body.y, 70, 40);
            ui.Panel(box, number == 0 ? new Color(0.05f, 0.5f, 0.2f, 0.95f) : CasinoGames.IsRed(number) ? new Color(0.75f, 0.06f, 0.08f, 0.95f) : new Color(0.06f, 0.06f, 0.08f, 0.95f));
            if (straightText.Stale(number)) straightText.Text = number.ToString();
            ui.Label(box, straightText.Text, 26, Color.white, TextAnchor.MiddleCenter, true);
            if (Button(new Rect(body.x + 654, body.y, 52, 40), "+", idle)) number = (number + 1) % 37;
            if (Button(new Rect(body.x + 720, body.y, 330, 40), GameSettings.T("SAYIYA OYNA  36x", "STRAIGHT UP  36x"), can, size: 20)) SpinRoulette(RouletteBet.Straight(number));
        }

        void Roulette(Rect area, RouletteStation station, bool idle)
        {
            // Six even-money bets over the dozens and the columns, which pay three times the stake.
            bool can = idle && Wallet.Chips >= stake;
            for (int i = 0; i < CasinoRules.Outside.Length; i++)
            {
                var rect = new Rect(area.x + (i % 6) * 188, area.y + (i / 6) * 54, 176, 46);
                if (Button(rect, OutsideLabels[i], can, size: 20)) SpinRoulette(CasinoRules.Outside[i]);
            }
            if (outcome.Length > 0) ui.Label(new Rect(area.x, area.y + 110, area.width, 36), outcome, 26, UiKit.Accent, TextAnchor.MiddleCenter, true);
            else if (idle && Wallet.Chips < stake)
            {
                if (needText.Stale(stake)) needText.Text = GameSettings.T($"En az {stake} fiş lazım. Kasa girişte.", $"{stake} chips minimum. The cashier is by the door.");
                ui.Label(new Rect(area.x, area.y + 110, area.width, 36), needText.Text, 21, UiKit.Soft, TextAnchor.MiddleCenter);
            }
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

        /// <summary>Your hand (or both, once split) and the dealer's, as words.</summary>
        string BlackjackWords(bool openDealer)
        {
            string mine;
            if (!blackjack.Split) mine = GameSettings.T($"Elin: {Hand(blackjack.Hands[0], false)}  = {CasinoGames.HandValue(blackjack.Hands[0])}", $"Your hand: {Hand(blackjack.Hands[0], false)}  = {CasinoGames.HandValue(blackjack.Hands[0])}");
            else
            {
                var parts = new List<string>();
                for (int h = 0; h < blackjack.HandCount; h++)
                {
                    string mark = !blackjack.Over && blackjack.Active == h ? "> " : "";
                    parts.Add($"{mark}" + GameSettings.T($"El {h + 1}", $"Hand {h + 1}") + $": {Hand(blackjack.Hands[h], false)}  = {CasinoGames.HandValue(blackjack.Hands[h])}");
                }
                mine = string.Join("     ", parts);
            }
            string dealer = openDealer
                ? $"{Hand(blackjack.Dealer, false)}  = {CasinoGames.HandValue(blackjack.Dealer)}"
                : Hand(blackjack.Dealer, true);
            return $"{mine}          " + GameSettings.T("Kasa", "Dealer") + $": {dealer}";
        }

        static void LayBlackjack(CardStation table, IReadOnlyList<int> hand0, IReadOnlyList<int> hand1, IReadOnlyList<int> dealer,
                                 bool split, bool over, int bet0, int bet1, int insurance, bool gesture = true)
        {
            if (hand0 != null)
            {
                float shift = split ? -0.36f : 0f;
                for (int i = 0; i < hand0.Count; i++)
                    table.Put(0, i, hand0.Count, TableCard(hand0[i], 0, i), true, split ? 0.1f : 0.165f, shift);
            }
            if (split && hand1 != null && table.hands.Length > 2)
                for (int i = 0; i < hand1.Count; i++)
                    table.Put(2, i, hand1.Count, TableCard(hand1[i], 2, i), true, 0.1f, 0.36f);
            if (dealer != null)
                for (int i = 0; i < dealer.Count; i++)
                    table.Put(1, i, dealer.Count, TableCard(dealer[i], 1, i), over || i != 1);
            table.Chips(0, bet0);
            table.Chips(1, bet1);
            table.Chips(2, insurance);
            if (gesture && table.floor) table.floor.Gesture(1);
        }

        void SendBlackjack(CardStation table, bool fresh, bool sync = false)
        {
            long flags = (fresh ? 1L : 0L)
                       | (blackjack.Split ? 2L : 0L)
                       | (blackjack.Over ? 4L : 0L)
                       | (blackjack.HandPayout[0] > 0 ? 8L : 0L)
                       | (blackjack.HandPayout[1] > 0 ? 16L : 0L)
                       | (blackjack.InsurancePayout > 0 ? 32L : 0L)
                       | (blackjack.Payout > 0 ? 64L : 0L)
                       | (sync ? 128L : 0L);
            PokerNet.Send(new PokerMsg
            {
                Kind = PokerMsg.Kinds.Blackjack,
                Table = PokerNet.TableId(table),
                Ids = new[]
                {
                    PokerNet.PackCards(blackjack.Hands[0]),
                    blackjack.Split ? PokerNet.PackCards(blackjack.Hands[1]) : 0L,
                    PokerNet.PackCards(blackjack.Dealer),
                    flags
                },
                Chips = new[] { blackjack.Bets[0], blackjack.Bets[1], blackjack.Insurance, blackjack.Over ? blackjack.Payout : 0 }
            });
        }

        void ShowBlackjack(CardStation table, bool fresh = false)
        {
            watchedCollect.Remove(table);
            LayBlackjack(table, blackjack.Hands[0], blackjack.Split ? blackjack.Hands[1] : null, blackjack.Dealer,
                         blackjack.Split, blackjack.Over, blackjack.Bets[0], blackjack.Bets[1], blackjack.Insurance);
            SendBlackjack(table, fresh);
            // The dealer's second card stays secret until the table has shown the end of the hand.
            blackjackHidden = BlackjackWords(false);
            blackjackOpen = blackjack.Over ? BlackjackWords(true) : blackjackHidden;
            if (!blackjack.Over) return;
            var at = table;
            int paid = blackjack.Payout;
            bool first = blackjack.HandPayout[0] > 0, second = blackjack.HandPayout[1] > 0, insured = blackjack.InsurancePayout > 0;
            Owe(table, paid, blackjack.Result + (paid > 0 ? $"  (+{paid})" : ""), () =>
            {
                if (!at || at.hands == null || at.hands.Length == 0 || !at.hands[0] || !at.shoe) return;
                // Yours again, or the house's.
                at.Collect(0, first ? at.hands[0].position : at.shoe.position);
                at.Collect(1, second ? at.hands[0].position : at.shoe.position);
                at.Collect(2, insured ? at.hands[0].position : at.shoe.position);
            });
        }

        void BlackjackRow(Rect area, CardStation table)
        {
            if (blackjack.Over)
            {
                if (Button(new Rect(area.x, area.y, 300, 56), GameSettings.T("KART DAĞIT", "DEAL"), Ready && Wallet.Chips >= stake)) DealBlackjack();
                Result(new Rect(area.x, area.y + 8, area.width, 40), outcome);
            }
            else if (blackjack.InsuranceOffered)
            {
                // The dealer shows an ace: insurance is half the stake and pays 2 to 1 if the hole card makes blackjack.
                int cost = blackjack.InsuranceCostNow;
                if (insureText.Stale(cost)) insureText.Text = GameSettings.T($"SİGORTA  ({cost})", $"INSURANCE  ({cost})");
                if (Button(new Rect(area.x, area.y, 270, 56), insureText.Text, !table.Busy && Wallet.Chips >= cost)) Insure(true);
                else if (Button(new Rect(area.x + 282, area.y, 240, 56), GameSettings.T("SİGORTASIZ", "NO INSURANCE"), !table.Busy)) Insure(false);
                ui.Label(new Rect(area.x + 540, area.y + 8, area.width - 540, 40), GameSettings.T("Kasada as var. Sigorta 2'ye 1 öder.", "Dealer shows an ace. Insurance pays 2 to 1."), 21, UiKit.Soft);
            }
            else
            {
                bool ready = !table.Busy;
                if (Button(new Rect(area.x, area.y, 210, 56), GameSettings.T("KART İSTE", "HIT"), ready)) BlackjackMove(true);
                else if (Button(new Rect(area.x + 222, area.y, 150, 56), GameSettings.T("DUR", "STAND"), ready)) BlackjackMove(false);
                else if (Button(new Rect(area.x + 384, area.y, 270, 56), GameSettings.T("İKİYE KATLA", "DOUBLE DOWN"), ready && blackjack.CanDouble && Wallet.Chips >= blackjack.DoubleCost)) DoubleDown();
                else if (Button(new Rect(area.x + 666, area.y, 150, 56), GameSettings.T("BÖL", "SPLIT"), ready && blackjack.CanSplit && table.hands.Length > 2 && Wallet.Chips >= blackjack.SplitCost)) SplitHand();
                if (blackjack.Split && splitText.Stale(blackjack.Active)) splitText.Text = GameSettings.T($"El {blackjack.Active + 1} oynuyor", $"Hand {blackjack.Active + 1} is playing");
                if (blackjack.Split) ui.Label(new Rect(area.x + 830, area.y + 8, area.width - 830, 40), splitText.Text, 22, UiKit.Soft);
            }
            if (blackjack.Hands[0].Count == 0) return;
            bool open = blackjack.Over && !Waiting;
            ui.Label(new Rect(area.x, area.y + 68, area.width, 36), open ? blackjackOpen : blackjackHidden, 24, Color.white);
        }

        // ----- poker -----
        void ShowPoker(CardStation table, int paidBefore)
        {
            Wallet.SpendChips(poker.PlayerPaid - paidBefore);
            for (int s = 0; s < PokerTable.Seats; s++)
                for (int i = 0; i < 2; i++)
                    table.Put(s, i, 2, poker.Hands[s][i], s == 0 || (poker.Showdown && poker.In[s]), 0.158f);
            for (int i = 0; i < poker.Board.Count; i++) table.Put(PokerTable.Seats, i, 5, poker.Board[i], true, 0.162f);
            table.Chips(0, poker.Pot);
            pokerLine = PokerWords();
            if (!poker.Over) return;
            if (poker.Payout == 0 && sitAt && sitAt.game == CasinoGame.Poker && PokerNet.Online && Wallet.Chips != sitChips)
            {
                sitChips = Wallet.Chips;
                lastBeat = Time.unscaledTime;
                PokerNet.Send(new PokerMsg { Kind = PokerMsg.Kinds.Sit, Table = sitId, A = sitChips });
            }
            var at = table;
            bool won = poker.Payout > 0;
            // Otherwise the pot slides to the winning opponent (or whoever stayed in the hand).
            int taker = poker.Winner > 0 ? poker.Winner : 2;
            if (poker.Winner <= 0)
                for (int s = PokerTable.Seats - 1; s > 0; s--)
                    if (poker.In[s]) taker = s;
            Owe(table, poker.Payout, poker.Result + (won ? $"  (+{poker.Payout})" : ""), () =>
            {
                if (!at || at.hands == null || at.hands.Length <= taker || !at.hands[0] || !at.hands[taker]) return;
                at.Collect(0, won ? at.hands[0].position : at.hands[taker].position);
            });
        }

        /// <summary>Your hand so far and what the others last did.</summary>
        string PokerWords()
        {
            var words = new List<string>();
            for (int s = 1; s < PokerTable.Seats; s++) words.Add($"{poker.NameAt(s)}: {poker.Said[s]}");
            var mine = new List<int>(poker.Board) { poker.Hands[0][0], poker.Hands[0][1] };
            if (poker.Board.Count >= 3) words.Insert(0, GameSettings.T($"Elin: {PokerHand.Names[PokerHand.Category(PokerHand.Evaluate(mine))]}", $"Your hand: {PokerHand.Names[PokerHand.Category(PokerHand.Evaluate(mine))]}"));
            return string.Join("      ", words);
        }

        void PokerRow(Rect area, CardStation table)
        {
            if (poker.Over)
            {
                bool can = Ready && Wallet.Chips >= PokerTable.MostExposure(stake);
                if (Button(new Rect(area.x, area.y, 300, 56), GameSettings.T("KART DAĞIT", "DEAL"), can)) DealPoker();
                if (outcome.Length > 0) Result(new Rect(area.x, area.y + 8, area.width, 40), outcome);
                else
                {
                    if (openText.Stale(stake)) openText.Text = GameSettings.T($"Oturmak için en az {PokerTable.MostExposure(stake)} fiş lazım.", $"{PokerTable.MostExposure(stake)} chips minimum to sit in.");
                    ui.Label(new Rect(area.x + 330, area.y + 8, area.width - 330, 40), openText.Text, 20, UiKit.Soft);
                }
            }
            else
            {
                bool ready = !table.Busy && poker.Waiting;
                if (Button(new Rect(area.x, area.y, 110, 56), GameSettings.T("PAS", "FOLD"), ready)) PokerMove(PokerAction.Fold);
                else if (poker.ToCall > 0)
                {
                    if (callText.Stale(poker.ToCall)) callText.Text = GameSettings.T($"GÖR  ({poker.ToCall})", $"CALL  ({poker.ToCall})");
                    if (Button(new Rect(area.x + 122, area.y, 200, 56), callText.Text, ready)) PokerMove(PokerAction.Call);
                }
                else if (Button(new Rect(area.x + 122, area.y, 200, 56), GameSettings.T("BEKLE", "CHECK"), ready)) PokerMove(PokerAction.Check);
                SizeControls(area, ready);
                if (handIds != null && poker.Shared)
                {
                    string who = poker.TurnName;
                    int left = Mathf.Clamp(Mathf.CeilToInt(TurnSeconds - turnWaited), 0, (int)TurnSeconds);
                    if (turnText.Stale((who, left))) turnText.Text = GameSettings.T($"Sıra: {who}  ({left} s)", $"Turn: {who}  ({left} s)");
                    ui.Label(new Rect(area.x + 440, area.y - 52, area.width - 440, 40), turnText.Text, 22, poker.Waiting ? UiKit.Accent : Color.white, TextAnchor.MiddleRight, true);
                }
                if (potText.Stale(poker.Pot)) potText.Text = $"Pot: {poker.Pot}";
                ui.Label(new Rect(area.x + 480, area.y - 100, 300, 40), potText.Text, 26, UiKit.Accent, TextAnchor.MiddleCenter, true);
            }
            if (poker.Hands[0].Count == 0) return;
            ui.Label(new Rect(area.x, area.y + 68, area.width, 36), pokerLine, 23, Color.white);
        }

        /// <summary>Any bet from the ante up to the pot: step it, or take half the pot, the pot or everything.</summary>
        void SizeControls(Rect area, bool ready)
        {
            bool opening = poker.CanBet, raising = poker.CanRaise;
            if (!opening && !raising)
            {
                if (poker.Waiting) ui.Label(new Rect(area.x + 340, area.y + 8, area.width - 340, 40), poker.PlayerLeft <= 0 ? GameSettings.T("Fişin bitti", "Out of chips") : GameSettings.T("Artırma sınırı", "Raise limit reached"), 20, UiKit.Soft);
                return;
            }
            int low = opening ? poker.MinBet : poker.MinRaiseTo, high = opening ? poker.MaxBet : poker.MaxRaiseTo;
            // A new round (or a bet to answer) starts again from the smallest amount.
            var now = ((int)poker.Round, poker.ToCall > 0);
            if (raiseFor != now) { raiseFor = now; raiseAmount = low; }
            raiseAmount = Mathf.Clamp(raiseAmount, low, high);
            int step = Mathf.Max(5, stake / 2);
            if (Button(new Rect(area.x + 340, area.y, 50, 56), "-", ready && raiseAmount > low)) raiseAmount = Mathf.Max(low, raiseAmount - step);
            if (amountText.Stale(raiseAmount)) amountText.Text = raiseAmount.ToString();
            ui.Label(new Rect(area.x + 392, area.y, 100, 56), amountText.Text, 28, Color.white, TextAnchor.MiddleCenter, true);
            if (Button(new Rect(area.x + 494, area.y, 50, 56), "+", ready && raiseAmount < high)) raiseAmount = Mathf.Min(high, raiseAmount + step);
            if (Button(new Rect(area.x + 556, area.y, 92, 56), "½ Pot", ready, size: 19)) raiseAmount = poker.SizedBet(0.5f);
            if (Button(new Rect(area.x + 656, area.y, 80, 56), "Pot", ready, size: 19)) raiseAmount = poker.SizedBet(1f);
            if (Button(new Rect(area.x + 744, area.y, 92, 56), GameSettings.T("Hepsi", "All in"), ready, size: 19)) raiseAmount = high;
            if (raiseText.Stale((raiseAmount, opening))) raiseText.Text = opening ? GameSettings.T($"BAHİS  ({raiseAmount})", $"BET  ({raiseAmount})") : GameSettings.T($"ARTIR  ({raiseAmount})", $"RAISE  ({raiseAmount})");
            if (Button(new Rect(area.x + 848, area.y, 272, 56), raiseText.Text, ready)) PokerMove(opening ? PokerAction.Bet : PokerAction.Raise);
        }
    }
}
