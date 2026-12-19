using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>Both villages: nothing stands in anything else, doors and streets are free, and they are not the same village.</summary>
    public class VillagePlanTests
    {
        static Vector2[] Rect(Vector2 at, float yaw, float w, float d)
        {
            Vector2 P(float x, float y) => at + VillagePlan.Turn(new Vector2(x * w * 0.5f, y * d * 0.5f), yaw);
            return new[] { P(-1, -1), P(1, -1), P(1, 1), P(-1, 1) };
        }

        static float Gap(Vector2[] a, Vector2[] b)
        {
            float best = float.MinValue;
            foreach (var r in new[] { a, b })
                for (int i = 0; i < 4; i++)
                {
                    var edge = (r[(i + 1) % 4] - r[i]).normalized;
                    var n = new Vector2(edge.y, -edge.x);
                    float a0 = float.MaxValue, a1 = float.MinValue, b0 = a0, b1 = a1;
                    foreach (var p in a) { float v = Vector2.Dot(p, n); a0 = Mathf.Min(a0, v); a1 = Mathf.Max(a1, v); }
                    foreach (var p in b) { float v = Vector2.Dot(p, n); b0 = Mathf.Min(b0, v); b1 = Mathf.Max(b1, v); }
                    best = Mathf.Max(best, Mathf.Max(b0 - a1, a0 - b1));
                }
            return best;
        }

        static List<(string name, Vector2[] area)> Solid(VillagePlan plan)
        {
            var list = new List<(string, Vector2[])>();
            foreach (var h in plan.Houses) list.Add((h.Name, Rect(h.At, h.Yaw, h.Width + 1f, h.Depth + 1.4f)));
            if (plan.HasCasino) list.Add(("casino", Rect(plan.Casino.At, plan.Casino.Yaw, 23f, 18.5f)));
            list.Add(("rink", Rect(plan.Rink.At, plan.Rink.Yaw, 11.8f, 19.8f)));
            list.Add(("tower", Rect(plan.Tower.At, plan.Tower.Yaw, plan.OldTown ? 9f : 4f, plan.OldTown ? 14f : 4f)));
            return list;
        }

        [Test]
        public void NothingStandsInAnythingElse([Values(false, true)] bool map)
        {
            var plan = VillagePlan.Of(map);
            var solid = Solid(plan);
            for (int i = 0; i < solid.Count; i++)
                for (int j = 0; j < i; j++)
                    Assert.Greater(Gap(solid[i].area, solid[j].area), 0.3f, $"{map}: {solid[i].name} and {solid[j].name}");
            foreach (var (spots, w, d) in new[] { (plan.Lamps, 0.6f, 0.6f), (plan.Benches, 2f, 1.2f), (plan.Racks, 3.4f, 1f), (plan.DeckRows, 4f, 1.6f), (plan.Snowmen, 1f, 1f), (new[] { plan.Stand }, 5f, 2.4f), (new[] { plan.FirePit }, 4.4f, 4.4f) })
                foreach (var spot in spots)
                    foreach (var (name, area) in solid)
                        Assert.Greater(Gap(Rect(spot.At, spot.Yaw, w, d), area), 0f, $"{map}: something at {spot.At} stands in {name}");
        }

        [Test]
        public void DoorsAndLandingPlacesAreFree([Values(false, true)] bool map)
        {
            var plan = VillagePlan.Of(map);
            var solid = Solid(plan);
            foreach (var h in plan.Houses)
                foreach (var (name, area) in solid)
                    if (name != h.Name) Assert.Greater(Gap(Rect(h.Out(0f, h.Depth * 0.5f + 2.2f), h.Yaw, 2f, 2.6f), area), 0f, $"{map}: {name} blocks the door of {h.Name}");
            // Where the fast travel and the spawn put you down.
            foreach (float z in new[] { -22f, 22f })
                foreach (var (name, area) in solid)
                    Assert.Greater(Gap(Rect(new Vector2(0f, z), 0f, 3f, 3f), area), 0f, $"{map}: {name} stands on the landing place at {z}");
        }

        [Test]
        public void PeopleStrollInTheStreetNotThroughHouses([Values(false, true)] bool map)
        {
            var plan = VillagePlan.Of(map);
            var solid = Solid(plan);
            var random = new System.Random(3);
            int inside = 0;
            for (int i = 0; i < 400; i++)
            {
                var at = plan.Stroll((float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble());
                foreach (var (_, area) in solid) if (Gap(Rect(at, 0f, 0.4f, 0.4f), area) < 0f) { inside++; break; }
            }
            Assert.Less(inside, 24, $"{map}: street points inside houses, of 400");
        }

        [Test]
        public void TheTwoVillagesDiffer()
        {
            VillagePlan a = VillagePlan.Of(true), b = VillagePlan.Of(false);
            Assert.AreNotEqual(a.OldTown, b.OldTown);
            int same = 0;
            foreach (var x in a.Houses) foreach (var y in b.Houses) if (Vector2.Distance(x.At, y.At) < 2.5f) same++;
            Assert.Less(same, 3, "houses standing in the same place in both villages");
        }
    }
}
