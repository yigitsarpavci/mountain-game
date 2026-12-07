using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// A card table. The game says which card lies where and which way up; new cards slide
    /// out from the shoe and turned ones flip over. Chips for the bets stand on the cloth.
    /// </summary>
    public class CardStation : CasinoStation
    {
        const float DealTime = 0.42f, DealGap = 0.16f;

        public Transform shoe;
        public Transform[] hands;       // where each hand's cards go: blackjack you, dealer; poker the four seats then the middle
        public Transform[] chipSpots;   // where each seat's bet stands, then the pot

        class Laid
        {
            public Transform card;
            public int value;
            public bool up, heard;
            public float start, turned = -10f;
            public Vector3 from, to;
            public Quaternion facing;
        }

        readonly Dictionary<(int hand, int place), Laid> laid = new();
        readonly Dictionary<int, (Transform stack, int amount)> stacks = new();
        float nextDeal, busyUntil;

        public override bool Busy => Time.time < busyUntil;

        /// <summary>Where the cards of a hand lie: side by side, centred on the hand's spot.</summary>
        public static float Offset(int place, int count, float spacing) => (place - (count - 1) * 0.5f) * spacing;

        /// <param name="value">0..51, as in PokerHand.</param>
        /// <param name="shift">How far along the spot's right the whole hand is moved (a split hand sits to one side).</param>
        public void Put(int hand, int place, int count, int value, bool faceUp, float spacing = 0.165f, float shift = 0f)
        {
            if (!floor || !shoe || hands == null || hand < 0 || hand >= hands.Length || !hands[hand]) return;
            var spot = hands[hand];
            var to = spot.position + spot.right * (Offset(place, count, spacing) + shift) + Vector3.up * (0.004f + place * 0.0015f);
            if (!laid.TryGetValue((hand, place), out var item) || item.value != value)
            {
                if (item != null && item.card) Destroy(item.card.gameObject);
                nextDeal = Mathf.Max(Time.time, nextDeal) + DealGap;
                busyUntil = Mathf.Max(busyUntil, nextDeal + DealTime);
                item = new Laid { card = floor.NewCard(value), value = value, up = faceUp, start = nextDeal, from = shoe.position };
                item.card.gameObject.SetActive(false);
                laid[(hand, place)] = item;
            }
            else
            {
                if (item.up != faceUp)
                {
                    item.up = faceUp;
                    item.turned = Time.time;
                    busyUntil = Mathf.Max(busyUntil, Time.time + 0.32f);
                    floor.Sound(CasinoSounds.Kind.Flip, to, 0.8f);
                }
                // A card that has landed and must now lie elsewhere (a hand made room, or was split) slides over.
                if (item.heard && (to - item.to).sqrMagnitude > 1e-6f)
                {
                    item.from = item.card.position;
                    item.start = Time.time;
                    busyUntil = Mathf.Max(busyUntil, Time.time + DealTime);
                }
            }
            item.to = to;
            item.facing = spot.rotation;
        }

        public void Chips(int spot, int amount)
        {
            if (!floor || chipSpots == null || spot < 0 || spot >= chipSpots.Length || !chipSpots[spot]) return;
            bool has = stacks.TryGetValue(spot, out var current);
            if (has && current.amount == amount) return;
            if (has && current.stack) Destroy(current.stack.gameObject);
            if (amount <= 0) { stacks.Remove(spot); return; }
            stacks[spot] = (floor.Stack(chipSpots[spot].position, amount), amount);
            floor.Sound(CasinoSounds.Kind.Chips, chipSpots[spot].position, 0.8f);
        }

        /// <summary>The bet on a spot is taken to the winner (or the house).</summary>
        public void Collect(int spot, Vector3 to)
        {
            if (!stacks.TryGetValue(spot, out var current)) return;
            stacks.Remove(spot);
            if (current.stack) floor.Sweep(current.stack, to);
            floor.Sound(CasinoSounds.Kind.Chip, to, 0.7f, 0.25f);
        }

        /// <summary>Removes any leftover cards on a hand at or past <paramref name="keepCount"/> (e.g. after a spectator resync).</summary>
        public void Trim(int hand, int keepCount)
        {
            List<(int, int)> extra = null;
            foreach (var pair in laid)
                if (pair.Key.hand == hand && pair.Key.place >= keepCount)
                    (extra ??= new()).Add(pair.Key);
            if (extra == null) return;
            for (int i = 0; i < extra.Count; i++)
            {
                var key = extra[i];
                if (laid[key].card) Destroy(laid[key].card.gameObject);
                laid.Remove(key);
            }
        }

        public void Clear()
        {
            foreach (var item in laid.Values)
                if (item.card) Destroy(item.card.gameObject);
            laid.Clear();
            foreach (var (stack, _) in stacks.Values)
                if (stack) Destroy(stack.gameObject);
            stacks.Clear();
            nextDeal = busyUntil = 0f;
        }

        void Update()
        {
            foreach (var item in laid.Values)
            {
                if (!item.card || Time.time < item.start) continue;
                if (!item.card.gameObject.activeSelf) item.card.gameObject.SetActive(true);
                if (!item.heard)
                {
                    item.heard = true;
                    floor.Sound(CasinoSounds.Kind.Card, item.to, 0.8f, DealTime * 0.6f);
                }
                float t = Mathf.SmoothStep(0f, 1f, (Time.time - item.start) / DealTime);
                var at = Vector3.Lerp(item.from, item.to, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 0.12f);
                // A card shows its back (turned over) until it is face up.
                float turn = Mathf.Clamp01((Time.time - item.turned) / 0.3f);
                float roll = item.up ? Mathf.Lerp(180f, 0f, turn) : Mathf.Lerp(0f, 180f, turn);
                if (item.turned < 0f) roll = item.up ? 0f : 180f;
                at.y += Mathf.Sin(turn * Mathf.PI) * (turn < 1f ? 0.07f : 0f);
                item.card.SetPositionAndRotation(at, item.facing * Quaternion.Euler(0f, (1f - t) * 70f, roll));
            }
        }
    }
}
