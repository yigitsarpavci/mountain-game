using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>
    /// Verifies SummitBuilder's pure layout, clearance, procedural piste map and triangle budget
    /// invariants on both Zirve and Bansko.
    /// </summary>
    [TestFixture(MapId.Zirve)]
    [TestFixture(MapId.Bansko)]
    public class SummitTests
    {
        readonly MapId id;
        public SummitTests(MapId id) => this.id = id;

        [SetUp]
        public void UseMap() => MountainShape.Use(id);

        [OneTimeTearDown]
        public void Restore() => MountainShape.Use(MapId.Zirve);

        static Type SummitBuilderType()
        {
            const string fullName = "Mountain.EditorTools.SummitBuilder";
            var type = Type.GetType(fullName + ", Mountain.Editor");
            if (type != null) return type;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                type = asm.GetType(fullName);
                if (type != null) return type;
            }
            return null;
        }

        static (string Name, string Kind, Vector2 Position, float Radius, float Yaw, int Triangles)[] InvokePlan()
        {
            var type = SummitBuilderType();
            Assert.IsNotNull(type, "Mountain.EditorTools.SummitBuilder should be loaded in EditMode");
            var method = type.GetMethod("PlanLayout", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(method, "SummitBuilder.PlanLayout() must exist");
            return ((string, string, Vector2, float, float, int)[])method.Invoke(null, null);
        }

        static int InvokeTriangleEstimate()
        {
            var type = SummitBuilderType();
            Assert.IsNotNull(type);
            var method = type.GetMethod("EstimateTotalTriangles", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(method, "SummitBuilder.EstimateTotalTriangles() must exist");
            return (int)method.Invoke(null, null);
        }

        static Color[] InvokePisteMapPixels(int width, int height, Vector2 marker)
        {
            var type = SummitBuilderType();
            Assert.IsNotNull(type);
            var method = type.GetMethod("BuildPisteMapPixels", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(method, "SummitBuilder.BuildPisteMapPixels(int, int, Vector2) must exist");
            return (Color[])method.Invoke(null, new object[] { width, height, marker });
        }

        [Test]
        public void SummitPlanIncludesEveryRequiredFeatureKind()
        {
            var plan = InvokePlan();
            Assert.Greater(plan.Length, 20, $"{id}: summit should feel populated");

            var kinds = new HashSet<string>();
            foreach (var item in plan) kinds.Add(item.Kind);

            foreach (var required in new[]
                     {
                         "Hut", "SkiRack", "Bench", "MapBoard", "InfoBoard",
                         "Net", "WeatherMast", "SnowBank", "Groomer", "Flag", "Crowd"
                     })
                Assert.IsTrue(kinds.Contains(required), $"{id}: missing summit feature kind '{required}'");

            if (id == MapId.Bansko)
            {
                var polyana = MountainShape.Lifts[0].Top;
                var todorka = MountainShape.Lifts[2].Top;
                int nearPolyana = 0, nearTodorka = 0;
                foreach (var item in plan)
                {
                    if (Vector2.Distance(item.Position, polyana) < 60f) nearPolyana++;
                    if (Vector2.Distance(item.Position, todorka) < 60f) nearTodorka++;
                }
                Assert.GreaterOrEqual(nearPolyana, 10, "Bansko gondola top station (Polyana) should be dressed");
                Assert.GreaterOrEqual(nearTodorka, 8, "Bansko peak station (Todorka) should be dressed");
            }
        }

        [Test]
        public void EverySummitPropKeepsClearOfSpawnPistesLiftsAndSigns()
        {
            var map = MountainShape.Map;
            var plan = InvokePlan();
            var fences = LiftFence.All();
            var spawnPos = Stations.Get(0).position;
            var spawn = new Vector2(spawnPos.x, spawnPos.z);
            var startSign = id == MapId.Zirve ? new Vector2(5.5f, 13f) : map.Village + new Vector2(9f, -38f);

            var liftPoints = new List<(string label, Vector2 at)>();
            var liftSigns = new List<(string label, Vector2 at)>();
            for (int l = 0; l < MountainShape.Lifts.Length; l++)
            {
                var def = MountainShape.Lifts[l];
                var loop = new LiftLoop(l);
                var down = LiftLayout.Direction(l);
                var side = Vector3.Cross(Vector3.up, down);

                Vector2 Flat(Vector3 v) => new(v.x, v.z);
                liftPoints.Add(($"{def.Name} bottom gate", Flat(LiftSystem.Gate(loop, false))));
                if (def.Kind == LiftKind.Gondola)
                    liftPoints.Add(($"{def.Name} top gate", Flat(LiftSystem.Gate(loop, true))));
                liftPoints.Add(($"{def.Name} top exit", Flat(LiftSystem.Exit(l, false).Item1)));
                liftPoints.Add(($"{def.Name} bottom exit", Flat(LiftSystem.Exit(l, true).Item1)));
                var topSign = LiftLayout.TopStation(l) - side * 8f - down * 2f;
                liftSigns.Add(($"{def.Name} top sign", Flat(topSign)));
            }

            foreach (var item in plan)
            {
                var at = item.Position;
                float r = item.Radius;

                Assert.Less(map.EdgeDistance(at.x, at.y), map.Boundary - 15f, $"{item.Name} inside boundary");
                Assert.GreaterOrEqual(MountainShape.Normal(at.x, at.y).y, 0.74f, $"{item.Name} on gentle snow");
                Assert.GreaterOrEqual(Vector2.Distance(at, spawn), r + 5f, $"{item.Name} clear of player spawn");
                Assert.GreaterOrEqual(Vector2.Distance(at, startSign), r + 3f, $"{item.Name} clear of start signpost");

                if (id == MapId.Zirve)
                {
                    bool inLaunchLane = at.y >= 4f && at.y <= 46f && Mathf.Abs(at.x) < r + 5f;
                    Assert.IsFalse(inLaunchLane, $"{item.Name} must not block the Güneş launch corridor ahead of spawn");
                    Assert.GreaterOrEqual(at.magnitude, r + 8f, $"{item.Name} clear of central Zirve hub");
                }

                Assert.IsFalse(LiftFence.Fenced(fences, at, r + 1.4f), $"{item.Name} clear of lift fences");
                Assert.IsFalse(PisteLighting.NearLift(at, r + 4f), $"{item.Name} clear of lift cables");

                foreach (var (label, pt) in liftPoints)
                    Assert.GreaterOrEqual(Vector2.Distance(at, pt), r + 3.8f, $"{item.Name} clear of {label}");
                foreach (var (label, pt) in liftSigns)
                    Assert.GreaterOrEqual(Vector2.Distance(at, pt), r + 3f, $"{item.Name} clear of {label}");

                foreach (var piste in MountainShape.Pistes)
                {
                    piste.Project(at, out float along, out float sideways);
                    if (id == MapId.Zirve)
                    {
                        if (along < 8f || along > piste.Length - 2f) continue;
                        Assert.GreaterOrEqual(Mathf.Abs(sideways), r + 6f,
                                              $"{item.Name} clear of {piste.Name} start corridor (along {along:F1} m)");
                    }
                    else
                    {
                        if (along < -2f || along > piste.Length + 2f) continue;
                        Assert.GreaterOrEqual(Mathf.Abs(sideways), piste.HalfWidth + r + 1f,
                                              $"{item.Name} clear of {piste.Name} (along {along:F1} m)");
                    }
                }
            }
        }

        [Test]
        public void MajorSummitStructuresDoNotOverlapEachOther()
        {
            var plan = InvokePlan();
            var solid = new List<(string Name, Vector2 Position, float Radius)>();
            foreach (var item in plan)
            {
                if (item.Kind == "SnowBank" || item.Kind == "Net") continue;
                solid.Add((item.Name, item.Position, item.Radius));
            }

            for (int i = 0; i < solid.Count; i++)
            for (int j = i + 1; j < solid.Count; j++)
            {
                float dist = Vector2.Distance(solid[i].Position, solid[j].Position);
                float min = solid[i].Radius + solid[j].Radius;
                Assert.GreaterOrEqual(dist, min,
                                      $"{solid[i].Name} and {solid[j].Name} overlap (dist {dist:F2} m < {min:F2} m)");
            }
        }

        [Test]
        public void SummitTriangleBudgetStaysUnderSixtyThousand()
        {
            var plan = InvokePlan();
            int sum = 0;
            foreach (var item in plan)
            {
                Assert.Greater(item.Triangles, 0, $"{item.Name} should report positive triangles");
                sum += item.Triangles;
            }
            int reported = InvokeTriangleEstimate();
            Assert.AreEqual(sum, reported);
            Assert.Greater(reported, 15000, "summit should contain substantial 3D props");
            Assert.LessOrEqual(reported, 60000, $"{id}: summit budget {reported} exceeds 60,000 triangles");
        }

        [Test]
        public void ProceduralPisteMapHasFrameBorderAndSummitMarker()
        {
            var marker = id == MapId.Zirve ? Vector2.zero : MountainShape.Lifts[0].Top;
            const int size = 64;
            var pixels = InvokePisteMapPixels(size, size, marker);
            Assert.AreEqual(size * size, pixels.Length);

            // Corner pixel must be the dark timber frame border.
            var corner = pixels[0];
            Assert.Less(corner.r, 0.25f);
            Assert.Less(corner.g, 0.2f);
            Assert.Less(corner.b, 0.15f);

            // Pixel at the summit's map coordinate must be the bright red "You are here" dot.
            var uv = MapData.ToMap(new Vector3(marker.x, 0f, marker.y));
            int mx = Mathf.Clamp(Mathf.RoundToInt(uv.x * (size - 1)), 0, size - 1);
            int my = Mathf.Clamp(Mathf.RoundToInt(uv.y * (size - 1)), 0, size - 1);
            var dot = pixels[my * size + mx];
            Assert.Greater(dot.r, 0.75f, "summit marker dot should be red");
            Assert.Less(dot.g, 0.25f, "summit marker dot should be red");
            Assert.Less(dot.b, 0.25f, "summit marker dot should be red");
        }
    }
}
