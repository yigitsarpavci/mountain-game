using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class NaturalJumpTests
    {
        [SetUp] public void Open() => MountainShape.Use(MapId.Zirve);

        [Test]
        public void TheOpenSnowIsFullOfThingsToJumpOff()
        {
            var kinds = new int[5];
            foreach (var hit in NaturalJumps.All) kinds[(int)hit.Kind]++;
            Assert.Greater(NaturalJumps.All.Count, 600);
            foreach (int n in kinds) Assert.Greater(n, 60);
        }

        [Test]
        public void TheyLeaveRunsAndLiftsAlone()
        {
            foreach (var hit in NaturalJumps.All)
                for (float s = -22f; s <= 22f; s += 11f)
                {
                    var p = hit.At + hit.Down * s;
                    if (NaturalJumps.Offset(p.x, p.y) == 0f) continue;
                    MountainShape.PisteAt(p.x, p.y, out float onPiste);
                    Assert.Less(onPiste, 0.3f, $"{hit.Kind} at {hit.At}");
                    Assert.Less(MountainShape.LiftCorridor(p.x, p.y), 0.3f, $"{hit.Kind} at {hit.At}");
                }
        }

        [Test]
        public void ALipStandsUpAndFallsAwayBelow()
        {
            foreach (var hit in NaturalJumps.All)
            {
                if (hit.Kind != NaturalHitKind.WindLip && hit.Kind != NaturalHitKind.Step) continue;
                Assert.Greater(hit.Height(-0.6f, 0f), hit.Size * 0.7f);
                Assert.Less(hit.Height(5f, 0f), 0.1f);
            }
        }

        [Test]
        public void TheirSquaresMeetTheirNeighboursFlat()
        {
            var map = MountainShape.Map;
            int across = Mathf.RoundToInt((map.MaxX - map.MinX) / 96f);
            float size = (map.MaxX - map.MinX) / across;
            foreach (var hit in NaturalJumps.All)
            {
                float edge = map.MinX + Mathf.Floor((hit.At.x - map.MinX) / size) * size;
                for (float z = -20f; z <= 20f; z += 2f) Assert.AreEqual(0f, NaturalJumps.Offset(edge + 0.01f, hit.At.y + z), 1e-5f);
            }
        }

        /// How far somebody standing at a place has to climb, at the least, to get away from a shape (m).
        static float Climb(NaturalHit hit, float along)
        {
            const int n = 14; const float cell = 2f;       // 28 m to each side
            var height = new float[2 * n + 1, 2 * n + 1]; var need = new float[2 * n + 1, 2 * n + 1];
            for (int i = 0; i <= 2 * n; i++)
            for (int j = 0; j <= 2 * n; j++)
            {
                height[i, j] = MountainShape.Height(hit.At.x + (i - n) * cell, hit.At.y + (j - n) * cell);
                need[i, j] = float.MaxValue;
            }
            int si = n + Mathf.RoundToInt(hit.Down.x * along / cell), sj = n + Mathf.RoundToInt(hit.Down.y * along / cell);
            need[si, sj] = height[si, sj];
            for (bool changed = true; changed;)
            {
                changed = false;
                for (int i = 0; i <= 2 * n; i++)
                for (int j = 0; j <= 2 * n; j++)
                {
                    if (need[i, j] == float.MaxValue) continue;
                    for (int a = -1; a <= 1; a++)
                    for (int b = -1; b <= 1; b++)
                    {
                        int k = i + a, l = j + b;
                        if (k < 0 || l < 0 || k > 2 * n || l > 2 * n) continue;
                        float top = Mathf.Max(need[i, j], height[k, l]);
                        if (top < need[k, l] - 1e-4f) { need[k, l] = top; changed = true; }
                    }
                }
            }
            // Away: lower than where they stood, at the edge of the piece looked at.
            float least = float.MaxValue;
            for (int i = 0; i <= 2 * n; i++)
            for (int j = 0; j <= 2 * n; j++)
                if ((i == 0 || j == 0 || i == 2 * n || j == 2 * n) && height[i, j] < height[si, sj]) least = Mathf.Min(least, need[i, j]);
            return least - height[si, sj];
        }

        /// Whoever goes slowly must always find a way on down, from behind the lip as well as from the landing.
        [Test]
        public void NobodyIsCaughtBehindThem()
        {
            var deep = new System.Text.StringBuilder();
            int held = 0;
            foreach (var hit in NaturalJumps.All)
                foreach (float along in new[] { -8f, 2f, 10f })
                {
                    float climb = Climb(hit, along);
                    if (climb <= 0.25f) continue;
                    held++;
                    if (held <= 12) deep.Append($"{hit.Kind} {hit.Size:0.0} at {hit.At:0}, {along:0} m along: {climb:0.00} m up\n");
                }
            Assert.AreEqual(0, held, "places where the snow holds a rider back:\n" + deep);
        }
    }
}
