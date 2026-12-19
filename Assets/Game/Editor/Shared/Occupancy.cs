using System.Collections.Generic;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>Remembers the ground each placed object takes, so nothing is built inside anything else.</summary>
    static class Occupancy
    {
        const float Cell = 12f;
        static readonly Dictionary<(int, int), List<(Vector2 at, float radius)>> grid = new();

        public static void Clear() => grid.Clear();

        static (int, int) Key(Vector2 p) => (Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell));

        public static bool Free(Vector2 at, float radius)
        {
            var (cx, cz) = Key(at);
            for (int x = cx - 1; x <= cx + 1; x++)
            for (int z = cz - 1; z <= cz + 1; z++)
            {
                if (!grid.TryGetValue((x, z), out var list)) continue;
                foreach (var (other, r) in list)
                    if ((other - at).sqrMagnitude < (radius + r) * (radius + r)) return false;
            }
            return true;
        }

        public static void Claim(Vector2 at, float radius)
        {
            if (!grid.TryGetValue(Key(at), out var list)) grid[Key(at)] = list = new List<(Vector2, float)>();
            list.Add((at, Mathf.Min(radius, Cell * 0.5f)));
        }

        public static void Claim(Vector3 at, float radius) => Claim(new Vector2(at.x, at.z), radius);

        /// <summary>A long thin thing, such as a wall or a wide sign.</summary>
        public static void ClaimLine(Vector2 from, Vector2 to, float radius)
        {
            int count = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) / radius));
            for (int i = 0; i <= count; i++) Claim(Vector2.Lerp(from, to, i / (float)count), radius);
        }
    }
}
