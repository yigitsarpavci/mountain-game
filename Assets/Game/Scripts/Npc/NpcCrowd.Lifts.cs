using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Skiers done with a run take the lift up again where it can be seen: from the front of
    /// the queue they shuffle out to the loading line, the next free carrier picks them up,
    /// and they ride it to the top, where they get off and go out of sight to ski again.
    /// Whenever any of it cannot be done, they simply leave unseen as before.
    /// </summary>
    public partial class NpcCrowd
    {
        /// <summary>Someone of the crowd riding a carrier they got on at the gate.</summary>
        class Ride
        {
            public LiftLine line;
            public int carrier;
            public GameObject group;
            public Person seated, skier;
            public float time;
        }

        readonly List<Ride> rides = new();
        readonly HashSet<LiftLine> stepping = new();       // lines someone is stepping out onto

        /// <summary>Picks the carrier to step out for, if one comes in good time; false if none does.</summary>
        bool TryBoard(Person p)
        {
            var line = p.exitLine;
            if (!line || line.Loop == null || line.PlayerStepping || stepping.Contains(line)) return false;
            var loop = line.Loop;
            var kind = line.Kind;
            var heading = loop.HeadingAt(loop.BoardUp);
            var right = Vector3.Cross(Vector3.up, heading);
            float jitter = Range(-1f, 1f);
            float x = kind is LiftKind.RopeTow or LiftKind.Platter ? 0f : NpcSteering.SeatPlace(kind, 1, 0, jitter);
            var at = loop.Path.PointAt(loop.BoardUp) + LiftLayout.BesideRope(kind, heading)
                     - heading * LiftLayout.DragTrail(kind) + right * x;
            if (NetSession.Online && NetSession.SomeoneAt(at, 1.4f)) return false;
            var spot = Flat(at);
            // A cabin is met beside its doors, on the gate's side, not stood in the way of.
            if (kind == LiftKind.Gondola)
            {
                var outward = p.exit - spot;
                if (outward.sqrMagnitude > 1e-4f) spot += outward.normalized * 1.1f;
            }
            int carrier = line.NextFree(loop.BoardUp, out float seconds);
            // Time to get out there, but no long stand on the line while others pass over it.
            float walk = Vector2.Distance(p.at, spot) / BoardPace + 0.6f;
            if (carrier < 0 || seconds < walk || seconds > walk + 1.5f) return false;
            if (NetSession.Online && !LiftLayout.OnSnowAllTheWay(kind)
                && NetSession.SomeoneAt(line.carriers[carrier].position + Vector3.down * LiftLayout.DropFor(kind), 1.4f))
                return false;
            line.Reserve(carrier, true);
            stepping.Add(line);
            p.boardCarrier = carrier;
            p.boardSpot = spot;
            p.seatJitter = jitter;
            p.boardBy = seconds + 4f;
            LiftStationDetails.NotifyNpcGateScan(line);
            return true;
        }

        /// <summary>Gives up getting on: the carrier is free for others again.</summary>
        void StopBoarding(Person p)
        {
            var line = p.exitLine;
            if (line)
            {
                line.Reserve(p.boardCarrier, false);
                stepping.Remove(line);
            }
            p.boardCarrier = -1;
            p.queued = 0f;
        }

        /// <summary>Out to the loading line, then onto the carrier as it comes past.</summary>
        void Boarding(Person p, float dt, Vector3 eye)
        {
            var line = p.exitLine;
            p.boardBy -= dt;
            if (!line || line.Taken(p.boardCarrier) || p.boardBy < 0f) { StopBoarding(p); return; }
            var loop = line.Loop;
            float length = loop.Path.Length;
            float d = line.DistanceOf(p.boardCarrier, line.Clock);
            float past = Mathf.Repeat(d - loop.BoardUp + length * 0.5f, length) - length * 0.5f;
            if (past >= 0f) { GetOn(p); return; }

            var to = p.boardSpot - p.at;
            float left = to.magnitude;
            float step = Mathf.Min(left, BoardPace * dt);
            var from = p.at;
            // Through the opening in the fence, as the player goes: nothing to steer round.
            if (left > 1e-3f) p.at += to / left * step;
            sliding[p.slot] = p.at;
            motion[p.slot] = dt > 1e-4f ? (p.at - from) / dt : Vector2.zero;
            p.speed = p.advance = dt > 1e-4f ? step / dt : 0f;
            // Walking out they face where they go; on the line they turn to face up it, ready.
            var up = loop.HeadingAt(loop.BoardUp);
            var face = left > 0.3f ? to / left : new Vector2(up.x, up.z);
            var position = MountainShape.OnSnow(p.at);
            p.renderer.enabled = (position - eye).sqrMagnitude < SkierSeen * SkierSeen;
            var normal = MountainShape.Normal(p.at.x, p.at.y, 1f);
            var forward = Vector3.ProjectOnPlane(new Vector3(face.x, 0f, face.y), normal);
            var rotation = forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward, normal) : p.body.rotation;
            p.body.SetPositionAndRotation(position, Quaternion.RotateTowards(p.body.rotation, rotation, 220f * dt));
            p.turn = 0f;
            var set = p.boarder ? p.clothes.board : p.clothes.ski;
            Wear(p, set[set.Length / 2]);
        }

        /// <summary>The carrier is here: the skier becomes its passenger, in the same clothes.</summary>
        void GetOn(Person p)
        {
            var line = p.exitLine;
            int carrier = p.boardCarrier;
            StopBoarding(p);
            if (line.Taken(carrier)) return;
            if (NetSession.Online)
            {
                if (NetSession.SomeoneAt(line.SeatAt(line.Loop.BoardUp), 1.4f)) return;
                if (!LiftLayout.OnSnowAllTheWay(line.Kind)
                    && NetSession.SomeoneAt(line.carriers[carrier].position + Vector3.down * LiftLayout.DropFor(line.Kind), 1.4f))
                    return;
            }
            var group = PassengerGroup(line, carrier, LiftLayout.OnSnowAllTheWay(line.Kind));
            var seated = AddPassenger(line, carrier, group.transform, 1, 0, p.colour, p.seatJitter);
            line.Occupy(carrier, group);
            rides.Add(new Ride { line = line, carrier = carrier, group = group, seated = seated, skier = p });
            Leave(p);
            p.rest = float.MaxValue;        // back on the snow once off at the top
        }

        /// <summary>Lets riders off once their carrier has carried them past the top station.</summary>
        void FollowRides(float dt)
        {
            for (int i = rides.Count - 1; i >= 0; i--)
            {
                var ride = rides[i];
                ride.time += dt;
                bool off = !ride.line || ride.time > ride.line.Loop.Period;      // should anything go wrong
                if (!off && ride.time > 2f)
                {
                    var loop = ride.line.Loop;
                    float d = ride.line.DistanceOf(ride.carrier, ride.line.Clock);
                    off = d > loop.LeaveUp + 1.5f && d < loop.BoardDown;
                }
                if (!off) continue;
                GetOff(ride);
                rides.RemoveAt(i);
            }
        }

        void GetOff(Ride ride)
        {
            if (ride.line)
            {
                ride.line.Occupy(ride.carrier, null);
                // Occasional realistic top-ramp stumble briefly pauses the chairlift.
                if (ride.line.Kind == LiftKind.Chair && random != null && random.NextDouble() < 0.06)
                    ride.line.TriggerTopStop(4.6f);
            }
            var seated = ride.seated;
            if (seated.live != null) Release(seated.live);
            people.Remove(seated);
            for (int k = chairRiders.Count - 1; k >= 0; k--)
                if (chairRiders[k].filter == seated.filter) chairRiders.RemoveAt(k);
            if (ride.group) Destroy(ride.group);
            OnLifts--;
            // Off at the top and away: they turn up on their run again once nobody is looking.
            ride.skier.rest = Range(0.5f, 3f);
        }
    }
}
