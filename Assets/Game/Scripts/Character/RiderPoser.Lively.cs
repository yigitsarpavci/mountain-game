using UnityEngine;

namespace Mountain
{
    public static partial class RiderPoser
    {
        /// <summary>Where your own hands are held in first person skiing, from the head: just inside the lower edge of the view.</summary>
        static readonly Vector3 SeenHand = new(0.27f, -0.29f, 0.5f);

        static float Not(float share) => 1f - Mathf.Clamp01(Mathf.Abs(share));

        /// <summary>
        /// A rider at speed is never a statue: the trunk leads every change of edge, the outside hand drives
        /// through the turn, and the hands keep working to stay in balance. Nothing moves standing still.
        /// </summary>
        static void Lively(ref RiderPose p, in PoseInput i)
        {
            if (!i.Skiing || i.Board || i.Mounted || i.Sledging || i.Atv) return;
            float free = Not(i.Drag) * Not(i.Rope) * Not(i.Sit) * Not(i.Climb) * Not(i.Ice) * Not(i.Wing)
                         * Not(i.Fly) * Not(i.Grab) * Not(i.BrakeTurn) * Not(i.RailAcross) * Not(i.Push) * Not(i.HandCarry);
            if (free < 0.01f) return;
            float ride = free * Not(i.Tuck) * Not(i.Air) * Not(i.Brake) * Mathf.Clamp01(i.Speed * 1.6f);
            float seen = free * (1f - 0.6f * Mathf.Clamp01(i.Air)) * Mathf.Clamp01(i.OwnEyes);
            if (ride < 0.01f && seen < 0.01f) return;

            float carve = Mathf.Clamp(i.Lean / FullCarveLean, -1f, 1f), lead = Mathf.Clamp(i.Edge - carve, -1f, 1f);
            float a = Mathf.Sin(i.Idle * 3.1f), b = Mathf.Sin(i.Idle * 4.7f + 1.3f), c = Mathf.Sin(i.Idle * 7.3f + 0.4f);
            var moved = Bow(ref p, ride * new Vector3(0.05f * lead + 0.012f * a, 0f, 0.04f * Mathf.Abs(lead) + 0.012f * b));
            float twist = ride * (13f * lead + 2.5f * a + 1.2f * c);
            TwistChest(ref p, twist);
            var round = Quaternion.Euler(0f, twist, 0f);

            Vector3 Hand(Vector3 hand, float side, in PoseInput k, in RiderPose q)
            {
                hand = q.Chest + round * (hand + moved - q.Chest);
                if (seen > 0.01f)
                {
                    // A planted pole still has to reach the snow.
                    float plant = k.PlantSide * side > 0f ? Mathf.Sin(Mathf.Clamp01(k.Plant) * Mathf.PI) : 0f;
                    hand = Vector3.Lerp(hand, q.Head + new Vector3(side * Mathf.Lerp(SeenHand.x, 0.15f, k.Tuck), Mathf.Lerp(SeenHand.y, -0.27f, k.Tuck), SeenHand.z), seen * 0.82f * (1f - 0.55f * plant));
                }
                bool outside = carve * side < 0f;
                var turn = outside ? new Vector3(0f, 0.06f, 0.07f) : new Vector3(side * 0.06f, -0.03f, -0.02f);
                return hand + ride * (turn * Mathf.Abs(carve)
                                      + new Vector3(side * 0.03f, 0.05f, 0.04f) * Mathf.Abs(lead)
                                      + new Vector3(side * 0.016f * b,
                                                    0.022f * Mathf.Sin(k.Idle * 5.3f + side * 1.1f) + 0.008f * c,
                                                    0.02f * Mathf.Sin(k.Idle * 3.9f + side * 1.7f)));
            }
            Rehand(ref p, i, Hand(p.HandL, -1f, i, p), Hand(p.HandR, 1f, i, p));
        }

        /// <summary>On a board in first person: the front hand out ahead of you, the back one lower at the side, in the stance turned down the board.</summary>
        static void SeenOnBoard(ref RiderPose p, in PoseInput i)
        {
            float seen = Mathf.Clamp01(i.OwnEyes) * Not(i.Drag) * Not(i.Rope) * Not(i.Sit) * Not(i.Wing) * Not(i.Fly)
                         * Not(i.Grab) * Not(i.RailAcross) * (1f - 0.6f * Mathf.Clamp01(i.Air));
            if (!i.Board || seen < 0.01f || i.Mounted || i.Sledging || i.Atv) return;
            bool rightLeads = i.Switch > 0.5f;
            // They rise and fall with the turns and the bumps, the front one leading into each change of edge.
            float carve = Mathf.Clamp(i.Lean / FullCarveLean, -1f, 1f), lead = Mathf.Clamp(i.Edge - carve, -1f, 1f);
            float go = Mathf.Clamp01(i.Speed * 1.6f), a = Mathf.Sin(i.Idle * 3.3f), b = Mathf.Sin(i.Idle * 4.9f + 1.1f);
            var front = p.Head + new Vector3(-0.1f, -0.24f, 0.6f)
                        + go * new Vector3(0.1f * carve + 0.08f * lead + 0.012f * b, 0.05f * Mathf.Abs(lead) + 0.022f * a, 0.02f * b);
            var rear = p.Head + new Vector3(0.34f, -0.27f, 0.48f)
                       + go * new Vector3(0.06f * carve - 0.05f * lead + 0.014f * a, 0.06f * Mathf.Abs(carve) + 0.026f * b, 0.03f * a);
            // Crouched low the arms come in front, higher up in the view.
            front += i.Tuck * new Vector3(0.02f, 0.1f, 0.04f);
            rear += i.Tuck * new Vector3(-0.12f, 0.1f, 0.14f);
            var restL = rightLeads ? rear : front; var restR = rightLeads ? front : rear;
            Rehand(ref p, i, Vector3.Lerp(p.HandL, restL, seen * 0.92f), Vector3.Lerp(p.HandR, restR, seen * 0.9f));
        }
    }
}
