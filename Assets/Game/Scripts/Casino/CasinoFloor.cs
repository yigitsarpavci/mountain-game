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
        public Transform[] idlers;                  // customers standing about: watching, chatting, queueing
        public Transform waiterHome, aisle;

        static readonly int[] Values = { 500, 100, 25, 5, 1 };
        static readonly string[] Suits = { "♣", "♦", "♥", "♠" };

        class Move
        {
            public Transform thing;
            public Vector3 from, to;
            public float start, duration, arc, remove;
        }

        readonly List<Move> moves = new();
        readonly List<(Transform thing, float at)> doomed = new();
        Puppet[] staff, guests, loungers;
        float[] dealingAt;

        // ----- sounds: a few sources that take turns, and the murmur of the room -----
        const int Voices = 8;
        AudioSource[] voices, murmur;
        int nextVoice;

        // ----- the waiter -----
        public enum Errand { Waiting, Bringing, Serving, Returning }

        public Errand Waiter { get; private set; }
        Puppet waiter;
        Transform tray;
        readonly Queue<Vector3> path = new();
        readonly List<Vector3> way = new();
        float walkPhase, serveFor, pace, briskness = 1.65f;
        System.Action onServed;

        void Start()
        {
            MakeSounds();
            if (!crowd || !crowd.template) return;
            staff = new Puppet[standing != null ? standing.Length : 0];
            for (int i = 0; i < staff.Length; i++)
            {
                staff[i] = crowd.MakePuppet(standing[i], i + 1);
                staff[i].Pose(default, MoveKind.Walk, 0f);
            }
            if (cashier && staff.Length > 2) cashier.cashier = staff[2];
            guests = new Puppet[seated != null ? seated.Length : 0];
            for (int i = 0; i < guests.Length; i++)
            {
                guests[i] = crowd.MakePuppet(seated[i], i * 3 + 3);
                guests[i].Pose(new PoseInput { Sit = 1f }, MoveKind.Walk, 0f);
            }
            dealingAt = new float[staff.Length];
            for (int i = 0; i < dealingAt.Length; i++) dealingAt[i] = -100f;
            loungers = new Puppet[idlers != null ? idlers.Length : 0];
            for (int i = 0; i < loungers.Length; i++)
            {
                loungers[i] = crowd.MakePuppet(idlers[i], i * 5 + 2);
                loungers[i].Pose(default, MoveKind.Walk, 0f);
            }
            if (waiterHome)
            {
                waiter = crowd.MakePuppet(waiterHome, 1);
                waiter.Pose(default, MoveKind.Walk, 0f);
                if (trayTemplate)
                {
                    tray = Instantiate(trayTemplate, waiter.transform);
                    tray.localPosition = new Vector3(0.27f, 1.2f, 0.34f);
                    tray.gameObject.SetActive(false);
                }
            }
        }

        void MakeSounds()
        {
            voices = new AudioSource[Voices];
            for (int i = 0; i < Voices; i++)
            {
                voices[i] = new GameObject("Casino Sound").AddComponent<AudioSource>();
                voices[i].dopplerLevel = 0f;
                voices[i].transform.SetParent(transform, false);
                voices[i].playOnAwake = false;
                voices[i].spatialBlend = 0.85f;
                voices[i].minDistance = 2.5f;
                voices[i].maxDistance = 22f;
                voices[i].rolloffMode = AudioRolloffMode.Linear;
            }
            var bed = new GameObject("Casino Murmur").AddComponent<AudioSource>();
            bed.dopplerLevel = 0f;
            bed.transform.SetParent(transform, false);
            bed.loop = true;
            bed.playOnAwake = false;
            bed.spatialBlend = 0f;
            bed.volume = 0f;
            murmur = new[] { bed };
        }

        /// <summary>Plays a casino sound where it happens. It is heard from near, and fades with distance.</summary>
        public void Sound(CasinoSounds.Kind kind, Vector3 at, float volume = 1f, float delay = 0f)
        {
            if (voices == null) return;
            // The next source that is free, or else the one that has been playing longest.
            AudioSource source = null;
            for (int i = 0; i < Voices && !source; i++)
            {
                var candidate = voices[(nextVoice + i) % Voices];
                if (!candidate.isPlaying) source = candidate;
            }
            source ??= voices[nextVoice];
            nextVoice = (nextVoice + 1) % Voices;
            source.transform.position = at;
            source.clip = CasinoSounds.Clip(kind);
            source.volume = Mathf.Clamp01(volume) * GameSettings.Effects;
            source.pitch = Random.Range(0.95f, 1.05f);
            if (delay > 0f) source.PlayDelayed(delay);
            else source.Play();
        }

        /// <summary>The murmur is up in the room, quieter at the door, and gone outside.</summary>
        void Hum(bool inside, bool atDoor)
        {
            var bed = murmur != null ? murmur[0] : null;
            if (!bed) return;
            float wanted = (inside ? 0.3f : atDoor ? 0.1f : 0f) * GameSettings.Effects;
            if (!bed.clip && wanted > 0f) bed.clip = CasinoSounds.Murmur;          // made on first need
            if (!bed.clip) return;
            bed.volume = Mathf.MoveTowards(bed.volume, wanted, Time.deltaTime * 0.25f);
            if (bed.volume > 0.001f && !bed.isPlaying) bed.Play();
            else if (bed.volume <= 0.001f && wanted <= 0f && bed.isPlaying) bed.Pause();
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
            int suit = Mathf.Clamp(value / 13, 0, Suits.Length - 1);
            var text = card.GetComponentInChildren<TextMesh>(true);
            text.text = PokerHand.RankName(value) + "\n" + Suits[suit];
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
            Sound(CasinoSounds.Kind.Chips, at, 0.9f);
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
            pace = 0f;
            briskness = Random.Range(1.45f, 1.85f);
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
                    if (Waiter == Errand.Bringing) { Waiter = Errand.Serving; serveFor = Random.Range(1.1f, 2f); }
                    else
                    {
                        Waiter = Errand.Waiting;
                        body.SetPositionAndRotation(waiterHome.position, waiterHome.rotation);
                    }
                    return;
                }
                var to = path.Peek() - body.position;
                to.y = 0f;
                // Sets off gently, slows for corners and to arrive, and hurries a little going back.
                float turn = to.sqrMagnitude > 1e-4f ? Vector3.Angle(body.forward, to) : 0f;
                float wanted = briskness * (Waiter == Errand.Returning ? 1.12f : 1f) * Mathf.Lerp(1f, 0.45f, turn / 90f);
                if (path.Count == 1) wanted *= Mathf.Clamp(to.magnitude / 0.8f, 0.4f, 1f);
                pace = Mathf.MoveTowards(pace, wanted, 3f * dt);
                float step = pace * dt;
                if (to.magnitude <= step) { body.position = path.Dequeue(); return; }
                body.position += to.normalized * step;
                body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(to), 420f * dt);
                walkPhase = Puppet.Stride(walkPhase, step);
                waiter.Pose(new PoseInput { Walk = 0.85f, WalkPhase = walkPhase, Hold = Waiter == Errand.Bringing ? 0.75f : 0f }, MoveKind.Walk, dt);
                return;
            }
            if (Waiter != Errand.Serving)
            {
                var waiting = StaffPose(1, Time.time, 100f);      // behind the bar like the others
                waiter.Pose(waiting, MoveKind.Walk, dt, 3f);
                return;
            }
            pace = 0f;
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

        /// <summary>
        /// A member of staff: dealing when there is business, and otherwise shifting about,
        /// glancing round the room and finding small things to do at moments of their own.
        /// </summary>
        /// <param name="since">Seconds since they last had something to deal or hand over.</param>
        static PoseInput StaffPose(int who, float now, float since)
        {
            int seed = 40 + who;
            var pose = new PoseInput
            {
                Edge = (Mathf.PerlinNoise(now * 0.22f, who * 7.7f) - 0.5f) * 0.55f,
                Look = (Mathf.PerlinNoise(who * 3.1f, now * 0.17f) - 0.5f) * 50f
            };
            if (since < 1.5f)
            {
                // Reaching out over the table with the right hand, never quite the same way twice.
                int deal = Mathf.FloorToInt((now - since) * 10f);
                pose.Hold = 0.9f;
                pose.Sip = 0.12f + (0.09f + 0.11f * Rhythm.Hash(deal, seed))
                                   * Mathf.Abs(Mathf.Sin(since * (4.5f + 3f * Rhythm.Hash(seed, deal))));
                pose.Tuck = 0.1f + 0.12f * Rhythm.Hash(deal, seed + 1);
                pose.Look *= 0.2f;
                return pose;
            }
            // The barman (the fourth) is busier than the others.
            float t = Rhythm.Since(now, seed, who == 3 ? 6f : 13f, 3.4f, out int index);
            float length = 1.4f + 2f * Rhythm.Hash(index, seed + 2);
            if (t < 0f || t > length) return pose;
            if (who == 3 || Rhythm.Hash(index, seed + 3) < 0.4f)
            {
                // Polishing a glass, or squaring up what lies in front of them.
                pose.Hold = who == 3 ? 0.8f : 0.55f;
                pose.Sip = 0.14f + 0.07f * Mathf.Sin(t * 8f);
                pose.Tuck = who == 3 ? 0.03f : 0.1f;
                pose.Look *= 0.3f;
            }
            else
            {
                // A good look to one side of the room.
                pose.Look = (Rhythm.Hash(index, seed + 4) < 0.5f ? -1f : 1f) * (25f + 30f * Rhythm.Hash(seed, index));
            }
            return pose;
        }

        /// <summary>Someone seated: what they do next, and when, is anybody's guess.</summary>
        static PoseInput GuestPose(int who, float now, out bool drinking)
        {
            int seed = 70 + who;
            var pose = new PoseInput
            {
                Sit = 1f,
                Look = (Mathf.PerlinNoise(now * 0.2f, who * 5.3f) - 0.5f) * 44f,
                Tuck = Mathf.Max(0f, Mathf.PerlinNoise(who * 9.1f, now * 0.12f) - 0.45f) * 0.3f      // leaning in
            };
            float t = Rhythm.Since(now, seed, 7f, 4.2f, out int index);
            float choice = Rhythm.Hash(index, seed + 1);
            drinking = t >= 0f && t < 3.4f && choice < 0.34f;
            if (t < 0f || t > 4.2f) return pose;
            if (drinking) { pose.Hold = 1f; pose.Sip = EmoteInfo.Raise(t); }
            else if (choice < 0.6f && t < 1.4f)
            {
                // Reaching for chips.
                pose.Hold = 0.8f;
                pose.Sip = 0.06f + 0.08f * Rhythm.Hash(seed, index);
                pose.Tuck += 0.08f;
            }
            else if (choice >= 0.6f && choice < 0.82f && t < 2.6f)
            {
                // Making a point to the others.
                pose.Hold = 0.6f;
                pose.Sip = 0.18f + 0.2f * Mathf.PerlinNoise(t * 3f, seed);
                pose.Look += Rhythm.Hash(index, seed + 2) < 0.5f ? -30f : 30f;
            }
            return pose;
        }

        /// <summary>A customer standing about: shifting, looking round, sipping a drink, now and then making a point.</summary>
        static PoseInput IdlerPose(int who, float now, out bool drinking)
        {
            int seed = 110 + who;
            var pose = new PoseInput
            {
                Edge = (Mathf.PerlinNoise(now * 0.2f, who * 6.1f) - 0.5f) * 0.6f,
                Look = (Mathf.PerlinNoise(who * 4.3f, now * 0.15f) - 0.5f) * 56f
            };
            float t = Rhythm.Since(now, seed, 9f, 4.6f, out int index);
            float choice = Rhythm.Hash(index, seed + 1);
            drinking = t >= 0f && t < 3.6f && choice < 0.4f;
            if (t < 0f || t > 4.6f) return pose;
            if (drinking) { pose.Hold = 1f; pose.Sip = EmoteInfo.Raise(t); }
            else if (choice < 0.75f && t < 2.8f)
            {
                // Talking, with a hand to help.
                pose.Hold = 0.6f;
                pose.Sip = 0.18f + 0.2f * Mathf.PerlinNoise(t * 3f, seed);
            }
            return pose;
        }

        Camera cachedCam;

        // The room's people and tables: their parts are many and small, and from further off
        // than this from the walls not one can be made out through the door, m.
        const float PeopleSeen = 18f;
        Renderer[] within;
        bool unseen;

        void ShowRoom()
        {
            if (!cachedCam || !room) return;
            bool far = !room.Contains(cachedCam.transform.position, PeopleSeen);
            // Looked up again each time it empties of eyes, so whoever came in meanwhile is caught.
            if (far == unseen) return;
            unseen = far;
            if (far)
            {
                var found = new List<Renderer>();
                foreach (var figure in GetComponentsInChildren<Puppet>(true)) found.AddRange(figure.GetComponentsInChildren<Renderer>(true));
                foreach (var table in GetComponentsInChildren<CasinoStation>(true)) found.AddRange(table.GetComponentsInChildren<Renderer>(true));
                within = found.ToArray();
            }
            if (within == null) return;
            foreach (var drawn in within)
                if (drawn) drawn.forceRenderingOff = far;
        }

        void Update()
        {
            float now = Time.time;
            for (int i = moves.Count - 1; i >= 0; i--)
            {
                var move = moves[i];
                if (!move.thing) { moves.RemoveAt(i); continue; }
                if (now < move.start) continue;
                float t = move.duration <= 0f ? 1f : Mathf.SmoothStep(0f, 1f, (now - move.start) / move.duration);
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
            if (!cachedCam) cachedCam = Camera.main;
            ShowRoom();
            bool seen = cachedCam && room && room.Contains(cachedCam.transform.position, 4f);
            Hum(seen && room.Contains(cachedCam.transform.position), seen);
            if (staff == null) return;
            float dt = Time.deltaTime;
            // A waiter on an errand carries on unwatched, or the order would hang until you came back.
            if (seen || Waiter != Errand.Waiting) WalkWaiter(dt);
            if (!seen) return;
            for (int i = 0; i < staff.Length; i++)
            {
                float since = now - dealingAt[i];
                if (i == 2 && cashier) since = now - cashier.ActedAt;
                staff[i].Pose(StaffPose(i, now, since), MoveKind.Walk, dt, 7f);
            }
            for (int i = 0; i < guests.Length; i++)
            {
                bool away = PokerChairs.Taken(i);
                if (guests[i].gameObject.activeSelf == away) guests[i].gameObject.SetActive(!away);
                if (away) continue;
                var pose = GuestPose(i, now, out bool drinking);
                guests[i].Hold(MoveKind.Walk, false, drinking && i % 2 == 0 ? Emote.Beer : Emote.None);
                guests[i].Pose(pose, MoveKind.Walk, dt, 6f);
            }
            for (int i = 0; i < loungers.Length; i++)
            {
                var pose = IdlerPose(i, now, out bool drinking);
                loungers[i].Hold(MoveKind.Walk, false, drinking ? Emote.Beer : Emote.None);
                loungers[i].Pose(pose, MoveKind.Walk, dt, 6f);
            }
        }
    }
}
