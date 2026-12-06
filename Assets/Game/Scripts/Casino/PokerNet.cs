using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>One word between friends in the casino: poker hands, table broadcasts and waiter orders.</summary>
    public struct PokerMsg
    {
        public enum Kinds : byte { Sit, Leave, Deal, Move, AskDeal, Order, Slot, Roulette, Blackjack }

        public Kinds Kind;
        public ulong From;
        public int Table;
        /// <summary>Sit: chips. Deal: the ante. Move: what is done (PokerTable.Act). AskDeal: the ante wanted.</summary>
        public int A;
        /// <summary>Deal: the shuffle. Move: the amount.</summary>
        public int B;
        /// <summary>Deal: the friends dealt in (ids) and their chips, in seat order; -1 for none.</summary>
        public long[] Ids;
        public int[] Chips;
    }

    /// <summary>A friend's deal request kept by the dealer until the table is ready, or dropped after 15 s.</summary>
    public struct PendingDeal
    {
        public const float Lifetime = 15f;

        public bool Active { get; private set; }
        public int Stake { get; private set; }
        float askedAt;

        public void Set(int stake, float now)
        {
            Active = true;
            Stake = stake;
            askedAt = now;
        }

        public void Clear() => Active = false;

        public bool Expired(float now) => Active && now - askedAt > Lifetime;
    }

    /// <summary>
    /// Who sits at which poker table, and the words they send each other: sitting down,
    /// getting up, a deal, a move. The rules run on every machine from the same shuffle (see
    /// PokerTable), so only these few words have to travel.
    /// </summary>
    public static class PokerNet
    {
        static readonly Dictionary<int, Dictionary<ulong, int>> seated = new();

        /// <summary>A word arrived from a friend (never from ourselves).</summary>
        public static event Action<PokerMsg> Heard;
        /// <summary>A friend left the game.</summary>
        public static event Action<ulong> Dropped;

        public static bool Online => NetSession.Online;
        public static ulong Me => NetSession.Online ? NetSession.LocalId : (ulong)Mathf.Max(0, NetSession.Slot);

        /// <summary>The same number for the same table on every machine: its map and its name.</summary>
        public static int TableId(CasinoStation station)
        {
            string text = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + "/" + station.name;
            unchecked
            {
                int hash = 23;
                foreach (char c in text) hash = hash * 31 + c;
                return hash;
            }
        }

        public static void Send(PokerMsg msg)
        {
            if (!Online) return;
            msg.From = Me;
            NetSession.Instance.SendPoker(msg);
        }

        /// <summary>Friends known to sit at this table (not ourselves) and the chips they last said they had.</summary>
        public static IReadOnlyDictionary<ulong, int> Friends(int table) =>
            seated.TryGetValue(table, out var group) ? group : new Dictionary<ulong, int>();

        /// <summary>Whether any connected friend currently occupies this casino station.</summary>
        public static bool StationTaken(CasinoStation station)
        {
            if (!Online || !station || !NetSession.Instance) return false;
            var others = NetSession.Instance.Others;
            foreach (var id in Friends(TableId(station)).Keys)
                if (others.ContainsKey(id)) return true;
            return false;
        }

        /// <summary>Whether a connected friend with a lower id also occupies this casino station.</summary>
        public static bool HasEarlierFriend(CasinoStation station)
        {
            if (!Online || !station || !NetSession.Instance) return false;
            ulong mine = Me;
            var others = NetSession.Instance.Others;
            foreach (var id in Friends(TableId(station)).Keys)
                if (id < mine && others.ContainsKey(id)) return true;
            return false;
        }

        /// <summary>Packs up to 16 blackjack cards (1..13) into one 64-bit word, 4 bits per card.</summary>
        public static long PackCards(IReadOnlyList<int> cards)
        {
            long packed = 0;
            if (cards == null) return 0;
            int count = Mathf.Min(cards.Count, 16);
            for (int i = 0; i < count; i++)
                packed |= ((long)(cards[i] & 0xF)) << (i * 4);
            return packed;
        }

        /// <summary>Unpacks blackjack cards (1..13) previously packed with PackCards.</summary>
        public static List<int> UnpackCards(long packed)
        {
            var cards = new List<int>();
            for (int i = 0; i < 16; i++)
            {
                int c = (int)((packed >> (i * 4)) & 0xF);
                if (c == 0) break;
                if (c <= 13) cards.Add(c);
            }
            return cards;
        }

        /// <summary>Same for everyone on one map: which casino a word is about.</summary>
        public static int MapId()
        {
            unchecked
            {
                int hash = 17;
                foreach (char c in UnityEngine.SceneManagement.SceneManager.GetActiveScene().name) hash = hash * 31 + c;
                return hash;
            }
        }

        public static void Receive(PokerMsg msg)
        {
            // Room-wide waiter errands and table broadcasts do not change seat rosters.
            if (msg.Kind is PokerMsg.Kinds.Order or PokerMsg.Kinds.Slot or PokerMsg.Kinds.Roulette or PokerMsg.Kinds.Blackjack)
            {
                Heard?.Invoke(msg);
                return;
            }
            if (!seated.TryGetValue(msg.Table, out var group)) seated[msg.Table] = group = new Dictionary<ulong, int>();
            if (msg.Kind == PokerMsg.Kinds.Sit)
            {
                bool news = !group.ContainsKey(msg.From);
                group[msg.From] = msg.A;
                // Someone new has come to a table we sit at: let them know we are here too.
                if (news) Heard?.Invoke(new PokerMsg { Kind = PokerMsg.Kinds.Sit, From = msg.From, Table = msg.Table, A = -1 });
                return;
            }
            if (msg.Kind == PokerMsg.Kinds.Leave) group.Remove(msg.From);
            Heard?.Invoke(msg);
        }

        public static void Gone(ulong who)
        {
            foreach (var group in seated.Values) group.Remove(who);
            Dropped?.Invoke(who);
        }

        public static void Forget() => seated.Clear();
    }
}
