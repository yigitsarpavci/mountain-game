using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Runs the casino's room: the cards, chips and notes that move about, the people who
    /// work and play here, and the waiter who brings drinks to your seat.
    /// </summary>
    public class CasinoFloor : MonoBehaviour
    {
        public IndoorArea room;
        public Transform cardTemplate, chipTemplate, noteTemplate, trayTemplate;
        public Material[] chipColours;              // for 1, 5, 25, 100 and 500
        public Material cardRed, cardBlack;
        public NpcCrowd crowd;
        public CashierStation cashier;

        [Header("People: where they stand or sit, in this order")]
        public Transform[] standing;                // croupier, blackjack dealer, cashier, bartender
        public Transform[] seated;                  // three poker players, then others
        public Transform waiterHome, aisle;

        static readonly int[] Values = { 500, 100, 25, 5, 1 };

        class Move
        {
            public Transform thing;
            public Vector3 from, to;
            public float start, duration, arc, remove;
        }

        readonly List<Move> moves = new();
        readonly List<(Transform thing, float at)> doomed = new();
        Puppet[] staff, guests;
        float[] dealingAt;

        // ----- the waiter -----
        public enum Errand { Waiting, Bringing, Serving, Returning }

        public Errand Waiter { get; private set; }
        Puppet waiter;
        Transform tray;
        readonly Queue<Vector3> path = new();
        readonly List<Vector3> way = new();
        float walkPhase, serveFor;
        System.Action onServed;

        void Start()
        {
            if (!crowd || !crowd.template) return;
            staff = new Puppet[standing.Length];
            for (int i = 0; i < standing.Length; i++)
            {
                staff[i] = crowd.MakePuppet(standing[i], i + 1);
                staff[i].Pose(default, MoveKind.Walk, 0f);
            }
            if (cashier && staff.Length > 2) cashier.cashier = staff[2];
            guests = new Puppet[seated.Length];
            for (int i = 0; i < seated.Length; i++)
            {
                guests[i] = crowd.MakePuppet(seated[i], i * 2 + 3);
                guests[i].Pose(new PoseInput { Sit = 1f }, MoveKind.Walk, 0f);
            }
            dealingAt = new float[standing.Length];
            for (int i = 0; i < dealingAt.Length; i++) dealingAt[i] = -100f;
            waiter = crowd.MakePuppet(waiterHome, 1);
            waiter.Pose(default, MoveKind.Walk, 0f);
            if (trayTemplate)
            {
                tray = Instantiate(trayTemplate, waiter.transform);
                tray.localPosition = new Vector3(0.27f, 1.2f, 0.34f);
                tray.gameObject.SetActive(false);
            }
        }

        /// <summary>A member of staff makes a dealing movement.</summary>
        public void Gesture(int who)
        {
            if (dealingAt != null && who >= 0 && who < dealingAt.Length) dealingAt[who] = Time.time;
        }

        // ----- things on the tables -----
        public Transform NewCard(int value)
        {
            var card = Instantiate(cardTemplate, transform);
            int suit = value / 13;
            var text = card.GetComponentInChildren<TextMesh>(true);
            text.text = PokerHand.RankName(value) + "\n" + new[] { "♣", "♦", "♥", "♠" }[suit];
            var colour = suit is 1 or 2 ? cardRed : cardBlack;
            text.color = colour.GetColor("_BaseColor");
            return card;
        }

        /// <summary>How many chips of each value make an amount (the biggest first).</summary>
        public static List<int> ChipsFor(int amount, int most = 36)
        {
            var chips = new List<int>();
            for (int v = 0; v < Values.Length; v++)
                while (amount >= Values[v] && chips.Count < most)
                {
                    chips.Add(Values[v]);
                    amount -= Values[v];
                }
            return chips;
        }

        /// <summary>Stacks of chips worth an amount, standing at a place.</summary>
        public Transform Stack(Vector3 at, int amount)
        {
            var root = new GameObject("Chips").transform;
            root.SetParent(transform, false);
            root.position = at;
            var heights = new Dictionary<int, int>();
            var columns = new List<int>();
            foreach (int value in ChipsFor(amount))
            {
                if (!heights.ContainsKey(value)) { heights[value] = 0; columns.Add(value); }
                var chip = Instantiate(chipTemplate, root);
                chip.gameObject.SetActive(true);
                int column = columns.IndexOf(value);
                chip.localPosition = new Vector3((column % 3) * 0.056f - 0.056f, 0.006f + heights[value] * 0.0105f, (column / 3) * 0.056f);
                int kind = System.Array.IndexOf(Values, value);
                chip.GetComponent<Renderer>().sharedMaterial = chipColours[chipColours.Length - 1 - kind];
                heights[value]++;
            }
            return root;
        }

        public Transform NewNote(Vector3 at)
        {
            var note = Instantiate(noteTemplate, transform);
            note.gameObject.SetActive(true);
            note.position = at;
            return note;
        }

        /// <summary>Moves a thing to a place, after a delay; then removes it some time later (if remove &gt; 0).</summary>
        public void Slide(Transform thing, Vector3 to, float duration, float delay = 0f, float arc = 0f, float remove = 0f) =>
            moves.Add(new Move { thing = thing, from = thing.position, to = to, start = Time.time + delay, duration = duration, arc = arc, remove = remove });

        /// <summary>A lost (or taken) stake is drawn away and gone.</summary>
        public void Sweep(Transform stack, Vector3 to) => Slide(stack, to, 0.6f, 0.2f, 0.03f, 0.15f);

        /// <summary>Winnings tumble out and come to rest, then are gathered up.</summary>
        public void SpillChips(Vector3 at, int amount)
        {
            var chips = ChipsFor(Mathf.Min(amount, 3000), 14);
            for (int i = 0; i < chips.Count; i++)
            {
                var stack = Stack(at + Vector3.up * 0.28f, chips[i]);
                var rest = at + new Vector3(Random.Range(-0.13f, 0.13f), 0.002f * i, Random.Range(-0.08f, 0.08f));
                Slide(stack, rest, 0.35f, i * 0.07f, 0.1f, 2.2f);
            }
        }

        // ----- drinks -----
        /// <summary>Sends the waiter to a seat. Served is called when the drink is handed over.</summary>
        public bool CallWaiter(Vector3 seat, float seatHeading, System.Action served)
        {
            if (!waiter || Waiter != Errand.Waiting) return false;
            onServed = served;
            way.Clear();
            var beside = seat + Quaternion.Euler(0f, seatHeading, 0f) * new Vector3(0.78f, 0f, -0.25f);
            // Out from behind the bar to the aisle, along it, and in to the seat.
            var local = aisle.InverseTransformPoint(beside);
            // Keeps clear of the stools in front of the machines along the left wall.
            float lane = Mathf.Max(local.x, -8.6f);
            way.Add(waiterHome.position);
            way.Add(aisle.TransformPoint(new Vector3(aisle.InverseTransformPoint(waiterHome.position).x, 0f, 0f)));
            way.Add(aisle.TransformPoint(new Vector3(lane, 0f, 0f)));
            way.Add(aisle.TransformPoint(new Vector3(lane, 0f, local.z)));
            way.Add(beside);
            path.Clear();
            for (int i = 1; i < way.Count; i++) path.Enqueue(way[i]);
            Waiter = Errand.Bringing;
            waiter.transform.position = way[0];
            if (tray) tray.gameObject.SetActive(true);
            return true;
        }

        void WalkWaiter(float dt)
        {
            if (!waiter) return;
            var body = waiter.transform;
            if (Waiter == Errand.Bringing || Waiter == Errand.Returning)
            {
                if (path.Count == 0)
                {
                    if (Waiter == Errand.Bringing) { Waiter = Errand.Serving; serveFor = 1.3f; }
                    else
                    {
                        Waiter = Errand.Waiting;
                        body.SetPositionAndRotation(waiterHome.position, waiterHome.rotation);
                    }
                    return;
                }
                var to = path.Peek() - body.position;
                to.y = 0f;
                float step = 1.65f * dt;
                if (to.magnitude <= step) { body.position = path.Dequeue(); return; }
                body.position += to.normalized * step;
                body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(to), 420f * dt);
                walkPhase = Puppet.Stride(walkPhase, step);
                waiter.Pose(new PoseInput { Walk = 0.85f, WalkPhase = walkPhase, Hold = Waiter == Errand.Bringing ? 0.75f : 0f }, MoveKind.Walk, dt);
                return;
            }
            if (Waiter != Errand.Serving)
            {
                waiter.Pose(new PoseInput { Edge = Mathf.Sin(Time.time * 0.5f) * 0.12f }, MoveKind.Walk, dt, 3f);
                return;
            }
            serveFor -= dt;
            waiter.Pose(new PoseInput { Hold = 1f, Sip = 0.15f, Tuck = 0.12f }, MoveKind.Walk, dt, 6f);
            if (serveFor > 0f) return;
            onServed?.Invoke();
            onServed = null;
            if (tray) tray.gameObject.SetActive(false);
            Waiter = Errand.Returning;
            path.Clear();
            for (int i = way.Count - 2; i >= 0; i--) path.Enqueue(way[i]);
        }

        Camera cachedCam;

        void Update()
        {
            float now = Time.time;
            for (int i = moves.Count - 1; i >= 0; i--)
            {
                var move = moves[i];
                if (!move.thing) { moves.RemoveAt(i); continue; }
                if (now < move.start) continue;
                float t = Mathf.SmoothStep(0f, 1f, (now - move.start) / move.duration);
                move.thing.position = Vector3.Lerp(move.from, move.to, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * move.arc);
                if (t < 1f) continue;
                if (move.remove > 0f) doomed.Add((move.thing, now + move.remove));
                moves.RemoveAt(i);
            }
            for (int i = doomed.Count - 1; i >= 0; i--)
            {
                if (now < doomed[i].at) continue;
                if (doomed[i].thing) Destroy(doomed[i].thing.gameObject);
                doomed.RemoveAt(i);
            }

            // The people are only worth moving while someone is inside (or right at the door of) the casino.
            if (staff == null) return;
            if (!cachedCam) cachedCam = Camera.main;
            bool seen = cachedCam && room && room.Contains(cachedCam.transform.position, 4f);
            float dt = Time.deltaTime;
            // A waiter on an errand carries on unwatched, or the order would hang until you came back.
            if (seen || Waiter != Errand.Waiting) WalkWaiter(dt);
            if (!seen) return;
            for (int i = 0; i < staff.Length; i++)
            {
                float clock = now + i * 2.3f;
                float since = now - dealingAt[i];
                if (i == 2 && cashier) since = now - cashier.ActedAt;
                var pose = new PoseInput { Edge = Mathf.Sin(clock * 0.6f) * 0.1f };
                if (since < 1.5f)
                {
                    // Reaching out over the table with the right hand, a couple of times.
                    pose.Hold = 0.9f;
                    pose.Sip = 0.12f + 0.14f * Mathf.Abs(Mathf.Sin(since * 6f));
                    pose.Tuck = 0.16f;
                }
                else if (i == 3)
                    pose.Hold = Mathf.Repeat(clock, 8f) < 2.5f ? 0.8f : 0f;      // the barman polishes a glass
                staff[i].Pose(pose, MoveKind.Walk, dt, 7f);
            }
            for (int i = 0; i < guests.Length; i++)
            {
                float clock = now + i * 3.7f;
                float beat = Mathf.Repeat(clock, 11f + i);
                var pose = new PoseInput { Sit = 1f };
                if (beat < 3.2f) { pose.Hold = 1f; pose.Sip = EmoteInfo.Raise(beat); }       // a drink now and then
                else if (beat > 6f && beat < 7.2f) { pose.Hold = 0.8f; pose.Sip = 0.1f; }    // reaching for chips
                guests[i].Hold(MoveKind.Walk, false, beat < 3.2f && i % 2 == 0 ? Emote.Beer : Emote.None);
                guests[i].Pose(pose, MoveKind.Walk, dt, 6f);
            }
        }
    }
}
