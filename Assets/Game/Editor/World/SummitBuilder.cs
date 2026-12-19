using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Dresses the mountain's summit arrival and start areas (station 0 of Zirve, plus the
    /// and the two high stations of Gündoğdu) with a
    /// solid timber-and-stone alpine hut, ski racks, benches, roofed piste map and info boards,
    /// safety nets with padded posts, a weather mast, snow banks, a parked piste groomer,
    /// thick 3D flags and small groups of standing/seated skiers drawn from NpcBuilder's crowd.
    /// Everything is placed clear of pistes, lifts, gates, exits, existing signs and spawn,
    /// claims Occupancy so forests keep clear, and merges cleanly via StaticMerger.
    /// </summary>
    public static class SummitBuilder
    {
        public const int MaxTriangleBudget = 120000;
        const int EstimatedCrowdFigureTriangles = 2600;

        struct PlannedItem
        {
            public string Name;
            public string Kind;
            public Vector2 Position;
            public Vector2 EndPosition;     // used for multi-span safety net runs
            public float Radius;
            public float Yaw;
            public int Variant;             // hut style, crowd count, net spans, flag colour
            public int Triangles;
            public string Title;
            public string Subtitle;
            public Vector2 MapMarker;
        }

        // Reusable materials & procedural meshes for one build pass.
        static string assetFolder;
        static Func<string, Color, float, Material> makeMat;
        static Func<string, Color, Material> makeGlassMat;
        static Material beam, boards, stone, shingle, snow, steel, iron, dark, windowGlow, lampGlow;
        static Material glass, orangeNet, rescueRed, yellow, solar, planks;
        static Material[] accentColours;
        static Mesh cyl8, cyl10, snowDome, octaGem, benchModel;

        // ---------------------------------------------------------------- pure layout & validation

        /// <summary>
        /// Plans the full summit layout for the currently selected MountainShape.Map without
        /// creating scene objects. Used both by Build() and by EditMode tests.
        /// </summary>
        public static (string Name, string Kind, Vector2 Position, float Radius, float Yaw, int Triangles)[] PlanLayout()
        {
            var items = BuildPlan(checkOccupancy: false);
            var result = new (string, string, Vector2, float, float, int)[items.Count];
            for (int i = 0; i < items.Count; i++)
                result[i] = (items[i].Name, items[i].Kind, items[i].Position, items[i].Radius, items[i].Yaw, items[i].Triangles);
            return result;
        }

        /// <summary>Total estimated triangles for the active map's summit additions.</summary>
        public static int EstimateTotalTriangles()
        {
            int total = 0;
            foreach (var item in BuildPlan(checkOccupancy: false)) total += item.Triangles;
            return total;
        }

        /// <summary>
        /// Checks whether a footprint centred at <paramref name="at"/> with <paramref name="radius"/>
        /// keeps clear of spawn, the launch sightline, pistes, lifts, fences, gates, exits,
        /// existing signs and steep cliffs on the active map.
        /// </summary>
        public static bool ClearOfHazards(Vector2 at, float radius, bool isZirve,
                                          IReadOnlyList<Vector2[]> fences,
                                          IReadOnlyList<Vector2> liftZones,
                                          IReadOnlyList<Vector2> signSpots,
                                          bool checkOccupancy = false)
        {
            var map = MountainShape.Map;
            if (map.EdgeDistance(at.x, at.y) >= map.Boundary - 20f) return false;
            if (MountainShape.Normal(at.x, at.y).y < 0.76f) return false;

            // Keep clear of player spawn and (on Zirve) the straight launch corridor down Güneş.
            float spawnMin = radius + 5.5f;
            if ((at - map.Spawn).sqrMagnitude < spawnMin * spawnMin) return false;
            if (isZirve && at.y >= 4f && at.y <= 46f && Mathf.Abs(at.x) < radius + 5.5f) return false;

            // Keep clear of the Start Signpost and all lift top/bottom signs.
            foreach (var sign in signSpots)
            {
                float d = radius + 3.4f;
                if ((at - sign).sqrMagnitude < d * d) return false;
            }

            // Keep clear of every lift's fenced area, cables, boarding gates and arrival exits.
            if (LiftFence.Fenced(fences, at, radius + 1.8f)) return false;
            if (PisteLighting.NearLift(at, radius + 4.4f)) return false;
            foreach (var zone in liftZones)
            {
                float d = radius + 4.0f;
                if ((at - zone).sqrMagnitude < d * d) return false;
            }

            // Keep clear of every piste's start line and skied corridor.
            if (isZirve)
            {
                // Leave the central summit hub open where all six spokes fan out.
                if (at.magnitude < radius + 8.5f) return false;
                foreach (var piste in MountainShape.Pistes)
                {
                    piste.Project(at, out float along, out float sideways);
                    if (along < 6f || along > piste.Length - 2f) continue;
                    float corridor = along < 44f ? 6.5f : Mathf.Min(piste.HalfWidth * 0.85f, 14f);
                    if (Mathf.Abs(sideways) < radius + corridor) return false;
                }
            }
            else
            {
                foreach (var piste in MountainShape.Pistes)
                {
                    piste.Project(at, out float along, out float sideways);
                    float keep = piste.HalfWidth + radius + 1.2f;
                    if (along >= -2f && along <= piste.Length + 2f && Mathf.Abs(sideways) < keep) return false;
                    float startKeep = piste.HalfWidth * 0.75f + radius + 2.5f;
                    if ((at - piste.Points[0]).sqrMagnitude < startKeep * startKeep) return false;
                }
            }

            if (checkOccupancy && !Occupancy.Free(at, radius + 0.6f)) return false;
            return true;
        }

        /// <summary>
        /// Generates a procedural piste map image for the summit board using MapData.Paint,
        /// framed with a dark alpine border, a north indicator and a bright marker at the summit.
        /// </summary>
        public static Color[] BuildPisteMapPixels(int width, int height, Vector2 markerWorld)
        {
            var pixels = MapData.Paint(width, height);
            var border = new Color(0.16f, 0.11f, 0.07f, 1f);
            var trim = new Color(0.86f, 0.82f, 0.72f, 1f);
            int frame = Mathf.Max(3, Mathf.Min(width, height) / 42);

            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                bool outer = x < frame || x >= width - frame || y < frame || y >= height - frame;
                bool inner = x == frame || x == width - frame - 1 || y == frame || y == height - frame - 1;
                if (outer) pixels[y * width + x] = border;
                else if (inner) pixels[y * width + x] = trim;
            }

            // "You are here" bullseye marker at the summit location.
            var uv = MapData.ToMap(new Vector3(markerWorld.x, 0f, markerWorld.y));
            float mx = Mathf.Clamp01(uv.x) * (width - 1);
            float my = Mathf.Clamp01(uv.y) * (height - 1);
            float outerR = Mathf.Max(5f, width * 0.032f);
            float innerR = outerR * 0.56f;
            int minX = Mathf.Max(frame + 1, Mathf.FloorToInt(mx - outerR - 1));
            int maxX = Mathf.Min(width - frame - 2, Mathf.CeilToInt(mx + outerR + 1));
            int minY = Mathf.Max(frame + 1, Mathf.FloorToInt(my - outerR - 1));
            int maxY = Mathf.Min(height - frame - 2, Mathf.CeilToInt(my + outerR + 1));
            var ringCol = new Color(0.96f, 0.94f, 0.88f, 1f);
            var dotCol = new Color(0.9f, 0.1f, 0.08f, 1f);
            for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                float d = Mathf.Sqrt((x - mx) * (x - mx) + (y - my) * (y - my));
                if (d <= innerR) pixels[y * width + x] = dotCol;
                else if (d <= outerR) pixels[y * width + x] = ringCol;
            }

            // Small north arrow chevron in the upper-right corner.
            int cx = width - frame - Mathf.Max(12, width / 12);
            int cy = height - frame - Mathf.Max(14, height / 11);
            int arm = Mathf.Max(6, width / 32);
            for (int dy = -arm; dy <= arm; dy++)
            for (int dx = -arm; dx <= arm; dx++)
            {
                int px = cx + dx, py = cy + dy;
                if (px <= frame || px >= width - frame - 1 || py <= frame || py >= height - frame - 1) continue;
                bool shaft = Mathf.Abs(dx) <= 1 && dy <= arm - 1;
                bool head = dy >= 0 && Mathf.Abs(dx) <= (arm - dy) && Mathf.Abs(dx) >= (arm - dy) - 2;
                if (shaft || head) pixels[py * width + px] = border;
            }
            return pixels;
        }

        static void GatherMapKeepOuts(out List<Vector2[]> fences, out List<Vector2> liftZones, out List<Vector2> signSpots)
        {
            fences = LiftFence.All();
            liftZones = new List<Vector2>();
            signSpots = new List<Vector2>();
            var map = MountainShape.Map;

            // Mirror SignBuilder.StartSign placement so we never collide with it.
            var startSign = new Vector2(5.5f, 13f);
            signSpots.Add(startSign);

            for (int l = 0; l < MountainShape.Lifts.Length; l++)
            {
                var def = MountainShape.Lifts[l];
                var loop = new LiftLoop(l);
                var down = LiftLayout.Direction(l);
                var side = Vector3.Cross(Vector3.up, down);

                void Add3(List<Vector2> list, Vector3 v) => list.Add(new Vector2(v.x, v.z));
                Add3(liftZones, LiftSystem.Gate(loop, false));
                if (def.Kind == LiftKind.Gondola) Add3(liftZones, LiftSystem.Gate(loop, true));
                Add3(liftZones, LiftSystem.Exit(l, false).Item1);
                Add3(liftZones, LiftSystem.Exit(l, true).Item1);
                liftZones.Add(def.Top);
                liftZones.Add(def.Bottom);

                var topSign = LiftLayout.TopStation(l) - side * 8f - down * 2f;
                var botSign = LiftLayout.BottomStation(l) - side * 8.4f + down * 3f;
                Add3(signSpots, topSign);
                Add3(signSpots, botSign);
            }
        }

        static Vector2? FindClearSpot(Vector2 wanted, float radius, bool isZirve,
                                      IReadOnlyList<Vector2[]> fences, IReadOnlyList<Vector2> liftZones,
                                      IReadOnlyList<Vector2> signSpots, List<(Vector2 pos, float rad)> placed,
                                      bool checkOccupancy, bool allowNestle = false)
        {
            bool Fits(Vector2 at)
            {
                if (!ClearOfHazards(at, radius, isZirve, fences, liftZones, signSpots, checkOccupancy)) return false;
                float pad = allowNestle ? 0.15f : 0.65f;
                foreach (var (other, r) in placed)
                {
                    float min = radius + r + pad;
                    if ((at - other).sqrMagnitude < min * min) return false;
                }
                return true;
            }

            if (Fits(wanted)) return wanted;
            for (int ring = 1; ring <= 10; ring++)
            {
                float dist = ring * 1.15f;
                for (int a = 0; a < 12; a++)
                {
                    float ang = a * (Mathf.PI * 2f / 12f);
                    var candidate = wanted + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * dist;
                    if (Fits(candidate)) return candidate;
                }
            }
            return null;
        }

        static List<PlannedItem> BuildPlan(bool checkOccupancy)
        {
            var map = MountainShape.Map;
            bool isZirve = true;        // the hub of Zirve itself; Gündoğdu's two stations, below, are judged as open hillside
            GatherMapKeepOuts(out var fences, out var liftZones, out var signSpots);

            var items = new List<PlannedItem>();
            var placed = new List<(Vector2 pos, float rad)>();

            void TryAdd(string name, string kind, Vector2 wanted, float radius, float yaw, int triangles,
                        int variant = 0, string title = null, string subtitle = null, Vector2 mapMarker = default,
                        bool allowNestle = false)
            {
                var spot = FindClearSpot(wanted, radius, isZirve, fences, liftZones, signSpots, placed, checkOccupancy, allowNestle);
                if (spot == null) return;
                placed.Add((spot.Value, radius));
                items.Add(new PlannedItem
                {
                    Name = name,
                    Kind = kind,
                    Position = spot.Value,
                    Radius = radius,
                    Yaw = yaw,
                    Variant = variant,
                    Triangles = triangles,
                    Title = title,
                    Subtitle = subtitle,
                    MapMarker = mapMarker
                });
            }

            void TryAddNet(string name, Vector2 from, Vector2 to, int spans)
            {
                // Validate every post along the net run so it never clips a piste, lift, sign or structure.
                for (int i = 0; i <= spans; i++)
                {
                    var p = Vector2.Lerp(from, to, i / (float)spans);
                    if (!ClearOfHazards(p, 0.6f, isZirve, fences, liftZones, signSpots, checkOccupancy)) return;
                    foreach (var (other, r) in placed)
                        if ((p - other).sqrMagnitude < (r + 0.65f) * (r + 0.65f)) return;
                }
                for (int i = 0; i <= spans; i++)
                    placed.Add((Vector2.Lerp(from, to, i / (float)spans), 0.6f));
                float yaw = Mathf.Atan2(to.x - from.x, to.y - from.y) * Mathf.Rad2Deg;
                items.Add(new PlannedItem
                {
                    Name = name,
                    Kind = "Net",
                    Position = from,
                    EndPosition = to,
                    Radius = 0.6f,
                    Yaw = yaw,
                    Variant = spans,
                    Triangles = spans * 210 + 90
                });
            }

            if (isZirve)
            {
                var zirveMarker = Vector2.zero;

                // NW plateau (between Snow Park 270° and Güneş 0°, directly visible front-left from spawn):
                TryAdd("Zirve Kiosk", "Hut", new Vector2(-15.5f, 13.8f), 3.6f, 135f, 1680,
                       variant: 0, title: "ZİRVE BÜFESİ", subtitle: "Sıcak çay • Salep • İlk yardım");
                TryAdd("NW Ski Rack", "SkiRack", new Vector2(-10.2f, 16.6f), 1.45f, 145f, 520, variant: 0);
                TryAdd("NW Bench", "Bench", new Vector2(-11.4f, 8.4f), 1.15f, 55f, 170, variant: 0, title: "Zirve Bankı");
                TryAdd("Hut Crowd", "Crowd", new Vector2(-10.8f, 11.6f), 1.25f, 135f, 3 * EstimatedCrowdFigureTriangles, variant: 3, allowNestle: true);

                // NE plateau (between Güneş 0° and Kartal 90°, right beside Gondola arrival & visible front-right):
                TryAdd("Piste Map Board", "MapBoard", new Vector2(12.2f, 12.6f), 1.75f, 225f, 380,
                       title: "PİST HARİTASI  •  ZİRVE 2400 m",
                       subtitle: "Mavi: Kolay  •  Kırmızı: Orta  •  Siyah: Zor  •  Park",
                       mapMarker: zirveMarker);
                TryAdd("Info Board", "InfoBoard", new Vector2(15.6f, 9.8f), 1.55f, 245f, 360,
                       title: "ZİRVE BİLGİ PANOSU",
                       subtitle: "Rakım: 2400 m  •  Kar: 165 cm\nSıcaklık: -6 °C  •  Rüzgar: 18 km/s KB\nTüm pistler ve liftler açık\nAcil Dağ Kurtarma: 112");
                TryAdd("NE Ski Rack", "SkiRack", new Vector2(19.6f, 10.8f), 1.45f, 220f, 520, variant: 1);
                TryAdd("NE Bench A", "Bench", new Vector2(10.8f, 16.8f), 1.15f, 190f, 170 + EstimatedCrowdFigureTriangles, variant: 1, title: "Manzara Bankı");
                TryAdd("NE Bench B", "Bench", new Vector2(16.6f, 14.8f), 1.15f, 230f, 170, variant: 0, title: "Zirve Bankı");
                TryAdd("Map Readers", "Crowd", new Vector2(9.6f, 10.0f), 1.15f, 45f, 2 * EstimatedCrowdFigureTriangles, variant: 2, allowNestle: true);
                TryAdd("Arrival Crowd", "Crowd", new Vector2(13.8f, 17.8f), 1.25f, 210f, 3 * EstimatedCrowdFigureTriangles, variant: 3);

                // SSE service pocket (between Vadi 135° and Uçurum 180°, no lifts):
                TryAdd("Piste Groomer", "Groomer", new Vector2(13.2f, -31.5f), 3.3f, 335f, 2850, variant: 0);
                TryAdd("South Ski Rack", "SkiRack", new Vector2(10.8f, -24.4f), 1.45f, 340f, 520, variant: 2);

                // SSW alpine ridge (between Uçurum 180° and Orman 225°, no lifts):
                TryAdd("Weather Mast", "WeatherMast", new Vector2(-12.2f, -29.0f), 1.6f, 180f, 760, variant: 0);
                TryAdd("South Bench", "Bench", new Vector2(-10.6f, -23.8f), 1.15f, 25f, 170 + EstimatedCrowdFigureTriangles, variant: 1, title: "Güney Bankı");
                TryAdd("South Crowd", "Crowd", new Vector2(-13.8f, -25.2f), 1.15f, 160f, 2 * EstimatedCrowdFigureTriangles, variant: 2);

                // Flags framing the plaza & weather station:
                TryAdd("Flag NE 1", "Flag", new Vector2(10.4f, 20.0f), 0.6f, 130f, 145, variant: 0);
                TryAdd("Flag NE 2", "Flag", new Vector2(13.4f, 20.8f), 0.6f, 135f, 145, variant: 1);
                TryAdd("Flag NW 1", "Flag", new Vector2(-11.0f, 20.2f), 0.6f, 125f, 145, variant: 0);
                TryAdd("Flag NW 2", "Flag", new Vector2(-19.2f, 9.8f), 0.6f, 140f, 145, variant: 2);
                TryAdd("Flag S 1", "Flag", new Vector2(-10.4f, -26.8f), 0.6f, 150f, 145, variant: 3);
                TryAdd("Flag S 2", "Flag", new Vector2(10.0f, -27.2f), 0.6f, 145f, 145, variant: 0);

                // Safety nets & padded posts along shoulders and behind the groomer bay:
                TryAddNet("Safety Net NW", new Vector2(-21.8f, 10.2f), new Vector2(-18.2f, 20.0f), 3);
                TryAddNet("Safety Net Groomer", new Vector2(10.8f, -35.6f), new Vector2(17.4f, -33.0f), 3);
                TryAddNet("Safety Net South", new Vector2(-15.6f, -32.6f), new Vector2(-10.6f, -34.8f), 2);

                // Sculpted snow banks nestled behind the hut, groomer blade, and edges:
                TryAdd("Snow Bank NW 1", "SnowBank", new Vector2(-15.8f, 19.6f), 1.35f, 35f, 340, variant: 0, allowNestle: true);
                TryAdd("Snow Bank NW 2", "SnowBank", new Vector2(-16.2f, 8.6f), 1.3f, 75f, 260, variant: 1, allowNestle: true);
                TryAdd("Snow Bank NE", "SnowBank", new Vector2(17.8f, 18.0f), 1.3f, 120f, 260, variant: 1, allowNestle: true);
                TryAdd("Snow Bank Groomer", "SnowBank", new Vector2(17.4f, -29.0f), 1.35f, 335f, 340, variant: 2, allowNestle: true);
                TryAdd("Snow Bank Mast", "SnowBank", new Vector2(-15.2f, -29.6f), 1.35f, 15f, 340, variant: 0, allowNestle: true);
            }
            isZirve = false;
            {
                // Gündoğdu: the meadow at the top of its gondola
                // and the top of the steep chair, its true summit.
                static Vector2 On(float x, float z) => ZirveMap.GunPeak + new Vector2(x, z);
                Vector2 TopOf(string lift) => System.Array.Find(MountainShape.Lifts, l => l.Name == lift).Top;
                var meadow = TopOf("Taşköy Gondolu");
                var ridge = TopOf("Sarp Telesiyej");

                // --- 1. The meadow (Taşköy Gondolu's top station) ---
                // East arrival terrace (clear of Gondola fence/gate/exit and south of Köy Yolu):
                TryAdd("Meadow Hut", "Hut", On(27.5f, 279.0f), 3.6f, 315f, 1680,
                       variant: 0, title: "YAYLA DAĞ EVİ", subtitle: "Sıcak içecek • Pist danışma");
                TryAdd("Meadow Rack E", "SkiRack", On(22.2f, 271.5f), 1.45f, 310f, 520, variant: 0);
                TryAdd("Meadow Bench E1", "Bench", On(21.4f, 277.8f), 1.15f, 285f, 170 + EstimatedCrowdFigureTriangles, variant: 1, title: "Yayla Bankı");
                TryAdd("Meadow Bench E2", "Bench", On(26.5f, 272.2f), 1.15f, 330f, 170, variant: 0, title: "Manzara Bankı");
                TryAdd("Meadow Crowd E", "Crowd", On(23.2f, 275.0f), 1.2f, 315f, 3 * EstimatedCrowdFigureTriangles, variant: 3);
                TryAdd("Meadow Weather Mast", "WeatherMast", On(33.5f, 286.5f), 1.6f, 180f, 760, variant: 0);

                // West arrival terrace (clear of Gondola fence and east of Eski Pist):
                TryAdd("Meadow Map Board", "MapBoard", On(-2.2f, 268.2f), 1.75f, 45f, 380,
                       title: "PİST HARİTASI  •  GÜNDOĞDU",
                       subtitle: "Mavi: Kolay  •  Kırmızı: Orta  •  Siyah: Zor  •  Bağlantı",
                       mapMarker: meadow);
                TryAdd("Meadow Info Board", "InfoBoard", On(-4.4f, 272.8f), 1.55f, 65f, 360,
                       title: "YAYLA BİLGİ PANOSU",
                       subtitle: "Kar: 145 cm\nSıcaklık: -4 °C  •  Rüzgar: 12 km/s B\nZirve çıkışı: Dereboyu ve Yayla Telesiyej\nAcil Dağ Kurtarma: 112");
                TryAdd("Meadow Rack W", "SkiRack", On(-1.4f, 276.6f), 1.45f, 75f, 520, variant: 1);
                TryAdd("Meadow Bench W", "Bench", On(-5.6f, 277.5f), 1.15f, 70f, 170, variant: 0, title: "Zirve Bankı");
                TryAdd("Meadow Groomer", "Groomer", On(-1.8f, 286.2f), 3.3f, 25f, 2850, variant: 0);
                TryAdd("Meadow Map Readers", "Crowd", On(0.2f, 270.4f), 1.15f, 225f, 2 * EstimatedCrowdFigureTriangles, variant: 2, allowNestle: true);
                TryAdd("Meadow Crowd W", "Crowd", On(1.4f, 274.2f), 1.15f, 260f, 2 * EstimatedCrowdFigureTriangles, variant: 2);

                TryAdd("Meadow Flag 1", "Flag", On(21.6f, 269.0f), 0.6f, 120f, 145, variant: 1);
                TryAdd("Meadow Flag 2", "Flag", On(24.6f, 268.8f), 0.6f, 125f, 145, variant: 0);
                TryAdd("Meadow Flag 3", "Flag", On(0.8f, 265.2f), 0.6f, 115f, 145, variant: 2);
                TryAdd("Meadow Flag 4", "Flag", On(-4.2f, 264.6f), 0.6f, 110f, 145, variant: 3);

                TryAddNet("Meadow Net E", On(33.0f, 274.5f), On(34.0f, 283.0f), 3);
                TryAddNet("Meadow Net W", On(-7.8f, 281.5f), On(-5.4f, 290.0f), 3);

                TryAdd("Meadow Bank E1", "SnowBank", On(30.2f, 284.2f), 1.35f, 35f, 340, variant: 0, allowNestle: true);
                TryAdd("Meadow Bank E2", "SnowBank", On(30.4f, 273.0f), 1.3f, 110f, 260, variant: 1, allowNestle: true);
                TryAdd("Meadow Bank W1", "SnowBank", On(0.2f, 281.4f), 1.35f, 20f, 340, variant: 2, allowNestle: true);
                TryAdd("Meadow Bank W2", "SnowBank", On(-7.6f, 274.5f), 1.3f, 70f, 260, variant: 1, allowNestle: true);

                // --- 2. The ridge (Sarp Telesiyej's top station) ---
                TryAdd("Ridge Shelter", "Hut", On(-436.0f, -1028.0f), 3.0f, 175f, 1120,
                       variant: 1, title: "SARP KURTARMA", subtitle: "Zirve İstasyonu");
                TryAdd("Ridge Map Board", "MapBoard", On(-443.5f, -1024.5f), 1.75f, 160f, 380,
                       title: "PİST HARİTASI  •  SARP",
                       subtitle: "Sarp • Şahin • Kurt Boğazı",
                       mapMarker: ridge);
                TryAdd("Ridge Info Board", "InfoBoard", On(-429.2f, -1024.8f), 1.55f, 195f, 360,
                       title: "SARP ZİRVE BİLGİ",
                       subtitle: "Kar: 210 cm\nSıcaklık: -9 °C  •  Rüzgar: 26 km/s B\nDik yamaçlara dikkat\nAcil Dağ Kurtarma: 112");
                TryAdd("Ridge Rack", "SkiRack", On(-440.5f, -1022.5f), 1.45f, 175f, 520, variant: 2);
                TryAdd("Ridge Bench", "Bench", On(-431.8f, -1022.2f), 1.15f, 180f, 170, variant: 0, title: "Sarp Bankı");
                TryAdd("Ridge Mast", "WeatherMast", On(-445.5f, -1029.8f), 1.6f, 180f, 760, variant: 0);
                TryAdd("Ridge Crowd", "Crowd", On(-436.0f, -1021.8f), 1.2f, 175f, 3 * EstimatedCrowdFigureTriangles, variant: 3);
                TryAdd("Ridge Flag 1", "Flag", On(-441.5f, -1029.8f), 0.6f, 130f, 145, variant: 0);
                TryAdd("Ridge Flag 2", "Flag", On(-429.8f, -1029.6f), 0.6f, 140f, 145, variant: 1);
                TryAddNet("Ridge Net", On(-443.5f, -1034.2f), On(-429.0f, -1034.8f), 4);
                TryAdd("Ridge Bank 1", "SnowBank", On(-440.5f, -1032.4f), 1.35f, 10f, 340, variant: 0, allowNestle: true);
                TryAdd("Ridge Bank 2", "SnowBank", On(-431.8f, -1032.0f), 1.3f, 155f, 260, variant: 1, allowNestle: true);
            }

            return items;
        }

        // ---------------------------------------------------------------- scene construction

        /// <summary>
        /// Builds the summit props and standing crowd under a single "Summit" root object,
        /// claims Occupancy for each footprint (keeping forests and rocks clear), and leaves
        /// everything ready for StaticMerger.Merge.
        /// </summary>
        public static void Build(string folder, Func<string, Color, float, Material> material,
                                 Func<string, Color, Material> glassMaterial, Material signPlanks, NpcCrowd crowd)
        {
            assetFolder = folder;
            makeMat = material;
            makeGlassMat = glassMaterial;
            planks = signPlanks;
            InitLook();

            var root = new GameObject("Summit").transform;
            var items = BuildPlan(checkOccupancy: true);
            int seed = 101 + (int)MountainShape.Map.Id * 37;

            foreach (var item in items)
            {
                if (item.Kind == "Net")
                {
                    Occupancy.ClaimLine(item.Position, item.EndPosition, 1.3f);
                    BuildSafetyNet(root, item.Name, item.Position, item.EndPosition, item.Variant);
                    continue;
                }

                Occupancy.Claim(item.Position, item.Radius + 1.4f);
                var at = MountainShape.OnSnow(item.Position);
                switch (item.Kind)
                {
                    case "Hut":
                        BuildHut(root, item.Name, at, item.Yaw, item.Variant == 1, item.Title, item.Subtitle);
                        break;
                    case "SkiRack":
                        BuildSkiRack(root, item.Name, at, item.Yaw, seed + item.Variant * 19);
                        break;
                    case "Bench":
                        BuildBench(root, item.Name, at, item.Yaw, item.Title, item.Variant == 1, crowd, seed);
                        break;
                    case "MapBoard":
                        BuildMapBoard(root, item.Name, at, item.Yaw, item.Title, item.Subtitle, item.MapMarker);
                        break;
                    case "InfoBoard":
                        BuildInfoBoard(root, item.Name, at, item.Yaw, item.Title, item.Subtitle);
                        break;
                    case "WeatherMast":
                        BuildWeatherMast(root, item.Name, at, item.Yaw);
                        break;
                    case "Groomer":
                        BuildGroomer(root, item.Name, item.Position, item.Yaw);
                        break;
                    case "Flag":
                        BuildFlag(root, item.Name, at, item.Yaw, item.Variant);
                        break;
                    case "SnowBank":
                        BuildSnowBank(root, item.Name, at, item.Yaw, item.Variant);
                        break;
                    case "Crowd":
                        BuildCrowdGroup(root, item.Name, item.Position, item.Yaw, item.Variant, crowd, seed);
                        break;
                }
                seed += 13;
            }
            if (MountainShape.Map is ZirveMap)
            {
                BuildPeakTop(root, crowd, seed, ZirveMap.AkPeak, "Akdoruk", "Boğaz pisti: kolay iniş\nDiğerleri ileri düzey",
                             297f, 125f, 45f, 215f);
                BuildPeakTop(root, crowd, seed + 7, ZirveMap.KaPeak, "Karadoruk",
                             "Geçit pisti: en kolay iniş\nKarakış ve Kuzey Duvarı: yalnız uzmanlar", 245f, 145f, 35f, 305f);
            }
            BuildParkVenues(root, crowd, seed + 400);
            BuildWesternStations(root, crowd, seed + 200);
        }

        /// <summary>
        /// The western mountains get the same dressing as Zirve: at every lift's two stations a
        /// hut, racks, benches, a crowd, flags and snow banks to the side of the station, a
        /// parked groomer at each foot, and snow banks and flags along every run.
        /// </summary>
        static void BuildWesternStations(Transform root, NpcCrowd crowd, int seed)
        {
            int n = 0;
            bool Place(Vector2 at, float radius, bool rigid = false)
            {
                if (LiftLayout.OnRunCentre(at, radius + 6f) || !Occupancy.Free(at, radius + 1f)) return false;
                // A bench, a rack or a hut stands on one level: on a steep bit of hill one end of
                // it hung in the air. Those go only where the snow under them is fairly even.
                if (rigid && Uneven(at, radius) > 0.22f + radius * 0.12f) return false;
                Occupancy.Claim(at, radius + 1.2f);
                return true;
            }
            for (int l = 0; l < MountainShape.Lifts.Length; l++)
            {
                var def = MountainShape.Lifts[l];
                var down = LiftLayout.Direction(l);
                var side = Vector3.Cross(Vector3.up, down);
                var flatDown = new Vector2(down.x, down.z).normalized;
                var flatSide = new Vector2(side.x, side.z).normalized;
                foreach (bool top in new[] { false, true })
                {
                    var station = top ? def.Top : def.Bottom;
                    float away = top ? 1f : -1f;
                    for (int sgn = -1; sgn <= 1; sgn += 2)
                    {
                        Vector2 At(float across, float along) => station + flatSide * (sgn * across) + flatDown * (away * along);
                        float yaw = Mathf.Atan2(-sgn * flatSide.x, -sgn * flatSide.y) * Mathf.Rad2Deg;
                        void Try(string kind, float across, float along, float radius, Action<Vector2, Vector3> build)
                        {
                            // Something that stands on one level is moved about the station a little
                            // until the snow under it is even enough, instead of being left out.
                            bool rigid = kind is "rack" or "bench" or "groomer" or "mast";      // a hut has its stone base
                            var at = At(across, along);
                            bool placed = false;
                            foreach (var (dx, dy) in rigid
                                         ? new[] { (0f, 0f), (0f, 6f), (0f, -6f), (5f, 0f), (-5f, 0f), (5f, 8f), (5f, -8f), (-5f, 8f), (-5f, -8f), (0f, 12f), (0f, -12f), (10f, 0f) }
                                         : new[] { (0f, 0f) })
                            {
                                var tried = At(across + dx, along + dy);
                                if (rigid && Uneven(tried, radius) > 0.22f + radius * 0.12f) continue;
                                if (!Place(tried, radius)) continue;
                                at = tried; placed = true; break;
                            }
                            if (!placed) return;
                            build(at, MountainShape.OnSnow(at));
                            seed += 11; n++;
                        }
                        string tag = $"{def.Name} {(top ? "Üst" : "Alt")} {sgn}";
                        Try("rack", 17f, 2f, 1.45f, (at, foot) => BuildSkiRack(root, tag + " Rack", foot, yaw, seed));
                        Try("bench", 19f, -3f, 1.15f, (at, foot) => BuildBench(root, tag + " Bench", foot, yaw, "Bank", sgn > 0, crowd, seed));
                        Try("crowd", 21f, 5f, 1.2f, (at, foot) => BuildCrowdGroup(root, tag + " Crowd", at, yaw, 3 + (seed & 1), crowd, seed));
                        Try("flag", 16f, -7f, 0.6f, (at, foot) => BuildFlag(root, tag + " Flag", foot, yaw, seed & 3));
                        Try("bank", 24f, 0f, 1.35f, (at, foot) => BuildSnowBank(root, tag + " Bank", foot, yaw, seed % 3));
                        Try("bank2", 15f, 10f, 1.3f, (at, foot) => BuildSnowBank(root, tag + " Bank B", foot, yaw + 40f, (seed + 1) % 3));
                        if (sgn > 0 && !top)
                        {
                            Try("hut", 28f, 6f, 3.8f, (at, foot) => BuildHut(root, tag + " Hut", foot, yaw, false, def.Name.ToUpper(new System.Globalization.CultureInfo("tr-TR")), "Sıcak içecek • Dinlenme"));
                            Try("groomer", 30f, -12f, 3.3f, (at, foot) => BuildGroomer(root, tag + " Groomer", at, yaw + 90f));
                        }
                        if (top && sgn < 0)
                            Try("mast", 24f, 8f, 1.6f, (at, foot) => BuildWeatherMast(root, tag + " Mast", foot, yaw));
                    }
                }
            }
            // Along every western run: banks at the shoulders and a flag now and then.
            foreach (var piste in MountainShape.Pistes)
            {
                if (piste.Grade == Grade.Road || piste.Points.Length == 0) continue;
                var start = piste.PointAt(0f);
                for (float d = 140f; d < piste.Length - 80f; d += 95f)
                {
                    var at = piste.PointAt(d);
                    var dir = piste.DirectionAt(d);
                    var perp = new Vector2(dir.y, -dir.x);
                    foreach (float sgn in new[] { -1f, 1f })
                    {
                        var spot = at + perp * sgn * (piste.HalfWidthAt(d) + 3.5f + (seed % 3));
                        if (!Place(spot, 1.4f)) continue;
                        float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg + (sgn > 0 ? 90f : -90f);
                        if ((int)(d / 95f) % 3 == 0) BuildFlag(root, piste.Name + " Flag", MountainShape.OnSnow(spot), yaw, seed & 3);
                        else BuildSnowBank(root, piste.Name + " Bank", MountainShape.OnSnow(spot), yaw, seed % 3);
                        seed += 7; n++;
                    }
                }
            }
            Debug.Log($"Western stations: {n} pieces");
        }

        static readonly (string title, string line)[] MountainCafes =
        {
            ("KARTAL YUVASI KAFE", "Sıcak içecek • Manzara"), ("ÇAM ALTI", "Salep • Çorba"), ("BUZ SAATİ", "Kahve • Tost"), ("SON VİRAJ", "Sıcak çikolata • Dinlenme"),
            ("KIRAĞI KULÜBESİ", "Çay • Sıcak şarap"), ("PATİKA KAFE", "Kahve • Kek"), ("RÜZGARALTI", "Çorba • Çay"), ("DAĞ EVİ", "Salep • Simit")
        };

        /// <summary>
        /// Places to stop all over the mountain: a hut, deckside benches, racks, flags and watchers at every snow park, and
        /// along each run every few hundred metres a small cafe or a spot to look out from.
        /// </summary>
        static void BuildParkVenues(Transform root, NpcCrowd crowd, int seed)
        {
            static bool OnSomeRun(Vector2 at, float reach)
            {
                foreach (var piste in MountainShape.Pistes)
                {
                    piste.Project(at, out float along, out float sideways);
                    if (along > 0.5f && along < piste.Length - 0.5f && Mathf.Abs(sideways) < piste.HalfWidthAt(along) + reach) return true;
                }
                return false;
            }
            int n = 0, cafe = 0;
            bool Try(Piste run, float d, float side, float beyond, float radius, float level, Action<Vector2, Vector3, float> build)
            {
                foreach (float move in new[] { 0f, 12f, -12f, 24f, -24f })
                foreach (float more in new[] { 0f, 3.5f })
                {
                    float at = Mathf.Clamp(d + move, 5f, run.Length - 5f);
                    var dir = run.DirectionAt(at);
                    var across = new Vector2(dir.y, -dir.x) * side;
                    var spot = run.PointAt(at) + across * (run.HalfWidthAt(at) + beyond + more);
                    if (OnSomeRun(spot, radius + 0.8f)) continue;
                    if (!Occupancy.Free(spot, radius + 1f) || Uneven(spot, radius) > level) continue;
                    Occupancy.Claim(spot, radius + 1.2f);
                    build(spot, MountainShape.OnSnow(spot), Mathf.Atan2(-across.x, -across.y) * Mathf.Rad2Deg);
                    n++; seed += 13;
                    return true;
                }
                return false;
            }
            foreach (int index in MountainShape.Map.Parks)
            {
                var run = MountainShape.Pistes[index];
                string title = run.Name.ToUpper(new System.Globalization.CultureInfo("tr-TR"));
                for (float d = 30f; d < run.Length - 30f; d += 70f)
                foreach (float side in new[] { -1f, 1f })
                {
                    int turn = (int)(d / 70f) + (side > 0f ? 2 : 0);
                    if (turn % 4 == 0)
                        Try(run, d, side, 6.5f, 3.8f, 2.6f, (_, foot, yaw) => BuildHut(root, run.Name + " Kafe " + (int)d, foot, yaw, d > 100f, title + " KAFE", "Sıcak içecek • Müzik"));
                    if (turn % 4 == 1) Try(run, d, side, 3f, 1.15f, 0.5f, (_, foot, yaw) => BuildBench(root, run.Name + " Bench " + (int)d, foot, yaw, "Bank", true, crowd, seed));
                    if (turn % 4 == 2) Try(run, d, side, 3f, 1.45f, 0.55f, (_, foot, yaw) => BuildSkiRack(root, run.Name + " Rack " + (int)d, foot, yaw, seed));
                    if (turn % 2 == 1) Try(run, d + 20f, side, 2.2f, 1.2f, 1f, (at, _, yaw) => BuildCrowdGroup(root, run.Name + " Crowd " + (int)d, at, yaw, 3, crowd, seed));
                    Try(run, d + 35f, side, 1.4f, 0.6f, 1f, (_, foot, yaw) => BuildFlag(root, run.Name + " Flag " + (int)d, foot, yaw, seed & 3));
                }
            }
            for (int i = 0; i < MountainShape.Pistes.Length; i++)
            {
                var run = MountainShape.Pistes[i];
                if (run.Grade is Grade.Road or Grade.Park) continue;
                int stop = i;
                for (float d = 170f + i * 37f % 90f; d < run.Length - 90f; d += 290f, stop++)
                {
                    float side = stop % 2 == 0 ? 1f : -1f;
                    if (stop % 2 == 0 && cafe < 14)
                    {
                        var (title, line) = MountainCafes[cafe % MountainCafes.Length];
                        if (Try(run, d, side, 6.5f, 3.8f, 2.6f, (_, foot, yaw) => BuildHut(root, "Mountain Cafe " + cafe, foot, yaw, true, title, line)))
                        {
                            cafe++;
                            Try(run, d + 9f, side, 5f, 1.45f, 0.6f, (_, foot, yaw) => BuildSkiRack(root, run.Name + " Cafe Rack", foot, yaw, seed));
                            Try(run, d - 9f, side, 5f, 1.15f, 0.55f, (_, foot, yaw) => BuildBench(root, run.Name + " Cafe Bench", foot, yaw, "Bank", false, crowd, seed));
                            Try(run, d - 12f, side, 4f, 1.2f, 1f, (at, _, yaw) => BuildCrowdGroup(root, run.Name + " Cafe Crowd", at, yaw, 3, crowd, seed));
                            continue;
                        }
                    }
                    Try(run, d, side, 5f, 1.15f, 0.55f, (_, foot, yaw) => BuildBench(root, run.Name + " Lookout", foot, yaw + 180f, "Bank", stop % 3 == 0, crowd, seed));
                    Try(run, d + 6f, side, 4f, 0.6f, 1f, (_, foot, yaw) => BuildFlag(root, run.Name + " Lookout Flag", foot, yaw, seed & 3));
                }
            }
            Debug.Log($"Park venues: {n} pieces, {cafe} mountain cafes");
        }

        /// <summary>What stands on a western top: a warming hut, a weather mast and a place to look out from.</summary>
        static void BuildPeakTop(Transform root, NpcCrowd crowd, int seed, Vector2 peak, string name, string advice,
                                 float hutBearing, float mastBearing, float boardBearing, float benchBearing)
        {
            // By bearing and metres from the summit, between the lifts' top stations and the runs' starts.
            (Vector3 foot, float yaw) Spot(float bearing, float metres, float radius)
            {
                var way = new Vector2(Mathf.Sin(bearing * Mathf.Deg2Rad), Mathf.Cos(bearing * Mathf.Deg2Rad));
                var at = peak + way * metres;
                Occupancy.Claim(at, radius + 1.4f);
                return (MountainShape.OnSnow(at), bearing + 180f);       // facing in, to whoever arrives
            }
            string height = $"{Mathf.RoundToInt(MountainShape.Map.Altitude(MountainShape.Height(peak.x, peak.y)) / 10f) * 10} m";
            string upper = name.ToUpper(new System.Globalization.CultureInfo("tr-TR"));
            var hut = Spot(hutBearing, 17f, 3.6f);
            BuildHut(root, $"{name} Hut", hut.foot, hut.yaw, true, upper, height);
            var mast = Spot(mastBearing, 14f, 1.2f);
            BuildWeatherMast(root, $"{name} Mast", mast.foot, mast.yaw);
            var board = Spot(boardBearing, 13f, 1.6f);
            BuildInfoBoard(root, $"{name} Board", board.foot, board.yaw, $"{upper} {height}", advice);
            var bench = Spot(benchBearing, 15f, 1.5f);
            BuildBench(root, $"{name} Bench", bench.foot, bench.yaw + 180f, "Manzara", true, crowd, seed);
            var flag = Spot(0f, 0f, 0.8f);
            BuildFlag(root, $"{name} Flag", flag.foot, 40f, 1);
        }

        // ---------------------------------------------------------------- materials & shared meshes

        static Material Reuse(string name, Color fallback, float smoothness)
        {
            var loaded = AssetDatabase.LoadAssetAtPath<Material>($"{assetFolder}/{name}.mat");
            return loaded ? loaded : makeMat(name, fallback, smoothness);
        }

        static void InitLook()
        {
            beam = Reuse("ChaletBeam", new Color(0.36f, 0.22f, 0.12f), 0.08f);
            boards = Reuse("ChaletBoards", new Color(0.62f, 0.43f, 0.25f), 0.08f);
            stone = Reuse("ChaletStone", new Color(0.68f, 0.64f, 0.58f), 0.06f);
            shingle = Reuse("ChaletShingle", new Color(0.36f, 0.2f, 0.14f), 0.08f);
            snow = Reuse("SnowCap", new Color(0.86f, 0.9f, 0.96f), 0.1f);
            steel = Reuse("LampSteel", new Color(0.3f, 0.33f, 0.38f), 0.5f);
            iron = Reuse("WroughtIron", new Color(0.08f, 0.085f, 0.095f), 0.35f);
            dark = Reuse("Dark", new Color(0.08f, 0.09f, 0.12f), 0.4f);
            windowGlow = Reuse("WindowGlow", new Color(0.22f, 0.3f, 0.38f), 0.3f);
            lampGlow = Reuse("StreetGlow", new Color(0.8f, 0.76f, 0.6f), 0.3f);
            glass = makeGlassMat("CabinGlass", new Color(0.62f, 0.8f, 0.95f, 0.18f));
            orangeNet = Reuse("Net", new Color(0.9f, 0.36f, 0.03f), 0.1f);
            rescueRed = Reuse("Cabin", new Color(0.76f, 0.1f, 0.09f), 0.45f);
            yellow = makeMat("SummitYellow", new Color(0.88f, 0.66f, 0.08f), 0.35f);
            solar = makeMat("SummitSolar", new Color(0.08f, 0.14f, 0.26f), 0.78f);

            accentColours = new[]
            {
                Reuse("SignBlue", new Color(0.08f, 0.17f, 0.38f), 0.15f),
                rescueRed,
                yellow,
                Reuse("SignGreen", new Color(0.08f, 0.2f, 0.15f), 0.15f),
                orangeNet,
                Reuse("SignBlack", new Color(0.05f, 0.05f, 0.055f), 0.2f)
            };

            cyl8 = MakeCylinder(8);
            cyl10 = MakeCylinder(10);
            snowDome = MakeDome(12, 4);
            octaGem = MakeOctahedron();
            benchModel = PropModels.LoadBench();
        }

        static Material PisteMapMaterial(Vector2 markerWorld)
        {
            string texName = $"SummitMap_{Mathf.RoundToInt(markerWorld.x)}_{Mathf.RoundToInt(markerWorld.y)}";
            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = texName,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4
            };
            texture.SetPixels(BuildPisteMapPixels(size, size, markerWorld));
            texture.Apply();
            string texPath = $"{assetFolder}/{texName}.asset";
            AssetDatabase.DeleteAsset(texPath);
            AssetDatabase.CreateAsset(texture, texPath);

            var mat = makeMat(texName, Color.white, 0.18f);
            mat.SetTexture("_BaseMap", texture);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ---------------------------------------------------------------- geometry helpers

        static Transform Child(Transform parent, string name, Vector3 position, float yaw = 0f)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            child.localPosition = position;
            child.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return child;
        }

        static Transform Box(Transform parent, Material mat, Vector3 pos, Vector3 size, Vector3 rot = default)
        {
            var part = PrototypeSceneBuilder.Part(PrimitiveType.Cube, parent, mat, pos, size);
            if (rot != default) part.localRotation = Quaternion.Euler(rot);
            return part;
        }

        static Transform Shape(Transform parent, Material mat, Mesh mesh, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            var go = new GameObject("Part");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        static Transform Cyl(Transform parent, Material mat, Vector3 pos, float diameter, float height, Quaternion rot, bool smooth10 = false) =>
            Shape(parent, mat, smooth10 ? cyl10 : cyl8, pos, rot, new Vector3(diameter, height, diameter));

        static Transform Strut(Transform parent, Material mat, Vector3 from, Vector3 to, float thick)
        {
            var delta = to - from;
            if (delta.sqrMagnitude < 1e-6f) return null;
            var bar = PrototypeSceneBuilder.Part(PrimitiveType.Cube, parent, mat, (from + to) * 0.5f,
                                                 new Vector3(thick, thick, delta.magnitude));
            bar.localRotation = Quaternion.LookRotation(delta);
            return bar;
        }

        /// <summary>
        /// The height of the snow under a point of a level, unscaled piece, in the piece's own
        /// space: on a slope one leg's foot is lower (or higher) than the piece's origin.
        /// </summary>
        static float GroundUnder(Transform piece, Vector3 local)
        {
            var world = piece.TransformPoint(new Vector3(local.x, 0f, local.z));
            return MountainShape.Height(world.x, world.z) - piece.position.y;
        }

        /// <summary>The lowest snow under a rectangle of a piece (its own x and z), in its own space.</summary>
        static float LowestUnder(Transform piece, float minX, float maxX, float minZ, float maxZ)
        {
            float low = float.MaxValue;
            for (int i = 0; i <= 4; i++)
            for (int k = 0; k <= 4; k++)
                low = Mathf.Min(low, GroundUnder(piece, new Vector3(Mathf.Lerp(minX, maxX, i / 4f), 0f, Mathf.Lerp(minZ, maxZ, k / 4f))));
            return low;
        }

        static float HighestUnder(Transform piece, float minX, float maxX, float minZ, float maxZ)
        {
            float high = float.MinValue;
            for (int i = 0; i <= 4; i++)
            for (int k = 0; k <= 4; k++)
                high = Mathf.Max(high, GroundUnder(piece, new Vector3(Mathf.Lerp(minX, maxX, i / 4f), 0f, Mathf.Lerp(minZ, maxZ, k / 4f))));
            return high;
        }

        /// <summary>An upright box from <paramref name="bottom"/> to <paramref name="top"/> of the piece's own space.</summary>
        static Transform Upright(Transform parent, Material mat, float x, float z, float bottom, float top, float sizeX, float sizeZ) =>
            Box(parent, mat, new Vector3(x, (bottom + top) * 0.5f, z), new Vector3(sizeX, top - bottom, sizeZ));

        static void SolidBox(Transform parent, string name, Vector3 center, Vector3 size, bool blockCamera = false, bool obstacle = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.AddComponent<BoxCollider>().size = size;
            go.AddComponent<Barrier>();
            if (blockCamera) go.AddComponent<CameraBlocker>();
            if (obstacle) go.AddComponent<Obstacle>();
        }

        // ---------------------------------------------------------------- 1. Mountain Hut / Kiosk

        static void BuildHut(Transform parent, string name, Vector3 foot, float yaw, bool compact, string title, string subtitle)
        {
            var hut = Child(parent, name, foot, yaw);
            float w = compact ? 4.2f : 5.6f;
            float d = compact ? 3.4f : 4.4f;
            float h = compact ? 2.95f : 3.35f;
            float rise = compact ? 1.35f : 1.6f;
            float halfW = w * 0.5f, halfD = d * 0.5f;
            float porchD = compact ? 1.05f : 1.35f;

            // Set level on its slope, as a real hut is: raised until the snow uphill comes no
            // higher than its stone base, which then runs down to the lowest snow under it, so
            // no corner hangs over the slope and no wall is buried.
            float high = HighestUnder(hut, -halfW - 0.2f, halfW + 0.2f, -halfD - 0.2f, halfD + porchD + 0.3f);
            hut.localPosition += Vector3.up * Mathf.Max(0f, high - 0.25f);
            float low = LowestUnder(hut, -halfW - 0.2f, halfW + 0.2f, -halfD - 0.2f, halfD + 0.2f);
            float plinthBottom = Mathf.Min(-0.65f, low - 0.35f);
            // The floor is 0.35 m up: the stone base stays below the door, which is full height.
            const float floorY = 0.35f;
            Upright(hut, stone, 0f, 0f, plinthBottom, floorY, w + 0.36f, d + 0.36f);
            Box(hut, beam, new Vector3(0f, floorY + 0.03f, 0f), new Vector3(w + 0.24f, 0.14f, d + 0.24f));

            // Main thick timber wall body + corner posts & eaves beams.
            Box(hut, boards, new Vector3(0f, floorY + (h - floorY) * 0.5f, 0f), new Vector3(w, h - floorY, d));
            foreach (float x in new[] { -halfW, halfW })
            foreach (float z in new[] { -halfD, halfD })
                Box(hut, beam, new Vector3(x, h * 0.5f, z), new Vector3(0.24f, h, 0.24f));
            foreach (float z in new[] { -halfD - 0.04f, halfD + 0.04f })
                Box(hut, beam, new Vector3(0f, h - 0.09f, z), new Vector3(w + 0.24f, 0.18f, 0.14f));
            foreach (float x in new[] { -halfW - 0.04f, halfW + 0.04f })
                Box(hut, beam, new Vector3(x, h - 0.09f, 0f), new Vector3(0.14f, 0.18f, d + 0.24f));

            // Solid pitched roof with thick shingles, snow cap, rounded ridge, bargeboards and gables.
            float eaveOver = 0.65f, endOver = 0.65f;
            float halfSpan = halfD + eaveOver;
            float ridgeLen = w + endOver * 2f;
            float slopeDeg = Mathf.Atan2(rise, halfSpan) * Mathf.Rad2Deg;
            float run = Mathf.Sqrt(halfSpan * halfSpan + rise * rise);
            foreach (float side in new[] { -1f, 1f })
            {
                var tilt = Quaternion.Euler(side * slopeDeg, 0f, 0f);
                var at = new Vector3(0f, h + rise * 0.5f, side * halfSpan * 0.5f);
                Box(hut, shingle, at, new Vector3(ridgeLen, 0.22f, run)).localRotation = tilt;
                var cap = at + new Vector3(0f, 0.21f, 0f);
                Box(hut, snow, cap, new Vector3(ridgeLen - 0.16f, 0.22f, run - 0.22f)).localRotation = tilt;
                foreach (float end in new[] { -1f, 1f })
                    Box(hut, beam, at + new Vector3(end * (ridgeLen * 0.5f + 0.04f), -0.02f, 0f),
                        new Vector3(0.1f, 0.32f, run)).localRotation = tilt;
                for (float x = -halfW + 0.3f; x <= halfW - 0.25f; x += 1.05f)
                    Box(hut, beam, new Vector3(x, h - 0.08f + rise * 0.25f / halfSpan, side * (halfSpan - 0.28f)),
                        new Vector3(0.12f, 0.14f, 0.6f)).localRotation = tilt;
            }
            Cyl(hut, snow, new Vector3(0f, h + rise + 0.24f, 0f), 0.36f, ridgeLen - 0.14f, Quaternion.Euler(0f, 0f, 90f));

            // Thick gable end walls closing the roof cavity.
            // They follow the underside of the roof right out to the walls, so no slit of
            // shadow opens between gable and roof towards the eaves.
            float underEave = h + rise * (1f - halfD / halfSpan) - 0.12f;
            var gableProfile = new[]
            {
                new Vector2(-halfD, h - 0.04f), new Vector2(halfD, h - 0.04f), new Vector2(halfD, underEave),
                new Vector2(0f, h + rise - 0.06f), new Vector2(-halfD, underEave)
            };
            var gableMesh = MakePrism(gableProfile, 0.18f);
            foreach (float end in new[] { -1f, 1f })
                Shape(hut, boards, gableMesh, new Vector3(end * (halfW - 0.09f), 0f, 0f), Quaternion.identity, Vector3.one);

            // Stone chimney with cap, snow lip and dark flue.
            var chim = new Vector3(halfW * 0.42f, h + 0.2f, -halfD * 0.34f);
            float chimH = rise * 0.65f + 1.05f;
            Box(hut, stone, chim + Vector3.up * (chimH * 0.5f), new Vector3(0.72f, chimH, 0.72f));
            Box(hut, stone, chim + Vector3.up * (chimH + 0.07f), new Vector3(0.92f, 0.14f, 0.92f));
            Box(hut, snow, chim + Vector3.up * (chimH + 0.18f), new Vector3(0.84f, 0.1f, 0.84f));
            Cyl(hut, iron, chim + Vector3.up * (chimH + 0.38f), 0.28f, 0.34f, Quaternion.identity);

            // Front timber veranda/porch awning (+Z is front).
            float porchTop = h - 0.32f;
            foreach (float x in new[] { -halfW + 0.18f, halfW - 0.18f })
            {
                float postFoot = Mathf.Min(-0.4f, GroundUnder(hut, new Vector3(x, 0f, halfD + porchD)) - 0.3f);
                Upright(hut, beam, x, halfD + porchD, postFoot, porchTop, 0.18f, 0.18f);
                Strut(hut, beam, new Vector3(x, porchTop - 0.65f, halfD + porchD), new Vector3(x, porchTop - 0.1f, halfD + porchD * 0.45f), 0.12f);
            }
            Box(hut, beam, new Vector3(0f, porchTop - 0.06f, halfD + porchD), new Vector3(w + 0.2f, 0.16f, 0.16f));
            var awningTilt = Quaternion.Euler(14f, 0f, 0f);
            Box(hut, shingle, new Vector3(0f, porchTop + 0.14f, halfD + porchD * 0.54f), new Vector3(w + 0.45f, 0.14f, porchD + 0.4f)).localRotation = awningTilt;
            Box(hut, snow, new Vector3(0f, porchTop + 0.26f, halfD + porchD * 0.52f), new Vector3(w + 0.3f, 0.14f, porchD + 0.2f)).localRotation = awningTilt;

            // Solid entry door on the left + service kiosk counter/window on the right.
            float doorX = compact ? 0f : -halfW * 0.45f;
            // A stone step up to the floor, reaching down to the snow in front of it.
            float stepFoot = Mathf.Min(-0.2f, GroundUnder(hut, new Vector3(doorX, 0f, halfD + 0.62f)) - 0.25f);
            Upright(hut, stone, doorX, halfD + 0.42f, stepFoot, floorY - 0.15f, 1.55f, 0.85f);
            // The door stands on the floor: 2.1 m of leaf in a frame, a lintel over it.
            Box(hut, iron, new Vector3(doorX, floorY + 1.1f, halfD + 0.06f), new Vector3(1.06f, 2.2f, 0.12f));
            Box(hut, beam, new Vector3(doorX, floorY + 1.06f, halfD + 0.08f), new Vector3(0.92f, 2.1f, 0.11f));
            Box(hut, beam, new Vector3(doorX, floorY + 2.29f, halfD + 0.12f), new Vector3(1.36f, 0.18f, 0.2f));
            // Door lantern.
            Box(hut, iron, new Vector3(doorX + 0.72f, floorY + 1.95f, halfD + 0.22f), new Vector3(0.06f, 0.06f, 0.28f));
            Box(hut, lampGlow, new Vector3(doorX + 0.72f, floorY + 1.77f, halfD + 0.32f), new Vector3(0.16f, 0.24f, 0.16f));
            Box(hut, iron, new Vector3(doorX + 0.72f, floorY + 1.92f, halfD + 0.32f), new Vector3(0.22f, 0.06f, 0.22f));

            if (!compact)
            {
                // Thick recessed kiosk serving hatch with counter slab, hinged awning shutter & glowing interior.
                float hatchX = halfW * 0.26f;
                Box(hut, beam, new Vector3(hatchX, 1.65f, halfD + 0.08f), new Vector3(2.15f, 1.25f, 0.16f));
                Box(hut, windowGlow, new Vector3(hatchX, 1.65f, halfD + 0.12f), new Vector3(1.88f, 0.98f, 0.1f));
                Box(hut, glass, new Vector3(hatchX, 1.65f, halfD + 0.18f), new Vector3(1.88f, 0.98f, 0.03f));
                Box(hut, beam, new Vector3(hatchX, 1.65f, halfD + 0.19f), new Vector3(0.07f, 1.0f, 0.06f));
                // Thick wooden counter shelf supported by knee brackets.
                Box(hut, boards, new Vector3(hatchX, 1.04f, halfD + 0.34f), new Vector3(2.26f, 0.11f, 0.56f));
                foreach (float bx in new[] { hatchX - 0.85f, hatchX + 0.85f })
                    Strut(hut, beam, new Vector3(bx, 0.65f, halfD + 0.08f), new Vector3(bx, 1.0f, halfD + 0.54f), 0.09f);
                // Open shutter raised overhead on steel props.
                Box(hut, rescueRed, new Vector3(hatchX, 2.18f, halfD + 0.48f), new Vector3(2.04f, 0.08f, 0.78f), new Vector3(18f, 0f, 0f));
                foreach (float px in new[] { hatchX - 0.94f, hatchX + 0.94f })
                    Strut(hut, steel, new Vector3(px, 1.85f, halfD + 0.12f), new Vector3(px, 2.09f, halfD + 0.72f), 0.035f);

                // Interactable kiosk counter so the player can warm up with a hot drink at the summit.
                var use = Child(hut, "Use " + title, new Vector3(hatchX, 0f, halfD + 1.35f), 0f).gameObject.AddComponent<Interactable>();
                use.kind = PlaceKind.FoodStand;
                use.title = title;
                use.reach = 2.6f;
                // On a slope the customer stands lower than the hut's own floor.
                var stood = use.transform.position;
                stood.y = Mathf.Min(stood.y, MountainShape.Height(stood.x, stood.z));
                use.transform.position = stood;
            }
            else
            {
                // Alpine rescue cross emblem on compact Todorka shelter.
                Box(hut, snow, new Vector3(halfW * 0.34f, 1.75f, halfD + 0.06f), new Vector3(0.62f, 0.62f, 0.06f));
                Box(hut, rescueRed, new Vector3(halfW * 0.34f, 1.75f, halfD + 0.09f), new Vector3(0.42f, 0.14f, 0.04f));
                Box(hut, rescueRed, new Vector3(halfW * 0.34f, 1.75f, halfD + 0.09f), new Vector3(0.14f, 0.42f, 0.04f));
            }

            // Side and back windows with thick frames, snow sills and warm night glow.
            foreach (float side in new[] { -1f, 1f })
                HutWindow(hut, new Vector3(side * halfW, 1.8f, 0f), side * 90f, 1.1f, 0.95f);
            HutWindow(hut, new Vector3(0f, 1.8f, -halfD), 180f, 1.25f, 0.95f);

            // Thick wooden signboard above the porch awning.
            float signW = w * 0.84f;
            float signY = porchTop + 0.62f;
            float signZ = halfD + porchD + 0.08f;
            foreach (float bx in new[] { -signW * 0.36f, signW * 0.36f })
                Strut(hut, beam, new Vector3(bx, porchTop - 0.02f, halfD + porchD), new Vector3(bx, signY - 0.12f, signZ), 0.1f);
            Box(hut, planks, new Vector3(0f, signY, signZ), new Vector3(signW, 0.86f, 0.11f));
            Box(hut, beam, new Vector3(0f, signY + 0.46f, signZ), new Vector3(signW + 0.14f, 0.1f, 0.15f));
            Box(hut, beam, new Vector3(0f, signY - 0.46f, signZ), new Vector3(signW + 0.14f, 0.1f, 0.15f));
            Box(hut, snow, new Vector3(0f, signY + 0.54f, signZ), new Vector3(signW, 0.08f, 0.16f));
            SignBuilder.Text(hut, title, new Vector3(0f, signY + 0.16f, signZ + 0.08f), 180f, Mathf.Min(0.42f, signW / (title.Length * 0.62f)), signW - 0.3f);
            SignBuilder.Text(hut, subtitle, new Vector3(0f, signY - 0.22f, signZ + 0.08f), 180f, Mathf.Min(0.22f, signW / (subtitle.Length * 0.56f)), signW - 0.3f);

            // Single clean collider + camera blocker for the whole hut.
            // Down to the foot of the stone base, so nobody slips under a hut standing proud of its slope.
            float shellTop = h + rise * 0.45f;
            SolidBox(hut, "Hut Shell", new Vector3(0f, (shellTop + plinthBottom) * 0.5f, porchD * 0.25f),
                     new Vector3(w + 0.5f, shellTop - plinthBottom, d + porchD + 0.5f), blockCamera: true);
        }

        static void HutWindow(Transform hut, Vector3 at, float yaw, float w, float h)
        {
            var win = Child(hut, "Window", at, yaw);
            Box(win, windowGlow, new Vector3(0f, 0f, 0.04f), new Vector3(w, h, 0.06f));
            Box(win, beam, new Vector3(0f, 0f, 0.08f), new Vector3(0.07f, h, 0.06f));
            Box(win, beam, new Vector3(0f, h * 0.12f, 0.08f), new Vector3(w, 0.06f, 0.06f));
            foreach (float x in new[] { -w * 0.5f - 0.04f, w * 0.5f + 0.04f })
                Box(win, beam, new Vector3(x, 0f, 0.09f), new Vector3(0.1f, h + 0.14f, 0.11f));
            Box(win, beam, new Vector3(0f, h * 0.5f + 0.06f, 0.11f), new Vector3(w + 0.26f, 0.11f, 0.16f));
            Box(win, beam, new Vector3(0f, -h * 0.5f - 0.06f, 0.14f), new Vector3(w + 0.26f, 0.11f, 0.26f));
            Box(win, snow, new Vector3(0f, -h * 0.5f + 0.03f, 0.19f), new Vector3(w + 0.12f, 0.08f, 0.18f));
        }

        // ---------------------------------------------------------------- 2. Ski Racks with Skis

        /// <summary>A rack model's two meshes (paint and dark) from Models/Blender; false if either is missing.</summary>
        static void BuildSkiRack(Transform parent, string name, Vector3 foot, float yaw, int seed)
        {
            var rack = Child(parent, name, foot, yaw);
            var rng = new System.Random(seed);
            const float width = 2.7f;
            float halfW = width * 0.5f;

            // Thick A-frame timber end trusses sunk 0.25 m into the snow.
            foreach (float x in new[] { -halfW, halfW })
            {
                float g = Mathf.Min(GroundUnder(rack, new Vector3(x, 0f, -0.46f)), GroundUnder(rack, new Vector3(x, 0f, 0.46f)));
                Upright(rack, beam, x, 0f, Mathf.Min(-0.22f, g - 0.2f), 0.12f, 0.13f, 0.92f);
                Strut(rack, beam, new Vector3(x, 0.04f, -0.38f), new Vector3(x, 1.06f, -0.1f), 0.11f);
                Strut(rack, beam, new Vector3(x, 0.04f, 0.38f), new Vector3(x, 1.06f, 0.1f), 0.11f);
                Box(rack, beam, new Vector3(x, 1.06f, 0f), new Vector3(0.13f, 0.12f, 0.34f));
            }
            // Twin upper slotted horizontal rails & lower ski-tail trough.
            foreach (float z in new[] { -0.11f, 0.11f })
                Box(rack, boards, new Vector3(0f, 1.02f, z), new Vector3(width + 0.12f, 0.1f, 0.09f));
            Box(rack, boards, new Vector3(0f, 0.12f, 0f), new Vector3(width + 0.06f, 0.12f, 0.64f));
            Box(rack, snow, new Vector3(0f, 0.2f, 0f), new Vector3(width - 0.12f, 0.06f, 0.44f));

            // 7 standing skis (paired & solo) with thick bodies, curved tips, bindings and poles.
            for (int i = 0; i < 7; i++)
            {
                float x = -halfW + 0.32f + i * 0.31f + ((float)rng.NextDouble() - 0.5f) * 0.04f;
                float side = (i % 2 == 0) ? 1f : -1f;
                float lean = side * (7f + (float)rng.NextDouble() * 5f);
                float tall = 1.62f + (float)rng.NextDouble() * 0.16f;
                var colour = accentColours[(i + seed) % accentColours.Length];
                var tilt = Quaternion.Euler(lean, ((float)rng.NextDouble() - 0.5f) * 6f, 0f);
                var at = new Vector3(x, 0.18f + tall * 0.46f, side * 0.14f);

                // Modelled ski (Tools/Blender/rack_parts.py): sidecut, curled shovel, bindings, graphics.
                RackGear.Ski(rack, colour, i % 3 == 0 ? dark : snow, dark, at, tilt * (side < 0f ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity),
                             new Vector3(1f, tall / 1.7f, 1f));

                // Pair of ski poles leaning beside every second ski.
                if (i % 2 == 0)
                {
                    var poleAt = new Vector3(x + 0.085f, 0.72f, side * 0.21f);
                    Cyl(rack, steel, poleAt, 0.024f, 1.2f, tilt);
                    Cyl(rack, dark, poleAt + tilt * new Vector3(0f, 0.56f, 0f), 0.038f, 0.13f, tilt);
                    Cyl(rack, dark, poleAt + tilt * new Vector3(0f, -0.48f, 0f), 0.09f, 0.02f, tilt);
                }
            }

            // A thick snowboard standing at the far end of the rack.
            var boardCol = accentColours[(seed + 2) % accentColours.Length];
            var boardTilt = Quaternion.Euler(-10f, 6f, 0f);
            var bAt = new Vector3(halfW - 0.26f, 0.88f, -0.15f);
            RackGear.Board(rack, boardCol, snow, dark, bAt, boardTilt);

            SolidBox(rack, "Rack Bounds", new Vector3(0f, 0.72f, 0f), new Vector3(width + 0.2f, 1.45f, 0.96f), obstacle: true);
        }

        // ---------------------------------------------------------------- 3. Summit Benches

        static void BuildBench(Transform parent, string name, Vector3 foot, float yaw, string title,
                               bool hasSitter, NpcCrowd crowd, int seed)
        {
            var bench = Child(parent, name, foot, yaw);
            if (benchModel)
            {
                // Fit the scanned bench to the old box dimensions (2.0 x 1.025 x 0.585 m), backrest on -Z.
                Shape(bench, boards, benchModel, new Vector3(0f, -0.2f, -0.25f), Quaternion.identity,
                      PropModels.ScaleTo(benchModel, new Vector3(2.0f, 1.025f, 0.585f)));
            }
            else
            {
                // 3 thick seat slats & 2 backrest slats, matching VillageBuilder bench ergonomics.
                foreach (float z in new[] { -0.37f, -0.2f, -0.03f })
                    Box(bench, boards, new Vector3(0f, 0.465f, z), new Vector3(2.0f, 0.075f, 0.145f));
                foreach (float y in new[] { 0.72f, 0.94f })
                    Box(bench, boards, new Vector3(0f, y, -0.46f), new Vector3(2.0f, 0.17f, 0.065f));
                Box(bench, snow, new Vector3(0.12f, 1.06f, -0.46f), new Vector3(1.65f, 0.075f, 0.095f));

                foreach (float leg in new[] { -0.84f, 0.84f })
                {
                    // Legs reach down into the snow under each of them, so slopes never leave them hovering.
                    foreach (float z in new[] { -0.38f, -0.02f })
                        Upright(bench, iron, leg, z, Mathf.Min(-0.22f, GroundUnder(bench, new Vector3(leg, 0f, z)) - 0.2f), 0.44f, 0.085f, 0.085f);
                    Box(bench, iron, new Vector3(leg, 0.72f, -0.51f), new Vector3(0.085f, 0.64f, 0.065f));
                    Box(bench, iron, new Vector3(leg, 0.4f, -0.2f), new Vector3(0.075f, 0.055f, 0.45f));
                }
            }

            // Player-usable seat on the left side of the bench.
            var seat = Child(bench, "Seat", new Vector3(-0.46f, 0f, 0f), 0f).gameObject.AddComponent<Interactable>();
            seat.kind = PlaceKind.Seat;
            seat.title = title ?? "Zirve Bankı";
            seat.reach = 1.45f;

            // Optional seated summit visitor on the right side (using NpcBuilder's cheap frozen pose).
            if (hasSitter && crowd != null && crowd.wardrobes != null && crowd.wardrobes.Length > 0)
            {
                var wardrobe = crowd.wardrobes[Mathf.Abs(seed) % crowd.wardrobes.Length];
                var look = (seed % 2 == 0 && wardrobe.sitDrink?.mesh) ? wardrobe.sitDrink : wardrobe.sit;
                PlaceCrowdFigure(bench, "Seated Visitor", new Vector3(0.48f, 0f, 0f), 0f, 0.98f, look, local: true);
            }

            SolidBox(bench, "Bench Bounds", new Vector3(0f, 0.52f, -0.24f), new Vector3(2.05f, 1.05f, 0.62f));
        }

        // ---------------------------------------------------------------- 4. Piste Map & Info Boards

        static void BuildBoardFrame(Transform board, float w, float h, float postH)
        {
            float halfW = w * 0.5f;
            // Two heavy square posts sunk 0.55 m into snow + diagonal knee braces.
            foreach (float x in new[] { -halfW - 0.12f, halfW + 0.12f })
            {
                // Each post and its footing stand on the snow under that post, not the board's middle.
                float g = GroundUnder(board, new Vector3(x, 0f, 0f));
                Upright(board, beam, x, 0f, Mathf.Min(-0.5f, g - 0.45f), postH, 0.18f, 0.18f);
                Upright(board, stone, x, 0f, g - 0.375f, g + 0.175f, 0.38f, 0.38f);
                Strut(board, beam, new Vector3(x, postH - 0.62f, 0f), new Vector3(x * 0.72f, postH - 0.14f, 0f), 0.1f);
            }
            // Thick framed cabinet box (0.16 m deep, finished on back too).
            float panelY = postH - 0.35f - h * 0.5f;
            Box(board, planks, new Vector3(0f, panelY, 0f), new Vector3(w, h, 0.14f));
            foreach (float y in new[] { -h * 0.5f, h * 0.5f })
                Box(board, beam, new Vector3(0f, panelY + y, 0f), new Vector3(w + 0.22f, 0.14f, 0.2f));
            foreach (float x in new[] { -halfW, halfW })
                Box(board, beam, new Vector3(x, panelY, 0f), new Vector3(0.14f, h + 0.12f, 0.2f));

            // Pitched protective timber & shingle canopy with thick snow cap.
            float roofY = postH + 0.1f;
            foreach (float side in new[] { -1f, 1f })
            {
                var tilt = Quaternion.Euler(side * 24f, 0f, 0f);
                Box(board, shingle, new Vector3(0f, roofY, side * 0.28f), new Vector3(w + 0.85f, 0.12f, 0.68f)).localRotation = tilt;
                Box(board, snow, new Vector3(0f, roofY + 0.1f, side * 0.26f), new Vector3(w + 0.7f, 0.11f, 0.58f)).localRotation = tilt;
            }
            Cyl(board, snow, new Vector3(0f, roofY + 0.22f, 0f), 0.2f, w + 0.72f, Quaternion.Euler(0f, 0f, 90f));
            // Hooded overhead lamp glowing softly at night.
            Box(board, iron, new Vector3(0f, postH - 0.12f, 0.34f), new Vector3(0.62f, 0.08f, 0.22f));
            Box(board, lampGlow, new Vector3(0f, postH - 0.17f, 0.34f), new Vector3(0.48f, 0.04f, 0.14f));
        }

        static void BuildMapBoard(Transform parent, string name, Vector3 foot, float yaw,
                                  string title, string subtitle, Vector2 markerWorld)
        {
            var board = Child(parent, name, foot, yaw);
            const float w = 3.0f, h = 2.0f, postH = 3.15f;
            BuildBoardFrame(board, w, h, postH);
            float panelY = postH - 0.35f - h * 0.5f;

            // Dedicated UV-mapped thick slab for the procedural piste map so North is up and West is left.
            var mapMaterial = PisteMapMaterial(markerWorld);
            var mapSlab = MakeTexturedPanel(2.68f, 1.32f, 0.04f);
            Shape(board, mapMaterial, mapSlab, new Vector3(0f, panelY + 0.04f, 0.085f), Quaternion.identity, Vector3.one);

            // Header bar and bottom piste grade legend bars.
            Box(board, dark, new Vector3(0f, panelY + 0.82f, 0.085f), new Vector3(2.74f, 0.26f, 0.04f));
            SignBuilder.Text(board, title, new Vector3(0f, panelY + 0.82f, 0.115f), 180f, 0.19f, 2.5f);

            Box(board, dark, new Vector3(0f, panelY - 0.79f, 0.085f), new Vector3(2.74f, 0.26f, 0.04f));
            float[] lx = { -1.16f, -0.52f, 0.22f, 0.86f };
            Material[] lc = { accentColours[0], accentColours[1], accentColours[5], accentColours[4] };
            for (int i = 0; i < 4; i++)
                Box(board, lc[i], new Vector3(lx[i], panelY - 0.66f, 0.105f), new Vector3(0.46f, 0.045f, 0.025f));
            SignBuilder.Text(board, subtitle, new Vector3(0f, panelY - 0.81f, 0.115f), 180f, 0.15f, 2.5f);

            SolidBox(board, "Map Board Bounds", new Vector3(0f, postH * 0.5f, 0f), new Vector3(w + 0.45f, postH, 0.55f));
        }

        static void BuildInfoBoard(Transform parent, string name, Vector3 foot, float yaw, string title, string body)
        {
            var board = Child(parent, name, foot, yaw);
            const float w = 2.45f, h = 1.75f, postH = 2.95f;
            BuildBoardFrame(board, w, h, postH);
            float panelY = postH - 0.35f - h * 0.5f;

            // Thick dark alpine notice slate inset inside the timber frame.
            Box(board, dark, new Vector3(0f, panelY, 0.08f), new Vector3(w - 0.26f, h - 0.24f, 0.04f));
            Box(board, accentColours[3], new Vector3(0f, panelY + h * 0.34f, 0.095f), new Vector3(w - 0.34f, 0.32f, 0.03f));
            SignBuilder.Text(board, title, new Vector3(0f, panelY + h * 0.34f, 0.125f), 180f, 0.18f, w - 0.5f);
            SignBuilder.Text(board, body, new Vector3(0f, panelY - 0.14f, 0.115f), 180f, 0.165f, w - 0.5f);

            // Physical open-status green beacon and red rescue badge on the frame.
            Box(board, accentColours[3], new Vector3(-w * 0.38f, panelY - 0.56f, 0.11f), new Vector3(0.12f, 0.12f, 0.03f));
            Box(board, rescueRed, new Vector3(w * 0.38f, panelY - 0.56f, 0.11f), new Vector3(0.18f, 0.06f, 0.03f));
            Box(board, rescueRed, new Vector3(w * 0.38f, panelY - 0.56f, 0.11f), new Vector3(0.06f, 0.18f, 0.03f));

            SolidBox(board, "Info Board Bounds", new Vector3(0f, postH * 0.5f, 0f), new Vector3(w + 0.45f, postH, 0.55f));
        }

        // ---------------------------------------------------------------- 5. Safety Nets & Padded Posts

        static void BuildSafetyNet(Transform parent, string name, Vector2 from, Vector2 to, int spans)
        {
            var net = Child(parent, name, Vector3.zero, 0f);
            spans = Mathf.Max(1, spans);

            for (int i = 0; i <= spans; i++)
            {
                var p = MountainShape.OnSnow(Vector2.Lerp(from, to, i / (float)spans));
                // Padded steel post: inner steel shaft + thick bright foam pad + dark retaining straps.
                Cyl(net, steel, p + Vector3.up * 0.72f, 0.08f, 1.95f, Quaternion.identity);
                var padMat = i % 2 == 0 ? orangeNet : rescueRed;
                // The pad runs down into the snow: standing on it, it showed a gap on any slope.
                Cyl(net, padMat, p + Vector3.up * 0.71f, 0.25f, 1.62f, Quaternion.identity);
                foreach (float sy in new[] { 0.24f, 0.78f, 1.32f })
                    Cyl(net, dark, p + Vector3.up * sy, 0.27f, 0.07f, Quaternion.identity);
                Cyl(net, yellow, p + Vector3.up * 1.56f, 0.23f, 0.12f, Quaternion.identity);
            }

            for (int i = 0; i < spans; i++)
            {
                var a = MountainShape.OnSnow(Vector2.Lerp(from, to, i / (float)spans));
                var b = MountainShape.OnSnow(Vector2.Lerp(from, to, (i + 1) / (float)spans));
                float len = Vector3.Distance(a, b);
                if (len < 0.2f) continue;

                // Top/mid/bottom thick orange mesh rails + vertical & diagonal lattice pickets (3D thickness, never paper).
                foreach (float ry in new[] { 0.28f, 0.78f, 1.3f })
                    Strut(net, orangeNet, a + Vector3.up * ry, b + Vector3.up * ry, 0.055f);
                Strut(net, dark, a + Vector3.up * 1.42f, b + Vector3.up * 1.42f, 0.036f);

                int pickets = Mathf.Max(3, Mathf.RoundToInt(len / 0.55f));
                for (int k = 1; k < pickets; k++)
                {
                    var m = Vector3.Lerp(a, b, k / (float)pickets);
                    Strut(net, orangeNet, m + Vector3.up * 0.26f, m + Vector3.up * 1.32f, 0.034f);
                }
                // Cross-bracing diagonals for authentic B-net silhouette.
                Strut(net, orangeNet, a + Vector3.up * 0.3f, Vector3.Lerp(a, b, 0.5f) + Vector3.up * 1.28f, 0.03f);
                Strut(net, orangeNet, Vector3.Lerp(a, b, 0.5f) + Vector3.up * 1.28f, b + Vector3.up * 0.3f, 0.03f);

                // Clean barrier collider per span.
                var wall = new GameObject("Net Barrier");
                wall.transform.SetParent(net, false);
                wall.transform.SetPositionAndRotation((a + b) * 0.5f + Vector3.up * 0.85f, Quaternion.LookRotation(b - a));
                wall.AddComponent<BoxCollider>().size = new Vector3(0.28f, 1.7f, len);
                wall.AddComponent<Barrier>();
            }
        }

        // ---------------------------------------------------------------- 6. Alpine Weather Mast

        static void BuildWeatherMast(Transform parent, string name, Vector3 foot, float yaw)
        {
            var mast = Child(parent, name, foot, yaw);

            // Concrete/stone footing sunk into the snow.
            Upright(mast, stone, 0f, 0f, Mathf.Min(-0.4f, LowestUnder(mast, -0.48f, 0.48f, -0.48f, 0.48f) - 0.3f), 0.6f, 0.95f, 0.95f);
            Box(mast, snow, new Vector3(0f, 0.62f, 0f), new Vector3(0.82f, 0.1f, 0.82f));

            // Braced lattice lower tower (0.4 m to 3.4 m).
            Vector3 FootC(float sx, float sz) => new(sx * 0.34f, 0.5f, sz * 0.34f);
            Vector3 TopC(float sx, float sz) => new(sx * 0.14f, 3.4f, sz * 0.14f);
            var corners = new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) };
            foreach (var (sx, sz) in corners)
                Strut(mast, steel, FootC(sx, sz), TopC(sx, sz), 0.065f);
            for (int tier = 0; tier < 3; tier++)
            {
                float t0 = tier / 3f, t1 = (tier + 1) / 3f;
                for (int c = 0; c < 4; c++)
                {
                    var (ax, az) = corners[c];
                    var (bx, bz) = corners[(c + 1) % 4];
                    var p0 = Vector3.Lerp(FootC(ax, az), TopC(ax, az), t0);
                    var p1 = Vector3.Lerp(FootC(bx, bz), TopC(bx, bz), t1);
                    var p2 = Vector3.Lerp(FootC(bx, bz), TopC(bx, bz), t0);
                    Strut(mast, steel, p0, p1, 0.036f);
                    Strut(mast, steel, p0, p2, 0.042f);
                }
            }

            // Upper tubular mast (3.2 m to 6.1 m).
            Cyl(mast, steel, new Vector3(0f, 4.65f, 0f), 0.12f, 2.95f, Quaternion.identity);

            // Instrument cabinet at chest height + status indicator.
            Box(mast, steel, new Vector3(0f, 1.55f, 0.28f), new Vector3(0.48f, 0.62f, 0.32f));
            Box(mast, dark, new Vector3(0f, 1.55f, 0.45f), new Vector3(0.36f, 0.48f, 0.03f));
            Box(mast, lampGlow, new Vector3(0.11f, 1.72f, 0.47f), new Vector3(0.06f, 0.06f, 0.025f));

            // Thick angled solar panel facing +Z (south when yaw = 180°).
            var panelTilt = Quaternion.Euler(42f, 0f, 0f);
            Box(mast, steel, new Vector3(0f, 2.75f, 0.38f), new Vector3(0.92f, 0.62f, 0.055f)).localRotation = panelTilt;
            Box(mast, solar, new Vector3(0f, 2.77f, 0.405f), new Vector3(0.84f, 0.54f, 0.03f)).localRotation = panelTilt;
            Strut(mast, steel, new Vector3(0f, 2.6f, 0.14f), new Vector3(0f, 2.74f, 0.36f), 0.06f);

            // Radiation shield stack & ultrasonic snow-depth boom.
            Strut(mast, steel, new Vector3(0f, 3.9f, 0f), new Vector3(-0.72f, 3.9f, 0f), 0.05f);
            Cyl(mast, steel, new Vector3(-0.68f, 3.83f, 0f), 0.05f, 0.24f, Quaternion.identity);
            for (int p = 0; p < 4; p++)
                Cyl(mast, snow, new Vector3(-0.68f, 3.74f + p * 0.06f, 0f), 0.22f, 0.03f, Quaternion.identity);
            Strut(mast, steel, new Vector3(0f, 3.3f, 0f), new Vector3(0.75f, 3.3f, 0f), 0.05f);
            Cyl(mast, dark, new Vector3(0.72f, 3.16f, 0f), 0.12f, 0.24f, Quaternion.identity);

            // Top sensor cross-arm: 3-cup anemometer on left, thick wind vane on right, aviation beacon at apex.
            Strut(mast, steel, new Vector3(-0.82f, 5.72f, 0f), new Vector3(0.82f, 5.72f, 0f), 0.055f);
            Cyl(mast, dark, new Vector3(-0.78f, 5.92f, 0f), 0.06f, 0.38f, Quaternion.identity);
            for (int c = 0; c < 3; c++)
            {
                float ang = c * 120f * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                Strut(mast, steel, new Vector3(-0.78f, 6.08f, 0f), new Vector3(-0.78f, 6.08f, 0f) + dir * 0.24f, 0.025f);
                Shape(mast, yellow, octaGem, new Vector3(-0.78f, 6.08f, 0f) + dir * 0.26f, Quaternion.identity, Vector3.one * 0.11f);
            }
            // Wind vane.
            Cyl(mast, dark, new Vector3(0.78f, 5.92f, 0f), 0.06f, 0.38f, Quaternion.identity);
            Box(mast, steel, new Vector3(0.78f, 6.08f, 0f), new Vector3(0.035f, 0.035f, 0.56f));
            Box(mast, rescueRed, new Vector3(0.78f, 6.1f, -0.22f), new Vector3(0.035f, 0.22f, 0.24f));
            Shape(mast, yellow, octaGem, new Vector3(0.78f, 6.08f, 0.3f), Quaternion.identity, Vector3.one * 0.09f);
            // Apex warning beacon.
            Cyl(mast, rescueRed, new Vector3(0f, 6.22f, 0f), 0.14f, 0.18f, Quaternion.identity);
            Shape(mast, lampGlow, octaGem, new Vector3(0f, 6.38f, 0f), Quaternion.identity, Vector3.one * 0.18f);

            SolidBox(mast, "Mast Bounds", new Vector3(0f, 2.8f, 0f), new Vector3(1.05f, 5.8f, 1.05f), obstacle: true);
        }

        // ---------------------------------------------------------------- 7. Snow Banks

        /// <summary>How far the snow rises and falls within a circle (m, highest less lowest).</summary>
        static float Uneven(Vector2 at, float radius)
        {
            float low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i < 9; i++)
            {
                var p = i == 8 ? at : at + new Vector2(Mathf.Cos(i * Mathf.PI / 4f), Mathf.Sin(i * Mathf.PI / 4f)) * radius;
                float h = MountainShape.Height(p.x, p.y);
                low = Mathf.Min(low, h); high = Mathf.Max(high, h);
            }
            return high - low;
        }

        static void BuildSnowBank(Transform parent, string name, Vector3 foot, float yaw, int variant)
        {
            var bank = Child(parent, name, foot, yaw);
            // Layered overlapping sculpted snow domes sunk 0.22 m into snow so edges blend softly.
            // Each lies on the snow under itself, tipped with the slope: laid level from the
            // bank's foot, on a steep hill their downhill sides stood out over thin air.
            if (variant == 0)
            {
                Lump(bank, new Vector3(0f, -0.22f, 0f), Quaternion.identity, new Vector3(1.9f, 0.92f, 1.25f));
                Lump(bank, new Vector3(1.1f, -0.24f, 0.25f), Quaternion.Euler(0f, 24f, 0f), new Vector3(1.25f, 0.68f, 0.95f));
                Lump(bank, new Vector3(-1.05f, -0.24f, -0.2f), Quaternion.Euler(0f, -18f, 0f), new Vector3(1.15f, 0.6f, 0.9f));
            }
            else if (variant == 1)
            {
                Lump(bank, new Vector3(0f, -0.22f, 0f), Quaternion.identity, new Vector3(1.55f, 0.72f, 1.1f));
                Lump(bank, new Vector3(-0.85f, -0.24f, 0.25f), Quaternion.Euler(0f, 35f, 0f), new Vector3(1.05f, 0.52f, 0.85f));
            }
            else
            {
                // Groomer-pushed wide berm ridge.
                Lump(bank, new Vector3(0f, -0.22f, 0f), Quaternion.identity, new Vector3(2.25f, 0.85f, 1.05f));
                Lump(bank, new Vector3(-1.35f, -0.24f, -0.1f), Quaternion.Euler(0f, -12f, 0f), new Vector3(1.2f, 0.62f, 0.9f));
                Lump(bank, new Vector3(1.35f, -0.24f, -0.1f), Quaternion.Euler(0f, 12f, 0f), new Vector3(1.2f, 0.62f, 0.9f));
            }
        }

        /// <summary>One dome of a bank, on the snow right under it and tipped to lie along it.</summary>
        static void Lump(Transform bank, Vector3 local, Quaternion turn, Vector3 size)
        {
            var world = bank.TransformPoint(new Vector3(local.x, 0f, local.z));
            var normal = MountainShape.Normal(world.x, world.z);
            float steep = Mathf.Sqrt(Mathf.Max(0f, 1f - normal.y * normal.y)) / Mathf.Max(0.3f, normal.y);
            // Sunk a little deeper the steeper it is: the rim follows the snow only so closely.
            float ground = MountainShape.Height(world.x, world.z) - bank.position.y;
            local.y += ground - Mathf.Min(0.35f, steep * Mathf.Max(size.x, size.z) * 0.12f);
            var lean = Quaternion.Inverse(bank.rotation) * Quaternion.FromToRotation(Vector3.up, normal) * bank.rotation;
            Shape(bank, snow, snowDome, local, lean * turn, size);
        }

        // ---------------------------------------------------------------- 8. Parked Piste Groomer

        /// <summary>
        /// A piste groomer parked on the snow, facing <paramref name="yaw"/>. Also used by
        /// PisteKitBuilder (after Build has set the materials up), a size larger there, as the
        /// machines that work the long runs are.
        /// </summary>
        static readonly System.Collections.Generic.Dictionary<string, Mesh> groomerMeshes = new();

        internal static void BuildGroomer(Transform parent, string name, Vector2 pos, float yaw, float size = 1f)
        {
            var foot = MountainShape.OnSnow(pos);
            var normal = MountainShape.Normal(pos.x, pos.y);
            var heading = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            var alignedForward = Vector3.ProjectOnPlane(heading, normal).normalized;
            var groomer = new GameObject(name).transform;
            groomer.SetParent(parent, false);
            groomer.SetPositionAndRotation(foot - normal * 0.08f, Quaternion.LookRotation(alignedForward, normal));
            groomer.localScale = Vector3.one * size;

            // The groomer modelled in Blender (Tools/Blender/vehicles.py), one mesh per material.
            var parts = new (string part, Material material)[]
            {
                ("Red", rescueRed), ("Dark", dark), ("Steel", steel), ("Glass", glass), ("Yellow", yellow), ("Lamp", lampGlow), ("Iron", iron)
            };
            var meshes = new Mesh[parts.Length];
            bool modelled = true;
            for (int i = 0; i < parts.Length && modelled; i++)
                modelled = meshes[i] = groomerMeshes.TryGetValue(parts[i].part, out var cached) && cached ? cached
                                     : groomerMeshes[parts[i].part] = SpruceModels.LoadSingle("VehGroomer" + parts[i].part);
            if (modelled)
            {
                if (!UnityEngine.Object.FindAnyObjectByType<GroomerModel>())
                {
                    var model = new GameObject("Groomer Model").AddComponent<GroomerModel>();
                    model.meshes = meshes;
                    model.materials = System.Array.ConvertAll(parts, x => x.material);
                    model.lampPart = System.Array.FindIndex(parts, x => x.part == "Lamp");
                }
                for (int i = 0; i < parts.Length; i++)
                {
                    var go = new GameObject("Groomer " + parts[i].part);
                    go.transform.SetParent(groomer, false);
                    go.AddComponent<MeshFilter>().sharedMesh = meshes[i];
                    go.AddComponent<MeshRenderer>().sharedMaterial = parts[i].material;
                }
                SolidBox(groomer, "Groomer Bounds", new Vector3(0f, 1.25f, -0.18f), new Vector3(3.7f, 2.55f, 5.65f), blockCamera: true, obstacle: true);
                return;
            }

            // Dual wide caterpillar tracks with bogie rollers and transverse grouser cleats.
            foreach (float sx in new[] { -1.16f, 1.16f })
            {
                // Track belt core & side frame beam.
                Box(groomer, dark, new Vector3(sx, 0.36f, -0.1f), new Vector3(1.04f, 0.62f, 3.45f));
                Box(groomer, steel, new Vector3(sx + Mathf.Sign(sx) * 0.36f, 0.36f, -0.1f), new Vector3(0.14f, 0.24f, 2.95f));
                // 5 bogie/sprocket rollers per track.
                for (int r = 0; r < 5; r++)
                {
                    float rz = -1.52f + r * 0.71f;
                    Cyl(groomer, iron, new Vector3(sx, 0.36f, rz), 0.64f, 1.08f, Quaternion.Euler(0f, 0f, 90f), smooth10: true);
                    Cyl(groomer, rescueRed, new Vector3(sx + Mathf.Sign(sx) * 0.54f, 0.36f, rz), 0.28f, 0.05f, Quaternion.Euler(0f, 0f, 90f));
                }
                // Raised steel grouser cleats along the top and sloped ends of the belt.
                for (int g = 0; g < 10; g++)
                {
                    float gz = -1.55f + g * 0.32f;
                    Box(groomer, steel, new Vector3(sx, 0.7f, gz), new Vector3(1.08f, 0.055f, 0.065f));
                }
                Box(groomer, steel, new Vector3(sx, 0.42f, 1.66f), new Vector3(1.08f, 0.07f, 0.07f));
                Box(groomer, steel, new Vector3(sx, 0.42f, -1.86f), new Vector3(1.08f, 0.07f, 0.07f));
            }

            // Heavy steel undercarriage chassis connecting both tracks.
            Box(groomer, dark, new Vector3(0f, 0.56f, -0.08f), new Vector3(1.65f, 0.42f, 3.35f));

            // Rear red engine deck with dark intake louvers, exhaust stack and safety rail.
            Box(groomer, rescueRed, new Vector3(0f, 1.12f, -0.96f), new Vector3(2.02f, 0.74f, 1.88f));
            Box(groomer, dark, new Vector3(0f, 1.52f, -0.96f), new Vector3(1.86f, 0.07f, 1.72f));
            foreach (float sx in new[] { -1.02f, 1.02f })
                for (int s = 0; s < 3; s++)
                    Box(groomer, dark, new Vector3(sx, 1.02f + s * 0.14f, -1.05f), new Vector3(0.05f, 0.07f, 1.25f));
            // Vertical exhaust stack & rear storage crate.
            Cyl(groomer, dark, new Vector3(-0.76f, 1.98f, -0.35f), 0.13f, 1.1f, Quaternion.identity);
            Box(groomer, steel, new Vector3(0.45f, 1.78f, -1.25f), new Vector3(0.86f, 0.48f, 0.62f));
            // Rear deck guard rails.
            foreach (float sx in new[] { -0.92f, 0.92f })
            {
                Strut(groomer, steel, new Vector3(sx, 1.5f, -1.82f), new Vector3(sx, 2.02f, -1.82f), 0.05f);
                Strut(groomer, steel, new Vector3(sx, 2.02f, -1.82f), new Vector3(sx, 2.02f, -0.18f), 0.05f);
            }
            Strut(groomer, steel, new Vector3(-0.92f, 2.02f, -1.82f), new Vector3(0.92f, 2.02f, -1.82f), 0.05f);

            // Forward-leaning panoramic operator cab with interior depth, pillars, glazing & beacons.
            Box(groomer, rescueRed, new Vector3(0f, 1.08f, 0.84f), new Vector3(2.04f, 0.64f, 1.56f));
            Box(groomer, dark, new Vector3(0f, 1.66f, 0.72f), new Vector3(1.66f, 0.86f, 1.12f));       // dark cab interior depth
            Box(groomer, rescueRed, new Vector3(0f, 2.26f, 0.62f), new Vector3(2.08f, 0.18f, 1.62f));  // thick cab roof
            // Sloped front windshield + side windows + thick A/B pillars.
            Box(groomer, glass, new Vector3(0f, 1.82f, 1.48f), new Vector3(1.88f, 0.92f, 0.045f), new Vector3(-16f, 0f, 0f));
            foreach (float sx in new[] { -0.97f, 0.97f })
            {
                Box(groomer, glass, new Vector3(sx, 1.82f, 0.74f), new Vector3(0.045f, 0.86f, 1.24f));
                Strut(groomer, dark, new Vector3(sx, 1.38f, 1.58f), new Vector3(sx, 2.22f, 1.34f), 0.09f);  // A-pillar
                Strut(groomer, dark, new Vector3(sx, 1.38f, 0.02f), new Vector3(sx, 2.22f, 0.02f), 0.1f);   // B-pillar
                // Wing mirrors on stalks.
                Strut(groomer, dark, new Vector3(sx, 1.98f, 1.32f), new Vector3(sx + Mathf.Sign(sx) * 0.28f, 1.98f, 1.42f), 0.035f);
                Box(groomer, dark, new Vector3(sx + Mathf.Sign(sx) * 0.3f, 1.84f, 1.42f), new Vector3(0.06f, 0.34f, 0.14f));
            }
            // Cab roof worklight bar & twin amber roof beacons.
            Box(groomer, steel, new Vector3(0f, 2.42f, 1.22f), new Vector3(1.86f, 0.07f, 0.09f));
            foreach (float lx in new[] { -0.68f, -0.24f, 0.24f, 0.68f })
                Box(groomer, lampGlow, new Vector3(lx, 2.42f, 1.28f), new Vector3(0.22f, 0.11f, 0.08f));
            foreach (float bx in new[] { -0.78f, 0.78f })
            {
                Cyl(groomer, dark, new Vector3(bx, 2.42f, 0.25f), 0.16f, 0.12f, Quaternion.identity);
                Cyl(groomer, yellow, new Vector3(bx, 2.55f, 0.25f), 0.15f, 0.18f, Quaternion.identity);
            }
            // Front headlights on cab nose.
            foreach (float hx in new[] { -0.76f, 0.76f })
                Box(groomer, lampGlow, new Vector3(hx, 1.15f, 1.63f), new Vector3(0.26f, 0.14f, 0.05f));

            // Front hydraulic snow blade (3.8 m wide) with angled wings, yellow safety edge & push arms.
            Box(groomer, rescueRed, new Vector3(0f, 0.56f, 2.48f), new Vector3(2.6f, 0.92f, 0.16f), new Vector3(-14f, 0f, 0f));
            Box(groomer, yellow, new Vector3(0f, 1.02f, 2.38f), new Vector3(2.62f, 0.12f, 0.18f), new Vector3(-14f, 0f, 0f));
            Box(groomer, steel, new Vector3(0f, 0.14f, 2.58f), new Vector3(2.62f, 0.12f, 0.12f));
            foreach (float sx in new[] { -1f, 1f })
            {
                var wingRot = Quaternion.Euler(-14f, -sx * 24f, 0f);
                Box(groomer, rescueRed, new Vector3(sx * 1.56f, 0.56f, 2.6f), new Vector3(0.68f, 0.92f, 0.15f)).localRotation = wingRot;
                Box(groomer, yellow, new Vector3(sx * 1.56f, 1.02f, 2.5f), new Vector3(0.7f, 0.12f, 0.17f)).localRotation = wingRot;
                // Twin lower push beams + upper hydraulic lift pistons.
                Strut(groomer, dark, new Vector3(sx * 0.52f, 0.42f, 1.45f), new Vector3(sx * 0.72f, 0.34f, 2.42f), 0.12f);
                Strut(groomer, steel, new Vector3(sx * 0.46f, 0.88f, 1.52f), new Vector3(sx * 0.58f, 0.76f, 2.38f), 0.085f);
            }

            // Rear corduroy tiller drum & rubber smoothing finisher flap.
            foreach (float sx in new[] { -0.58f, 0.58f })
                Strut(groomer, dark, new Vector3(sx, 0.62f, -1.72f), new Vector3(sx, 0.42f, -2.52f), 0.11f);
            Box(groomer, rescueRed, new Vector3(0f, 0.44f, -2.62f), new Vector3(3.55f, 0.42f, 0.56f));
            Cyl(groomer, dark, new Vector3(0f, 0.28f, -2.62f), 0.44f, 3.45f, Quaternion.Euler(0f, 0f, 90f));
            Box(groomer, dark, new Vector3(0f, 0.14f, -3.02f), new Vector3(3.62f, 0.09f, 0.48f), new Vector3(16f, 0f, 0f));

            SolidBox(groomer, "Groomer Bounds", new Vector3(0f, 1.25f, -0.18f), new Vector3(3.7f, 2.55f, 5.65f), blockCamera: true, obstacle: true);
        }

        // ---------------------------------------------------------------- 9. Flags on Poles

        static void BuildFlag(Transform parent, string name, Vector3 foot, float yaw, int variant)
        {
            var pole = Child(parent, name, foot, yaw);
            float height = 4.6f + (variant % 3) * 0.45f;

            // Stone anchor collar + snow heap around the base.
            Box(pole, stone, new Vector3(0f, 0.08f, 0f), new Vector3(0.42f, 0.52f, 0.42f));
            Shape(pole, snow, snowDome, new Vector3(0f, -0.14f, 0f), Quaternion.identity, new Vector3(0.55f, 0.26f, 0.55f));
            Cyl(pole, steel, new Vector3(0f, height * 0.5f, 0f), 0.085f, height, Quaternion.identity);
            Shape(pole, yellow, octaGem, new Vector3(0f, height + 0.08f, 0f), Quaternion.identity, Vector3.one * 0.16f);

            // Thick 3D sculpted waving flag banner (visible cleanly from both sides).
            var mat = variant % 4 == 0 ? rescueRed : variant % 4 == 1 ? accentColours[0]
                    : variant % 4 == 2 ? yellow : accentColours[3];
            var hoist = new Vector3(0.04f, height - 0.52f, 0f);
            Shape(pole, FlagCloth.Of(mat), FlagCloth.Sheet("Summit Flag", 0f, 1.45f, -0.42f, 0.42f, 1.45f), hoist, Quaternion.identity, Vector3.one);
            // Contrasting stripe band along the top/middle of the banner for alpine resort identity.
            foreach (float face in new[] { -1f, 1f })
                Shape(pole, FlagCloth.Of(snow), FlagCloth.Sheet(face < 0f ? "Summit Band Back" : "Summit Band Front", 0.16f, 0.58f, -0.09f, 0.09f, 1.45f, face * 0.009f),
                      hoist, Quaternion.identity, Vector3.one);

            SolidBox(pole, "Pole Bounds", new Vector3(0f, 1.3f, 0f), new Vector3(0.28f, 2.6f, 0.28f), obstacle: true);
        }

        // ---------------------------------------------------------------- 10. Standing Crowd Groups

        static void BuildCrowdGroup(Transform parent, string name, Vector2 centre, float yaw, int count, NpcCrowd crowd, int seed)
        {
            if (crowd == null || crowd.wardrobes == null || crowd.wardrobes.Length == 0) return;
            var group = Child(parent, name, Vector3.zero, 0f);
            var rng = new System.Random(seed * 29 + 7);
            count = Mathf.Clamp(count, 2, 3);

            // If this is a pair facing a board (e.g. Map Readers), stand side-by-side facing yaw;
            // otherwise stand in a small natural conversation circle facing inward.
            bool sideBySide = count == 2 && name.Contains("Reader");
            for (int i = 0; i < count; i++)
            {
                Vector2 flat;
                float facing;
                if (sideBySide)
                {
                    var right = new Vector2(Mathf.Cos(yaw * Mathf.Deg2Rad), -Mathf.Sin(yaw * Mathf.Deg2Rad));
                    flat = centre + right * ((i == 0 ? -0.46f : 0.46f) + ((float)rng.NextDouble() - 0.5f) * 0.1f);
                    facing = yaw + (i == 0 ? 12f : -12f);
                }
                else
                {
                    float a = (yaw + i * (360f / count) + ((float)rng.NextDouble() - 0.5f) * 24f) * Mathf.Deg2Rad;
                    float r = 0.68f + (float)rng.NextDouble() * 0.22f;
                    flat = centre + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r;
                    var inward = centre - flat;
                    facing = Mathf.Atan2(inward.x, inward.y) * Mathf.Rad2Deg + ((float)rng.NextDouble() - 0.5f) * 20f;
                }

                var wardrobe = crowd.wardrobes[(seed + i * 3) % crowd.wardrobes.Length];
                var look = i == 0 && wardrobe.talk?.mesh ? wardrobe.talk
                         : i == 1 && wardrobe.standRelaxed?.mesh ? wardrobe.standRelaxed
                         : wardrobe.stand;
                float scale = 0.94f + (float)rng.NextDouble() * 0.1f;
                PlaceCrowdFigure(group, $"Skier {i + 1}", MountainShape.OnSnow(flat), facing, scale, look, local: false);
            }
        }

        static void PlaceCrowdFigure(Transform parent, string name, Vector3 pos, float yaw, float scale,
                                     NpcCrowd.Look look, bool local)
        {
            if (look == null || !look.mesh || look.materials == null || look.materials.Length == 0) return;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            if (local)
            {
                go.transform.localPosition = pos;
                go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            }
            else
            {
                go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            }
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = look.mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = look.materials;
        }

        // ---------------------------------------------------------------- procedural solid meshes

        /// <summary>Closed low-poly cylinder of diameter 1 and height 1 centred at origin.</summary>
        static Mesh MakeCylinder(int sides)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                float u = i / (float)sides;
                var n = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                verts.Add(new Vector3(n.x * 0.5f, -0.5f, n.z * 0.5f)); norms.Add(n); uvs.Add(new Vector2(u, 0f));
                verts.Add(new Vector3(n.x * 0.5f, 0.5f, n.z * 0.5f));  norms.Add(n); uvs.Add(new Vector2(u, 1f));
                if (i == 0) continue;
                int v = i * 2 - 2;
                tris.AddRange(new[] { v, v + 1, v + 2, v + 2, v + 1, v + 3 });
            }
            foreach (float y in new[] { -0.5f, 0.5f })
            {
                int mid = verts.Count;
                var up = Vector3.up * Mathf.Sign(y);
                verts.Add(new Vector3(0f, y, 0f)); norms.Add(up); uvs.Add(new Vector2(0.5f, 0.5f));
                for (int i = 0; i <= sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    float c = Mathf.Cos(a), s = Mathf.Sin(a);
                    verts.Add(new Vector3(c * 0.5f, y, s * 0.5f)); norms.Add(up); uvs.Add(new Vector2(c * 0.5f + 0.5f, s * 0.5f + 0.5f));
                    if (i == 0) continue;
                    tris.AddRange(y > 0f ? new[] { mid, mid + i + 1, mid + i } : new[] { mid, mid + i, mid + i + 1 });
                }
            }
            var mesh = new Mesh { name = $"SummitCyl{sides}" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Smooth hemisphere of radius 1 and height 1 for wind-sculpted snow banks.</summary>
        static Mesh MakeDome(int around, int up)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int j = 0; j <= up; j++)
            {
                float b = j / (float)up * (Mathf.PI * 0.5f);
                float cb = Mathf.Cos(b), sb = Mathf.Sin(b);
                for (int i = 0; i <= around; i++)
                {
                    float a = i / (float)around * Mathf.PI * 2f;
                    var n = new Vector3(Mathf.Sin(a) * cb, sb, Mathf.Cos(a) * cb);
                    verts.Add(n);
                    norms.Add(n.normalized);
                    uvs.Add(new Vector2(i / (float)around, j / (float)up));
                }
            }
            int stride = around + 1;
            for (int j = 0; j < up; j++)
            for (int i = 0; i < around; i++)
            {
                int a = j * stride + i, b = a + 1, c = a + stride, d = c + 1;
                tris.AddRange(new[] { a, b, c, b, d, c });
            }
            var mesh = new Mesh { name = "SummitSnowDome" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Compact 8-face octahedron (1 across) for finials, anemometer cups and beacons.</summary>
        static Mesh MakeOctahedron()
        {
            var faces = new List<Vector3[]>();
            foreach (float x in new[] { -0.5f, 0.5f })
            foreach (float y in new[] { -0.5f, 0.5f })
            foreach (float z in new[] { -0.5f, 0.5f })
                faces.Add(new[] { new Vector3(x, 0f, 0f), new Vector3(0f, y, 0f), new Vector3(0f, 0f, z) });
            return MakeFaceted("SummitGem", faces);
        }

        /// <summary>Extrudes a convex 2D outline in (z, y) along x with thickness.</summary>
        static Mesh MakePrism(Vector2[] outline, float thickness)
        {
            var faces = new List<Vector3[]>();
            var near = new Vector3[outline.Length];
            var far = new Vector3[outline.Length];
            for (int i = 0; i < outline.Length; i++)
            {
                near[i] = new Vector3(-thickness * 0.5f, outline[i].y, outline[i].x);
                far[i] = new Vector3(thickness * 0.5f, outline[i].y, outline[i].x);
            }
            faces.Add(near);
            faces.Add(far);
            for (int i = 0; i < outline.Length; i++)
            {
                int next = (i + 1) % outline.Length;
                faces.Add(new[] { near[i], near[next], far[next], far[i] });
            }
            return MakeFaceted("SummitPrism", faces);
        }

        /// <summary>A closed 3D waving banner extending along +X from the pole, with solid thickness along Z.</summary>
        /// <summary>
        /// A thick 6-sided display slab whose +Z front face maps UVs directly (u=0 left / +X,
        /// u=1 right / -X, v=0 bottom / -Y, v=1 top / +Y) so MapData textures read upright.
        /// </summary>
        static Mesh MakeTexturedPanel(float width, float height, float depth)
        {
            float hw = width * 0.5f, hh = height * 0.5f, hd = depth * 0.5f;
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                int s = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
                uvs.Add(ua); uvs.Add(ub); uvs.Add(uc); uvs.Add(ud);
                tris.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
            }

            // Front (+Z): viewed from +Z toward -Z, +X is viewer-left (u=0) and -X is viewer-right (u=1).
            Face(new Vector3(hw, -hh, hd), new Vector3(hw, hh, hd), new Vector3(-hw, hh, hd), new Vector3(-hw, -hh, hd),
                 Vector3.forward, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f));
            // Back (-Z) and 4 perimeter thickness edges (sample border pixel).
            var edgeUv = new Vector2(0.01f, 0.01f);
            Face(new Vector3(-hw, -hh, -hd), new Vector3(-hw, hh, -hd), new Vector3(hw, hh, -hd), new Vector3(hw, -hh, -hd),
                 Vector3.back, edgeUv, edgeUv, edgeUv, edgeUv);
            Face(new Vector3(-hw, hh, hd), new Vector3(hw, hh, hd), new Vector3(hw, hh, -hd), new Vector3(-hw, hh, -hd),
                 Vector3.up, edgeUv, edgeUv, edgeUv, edgeUv);
            Face(new Vector3(-hw, -hh, -hd), new Vector3(hw, -hh, -hd), new Vector3(hw, -hh, hd), new Vector3(-hw, -hh, hd),
                 Vector3.down, edgeUv, edgeUv, edgeUv, edgeUv);
            Face(new Vector3(hw, -hh, -hd), new Vector3(hw, hh, -hd), new Vector3(hw, hh, hd), new Vector3(hw, -hh, hd),
                 Vector3.right, edgeUv, edgeUv, edgeUv, edgeUv);
            Face(new Vector3(-hw, -hh, hd), new Vector3(-hw, hh, hd), new Vector3(-hw, hh, -hd), new Vector3(-hw, -hh, -hd),
                 Vector3.left, edgeUv, edgeUv, edgeUv, edgeUv);

            var mesh = new Mesh { name = "SummitMapPanel" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh MakeFaceted(string name, List<Vector3[]> faces)
        {
            var middle = Vector3.zero;
            int total = 0;
            foreach (var face in faces)
                foreach (var c in face) { middle += c; total++; }
            middle /= Mathf.Max(1, total);

            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            foreach (var face in faces)
            {
                var corners = (Vector3[])face.Clone();
                var normal = Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]).normalized;
                var centre = Vector3.zero;
                foreach (var c in corners) centre += c / corners.Length;
                if (Vector3.Dot(normal, centre - middle) < 0f)
                {
                    Array.Reverse(corners);
                    normal = -normal;
                }
                int start = verts.Count;
                float ax = Mathf.Abs(normal.x), ay = Mathf.Abs(normal.y), az = Mathf.Abs(normal.z);
                foreach (var p in corners)
                {
                    verts.Add(p);
                    norms.Add(normal);
                    uvs.Add(ay > ax && ay > az ? new Vector2(p.x, p.z) : ax > az ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y));
                }
                for (int i = 1; i < corners.Length - 1; i++)
                {
                    tris.Add(start);
                    tris.Add(start + i);
                    tris.Add(start + i + 1);
                }
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
