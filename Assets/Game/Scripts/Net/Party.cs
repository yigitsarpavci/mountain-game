using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Keeps friends from being drawn inside one another: each player has their own place on a
    /// chair, in a cabin, behind a rope or beside a landing spot. Alone, everything is centred.
    /// </summary>
    public static class Party
    {
        /// <summary>For tests: stands in for the network's answer. Slot below zero: alone.</summary>
        public static int TestSlot = -1, TestCount = 1;

        public static int Slot => NetSession.Slot >= 0 ? NetSession.Slot : TestSlot;
        public static int Count => NetSession.Slot >= 0 ? NetSession.Count : TestCount;

        /// <summary>Which side of a shared seat: -1 left, 1 right, 0 middle (or alone).</summary>
        public static int Side(int slot) => slot < 0 ? 0 : (slot % 3) switch { 0 => -1, 1 => 1, _ => 0 };

        /// <summary>How far to one side this player sits on a lift, from the carrier's middle (rope: behind).</summary>
        public static Vector3 LiftSeat(LiftKind kind, Vector3 heading) => LiftSeat(kind, heading, Slot);

        /// <summary>Lift seat offset for an explicit locked slot (prevents mid-ride seat jumps on join/leave).</summary>
        public static Vector3 LiftSeat(LiftKind kind, Vector3 heading, int slot)
        {
            if (slot < 0) return Vector3.zero;
            var right = Vector3.Cross(Vector3.up, heading).normalized;
            return kind switch
            {
                LiftKind.Chair => right * (0.58f * Side(slot)),
                LiftKind.Gondola => right * (0.56f * Side(slot)),
                LiftKind.TBar => right * (0.31f * Side(slot)),
                LiftKind.RopeTow => -heading.normalized * (1.15f * (slot % 5)),
                _ => Vector3.zero        // a platter carries one: players take different ones
            };
        }

        /// <summary>Sideways from a shared spot (a station, a lift exit, a landing): 0, then either side in turn.</summary>
        public static float Beside(float spacing = 1.3f)
        {
            int slot = Slot;
            if (slot <= 0) return 0f;
            return (slot + 1) / 2 * spacing * (slot % 2 == 1 ? 1f : -1f);
        }
    }
}
