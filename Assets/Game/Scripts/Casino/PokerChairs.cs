using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Where friends at one poker table are drawn. Everybody sits down on the same spot, the near side of
    /// the table, so each machine keeps its own player there and puts the others in the chairs their cards
    /// lie in front of. The table's own players give up their chairs while a friend has them.
    /// </summary>
    public static class PokerChairs
    {
        static CardStation table;
        static float lookedAt = -100f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { table = null; lookedAt = -100f; }

        static CardStation Table()
        {
            if (table) return table;
            if (Time.unscaledTime - lookedAt < 2f) return null;
            lookedAt = Time.unscaledTime;
            foreach (var one in Object.FindObjectsByType<CardStation>(FindObjectsInactive.Exclude))
                if (one.game == CasinoGame.Poker) table = one;
            return table;
        }

        /// <summary>The chair (0 = the near side, then round the table) for somebody with this many lower ids
        /// at the table, seen by somebody with this many (0 for an onlooker).</summary>
        public static int Chair(int lowerThanThem, int lowerThanMe) =>
            ((lowerThanThem - lowerThanMe) % PokerTable.Seats + PokerTable.Seats) % PokerTable.Seats;

        static int Lower(ulong id, int at, bool withMe)
        {
            int n = withMe && PokerNet.Me < id ? 1 : 0;
            foreach (var other in PokerNet.Friends(at).Keys)
                if (other < id && NetSession.Instance.Others.ContainsKey(other)) n++;
            return n;
        }

        static int ChairOf(ulong friend, CardStation poker, int at)
        {
            bool playing = CasinoStation.Active == poker;
            return Chair(Lower(friend, at, playing), playing ? Lower(PokerNet.Me, at, false) : 0);
        }

        /// <summary>The place to draw a seated friend, when it is not where they say they are.</summary>
        public static bool Place(ulong friend, Vector3 where, out Vector3 place, out Quaternion facing)
        {
            place = default;
            facing = default;
            if (!NetSession.Instance) return false;
            var poker = Table();
            if (!poker || !poker.floor || poker.floor.seated == null || (poker.transform.position - where).sqrMagnitude > 16f) return false;
            int at = PokerNet.TableId(poker);
            if (PokerNet.TableOf(friend) != at) return false;
            int chair = ChairOf(friend, poker, at);
            if (chair == 0 || chair > poker.floor.seated.Length || !poker.floor.seated[chair - 1]) return false;
            var seat = poker.floor.seated[chair - 1];
            place = new Vector3(seat.position.x, where.y, seat.position.z);
            facing = seat.rotation;
            return true;
        }

        /// <summary>True while a friend sits in the chair of the table's own player number i (0..2).</summary>
        public static bool Taken(int i)
        {
            if (i >= PokerTable.Seats - 1 || !PokerNet.Online || !NetSession.Instance) return false;
            var poker = Table();
            if (!poker) return false;
            int at = PokerNet.TableId(poker);
            foreach (var friend in PokerNet.Friends(at).Keys)
                if (NetSession.Instance.Others.TryGetValue(friend, out var drawn) && drawn.Figure && ChairOf(friend, poker, at) == i + 1) return true;
            return false;
        }
    }
}
