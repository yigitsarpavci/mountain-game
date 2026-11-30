using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Mountain
{
    public enum MapLandmarkKind { Summit, Village, Casino, Cafe, Helipad, HeliDrop }
    public enum MapHoverKind { None, Piste, Lift, Landmark }

    public sealed class MapPisteInfo
    {
        public int PisteIndex;
        public int StationIndex;
        public string Name;
        public string BadgeText;
        public Grade Grade;
        public string GradeLabel;
        public float LengthMetres;
        public float TopAltitude;
        public float BottomAltitude;
        public float DropMetres;
        public string LengthText;
        public string DropText;
        public string AltitudeText;
        public Vector2 TeleportUv;
        public Vector2 LabelUv;
        public float LabelAngleDeg;
        public Vector2[] UvPoints;
    }

    public sealed class MapLiftInfo
    {
        public int LiftIndex;
        public int StationIndex;
        public string Name;
        public string BadgeText;
        public LiftKind Kind;
        public string KindLabel;
        public string SubtitleText;
        public int TowerCount;
        public float LengthMetres;
        public float BottomAltitude;
        public float TopAltitude;
        public float RiseMetres;
        public string LengthText;
        public string RiseText;
        public string AltitudeText;
        public Vector2 BottomUv;
        public Vector2 TopUv;
        public Vector2 MidUv;
        public Vector2 TeleportUv;
        public float AngleDeg;
        public Vector2[] TowerUvs;
    }

    public sealed class MapLandmarkInfo
    {
        public MapLandmarkKind Kind;
        public int StationIndex;
        public string Name;
        public string ShortLabel;
        public string Subtitle;
        public float Altitude;
        public float DropMetres;
        public string Metric1Label;
        public string Metric1Value;
        public string Metric2Label;
        public string Metric2Value;
        public string AltitudeText;
        public string ActionHint;
        public Vector2 Uv;
        public Vector2 OverviewSpreadDir;
        public float OverviewSpreadPx;
    }

    /// <summary>Value-type hover result so hover queries allocate zero garbage per frame.</summary>
    public readonly struct MapHover
    {
        public readonly MapHoverKind Kind;
        public readonly int Index;
        public readonly int StationIndex;
        public readonly string Title;
        public readonly string Subtitle;
        public readonly string Metric1Label;
        public readonly string Metric1Value;
        public readonly string Metric2Label;
        public readonly string Metric2Value;
        public readonly string AltitudeLine;
        public readonly string ActionHint;
        public readonly Color AccentColor;
        public readonly Vector2 AnchorUv;
        public readonly LiftKind LiftKind;
        public readonly MapLandmarkKind LandmarkKind;

        public bool Valid => Kind != MapHoverKind.None;
        public bool CanTeleport => StationIndex >= 0;

        public MapHover(MapHoverKind kind, int index, int stationIndex, string title, string subtitle,
                        string metric1Label, string metric1Value, string metric2Label, string metric2Value,
                        string altitudeLine, string actionHint, Color accentColor, Vector2 anchorUv,
                        LiftKind liftKind = LiftKind.Chair, MapLandmarkKind landmarkKind = MapLandmarkKind.Summit)
        {
            Kind = kind;
            Index = index;
            StationIndex = stationIndex;
            Title = title;
            Subtitle = subtitle;
            Metric1Label = metric1Label;
            Metric1Value = metric1Value;
            Metric2Label = metric2Label;
            Metric2Value = metric2Value;
            AltitudeLine = altitudeLine;
            ActionHint = actionHint;
            AccentColor = accentColor;
            AnchorUv = anchorUv;
            LiftKind = liftKind;
            LandmarkKind = landmarkKind;
        }
    }

    /// <summary>
    /// Precomputed resort map data for the active mountain: pistes, lifts with real tower
    /// positions, village/casino/cafe/heli landmarks, pre-formatted Turkish strings, and
    /// allocation-free screen-space hover hit-testing.
    /// </summary>
    public sealed class MapCatalog
    {
        static readonly CultureInfo Turkish = new("tr-TR");

        // Local coordinates inside VillageBuilder's village root (kept in sync with VillageBuilder.cs).
        static readonly Vector2 CasinoVillageLocal = new(-23.6f, 22f);
        static readonly Vector2 CafeVillageLocal = new(19f, 22f);

        public MapId Id { get; private set; }
        public string MapName { get; private set; }
        public string HeaderTitle { get; private set; }
        public string SwitchButtonText { get; private set; }
        public string SwitchSceneName { get; private set; }
        public int MinAltitude { get; private set; }
        public int MaxAltitude { get; private set; }
        public string ElevationRangeText { get; private set; }
        public string PisteSummaryText { get; private set; }

        public int BlueCount { get; private set; }
        public int RedCount { get; private set; }
        public int BlackCount { get; private set; }
        public int ParkCount { get; private set; }
        public int RoadCount { get; private set; }
        public string BlueCountText { get; private set; }
        public string RedCountText { get; private set; }
        public string BlackCountText { get; private set; }
        public string ParkCountText { get; private set; }
        public string RoadCountText { get; private set; }

        public MapPisteInfo[] Pistes { get; private set; }
        public MapLiftInfo[] Lifts { get; private set; }
        public MapLandmarkInfo[] Landmarks { get; private set; }

        /// <summary>World-space tower positions per lift, reused by MapData so LiftLayout.Cable runs once.</summary>
        public Vector2[][] LiftTowerWorldPoints { get; private set; }

        public static string GradeDisplayName(Grade grade) => grade switch
        {
            Grade.Blue => "Mavi Pist • Kolay",
            Grade.Red => "Kırmızı Pist • Orta",
            Grade.Black => "Siyah Pist • Zor",
            Grade.Park => "Snow Park • Atlayış ve Raylar",
            _ => "Bağlantı Yolu • Kolay"
        };

        public static string GradeShortName(Grade grade) => grade switch
        {
            Grade.Blue => "Kolay",
            Grade.Red => "Orta",
            Grade.Black => "Zor",
            Grade.Park => "Park",
            _ => "Bağlantı"
        };

        /// <summary>Converts a local village offset (matching VillageBuilder) to world XZ.</summary>
        public static Vector2 VillageWorldXZ(MapDefinition map, Vector2 localXZ)
        {
            var rotated = Quaternion.Euler(0f, map.VillageYaw, 0f) * new Vector3(localXZ.x, 0f, localXZ.y);
            return new Vector2(map.Village.x + rotated.x, map.Village.y + rotated.z);
        }

        /// <summary>
        /// Converts a world XZ tangent vector into a readable GUI label rotation angle in degrees,
        /// always kept upright so text reads naturally left-to-right.
        /// </summary>
        public static float ReadableLabelAngle(Vector2 worldDir)
        {
            if (worldDir.sqrMagnitude < 1e-6f) return 0f;
            // In GUI space, +X is east and +Y is south (-Z).
            float gx = worldDir.x;
            float gy = -worldDir.y;
            float angle = Mathf.Atan2(gy, gx) * Mathf.Rad2Deg;
            if (angle > 90f) angle -= 180f;
            else if (angle < -90f) angle += 180f;
            return Mathf.Clamp(angle, -52f, 52f);
        }

        public static MapCatalog Build()
        {
            var map = MountainShape.Map;
            var catalog = new MapCatalog
            {
                Id = map.Id,
                MapName = map.Name,
                HeaderTitle = $"{map.Name.ToUpper(Turkish)}  •  PİST HARİTASI",
                SwitchButtonText = map.Id == MapId.Zirve ? "Bansko Haritasına Geç ►" : "Zirve Dağı'na Geç ►",
                SwitchSceneName = map.Id == MapId.Zirve ? "Bansko" : "Zirve"
            };

            float minAlt = float.MaxValue;
            float maxAlt = float.MinValue;
            void RecordAlt(float alt)
            {
                if (alt < minAlt) minAlt = alt;
                if (alt > maxAlt) maxAlt = alt;
            }

            // 1. Build landmarks first so piste/lift label placement avoids them.
            var landmarks = new List<MapLandmarkInfo>(6);
            var placedLabelUvs = new List<Vector2>(40);

            var spawnPos = Stations.Get(0).position;
            float spawnAlt = map.Altitude(spawnPos.y);
            RecordAlt(spawnAlt);
            bool spawnIsVillage = Vector2.Distance(new Vector2(spawnPos.x, spawnPos.z), map.Village) < map.VillageRadius * 1.35f;

            if (!spawnIsVillage)
            {
                var uv = MapData.ToMap(spawnPos);
                landmarks.Add(new MapLandmarkInfo
                {
                    Kind = MapLandmarkKind.Summit,
                    StationIndex = 0,
                    Name = map.SpawnName,
                    ShortLabel = $"1 {map.SpawnName}",
                    Subtitle = "Başlangıç • Zirve İstasyonu",
                    Altitude = spawnAlt,
                    Metric1Label = "Rakım",
                    Metric1Value = FormatMetres(spawnAlt),
                    Metric2Label = "Bölge",
                    Metric2Value = map.Name,
                    AltitudeText = $"Rakım: {FormatMetres(spawnAlt)}",
                    ActionHint = "Işınlanmak için tıkla",
                    Uv = uv
                });
                placedLabelUvs.Add(uv);
            }

            // Village (Çarşı)
            int villageStation = Stations.VillageIndex;
            float villageAlt = map.Altitude(MountainShape.VillageHeight);
            RecordAlt(villageAlt);
            var villageUv = MapData.ToMap(new Vector3(map.Village.x, MountainShape.VillageHeight, map.Village.y));
            string villageLabel = spawnIsVillage ? $"1 {map.SpawnName}" : "Çarşı";
            landmarks.Add(new MapLandmarkInfo
            {
                Kind = MapLandmarkKind.Village,
                StationIndex = spawnIsVillage ? 0 : villageStation,
                Name = spawnIsVillage ? map.SpawnName : "Çarşı",
                ShortLabel = villageLabel,
                Subtitle = "Köy Merkezi • Dükkânlar ve Bar",
                Altitude = villageAlt,
                Metric1Label = "Rakım",
                Metric1Value = FormatMetres(villageAlt),
                Metric2Label = "Hizmet",
                Metric2Value = "Mağaza • Bar • Büfe",
                AltitudeText = $"Rakım: {FormatMetres(villageAlt)}",
                ActionHint = "Işınlanmak için tıkla",
                Uv = villageUv
            });
            placedLabelUvs.Add(villageUv);

            // Casino (Şanslı Ayı Kumarhanesi)
            var casinoXZ = VillageWorldXZ(map, CasinoVillageLocal);
            var casinoUv = MapData.ToMap(new Vector3(casinoXZ.x, MountainShape.VillageHeight, casinoXZ.y));
            Vector2 casinoSpread = (casinoUv - villageUv).sqrMagnitude > 1e-8f
                ? (casinoUv - villageUv).normalized
                : new Vector2(-1f, -0.4f).normalized;
            landmarks.Add(new MapLandmarkInfo
            {
                Kind = MapLandmarkKind.Casino,
                StationIndex = villageStation,
                Name = "Şanslı Ayı Kumarhanesi",
                ShortLabel = "Kumarhane",
                Subtitle = "Slot • Rulet • Blackjack • Poker",
                Altitude = villageAlt,
                Metric1Label = "Rakım",
                Metric1Value = FormatMetres(villageAlt),
                Metric2Label = "İkram",
                Metric2Value = "Ücretsiz Bar",
                AltitudeText = $"Rakım: {FormatMetres(villageAlt)}",
                ActionHint = "Çarşıya ışınlanmak için tıkla",
                Uv = casinoUv,
                OverviewSpreadDir = new Vector2(casinoSpread.x, -casinoSpread.y),
                OverviewSpreadPx = 28f
            });

            // Cafe (Kar Kafe)
            var cafeXZ = VillageWorldXZ(map, CafeVillageLocal);
            var cafeUv = MapData.ToMap(new Vector3(cafeXZ.x, MountainShape.VillageHeight, cafeXZ.y));
            Vector2 cafeSpread = (cafeUv - villageUv).sqrMagnitude > 1e-8f
                ? (cafeUv - villageUv).normalized
                : new Vector2(1f, -0.4f).normalized;
            landmarks.Add(new MapLandmarkInfo
            {
                Kind = MapLandmarkKind.Cafe,
                StationIndex = villageStation,
                Name = "Kar Kafe",
                ShortLabel = "Kar Kafe",
                Subtitle = "Sıcak Çikolata • Salep • Banitsa",
                Altitude = villageAlt,
                Metric1Label = "Rakım",
                Metric1Value = FormatMetres(villageAlt),
                Metric2Label = "Konum",
                Metric2Value = "Çarşı Terası",
                AltitudeText = $"Rakım: {FormatMetres(villageAlt)}",
                ActionHint = "Çarşıya ışınlanmak için tıkla",
                Uv = cafeUv,
                OverviewSpreadDir = new Vector2(cafeSpread.x, -cafeSpread.y),
                OverviewSpreadPx = 28f
            });

            // Helipad & HeliDrop
            if (map.Heli != null)
            {
                float padY = MountainShape.Height(map.Helipad.x, map.Helipad.y);
                float padAlt = map.Altitude(padY);
                RecordAlt(padAlt);
                var padUv = MapData.ToMap(new Vector3(map.Helipad.x, padY, map.Helipad.y));
                Vector2 padSpread = (padUv - villageUv).sqrMagnitude > 1e-8f
                    ? (padUv - villageUv).normalized
                    : new Vector2(1f, 0.35f).normalized;
                landmarks.Add(new MapLandmarkInfo
                {
                    Kind = MapLandmarkKind.Helipad,
                    StationIndex = villageStation,
                    Name = "Heli-Ski Pisti",
                    ShortLabel = "Helipad",
                    Subtitle = "Helikopter Kalkış Noktası",
                    Altitude = padAlt,
                    Metric1Label = "Rakım",
                    Metric1Value = FormatMetres(padAlt),
                    Metric2Label = "Erişim",
                    Metric2Value = "F tuşuyla bin",
                    AltitudeText = $"Rakım: {FormatMetres(padAlt)}",
                    ActionHint = "Çarşıya ışınlanmak için tıkla",
                    Uv = padUv,
                    OverviewSpreadDir = new Vector2(padSpread.x, -padSpread.y),
                    OverviewSpreadPx = 14f
                });

                var dropWorld = MountainShape.OnSnow(map.HeliDrop);
                float dropAlt = map.Altitude(dropWorld.y);
                float outletAlt = map.Altitude(MountainShape.Height(map.Heli.Outlet.x, map.Heli.Outlet.y));
                float heliDropDiff = Mathf.Max(0f, dropAlt - outletAlt);
                RecordAlt(dropAlt);
                var dropUv = MapData.ToMap(dropWorld);
                landmarks.Add(new MapLandmarkInfo
                {
                    Kind = MapLandmarkKind.HeliDrop,
                    StationIndex = -1,
                    Name = "Heli-Ski İniş (Toz Kar)",
                    ShortLabel = "Heli-Ski İniş",
                    Subtitle = "Pist Dışı Zirve • Derin Toz Kar",
                    Altitude = dropAlt,
                    DropMetres = heliDropDiff,
                    Metric1Label = "Rakım",
                    Metric1Value = FormatMetres(dropAlt),
                    Metric2Label = "İrtifa Farkı",
                    Metric2Value = FormatMetres(heliDropDiff),
                    AltitudeText = $"{FormatMetres(dropAlt)} → {FormatMetres(outletAlt)}",
                    ActionHint = "Çarşıdaki helikopterle ulaşılır",
                    Uv = dropUv
                });
                placedLabelUvs.Add(dropUv);
            }

            catalog.Landmarks = landmarks.ToArray();

            // 2. Build lifts and extract real tower positions from LiftLayout.Cable.
            var lifts = new MapLiftInfo[map.Lifts.Length];
            var towerWorldAll = new Vector2[map.Lifts.Length][];

            for (int l = 0; l < map.Lifts.Length; l++)
            {
                var def = map.Lifts[l];
                int stationIndex = Stations.FirstLift + l;
                var bottomWorld = LiftLayout.BottomStation(l);
                var topWorld = LiftLayout.TopStation(l);
                float botAlt = map.Altitude(bottomWorld.y);
                float topAlt = map.Altitude(topWorld.y);
                float rise = Mathf.Max(0f, topAlt - botAlt);
                RecordAlt(botAlt);
                RecordAlt(topAlt);

                bool drag = LiftLayout.OnSnowAllTheWay(def.Kind);
                var cable = LiftLayout.Cable(l);
                var towersWorld = new List<Vector2>(cable.Length);
                var towersUv = new List<Vector2>(cable.Length);
                for (int i = 1; i + 1 < cable.Length; i++)
                {
                    if (!drag && LiftLayout.UnderStation(l, cable[i])) continue;
                    var p = cable[i];
                    towersWorld.Add(new Vector2(p.x, p.z));
                    towersUv.Add(MapData.ToMap(p));
                }
                towerWorldAll[l] = towersWorld.ToArray();

                var bottomUv = MapData.ToMap(bottomWorld);
                var topUv = MapData.ToMap(topWorld);
                var midUv = Vector2.Lerp(bottomUv, topUv, 0.5f);
                var teleportUv = MapData.ToMap(Stations.Get(stationIndex).position);
                float length = Vector3.Distance(bottomWorld, topWorld);
                string kindName = LiftLayout.KindName(def.Kind);

                lifts[l] = new MapLiftInfo
                {
                    LiftIndex = l,
                    StationIndex = stationIndex,
                    Name = def.Name,
                    BadgeText = stationIndex < 9 ? $"{stationIndex + 1} {def.Name}" : def.Name,
                    Kind = def.Kind,
                    KindLabel = kindName,
                    SubtitleText = $"{kindName}  •  {towersUv.Count} direk",
                    TowerCount = towersUv.Count,
                    LengthMetres = length,
                    BottomAltitude = botAlt,
                    TopAltitude = topAlt,
                    RiseMetres = rise,
                    LengthText = FormatMetres(length),
                    RiseText = $"+{FormatMetres(rise)}",
                    AltitudeText = $"{FormatMetres(botAlt)} → {FormatMetres(topAlt)}",
                    BottomUv = bottomUv,
                    TopUv = topUv,
                    MidUv = midUv,
                    TeleportUv = teleportUv,
                    AngleDeg = ReadableLabelAngle(def.Top - def.Bottom),
                    TowerUvs = towersUv.ToArray()
                };
                if (def.Kind is LiftKind.Gondola or LiftKind.Chair)
                    placedLabelUvs.Add(midUv);
            }
            catalog.Lifts = lifts;
            catalog.LiftTowerWorldPoints = towerWorldAll;

            // 3. Build pistes with length, vertical drop, polyline UVs, and de-crowded label anchors.
            var pistes = new MapPisteInfo[map.Pistes.Length];
            int blue = 0, red = 0, black = 0, park = 0, road = 0;

            for (int p = 0; p < map.Pistes.Length; p++)
            {
                var piste = map.Pistes[p];
                int stationIndex = p + 1;
                switch (piste.Grade)
                {
                    case Grade.Blue: blue++; break;
                    case Grade.Red: red++; break;
                    case Grade.Black: black++; break;
                    case Grade.Park: park++; break;
                    default: road++; break;
                }

                var topWorld = MountainShape.OnSnow(piste.Points[0]);
                var botWorld = MountainShape.OnSnow(piste.Points[piste.Points.Length - 1]);
                float topAlt = map.Altitude(topWorld.y);
                float botAlt = map.Altitude(botWorld.y);
                float drop = Mathf.Max(0f, topAlt - botAlt);
                RecordAlt(topAlt);
                RecordAlt(botAlt);

                // Subsample piste polyline in UV space for fast allocation-free hover tests.
                int sampleCount = Mathf.Clamp(Mathf.CeilToInt(piste.Length / 24f) + 1, 4, 80);
                var uvPoints = new Vector2[sampleCount];
                for (int i = 0; i < sampleCount; i++)
                {
                    float s = piste.Length * i / (sampleCount - 1);
                    var pt = piste.PointAt(s);
                    uvPoints[i] = MapData.ToMap(new Vector3(pt.x, 0f, pt.y));
                }

                // Pick a label anchor along the run (between 28% and 76%) maximizing clearance from existing labels.
                float bestFrac = 0.5f;
                float bestScore = float.MinValue;
                for (int k = 0; k < 7; k++)
                {
                    float frac = Mathf.Lerp(0.28f, 0.76f, k / 6f);
                    var candPt = piste.PointAt(piste.Length * frac);
                    var candUv = MapData.ToMap(new Vector3(candPt.x, 0f, candPt.y));
                    float minDist = 1f;
                    for (int j = 0; j < placedLabelUvs.Count; j++)
                    {
                        float d = Vector2.Distance(candUv, placedLabelUvs[j]);
                        if (d < minDist) minDist = d;
                    }
                    // Slight preference for middle of run when clearances tie.
                    float score = minDist - Mathf.Abs(frac - 0.5f) * 0.04f;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestFrac = frac;
                    }
                }

                float labelDist = piste.Length * bestFrac;
                var labelWorld = piste.PointAt(labelDist);
                var labelUv = MapData.ToMap(new Vector3(labelWorld.x, 0f, labelWorld.y));
                if (piste.Grade != Grade.Road) placedLabelUvs.Add(labelUv);

                var labelDir = piste.DirectionAt(labelDist);
                var teleportUv = MapData.ToMap(Stations.Get(stationIndex).position);
                string badge = stationIndex < 9 ? $"{stationIndex + 1} {piste.Name}" : piste.Name;

                pistes[p] = new MapPisteInfo
                {
                    PisteIndex = p,
                    StationIndex = stationIndex,
                    Name = piste.Name,
                    BadgeText = badge,
                    Grade = piste.Grade,
                    GradeLabel = GradeDisplayName(piste.Grade),
                    LengthMetres = piste.Length,
                    TopAltitude = topAlt,
                    BottomAltitude = botAlt,
                    DropMetres = drop,
                    LengthText = FormatMetres(piste.Length),
                    DropText = FormatMetres(drop),
                    AltitudeText = $"{FormatMetres(topAlt)} → {FormatMetres(botAlt)}",
                    TeleportUv = teleportUv,
                    LabelUv = labelUv,
                    LabelAngleDeg = ReadableLabelAngle(labelDir),
                    UvPoints = uvPoints
                };
            }

            catalog.Pistes = pistes;
            catalog.BlueCount = blue;
            catalog.RedCount = red;
            catalog.BlackCount = black;
            catalog.ParkCount = park;
            catalog.RoadCount = road;
            catalog.BlueCountText = blue.ToString(Turkish);
            catalog.RedCountText = red.ToString(Turkish);
            catalog.BlackCountText = black.ToString(Turkish);
            catalog.ParkCountText = park.ToString(Turkish);
            catalog.RoadCountText = road.ToString(Turkish);

            catalog.MinAltitude = Mathf.RoundToInt(minAlt);
            catalog.MaxAltitude = Mathf.RoundToInt(maxAlt);
            catalog.ElevationRangeText = $"{FormatMetres(catalog.MinAltitude)} – {FormatMetres(catalog.MaxAltitude)}";
            catalog.PisteSummaryText = $"{pistes.Length} pist  •  {lifts.Length} lift";
            return catalog;
        }

        public static string FormatMetres(float metres) =>
            $"{Mathf.RoundToInt(metres).ToString("N0", Turkish)} m";

        /// <summary>
        /// Screen-local position of a landmark inside the viewport, applying a gentle overview
        /// separation for tightly clustered village buildings that smoothly collapses to exact
        /// coordinates as the player zooms in.
        /// </summary>
        public Vector2 LandmarkLocalPosition(int index, Rect viewport, float mapAspect, MapViewport view)
        {
            var lm = Landmarks[index];
            var p = view.UvToLocal(lm.Uv, viewport, mapAspect);
            if (lm.OverviewSpreadPx > 0f)
            {
                float spreadWeight = 1f - Mathf.SmoothStep(1.25f, 2.35f, view.Zoom);
                p += lm.OverviewSpreadDir * (lm.OverviewSpreadPx * spreadWeight);
            }
            return p;
        }

        /// <summary>
        /// Finds the closest interactive map element under a viewport-local pointer position.
        /// Priority: Landmarks -> Lift terminals & lines -> Piste labels & curves.
        /// Zero heap allocations.
        /// </summary>
        public MapHover FindHover(Vector2 localMouse, Rect viewport, float mapAspect, MapViewport view)
        {
            if (localMouse.x < 0f || localMouse.y < 0f || localMouse.x > viewport.width || localMouse.y > viewport.height)
                return default;

            // 1. Landmarks (icons are highest priority so village/casino/cafe/summit/heli are easy to pick).
            int bestLandmark = -1;
            float bestLandmarkDist = 20f;
            for (int i = 0; i < Landmarks.Length; i++)
            {
                var pos = LandmarkLocalPosition(i, viewport, mapAspect, view);
                float d = Vector2.Distance(localMouse, pos);
                if (d < bestLandmarkDist)
                {
                    bestLandmarkDist = d;
                    bestLandmark = i;
                }
            }
            if (bestLandmark >= 0)
            {
                var lm = Landmarks[bestLandmark];
                return new MapHover(
                    MapHoverKind.Landmark, bestLandmark, lm.StationIndex,
                    lm.Name, lm.Subtitle,
                    lm.Metric1Label, lm.Metric1Value,
                    lm.Metric2Label, lm.Metric2Value,
                    lm.AltitudeText, lm.ActionHint,
                    LandmarkAccent(lm.Kind), lm.Uv,
                    landmarkKind: lm.Kind);
            }

            // 2. Lift bottom stations / type icons, then lift lines.
            int bestLift = -1;
            float bestLiftDist = 18f;
            for (int l = 0; l < Lifts.Length; l++)
            {
                var lift = Lifts[l];
                var bot = view.UvToLocal(lift.BottomUv, viewport, mapAspect);
                var top = view.UvToLocal(lift.TopUv, viewport, mapAspect);
                var mid = view.UvToLocal(lift.MidUv, viewport, mapAspect);
                float dBot = Vector2.Distance(localMouse, bot);
                float dMid = Vector2.Distance(localMouse, mid);
                float dLine = DistancePointToSegment(localMouse, bot, top) + 5f;
                float d = Mathf.Min(dBot, Mathf.Min(dMid + 2f, dLine));
                if (d < bestLiftDist)
                {
                    bestLiftDist = d;
                    bestLift = l;
                }
            }

            // 3. Pistes (check label anchor + full polyline distance).
            int bestPiste = -1;
            float bestPisteDist = 14f;
            for (int p = 0; p < Pistes.Length; p++)
            {
                var piste = Pistes[p];
                var labelPos = view.UvToLocal(piste.LabelUv, viewport, mapAspect);
                float d = Vector2.Distance(localMouse, labelPos) * 0.78f;
                var pts = piste.UvPoints;
                Vector2 prev = view.UvToLocal(pts[0], viewport, mapAspect);
                for (int i = 1; i < pts.Length; i++)
                {
                    Vector2 curr = view.UvToLocal(pts[i], viewport, mapAspect);
                    float seg = DistancePointToSegment(localMouse, prev, curr);
                    if (seg < d) d = seg;
                    prev = curr;
                }
                if (d < bestPisteDist)
                {
                    bestPisteDist = d;
                    bestPiste = p;
                }
            }

            // Prefer whichever of lift or piste is closer (slight bias toward direct station/icon hits).
            if (bestLift >= 0 && (bestPiste < 0 || bestLiftDist <= bestPisteDist + 2f))
            {
                var lift = Lifts[bestLift];
                return new MapHover(
                    MapHoverKind.Lift, bestLift, lift.StationIndex,
                    lift.Name, lift.SubtitleText,
                    "Uzunluk", lift.LengthText,
                    "Yükseliş", lift.RiseText,
                    lift.AltitudeText, "Alt istasyona ışınlanmak için tıkla",
                    new Color(0.24f, 0.34f, 0.48f), lift.MidUv,
                    liftKind: lift.Kind);
            }

            if (bestPiste >= 0)
            {
                var piste = Pistes[bestPiste];
                return new MapHover(
                    MapHoverKind.Piste, bestPiste, piste.StationIndex,
                    piste.Name, piste.GradeLabel,
                    "Uzunluk", piste.LengthText,
                    "İrtifa Farkı", piste.DropText,
                    piste.AltitudeText, "Işınlanmak için tıkla",
                    MapData.RunColour(piste.Grade), piste.LabelUv);
            }

            return default;
        }

        public static Color LandmarkAccent(MapLandmarkKind kind) => kind switch
        {
            MapLandmarkKind.Summit => new Color(0.22f, 0.56f, 0.88f),
            MapLandmarkKind.Village => new Color(0.78f, 0.44f, 0.22f),
            MapLandmarkKind.Casino => new Color(0.86f, 0.64f, 0.14f),
            MapLandmarkKind.Cafe => new Color(0.72f, 0.42f, 0.18f),
            MapLandmarkKind.Helipad => new Color(0.18f, 0.62f, 0.72f),
            _ => new Color(0.32f, 0.54f, 0.86f)
        };

        public static float DistancePointToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 < 1e-6f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
