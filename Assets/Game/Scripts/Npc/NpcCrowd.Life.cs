using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// What gives the village its life: people go about with something to do. They look into
    /// shop windows, queue for food and walk off eating it, warm their hands round a cup, sit
    /// down on a free bench for a while, walk in pairs, wave as you pass, and fidget the way
    /// people standing about do.
    /// </summary>
    public partial class NpcCrowd
    {
        enum Errand { None, Browse, Eat, Drink, Sit }

        class Haunt
        {
            public PlaceKind kind;
            public Vector3 stand, facing;       // where to stand (or sit), and which way to look
            public Vector3 approach;            // for a seat: where to turn round before sitting
            public Quaternion seatTurn;
            public readonly List<Person> queue = new();
            public Transform spot;
        }

        const float SitDown = 1.1f;             // s to settle onto a seat, or to get up
        readonly List<Haunt> haunts = new();

        /// <summary>The places in the open street that people make for.</summary>
        void FindHaunts()
        {
            haunts.Clear();
            var middle = town.At;
            foreach (var spot in FindObjectsByType<Interactable>(FindObjectsInactive.Exclude))
            {
                var kind = spot.kind;
                bool seat = kind is PlaceKind.Seat or PlaceKind.FireSeat;
                if (!seat && kind != PlaceKind.Shop && kind != PlaceKind.FoodStand && kind != PlaceKind.Bar) continue;
                var at = spot.transform.position;
                if ((Flat(at) - middle).sqrMagnitude > 85f * 85f || IndoorArea.At(at + Vector3.up)) continue;
                var place = new Haunt { kind = kind, spot = spot.transform };
                if (seat)
                {
                    bool taken = false;
                    if (seats != null)
                        foreach (var other in seats)
                            if (other && (Flat(other.position) - Flat(at)).sqrMagnitude < 0.5f) taken = true;
                    if (taken) continue;
                    place.stand = at;
                    place.seatTurn = spot.transform.rotation;
                    place.facing = Vector3.ProjectOnPlane(spot.transform.forward, Vector3.up).normalized;
                    place.approach = at + place.facing * 0.75f;
                }
                else
                {
                    var toward = spot.transform.parent ? spot.transform.parent.position - at : -spot.transform.forward;
                    toward.y = 0f;
                    if (toward.sqrMagnitude < 0.01f) continue;
                    place.facing = toward.normalized;
                    var stand = at - place.facing * 0.25f;
                    // Clear of the counter itself.
                    for (int i = 0; i < 8 && !obstacles.Free(Flat(stand), WalkerRadius); i++) stand -= place.facing * 0.25f;
                    place.stand = place.approach = stand;
                }
                if (!seat || obstacles.Free(Flat(place.approach), WalkerRadius * 0.8f)) haunts.Add(place);
            }
        }

        bool PlayerNear(Vector3 at, float within) =>
            (playerKnown && (playerAt - Flat(at)).sqrMagnitude < within * within)
            || NetSession.SomeoneAt(at, within);

        /// <summary>Gives a walker something to go and do; false if nothing suits just now.</summary>
        bool TakeErrand(Person p)
        {
            if (haunts.Count == 0 || p.leader != null) return false;
            for (int tries = 0; tries < 6; tries++)
            {
                var place = haunts[random.Next(haunts.Count)];
                if ((place.stand - p.body.position).sqrMagnitude > 45f * 45f) continue;
                bool seat = place.kind is PlaceKind.Seat or PlaceKind.FireSeat;
                if (seat && (place.queue.Count > 0 || p.carries || PlayerNear(place.stand, 2f))) continue;
                if (!seat && place.queue.Count >= 3) continue;
                if ((place.kind == PlaceKind.FoodStand || place.kind == PlaceKind.Bar) && p.holdLeft > 0f) continue;
                p.errand = place.kind switch
                {
                    PlaceKind.Seat or PlaceKind.FireSeat => Errand.Sit,
                    PlaceKind.FoodStand => Errand.Eat,
                    PlaceKind.Bar => Errand.Drink,
                    _ => Errand.Browse
                };
                p.place = place;
                place.queue.Add(p);
                p.arrived = false;
                p.target = QueueSpot(p);
                p.headway = float.MaxValue;
                p.patience = 0f;
                p.hand = 0;
                return true;
            }
            return false;
        }

        Vector3 QueueSpot(Person p)
        {
            var place = p.place;
            if (place.kind is PlaceKind.Seat or PlaceKind.FireSeat) return place.approach;
            int turn = Mathf.Max(0, place.queue.IndexOf(p));
            var at = place.stand - place.facing * (turn * 0.85f);
            at.y = MountainShape.Height(at.x, at.z);
            return at;
        }

        void DropErrand(Person p)
        {
            p.place?.queue.Remove(p);
            p.place = null;
            p.errand = Errand.None;
            p.arrived = false;
            p.sat = 0f;
        }

        /// <summary>Someone at the place they were making for. Returns false once they are done with it.</summary>
        void Attend(Person p, float dt, float clock)
        {
            var place = p.place;
            p.velocity = Vector3.zero;
            p.gait = Mathf.MoveTowards(p.gait, 0f, 12f * dt);
            if (p.errand == Errand.Sit) { Sit(p, dt, clock); return; }

            // Move up as the queue does.
            var spot = QueueSpot(p);
            if ((Flat(spot) - p.at).sqrMagnitude > 0.45f * 0.45f)
            {
                p.arrived = false;
                p.target = spot;
                p.headway = float.MaxValue;
                p.patience = 0f;
                return;
            }
            var face = Quaternion.LookRotation(place.facing);
            p.body.rotation = Quaternion.RotateTowards(p.body.rotation, face, 200f * dt);
            Wear(p, AtEase(p, clock) ? p.clothes.stand : p.clothes.standRelaxed);
            if (place.queue.IndexOf(p) > 0) return;         // waiting their turn
            p.errandLeft -= dt;
            if (p.errandLeft > 0f) return;
            // Served: off they go with it.
            if (p.errand == Errand.Eat) { p.holding = Emote.Food; p.holdLeft = Range(22f, 45f); }
            else if (p.errand == Errand.Drink)
            {
                p.holding = random.NextDouble() < 0.5 ? Emote.HotDrink : Emote.Beer;
                p.holdLeft = Range(30f, 70f);
            }
            DropErrand(p);
            NewDestination(p);
        }

        /// <summary>Turning round at a bench, settling onto it, sitting a while, and getting up again.</summary>
        void Sit(Person p, float dt, float clock)
        {
            var place = p.place;
            bool wanted = PlayerNear(place.stand, 1.3f);
            p.errandLeft -= dt;
            bool leaving = p.errandLeft <= 0f || wanted;
            p.sat = Mathf.MoveTowards(p.sat, leaving ? 0f : 1f, dt / SitDown);
            float t = Mathf.SmoothStep(0f, 1f, p.sat);
            var at = Vector3.Lerp(place.approach, place.stand, t);
            at.y = Mathf.Lerp(MountainShape.Height(at.x, at.z), place.stand.y, t);
            p.body.position = Vector3.MoveTowards(p.body.position, at, 1.4f * dt);
            p.body.rotation = Quaternion.RotateTowards(p.body.rotation, place.seatTurn, 220f * dt);
            p.at = afoot[p.slot] = Flat(p.body.position);
            Wear(p, t > 0.5f ? (p.holding != Emote.None && CupRaised(p, clock) ? p.clothes.sitDrink : p.clothes.sit) : p.clothes.stand);
            if (leaving && p.sat <= 0f)
            {
                DropErrand(p);
                NewDestination(p);
            }
        }

        /// <summary>Reaching the place: how long they will be there.</summary>
        void Arrive(Person p)
        {
            p.arrived = true;
            p.errandLeft = p.errand switch
            {
                Errand.Sit => Range(18f, 55f),
                Errand.Browse => Range(5f, 14f),
                _ => Range(4f, 9f)
            };
        }

        /// <summary>The second of a pair keeps beside the first, and they chat whenever they stop.</summary>
        void KeepBeside(Person p)
        {
            var lead = p.leader;
            var right = lead.body.right;
            right.y = 0f;
            var beside = lead.body.position + right.normalized * (p.seed % 2 == 0 ? 0.85f : -0.85f);
            if (!obstacles.Free(Flat(beside), WalkerRadius)) beside = lead.body.position - lead.body.forward * 0.9f;
            beside.y = MountainShape.Height(beside.x, beside.z);
            p.target = beside;
            p.patience = 0f;
        }

        /// <summary>How far into a gesture someone standing about is just now, and which.</summary>
        static Gesture Fidget(Person p, float clock, Gesture[] among, float often, out float act)
        {
            const float length = 2.8f;
            float since = Rhythm.Since(clock, p.seed + 21, 9f, length, out int index);
            act = 0f;
            if (since < 0f || since >= length || Rhythm.Hash(index, p.seed + 22) > often) return Gesture.None;
            act = Mathf.SmoothStep(0f, 1f, Mathf.Min(since, length - since) / 0.6f);
            return among[(int)(Rhythm.Hash(p.seed + 23, index) * among.Length) % among.Length];
        }

        /// <summary>
        /// How far someone out walking is into a moment of standing to look about, 0..1: now
        /// and then, at moments of their own, they slow to a stand for a few seconds.
        /// </summary>
        static float Hesitation(Person p, float clock)
        {
            const float length = 4.5f;
            float since = Rhythm.Since(clock, p.seed + 31, 38f, length, out int index);
            if (since < 0f || since >= length || Rhythm.Hash(index, p.seed + 32) > 0.3f) return 0f;
            return Mathf.SmoothStep(0f, 1f, Mathf.Min(since, length - since) / 1.2f);
        }

        /// <summary>
        /// A short glance aside while walking, deg (positive to the right), or 0 between glances.
        /// Each picks their own moments, side and how far they turn.
        /// </summary>
        static float Glance(Person p, float clock)
        {
            const float length = 1.8f;
            float since = Rhythm.Since(clock, p.seed + 41, 7.5f, length, out int index);
            if (since < 0f || since >= length || Rhythm.Hash(index, p.seed + 42) > 0.45f) return 0f;
            float side = Rhythm.Hash(p.seed + 43, index) < 0.5f ? -1f : 1f;
            float far = Mathf.Lerp(22f, 55f, Rhythm.Hash(index, p.seed + 44));
            return side * far * Mathf.SmoothStep(0f, 1f, Mathf.Min(since, length - since) / 0.5f);
        }

        static readonly Gesture[] Waiting = { Gesture.Warm, Gesture.Hips, Gesture.Watch, Gesture.Warm, Gesture.Goggles };
        static readonly Gesture[] Loitering = { Gesture.Goggles, Gesture.Stretch, Gesture.Watch, Gesture.Warm, Gesture.Hips, Gesture.Point };
        static readonly Gesture[] Looking = { Gesture.Point, Gesture.Hips, Gesture.Point };
        static readonly Gesture[] Talking = { Gesture.Point, Gesture.Cheer, Gesture.Hips, Gesture.Warm };
        static readonly Gesture[] Sitting = { Gesture.Warm, Gesture.Stretch, Gesture.Watch, Gesture.Point };
        static readonly Gesture[] OnSkis = { Gesture.Goggles, Gesture.Point, Gesture.Cheer, Gesture.Goggles };

        /// <summary>
        /// Someone who notices you close by turns their head to you, and now and then waves
        /// (not everyone, and not again for a good while).
        /// </summary>
        bool Notice(Person p, ref PoseInput pose, float dt, bool handsFree)
        {
            p.greeted -= dt;
            if (!playerKnown) return false;
            var off = playerAt - Flat(p.body.position);
            float range = off.magnitude;
            if (p.waving > 0f)
            {
                p.waving -= dt;
                if (handsFree)
                {
                    pose.Gesture = Gesture.Wave;
                    pose.Act = Mathf.SmoothStep(0f, 1f, Mathf.Min(p.waving, 2.2f - p.waving) / 0.4f);
                }
            }
            if (range > 7f || range < 0.3f) return p.waving > 0f;
            var facing = Flat(p.body.forward);
            float angle = -Vector2.SignedAngle(facing, off);
            if (Mathf.Abs(angle) > 100f) return p.waving > 0f;
            if (p.greeted <= 0f && range < 5f && handsFree)
            {
                p.greeted = Range(60f, 160f);
                if (random.NextDouble() < 0.3) p.waving = 2.2f;
            }
            // A glance, not a stare.
            if (p.waving > 0f || Mathf.PerlinNoise(Time.time * 0.23f, p.phase) > 0.46f) pose.Look = Mathf.Clamp(angle, -68f, 68f);
            return p.waving > 0f;
        }
    }
}
