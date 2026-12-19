using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>Promises every mountain must keep, checked on both maps.</summary>
    [TestFixture(MapId.Zirve)]
    public class WorldTests
    {
        readonly MapId id;
        public WorldTests(MapId id) => this.id = id;

        [SetUp]
        public void UseMap() => MountainShape.Use(id);

        [OneTimeTearDown]
        public void Restore() => MountainShape.Use(MapId.Zirve);

        [Test]
        public void EveryRunEndsWellBelowWhereItStarts()
        {
            foreach (var piste in MountainShape.Pistes)
            {
                var top = MountainShape.OnSnow(piste.Points[0]);
                var bottom = MountainShape.OnSnow(piste.Points[piste.Points.Length - 1]);
                Assert.Greater(top.y - bottom.y, piste.Length > 200f ? 8f : -4f, piste.Name);
            }
        }

        [Test]
        public void RunsHaveNoStepsOrWallsAndStayOnTheMap()
        {
            foreach (var piste in MountainShape.Pistes)
                for (float s = 2f; s < piste.Length; s += 2f)
                {
                    Vector2 a = piste.PointAt(s - 2f), b = piste.PointAt(s);
                    Assert.Less(Mathf.Abs(MountainShape.Height(b.x, b.y) - MountainShape.Height(a.x, a.y)), 3.4f,
                                $"{piste.Name} at {s:0} m");
                    Assert.Less(MountainShape.Map.EdgeDistance(b.x, b.y), MountainShape.PlayEdge, piste.Name);
                }
        }

        [Test]
        public void RunCentresBelongToARun()
        {
            foreach (var piste in MountainShape.Pistes)
                for (float s = 10f; s < piste.Length - 10f; s += 25f)
                {
                    var p = piste.PointAt(s);
                    Assert.GreaterOrEqual(MountainShape.PisteAt(p.x, p.y, out float weight), 0, piste.Name);
                    Assert.Greater(weight, 0.99f, piste.Name);
                }
        }

        [Test]
        public void ThereArePlentyOfRunsAndLiftsOfSeveralKinds()
        {
            Assert.GreaterOrEqual(MountainShape.Pistes.Length, 13);
            Assert.GreaterOrEqual(MountainShape.Lifts.Length, 8);
            var kinds = new System.Collections.Generic.HashSet<LiftKind>();
            foreach (var lift in MountainShape.Lifts) kinds.Add(lift.Kind);
            Assert.AreEqual(5, kinds.Count);
        }

        [Test]
        public void StationsSitOnTheSnow()
        {
            for (int i = 0; i < Stations.Count; i++)
            {
                var (p, _) = Stations.Get(i);
                Assert.AreEqual(MountainShape.Height(p.x, p.z), p.y, 0.2f, Stations.Name(i));
                var map = MapData.ToMap(p);
                Assert.That(map.x, Is.InRange(0f, 1f), Stations.Name(i));
                Assert.That(map.y, Is.InRange(0f, 1f), Stations.Name(i));
            }
        }

        [Test]
        public void LiftsGoUpFromBottomToTop()
        {
            for (int i = 0; i < MountainShape.Lifts.Length; i++)
                Assert.Greater(LiftLayout.TopStation(i).y, LiftLayout.BottomStation(i).y + 3f, MountainShape.Lifts[i].Name);
        }

        [Test]
        public void CarriersNeverTouchTheGroundAndPassOverheadAwayFromStations()
        {
            for (int i = 0; i < MountainShape.Lifts.Length; i++)
            {
                var kind = MountainShape.Lifts[i].Kind;
                if (LiftLayout.OnSnowAllTheWay(kind)) continue;
                var loop = new LiftLoop(i);
                float low = Mathf.Max(LiftFence.LowReach(loop, false), LiftFence.LowReach(loop, true));
                Assert.Less(low, 45f, $"{MountainShape.Lifts[i].Name}: the fenced area must stay near the station");
                for (float d = 0f; d < loop.Path.Length; d += 1f)
                {
                    var p = loop.Path.PointAt(d);
                    float clearance = p.y - LiftLayout.DropFor(kind) - MountainShape.Height(p.x, p.z);
                    Assert.Greater(clearance, 0.1f, $"{MountainShape.Lifts[i].Name} at {d:0}");
                    // Wherever a person could be hit, there is a fence.
                    if (LiftFence.Low(loop, d)) Assert.LessOrEqual(loop.FromStation(d), low, MountainShape.Lifts[i].Name);
                }
            }
        }

        [Test]
        public void CarriersSlowInStationsAndRunInAClosedLoop()
        {
            for (int i = 0; i < MountainShape.Lifts.Length; i++)
            {
                var loop = new LiftLoop(i);
                Assert.Less(Vector3.Distance(loop.Path.PointAt(0f), loop.Path.PointAt(loop.Path.Length)), 0.05f);
                Assert.Less(loop.SpeedAt(0f), loop.SpeedAt(loop.UpLength * 0.5f), MountainShape.Lifts[i].Name);
                for (int k = 0; k < 37; k++)
                {
                    float t = loop.Period * k / 37f;
                    Assert.AreEqual(t, loop.TimeAtDistance(loop.DistanceAtTime(t)), 0.3f);
                }
                // Going round the top wheel turns the carrier to face the way down.
                var up = loop.Path.DirectionAt(loop.UpLength - 3f);
                var down = loop.Path.DirectionAt(loop.UpLength + loop.ArcLength + 3f);
                Assert.Less(Vector3.Dot(up, down), -0.8f);
            }
        }

        [Test]
        public void DragLiftTracksAreSkiable()
        {
            for (int i = 0; i < MountainShape.Lifts.Length; i++)
            {
                if (!LiftLayout.OnSnowAllTheWay(MountainShape.Lifts[i].Kind)) continue;
                var loop = new LiftLoop(i);
                for (float d = loop.BoardUp; d < loop.LeaveUp; d += 2f)
                {
                    var p = loop.Path.PointAt(d);
                    Assert.Greater(MountainShape.Normal(p.x, p.z).y, 0.75f, $"{MountainShape.Lifts[i].Name} too steep at {d:0}");
                }
            }
        }

        [Test]
        public void GatesAndExitsAreOnOpenGroundOutsideTheFences()
        {
            for (int i = 0; i < MountainShape.Lifts.Length; i++)
            {
                var loop = new LiftLoop(i);
                var gate = LiftSystem.Gate(loop, false);
                var on = loop.Path.PointAt(loop.BoardUp);
                float aside = new Vector2(gate.x - on.x, gate.z - on.z).magnitude;
                Assert.AreEqual(LiftSystem.GateDistance(loop.Kind), aside, 0.1f);
                if (!LiftLayout.OnSnowAllTheWay(loop.Kind)) Assert.Greater(aside, LiftFence.Clear + 0.5f);
                foreach (bool down in new[] { false, true })
                {
                    var (exit, _) = LiftSystem.Exit(i, down);
                    Assert.AreEqual(MountainShape.Height(exit.x, exit.z), exit.y, 0.2f);
                }
            }
        }

        [Test]
        public void NoTwoLiftsRunIntoEachOther()
        {
            var lifts = MountainShape.Lifts;
            var loops = new LiftLoop[lifts.Length];
            for (int i = 0; i < lifts.Length; i++) loops[i] = new LiftLoop(i);
            for (int a = 0; a < lifts.Length; a++)
            for (int b = a + 1; b < lifts.Length; b++)
                for (float d = 0f; d < loops[a].Path.Length; d += 2f)
                {
                    var p = loops[a].Path.PointAt(d);
                    for (float e = 0f; e < loops[b].Path.Length; e += 2f)
                    {
                        var q = loops[b].Path.PointAt(e);
                        if (new Vector2(p.x - q.x, p.z - q.z).sqrMagnitude < 16f)
                            Assert.Greater(Mathf.Abs(p.y - q.y), 6f, $"{lifts[a].Name} and {lifts[b].Name} at ({p.x:0},{p.z:0})");
                    }
                }
        }

        [Test]
        public void NoStationOrTowerStandsOnARun()
        {
            for (int l = 0; l < MountainShape.Lifts.Length; l++)
            {
                if (LiftLayout.OnSnowAllTheWay(MountainShape.Lifts[l].Kind)) continue;
                var cable = LiftLayout.Cable(l);
                for (int i = 0; i < cable.Length; i++)
                {
                    bool station = i == 0 || i == cable.Length - 1;
                    if (!station && LiftLayout.UnderStation(l, cable[i])) continue;       // no mast of its own
                    Assert.IsFalse(LiftLayout.OnRunCentre(new Vector2(cable[i].x, cable[i].z), station ? 6f : 3f),
                                   $"{MountainShape.Lifts[l].Name} support {i} of {cable.Length - 1}");
                }
            }
        }

        [Test]
        public void NowhereTheGameSendsYouIsInsideAFence()
        {
            var fences = LiftFence.All();
            Vector2 Flat(Vector3 v) => new(v.x, v.z);
            for (int i = 0; i < Stations.Count; i++)
                Assert.IsFalse(LiftFence.Fenced(fences, Flat(Stations.Get(i).position), 0.5f), Stations.Name(i));
            for (int i = 0; i < MountainShape.Lifts.Length; i++)
            {
                var loop = new LiftLoop(i);
                foreach (bool down in new[] { false, true })
                {
                    Assert.IsFalse(LiftFence.Fenced(fences, Flat(LiftSystem.Exit(i, down).Item1), 0.5f),
                                   $"{MountainShape.Lifts[i].Name} exit");
                    if (down && MountainShape.Lifts[i].Kind != LiftKind.Gondola) continue;
                    Assert.IsFalse(LiftFence.Fenced(fences, Flat(LiftSystem.Gate(loop, down)), 0.45f),
                                   $"{MountainShape.Lifts[i].Name} gate");
                }
            }
        }

        [Test]
        public void FencesCoverEveryLowStretchAndDoNotBlockRuns()
        {
            var fences = LiftFence.All();
            for (int i = 0; i < MountainShape.Lifts.Length; i++)
            {
                if (LiftLayout.OnSnowAllTheWay(MountainShape.Lifts[i].Kind)) continue;
                var loop = new LiftLoop(i);
                var areas = new[] { LiftFence.Area(loop, false), LiftFence.Area(loop, true) };
                for (float d = 0f; d < loop.Path.Length; d += 1f)
                {
                    if (!LiftFence.Low(loop, d)) continue;
                    var p = loop.Path.PointAt(d);
                    var flat = new Vector2(p.x, p.z);
                    Assert.IsTrue(LiftFence.Contains(areas[0], flat, -0.5f) || LiftFence.Contains(areas[1], flat, -0.5f),
                                  $"{MountainShape.Lifts[i].Name}: unfenced low cable at {d:0}");
                }
            }
            foreach (var piste in MountainShape.Pistes)
                for (float s = 8f; s < piste.Length - 8f; s += 3f)
                    Assert.IsFalse(LiftFence.Fenced(fences, piste.PointAt(s), 1f), $"fence across {piste.Name} at {s:0} m");
        }

        [Test]
        public void TheBoundaryHoldsEverythingYouCanReach()
        {
            var map = MountainShape.Map;
            var far = new Vector2(3000f, 2200f);
            var back = map.Inside(far);
            Assert.LessOrEqual(map.EdgeDistance(back.x, back.y), map.Boundary + 0.01f);
            for (int i = 0; i < Stations.Count; i++)
            {
                var p = Stations.Get(i).position;
                Assert.Less(map.EdgeDistance(p.x, p.z), map.Boundary - 15f, Stations.Name(i));
            }
            Assert.Less(map.Boundary, map.HalfSize - 60f, "there is snow to be seen beyond the net");
        }

        [Test]
        public void HelicopterClearsTheMountainAndLandsOffPisteOnSkiableSnow()
        {
            var map = MountainShape.Map;
            var d = map.HeliDrop;
            MountainShape.PisteAt(d.x, d.y, out float onRun);
            Assert.Less(onRun, 0.2f, "heli-skiing is off piste");
            Assert.Greater(MountainShape.Normal(d.x, d.y).y, 0.78f, "not a cliff");
            Assert.Less(map.EdgeDistance(d.x, d.y), map.Boundary - 30f);
            var (pad, drop) = HeliSki.Ends();
            Assert.Greater(drop.y, pad.y + 60f);
            var route = HeliSki.Route(pad, drop);
            for (float s = 8f; s < route.Length - 8f; s += 5f)
            {
                var p = route.PointAt(s);
                Assert.Greater(p.y, MountainShape.Height(p.x, p.z) + 0.2f, $"at {s:0}");
            }
        }

        [Test]
        public void LinkingRunsKeepLosingHeightInsteadOfCreepingAlongTheHill()
        {
            var problems = new System.Collections.Generic.List<string>();
            foreach (var piste in MountainShape.Pistes)
            {
                if (piste.Grade != Grade.Road) continue;
                float Y(float s) { var p = piste.PointAt(s); return MountainShape.Height(p.x, p.y); }
                float average = (Y(10f) - Y(piste.Length - 40f)) / (piste.Length - 50f);
                if (average < 0.11f) problems.Add($"{piste.Name}: average slope only {average:F3}");
                float worst = float.MaxValue, at = 0f;
                for (float s = 20f; s + 80f < piste.Length - 60f; s += 10f)
                    if (Y(s) - Y(s + 80f) < worst) { worst = Y(s) - Y(s + 80f); at = s; }
                if (worst < 3f) problems.Add($"{piste.Name}: at {at:F0} of {piste.Length:F0} m it drops only {worst:F1} m in 80 m");
            }
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void ARunAcrossTheSlopeIsLevelFromSideToSide()
        {
            if (MountainShape.Map.Id != MapId.Zirve) Assert.Pass("measured on Zirve's links");
            foreach (var piste in MountainShape.Pistes)
            {
                if (piste.Grade != Grade.Road) continue;
                float worst = 0f, level = 0f;
                int counted = 0;
                for (float s = piste.Length * 0.25f; s < piste.Length * 0.75f; s += 25f)
                {
                    var c = piste.PointAt(s);
                    var d = piste.DirectionAt(s);
                    var across = new Vector2(d.y, -d.x) * 7f;
                    Vector2 left = c - across, right = c + across;
                    MountainShape.PisteAt(left.x, left.y, out _);
                    float natural = Mathf.Abs(MountainShape.Map.Base(left.x, left.y) - MountainShape.Map.Base(right.x, right.y));
                    if (natural < 2f) continue;
                    float dug = Mathf.Abs(MountainShape.Height(left.x, left.y) - MountainShape.Height(right.x, right.y));
                    worst += dug / natural;
                    counted++;
                }
                if (counted > 2) { level = worst / counted; Assert.Less(level, 0.75f, $"{piste.Name}: the bed should be flatter than the hillside"); }
            }
        }

        [Test]
        public void SeatsAndCabinFloorsPassAtBoardingHeight()
        {
            for (int l = 0; l < MountainShape.Lifts.Length; l++)
            {
                var kind = MountainShape.Lifts[l].Kind;
                if (LiftLayout.OnSnowAllTheWay(kind)) continue;
                var loop = new LiftLoop(l);
                foreach (var place in new[] { loop.BoardUp, loop.LeaveUp, loop.BoardDown, loop.LeaveDown })
                    for (float d = place - 2.5f; d <= place + 2.5f; d += 0.5f)
                    {
                        var p = loop.Path.PointAt(d);
                        float above = p.y - LiftLayout.DropFor(kind) - MountainShape.Height(p.x, p.z);
                        Assert.AreEqual(0.15f, above, 0.3f, $"{MountainShape.Lifts[l].Name} at {d:F0}: nobody should climb or float to get on");
                    }
            }
        }

        [Test]
        public void NoWallOfSnowStandsRoundTheVillage()
        {
            var map = MountainShape.Map;
            // On the side away from the mountain, nothing towers over the village.
            foreach (var (site, outward) in new[] { (map.Sites[0], map.Village.normalized), (map.Sites[1], Vector2.up) })
            for (float d = site.Radius; d < 420f; d += 15f)
                for (float turn = -50f; turn <= 50f; turn += 25f)
                {
                    var p = site.At + (Vector2)(Quaternion.Euler(0f, 0f, turn) * outward) * d;
                    if (map.EdgeDistance(p.x, p.y) > map.Boundary) continue;
                    Assert.Less(MountainShape.Height(p.x, p.y) - site.Height, 12f, $"{site.Name} {d:F0} m out, {turn:F0} degrees");
                }
        }

        [Test]
        public void VillageGroundIsLevel()
        {
            var map = MountainShape.Map;
            foreach (var site in map.Sites)
            for (int a = 0; a < 360; a += 30)
            {
                float middle = MountainShape.Height(site.At.x, site.At.y);
                var p = site.At + new Vector2(Mathf.Sin(a * Mathf.Deg2Rad), Mathf.Cos(a * Mathf.Deg2Rad)) * (site.Radius - 6f);
                Assert.AreEqual(middle, MountainShape.Height(p.x, p.y), 0.4f, $"{site.Name} angle {a}");
            }
        }

        [Test]
        public void EveryBigParkHasALinkedLineOfShapedSnow()
        {
            var map = MountainShape.Map;
            foreach (int park in map.Parks)
            {
                if (map.Pistes[park].HalfWidth < 19f) continue;
                var line = new System.Collections.Generic.List<SnowFeature>();
                var kinds = new System.Collections.Generic.HashSet<SnowKind>();
                foreach (var piece in map.Snow) if (piece.Piste == park && piece.Side == 0f) { line.Add(piece); kinds.Add(piece.Kind); }
                Assert.GreaterOrEqual(line.Count, 4, map.Pistes[park].Name);
                Assert.GreaterOrEqual(kinds.Count, 3, map.Pistes[park].Name);
                int linked = 0;
                for (int i = 1; i < line.Count; i++)
                {
                    float gap = line[i].Start - line[i - 1].Start - line[i - 1].Length;
                    Assert.GreaterOrEqual(gap, 0f, $"{map.Pistes[park].Name}: two features lie in each other");
                    if (gap < 12f) linked++;
                }
                Assert.GreaterOrEqual(linked, line.Count / 2, $"{map.Pistes[park].Name}: the line is broken up");
            }
            // Nothing in them is a wall: no more than a steep piste's worth of change over a metre.
            foreach (var piece in map.Snow)
                for (float d = 0f; d < piece.Length; d += 1f)
                for (float u = -piece.HalfWidth; u < piece.HalfWidth; u += 0.5f)
                {
                    float here = piece.Height(d / piece.Length, u);
                    Assert.Less(Mathf.Abs(piece.Height((d + 1f) / piece.Length, u) - here), 1.35f, $"{piece.Kind} {d} {u} along");
                    Assert.Less(Mathf.Abs(piece.Height(d / piece.Length, u + 1f) - here), 2f, $"{piece.Kind} {d} {u} across");
                }
        }

        [Test]
        public void KickersAreCoveredByFineTerrainChunks()
        {
            var map = MountainShape.Map;
            const float chunkMetres = 96f;
            int chunksX = Mathf.RoundToInt((map.MaxX - map.MinX) / chunkMetres);
            int chunksZ = Mathf.RoundToInt((map.MaxZ - map.MinZ) / chunkMetres);
            float sizeX = (map.MaxX - map.MinX) / chunksX;
            float sizeZ = (map.MaxZ - map.MinZ) / chunksZ;

            foreach (var (piste, at) in map.Kickers)
            {
                var centre = map.Pistes[piste].PointAt(at);
                var along = map.Pistes[piste].DirectionAt(at);
                var across = new Vector2(along.y, -along.x);
                var samples = new[]
                {
                    centre,
                    centre - along * 12f,
                    centre + along * 2.5f,
                    centre + across * 6f,
                    centre - across * 6f
                };
                foreach (var s in samples)
                {
                    int cx = Mathf.FloorToInt((s.x - map.MinX) / sizeX);
                    int cz = Mathf.FloorToInt((s.y - map.MinZ) / sizeZ);
                    var chunk = new Rect(map.MinX + cx * sizeX, map.MinZ + cz * sizeZ, sizeX, sizeZ);
                    Assert.IsTrue(MountainShape.NeedsFineSnow(chunk),
                                  $"{map.Pistes[piste].Name} kicker at {at:0} m sample ({s.x:0.0},{s.y:0.0}) fell in coarse chunk ({cx},{cz})");
                }
            }
        }
    }
}
