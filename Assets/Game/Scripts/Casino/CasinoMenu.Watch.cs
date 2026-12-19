using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Friends' games seen from outside: each poker hand is followed from its own shuffle, its cards face
    /// down until they are shown, and whoever looks on at a table is told what is being played there.
    /// </summary>
    public partial class CasinoMenu
    {
        class Followed
        {
            public PokerTable table;
            public long[] ids;
            public int seed;
            public CardStation at;
            public bool collected;
        }

        struct Told
        {
            public string Live, Done;       // while the table is still showing it, and once it has
        }

        readonly Dictionary<int, Followed> followed = new();
        readonly Dictionary<int, Told> told = new();

        /// <summary>The hand being followed at a table (for tests), or null.</summary>
        public PokerTable FollowedAt(int table) => followed.TryGetValue(table, out var f) ? f.table : null;

        void StopWatching(int table) => followed.Remove(table);
        void ForgetWatched() { followed.Clear(); told.Clear(); }

        /// <summary>A word about a poker hand we are not dealt into. True when that is all there is to do with it.</summary>
        bool FollowPoker(PokerMsg m)
        {
            switch (m.Kind)
            {
                case PokerMsg.Kinds.Deal:
                    if (m.Ids == null || m.Chips == null || m.Ids.Length < PokerTable.Seats || m.Chips.Length < PokerTable.Seats || m.A <= 0) return false;
                    if (System.Array.IndexOf(m.Ids, (long)PokerNet.Me) >= 0) { StopWatching(m.Table); return false; }
                    if (m.Ids[0] < 0 || FindStation(m.Table) is not CardStation { game: CasinoGame.Poker } at) return true;
                    if (played == at && (!poker.Over || Waiting)) return true;       // our own hand lies on that cloth
                    var chips = new int[PokerTable.Seats];
                    var names = new string[PokerTable.Seats];
                    for (int i = 0; i < PokerTable.Seats; i++)
                        if (m.Ids[i] >= 0) { chips[i] = Mathf.Max(1, m.Chips[i]); names[i] = NetSession.NameOf((ulong)m.Ids[i]); }
                    var one = new Followed { table = new PokerTable(new System.Random(m.B)) { Watched = true }, ids = (long[])m.Ids.Clone(), seed = m.B, at = at };
                    one.table.DealTable(m.A, m.B, 0, chips, names);
                    followed[m.Table] = one;
                    at.Clear();
                    if (at.floor) at.floor.Gesture(1);
                    LayFollowed(m.Table, one);
                    return true;
                case PokerMsg.Kinds.Move:
                    if (!followed.TryGetValue(m.Table, out var hand) || m.Ids == null || m.Ids.Length == 0 || m.Ids[0] != hand.seed) return false;
                    FollowMove(m.Table, hand, m.From, (PokerTable.Act)m.A, m.B);
                    return true;
                case PokerMsg.Kinds.Leave:
                    if (followed.TryGetValue(m.Table, out var left)) FollowMove(m.Table, left, m.From, PokerTable.Act.Fold, 0);
                    return false;
            }
            return false;
        }

        void FollowMove(int table, Followed hand, ulong who, PokerTable.Act act, int amount)
        {
            int seat = System.Array.IndexOf(hand.ids, (long)who);
            if (seat < 0 || !hand.table.Apply(seat, act, amount)) return;
            LayFollowed(table, hand);
        }

        void FollowGone(ulong who)
        {
            foreach (var pair in followed) FollowMove(pair.Key, pair.Value, who, PokerTable.Act.Fold, 0);
        }

        void LayFollowed(int id, Followed hand)
        {
            var t = hand.table;
            var at = hand.at;
            if (!at) return;
            for (int s = 0; s < PokerTable.Seats; s++)
                for (int i = 0; i < 2; i++)
                    at.Put(s, i, 2, t.Hands[s][i], t.Showdown && t.In[s], 0.158f);
            for (int i = 0; i < t.Board.Count; i++) at.Put(PokerTable.Seats, i, 5, t.Board[i], true, 0.162f);
            at.Chips(0, t.Pot);
            var words = new List<string> { $"Pot: {t.Pot}" };
            for (int s = 0; s < PokerTable.Seats; s++) words.Add(t.Said[s].Length > 0 ? $"{t.NameAt(s)}: {t.Said[s]}" : t.NameAt(s));
            string live = string.Join("     ", words);
            told[id] = new Told { Live = live, Done = t.Over && t.Result.Length > 0 ? t.Result : live };
        }

        /// <summary>Once a followed hand has been shown, the pot goes to whoever won it.</summary>
        void SettleWatched()
        {
            foreach (var hand in followed.Values)
            {
                if (hand.collected || !hand.table.Over || !hand.at || hand.at.Busy) continue;
                hand.collected = true;
                int taker = Mathf.Max(0, hand.table.Winner);
                if (hand.at.hands != null && taker < hand.at.hands.Length && hand.at.hands[taker]) hand.at.Collect(0, hand.at.hands[taker].position);
            }
        }

        static string Won(int paid, int staked) => paid > 0
            ? GameSettings.T($"{UiKit.FormatNumber(paid)} fiş aldı", $"takes {UiKit.FormatNumber(paid)} chips")
            : GameSettings.T(staked > 0 ? $"{UiKit.FormatNumber(staked)} fiş kaybetti" : "Kaybetti", staked > 0 ? $"loses {UiKit.FormatNumber(staked)} chips" : "Loses");

        void TellSlot(PokerMsg m, SlotStation slot)
        {
            int bet = m.Chips.Length > 3 ? m.Chips[3] : 0;
            string stood = bet > 0 ? GameSettings.T($"Bahis: {bet}", $"Bet: {bet}") + "     " : "";
            told[m.Table] = new Told { Live = stood + GameSettings.T("Makaralar dönüyor", "The reels are spinning"), Done = stood + Won(m.A, bet) };
        }

        void TellRoulette(PokerMsg m, RouletteBet bet, int result)
        {
            string on = GameSettings.T($"{bet.Label} için {m.Chips[2]} fiş", $"{m.Chips[2]} chips on {bet.Label}");
            told[m.Table] = new Told { Live = on, Done = $"{CasinoRules.RouletteWords(result)}     {on}     {Won(m.B, m.Chips[2])}" };
        }

        void TellBlackjack(PokerMsg m, IReadOnlyList<int> first, IReadOnlyList<int> second, IReadOnlyList<int> dealer, bool over)
        {
            string Valued(IReadOnlyList<int> hand) => $"{Hand(hand, false)}  = {CasinoGames.HandValue(new List<int>(hand))}";
            string theirs = GameSettings.T("Eli", "Hand") + $": {Valued(first)}" + (second != null ? $"     {Valued(second)}" : "");
            string house = "          " + GameSettings.T("Kasa", "Dealer") + ": ";
            string live = theirs + house + Hand(dealer, true);
            int paid = m.Chips.Length > 3 ? m.Chips[3] : 0;
            told[m.Table] = new Told { Live = live, Done = over ? theirs + house + Valued(dealer) + "          " + Won(paid, m.Chips[0] + m.Chips[1] + m.Chips[2]) : live };
        }

        CachedText<(ulong, int)> watchTitle;

        /// <summary>Under the table being looked on at: whose game it is and how it stands.</summary>
        void WatchPanel()
        {
            var station = CasinoStation.Watched;
            GUI.depth = -5;
            ui.Begin(PanelWidth + 30f);
            var card = new Rect(ui.Width * 0.5f - PanelWidth * 0.5f, ui.Height - 150f, PanelWidth, 104f);
            ui.Sheet(card, new Color(0.045f, 0.062f, 0.095f, 0.92f));
            int id = PokerNet.TableId(station);
            if (PokerNet.WhoPlays(station, out ulong who) && watchTitle.Stale((who, (int)station.game)))
            {
                string game = station.game switch
                {
                    CasinoGame.Slot => ((SlotStation)station).Machine.Name, CasinoGame.Roulette => GameSettings.T("Rulet", "Roulette"),
                    CasinoGame.Blackjack => "Blackjack (21)", _ => "Poker"
                };
                watchTitle.Text = $"{NetSession.NameOf(who)}  |  {game}";
            }
            ui.Label(new Rect(card.x + 30, card.y + 10, card.width - 60, 40), watchTitle.Text ?? "", 27, Color.white, TextAnchor.MiddleLeft, true);
            string words = told.TryGetValue(id, out var now) ? (station.Busy ? now.Live : now.Done) : GameSettings.T("Yeni el bekleniyor", "Waiting for the next bet");
            ui.Label(new Rect(card.x + 30, card.y + 54, card.width - 60, 38), words, 22, UiKit.Accent);
        }
    }
}
