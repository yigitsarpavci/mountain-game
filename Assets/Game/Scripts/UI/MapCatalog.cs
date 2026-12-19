using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Mountain
{
    public enum MapLandmarkKind { Summit, Village, Casino, Cafe, Helipad, HeliDrop, Sport }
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
        public Vector2 OverviewSpreadPx;        // where feet stand close together, how far the icon steps aside on the overview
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

    /// <summary>2D oriented bounding box in viewport-local GUI coordinates for overlap-free label placement.</summary>
    public readonly struct MapObb
    {
        public readonly Vector2 Center;
        public readonly float HalfW, HalfH;
        public readonly float Cos, Sin;

        public MapObb(Vector2 center, float width, float height, float angleDeg)
        {
            Center = center;
            HalfW = width * 0.5f;
            HalfH = height * 0.5f;
            float rad = angleDeg * Mathf.Deg2Rad;
            Cos = Mathf.Cos(rad);
            Sin = Mathf.Sin(rad);
        }

        public Vector2 HalfExtentsAabb => new(
            Mathf.Abs(Cos) * HalfW + Mathf.Abs(Sin) * HalfH,
            Mathf.Abs(Sin) * HalfW + Mathf.Abs(Cos) * HalfH);

        public static bool Overlaps(in MapObb a, in MapObb b)
        {
            var d = b.Center - a.Center;
            var ea = a.HalfExtentsAabb;
            var eb = b.HalfExtentsAabb;
            if (Mathf.Abs(d.x) >= ea.x + eb.x || Mathf.Abs(d.y) >= ea.y + eb.y) return false;
            if (Separated(d, a.Cos, a.Sin, a, b)) return false;
            if (Separated(d, -a.Sin, a.Cos, a, b)) return false;
            if (Separated(d, b.Cos, b.Sin, a, b)) return false;
            if (Separated(d, -b.Sin, b.Cos, a, b)) return false;
            return true;
        }

        static bool Separated(Vector2 d, float ax, float ay, in MapObb a, in MapObb b)
        {
            float dist = Mathf.Abs(d.x * ax + d.y * ay);
            float ra = a.HalfW * Mathf.Abs(a.Cos * ax + a.Sin * ay)
                     + a.HalfH * Mathf.Abs(-a.Sin * ax + a.Cos * ay);
            float rb = b.HalfW * Mathf.Abs(b.Cos * ax + b.Sin * ay)
                     + b.HalfH * Mathf.Abs(-b.Sin * ax + b.Cos * ay);
            return dist >= ra + rb;
        }
    }

    /// <summary>Resolved viewport-local placement for a map label pill.</summary>
    public struct MapLabelPlacement
    {
        public bool Visible;
        public Vector2 Center;
        public float Width;
        public float Height;
        public float AngleDeg;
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
        static CultureInfo Turkish => UiKit.Turkish;

        public MapId Id { get; private set; }
        public string MapName { get; private set; }
        public string HeaderTitle { get; private set; }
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

        /// <summary>Cached non-overlapping screen-local label placements for the current viewport.</summary>
        public MapLabelPlacement[] LandmarkLabels { get; private set; }
        public MapLabelPlacement[] LiftLabels { get; private set; }
        public MapLabelPlacement[] PisteLabels { get; private set; }

        int[] pisteOrder;
        readonly List<MapObb> occupied = new(96);
        bool layoutValid;
        float layoutZoom, layoutViewW, layoutViewH;
        Vector2 layoutCenter;
        MapHoverKind layoutHoverKind;
        int layoutHoverIndex;

        public static string GradeDisplayName(Grade grade) => grade switch
        {
            Grade.Blue => GameSettings.T("Mavi Pist | Kolay", "Blue Piste | Easy"),
            Grade.Red => GameSettings.T("Kırmızı Pist | Orta", "Red Piste | Moderate"),
            Grade.Black => GameSettings.T("Siyah Pist | Zor", "Black Piste | Hard"),
            Grade.Park => GameSettings.T("Snow Park | Atlayış ve Raylar", "Snow Park | Jumps and Rails"),
            _ => GameSettings.T("Bağlantı Yolu | Kolay", "Link Road | Easy")
        };

        public static string GradeShortName(Grade grade) => grade switch
        {
            Grade.Blue => GameSettings.T("Kolay", "Easy"),
            Grade.Red => GameSettings.T("Orta", "Moderate"),
            Grade.Black => GameSettings.T("Zor", "Hard"),
            Grade.Park => GameSettings.T("Park", "Park"),
            _ => GameSettings.T("Bağlantı", "Link")
        };

        // px in the overview, north-east: clear of the gondola's foot.
        static readonly Vector2 VillageShift = new(11f, -11f);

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
                MapName = SignTranslations.Localize(map.Name),
                HeaderTitle = GameSettings.T($"{map.Name.ToUpper(Turkish)}  |  PİST HARİTASI", $"{SignTranslations.Localize(map.Name).ToUpper(System.Globalization.CultureInfo.InvariantCulture)}  |  PISTE MAP")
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
                    Name = SignTranslations.Localize(map.SpawnName),
                    ShortLabel = SignTranslations.Localize(map.SpawnName),
                    Subtitle = GameSettings.T("Başlangıç | Zirve İstasyonu", "Start | Summit Station"),
                    Altitude = spawnAlt,
                    Metric1Label = GameSettings.T("Rakım", "Altitude"),
                    Metric1Value = FormatMetres(spawnAlt),
                    Metric2Label = GameSettings.T("Bölge", "Area"),
                    Metric2Value = SignTranslations.Localize(map.Name),
                    AltitudeText = GameSettings.T($"Rakım: {FormatMetres(spawnAlt)}", $"Altitude: {FormatMetres(spawnAlt)}"),
                    ActionHint = GameSettings.T("Tıkla: ışınlan", "Click: teleport"),
                    Uv = uv
                });
                placedLabelUvs.Add(uv);
            }

            for (int i = 0; i < map.Summits.Length; i++)
            {
                int station = Stations.SummitIndex(i);
                var at = Stations.Get(station).position;
                float alt = map.Altitude(at.y);
                RecordAlt(alt);
                var uv = MapData.ToMap(at);
                landmarks.Add(new MapLandmarkInfo
                {
                    Kind = MapLandmarkKind.Summit,
                    StationIndex = station,
                    Name = SignTranslations.Localize(map.Summits[i].name),
                    ShortLabel = SignTranslations.Localize(map.Summits[i].name),
                    Subtitle = GameSettings.T("Zirve İstasyonu", "Summit Station"),
                    Altitude = alt,
                    Metric1Label = GameSettings.T("Rakım", "Altitude"),
                    Metric1Value = FormatMetres(alt),
                    Metric2Label = GameSettings.T("Bölge", "Area"),
                    Metric2Value = SignTranslations.Localize(map.Name),
                    AltitudeText = GameSettings.T($"Rakım: {FormatMetres(alt)}", $"Altitude: {FormatMetres(alt)}"),
                    ActionHint = GameSettings.T("Tıkla: ışınlan", "Click: teleport"),
                    Uv = uv
                });
                placedLabelUvs.Add(uv);
            }

            // Village (Çarşı)
            int villageStation = Stations.VillageIndex;
            float villageAlt = map.Altitude(MountainShape.VillageHeight);
            RecordAlt(villageAlt);
            var villageUv = MapData.ToMap(new Vector3(map.Village.x, MountainShape.VillageHeight, map.Village.y));
            string villageLabel = SignTranslations.Localize(map.Sites[0].Name);
            landmarks.Add(new MapLandmarkInfo
            {
                Kind = MapLandmarkKind.Village,
                StationIndex = spawnIsVillage ? 0 : villageStation,
                Name = villageLabel,
                ShortLabel = villageLabel,
                Subtitle = GameSettings.T("Köy Merkezi | Dükkânlar ve Bar", "Village Centre | Shops and Bar"),
                Altitude = villageAlt,
                Metric1Label = GameSettings.T("Rakım", "Altitude"),
                Metric1Value = FormatMetres(villageAlt),
                Metric2Label = GameSettings.T("Hizmet", "Services"),
                Metric2Value = GameSettings.T("Mağaza | Bar | Büfe", "Shops | Bar | Snack Bar"),
                AltitudeText = GameSettings.T($"Rakım: {FormatMetres(villageAlt)}", $"Altitude: {FormatMetres(villageAlt)}"),
                ActionHint = GameSettings.T("Tıkla: ışınlan", "Click: teleport"),
                Uv = villageUv,
                // A gondola's foot sits beside the village :
                // nudge the village icon away from it in the overview.
                OverviewSpreadDir = spawnIsVillage ? new Vector2(0f, -1f) : VillageShift.normalized,
                OverviewSpreadPx = spawnIsVillage ? 8f : VillageShift.magnitude
            });
            placedLabelUvs.Add(villageUv);
            for (int i = 1; i < map.Sites.Length; i++)
            {
                var site = map.Sites[i];
                float alt = map.Altitude(site.Height);
                RecordAlt(alt);
                var uv = MapData.ToMap(new Vector3(site.At.x, site.Height, site.At.y));
                landmarks.Add(new MapLandmarkInfo
                {
                    Kind = MapLandmarkKind.Village,
                    StationIndex = Stations.PlaceNamed(site.Name),
                    Name = SignTranslations.Localize(site.Name),
                    ShortLabel = SignTranslations.Localize(site.Name),
                    Subtitle = GameSettings.T("Eski Dağ Köyü | Dükkânlar ve Bar", "Old Mountain Village | Shops and Bar"),
                    Altitude = alt,
                    Metric1Label = GameSettings.T("Rakım", "Altitude"),
                    Metric1Value = FormatMetres(alt),
                    Metric2Label = GameSettings.T("Hizmet", "Services"),
                    Metric2Value = GameSettings.T("Mağaza | Bar | Büfe", "Shops | Bar | Snack Bar"),
                    AltitudeText = GameSettings.T($"Rakım: {FormatMetres(alt)}", $"Altitude: {FormatMetres(alt)}"),
                    ActionHint = GameSettings.T("Tıkla: ışınlan", "Click: teleport"),
                    Uv = uv,
                    OverviewSpreadDir = new Vector2(-0.75f, -0.66f),
                    OverviewSpreadPx = 26f
                });
                placedLabelUvs.Add(uv);
            }

            // Casino (Şanslı Ayı Kumarhanesi)
            var casinoXZ = VillageWorldXZ(map, VillagePlan.Of(map.Sites[0]).Casino.At);
            var casinoUv = MapData.ToMap(new Vector3(casinoXZ.x, MountainShape.VillageHeight, casinoXZ.y));
            Vector2 casinoSpread = (casinoUv - villageUv).sqrMagnitude > 1e-8f
                ? (casinoUv - villageUv).normalized
                : new Vector2(-1f, -0.4f).normalized;
            landmarks.Add(new MapLandmarkInfo
            {
                Kind = MapLandmarkKind.Casino,
                StationIndex = villageStation,
                Name = GameSettings.T("Şanslı Ayı Kumarhanesi", "Lucky Bear Casino"),
                ShortLabel = GameSettings.T("Kumarhane", "Casino"),
                Subtitle = GameSettings.T("Slot | Rulet | Blackjack | Poker", "Slots | Roulette | Blackjack | Poker"),
                Altitude = villageAlt,
                Metric1Label = GameSettings.T("Rakım", "Altitude"),
                Metric1Value = FormatMetres(villageAlt),
                Metric2Label = GameSettings.T("İkram", "Treats"),
                Metric2Value = GameSettings.T("Ücretsiz Bar", "Free Bar"),
                AltitudeText = GameSettings.T($"Rakım: {FormatMetres(villageAlt)}", $"Altitude: {FormatMetres(villageAlt)}"),
                ActionHint = GameSettings.T("Tıkla: çarşıya ışınlan", "Click: teleport to the market"),
                Uv = casinoUv,
                OverviewSpreadDir = spawnIsVillage ? new Vector2(0.92f, 0.39f) : new Vector2(casinoSpread.x, -casinoSpread.y),
                OverviewSpreadPx = spawnIsVillage ? 32f : 28f
            });

            // Cafe (Kar Kafe)
            var cafeXZ = VillageWorldXZ(map, VillagePlan.Of(map.Sites[0]).Cafe.At);
            var cafeUv = MapData.ToMap(new Vector3(cafeXZ.x, MountainShape.VillageHeight, cafeXZ.y));
            Vector2 cafeSpread = (cafeUv - villageUv).sqrMagnitude > 1e-8f
                ? (cafeUv - villageUv).normalized
                : new Vector2(1f, -0.4f).normalized;
            landmarks.Add(new MapLandmarkInfo
            {
                Kind = MapLandmarkKind.Cafe,
                StationIndex = villageStation,
                Name = GameSettings.T("Kar Kafe", "Snow Cafe"),
                ShortLabel = GameSettings.T("Kar Kafe", "Snow Cafe"),
                Subtitle = GameSettings.T("Sıcak Çikolata | Salep | Börek", "Hot Chocolate | Salep | Pastries"),
                Altitude = villageAlt,
                Metric1Label = GameSettings.T("Rakım", "Altitude"),
                Metric1Value = FormatMetres(villageAlt),
                Metric2Label = GameSettings.T("Konum", "Location"),
                Metric2Value = GameSettings.T("Çarşı Terası", "Market Terrace"),
                AltitudeText = GameSettings.T($"Rakım: {FormatMetres(villageAlt)}", $"Altitude: {FormatMetres(villageAlt)}"),
                ActionHint = GameSettings.T("Tıkla: çarşıya ışınlan", "Click: teleport to the market"),
                Uv = cafeUv,
                OverviewSpreadDir = spawnIsVillage ? new Vector2(-0.96f, 0.28f) : new Vector2(-0.45f, -0.9f),
                OverviewSpreadPx = spawnIsVillage ? 32f : 28f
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
                    StationIndex = Stations.PlaceNamed(MapDefinition.HelipadPlace) >= 0 ? Stations.PlaceNamed(MapDefinition.HelipadPlace) : villageStation,
                    Name = GameSettings.T("Helikopter Pisti", "Helipad"),
                    ShortLabel = GameSettings.T("Helikopter Pisti", "Helipad"),
                    Subtitle = GameSettings.T("Heli kalkışı", "Heli take-off"),
                    Altitude = padAlt,
                    Metric1Label = GameSettings.T("Rakım", "Altitude"),
                    Metric1Value = FormatMetres(padAlt),
                    Metric2Label = GameSettings.T("Erişim", "Access"),
                    Metric2Value = GameSettings.T("F tuşuyla bin", "Board with F"),
                    AltitudeText = GameSettings.T($"Rakım: {FormatMetres(padAlt)}", $"Altitude: {FormatMetres(padAlt)}"),
                    ActionHint = GameSettings.T("Tıkla: ışınlan", "Click: teleport"),
                    Uv = padUv,
                    OverviewSpreadDir = spawnIsVillage ? new Vector2(0.95f, -0.30f) : new Vector2(padSpread.x, -padSpread.y),
                    OverviewSpreadPx = spawnIsVillage ? 22f : 26f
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
                    StationIndex = Stations.PlaceNamed(MapDefinition.HeliDropPlace),
                    Name = GameSettings.T("Heli-Ski İniş (Toz Kar)", "Heli-Ski Drop (Powder)"),
                    ShortLabel = GameSettings.T("Heli-Ski İniş", "Heli-Ski Drop"),
                    Subtitle = GameSettings.T("Pist Dışı Zirve | Derin Toz Kar", "Off-Piste Summit | Deep Powder"),
                    Altitude = dropAlt,
                    DropMetres = heliDropDiff,
                    Metric1Label = GameSettings.T("Rakım", "Altitude"),
                    Metric1Value = FormatMetres(dropAlt),
                    Metric2Label = GameSettings.T("İrtifa Farkı", "Elevation Drop"),
                    Metric2Value = FormatMetres(heliDropDiff),
                    AltitudeText = $"{FormatMetres(dropAlt)} -> {FormatMetres(outletAlt)}",
                    ActionHint = Stations.PlaceNamed(MapDefinition.HeliDropPlace) >= 0 ? GameSettings.T("Tıkla: ışınlan", "Click: teleport") : GameSettings.T("Çarşıdan helikopterle", "By helicopter from the market"),
                    Uv = dropUv
                });
                placedLabelUvs.Add(dropUv);
            }

            // Sports grounds and other named places, each one a place to travel to.
            for (int i = 0; i < map.Places.Length; i++)
            {
                var place = map.Places[i];
                if (place.name == MapDefinition.HelipadPlace || place.name == MapDefinition.HeliDropPlace || System.Array.Exists(map.Sites, s => s.Name == place.name)) continue;
                var at = MountainShape.OnSnow(place.at);
                float alt = map.Altitude(at.y);
                RecordAlt(alt);
                var uv = MapData.ToMap(at);
                // A wingsuit exit stands a few steps below its summit: on the overview, set its
                // icon off to the side away from the summit's so the two can be told apart.
                Vector2 awayDir = Vector2.zero;
                bool nearSummit = false;
                foreach (var other in landmarks)
                    if (other.Kind == MapLandmarkKind.Summit && (uv - other.Uv).sqrMagnitude < 0.0004f) nearSummit = true;
                if (nearSummit)
                {
                    // Of eight ways out, the one that ends furthest from every other icon, judged on
                    // the overview's own scale (screen y runs down, uv y up).
                    Vector2 Screen(Vector2 u) => new(u.x * 1280f, -u.y * 1280f / MapData.Aspect);
                    var here = Screen(uv);
                    float best = -1f;
                    for (int k = 0; k < 8; k++)
                    {
                        float ang = k * Mathf.PI * 0.25f;
                        var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                        var spot = here + dir * 30f;
                        float nearest = float.MaxValue;
                        foreach (var other in landmarks)
                            nearest = Mathf.Min(nearest, (Screen(other.Uv) + other.OverviewSpreadDir * other.OverviewSpreadPx - spot).magnitude);
                        foreach (var lift in map.Lifts)
                            nearest = Mathf.Min(nearest, (Screen(MapData.ToMap(MountainShape.OnSnow(lift.Bottom))) - spot).magnitude);
                        if (nearest > best) { best = nearest; awayDir = dir; }
                    }
                }
                landmarks.Add(new MapLandmarkInfo
                {
                    OverviewSpreadDir = awayDir,
                    OverviewSpreadPx = awayDir == Vector2.zero ? 0f : 30f,
                    Kind = MapLandmarkKind.Sport,
                    StationIndex = Stations.Place(i),
                    Name = SignTranslations.Localize(place.name),
                    ShortLabel = SignTranslations.Localize(place.name),
                    Subtitle = MapDefinition.About(place.about),
                    Altitude = alt,
                    Metric1Label = GameSettings.T("Rakım", "Altitude"),
                    Metric1Value = FormatMetres(alt),
                    Metric2Label = GameSettings.T("Tür", "Type"),
                    Metric2Value = GameSettings.T("Spor alanı", "Sports area"),
                    AltitudeText = GameSettings.T($"Rakım: {FormatMetres(alt)}", $"Altitude: {FormatMetres(alt)}"),
                    ActionHint = GameSettings.T("Tıkla: ışınlan", "Click: teleport"),
                    Uv = uv
                });
                placedLabelUvs.Add(uv);
            }

            // Where the village icon was moved off the gondola, what stands round it moves too.
            if (!spawnIsVillage)
                foreach (var mark in landmarks)
                    if (mark.Kind is MapLandmarkKind.Casino or MapLandmarkKind.Cafe or MapLandmarkKind.Helipad)
                    {
                        var spread = mark.OverviewSpreadDir * mark.OverviewSpreadPx + VillageShift;
                        // The gondola's foot station sits just below-left: the cafe goes up out of its way.
                        if (mark.Kind == MapLandmarkKind.Cafe) spread += new Vector2(0f, -20f);
                        mark.OverviewSpreadDir = spread.normalized;
                        mark.OverviewSpreadPx = spread.magnitude;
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
                    Name = SignTranslations.Localize(def.Name),
                    BadgeText = SignTranslations.Localize(def.Name),
                    Kind = def.Kind,
                    KindLabel = SignTranslations.Localize(kindName),
                    SubtitleText = GameSettings.T($"{kindName}  |  {towersUv.Count} direk", $"{SignTranslations.Localize(kindName)}  |  {towersUv.Count} towers"),
                    TowerCount = towersUv.Count,
                    LengthMetres = length,
                    BottomAltitude = botAlt,
                    TopAltitude = topAlt,
                    RiseMetres = rise,
                    LengthText = FormatMetres(length),
                    RiseText = $"+{FormatMetres(rise)}",
                    AltitudeText = $"{FormatMetres(botAlt)} -> {FormatMetres(topAlt)}",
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
            catalog.SpreadLiftIcons();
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
                string displayName = SignTranslations.Localize(piste.Name).Replace('–', '-');
                string badge = displayName;

                pistes[p] = new MapPisteInfo
                {
                    PisteIndex = p,
                    StationIndex = stationIndex,
                    Name = displayName,
                    BadgeText = badge,
                    Grade = piste.Grade,
                    GradeLabel = GradeDisplayName(piste.Grade),
                    LengthMetres = piste.Length,
                    TopAltitude = topAlt,
                    BottomAltitude = botAlt,
                    DropMetres = drop,
                    LengthText = FormatMetres(piste.Length),
                    DropText = FormatMetres(drop),
                    AltitudeText = $"{FormatMetres(topAlt)} -> {FormatMetres(botAlt)}",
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
            catalog.ElevationRangeText = $"{FormatMetres(catalog.MinAltitude)} - {FormatMetres(catalog.MaxAltitude)}";
            catalog.PisteSummaryText = GameSettings.T($"{pistes.Length} pist  |  {lifts.Length} lift", $"{pistes.Length} pistes  |  {lifts.Length} lifts");
            catalog.LandmarkLabels = new MapLabelPlacement[catalog.Landmarks.Length];
            catalog.LiftLabels = new MapLabelPlacement[lifts.Length];
            catalog.PisteLabels = new MapLabelPlacement[pistes.Length];
            catalog.pisteOrder = new int[pistes.Length];
            for (int i = 0; i < pistes.Length; i++) catalog.pisteOrder[i] = i;
            System.Array.Sort(catalog.pisteOrder, (a, b) => pistes[a].LengthMetres.CompareTo(pistes[b].LengthMetres));
            return catalog;
        }

        public static float EstimateTextWidth(string text, float fontSize) =>
            string.IsNullOrEmpty(text) ? 0f : text.Length * fontSize * 0.62f;

        static readonly float[] LiftFracs = { 0.50f, 0.38f, 0.62f, 0.28f, 0.72f, 0.20f, 0.80f };
        static readonly float[] PisteFracs = { 0.50f, 0.40f, 0.60f, 0.30f, 0.70f, 0.20f, 0.80f, 0.12f, 0.88f };
        static readonly float[] PerpOffsets = { 0f, 18f, -18f, 34f, -34f, 50f, -50f, 68f, -68f };

        /// <summary>
        /// Computes non-overlapping viewport-local placements for all visible landmark, lift, and piste labels.
        /// Cached per viewport/hover state and uses pre-allocated buffers for zero GC per frame.
        /// </summary>
        public void EnsureLayout(Rect localView, float mapAspect, MapViewport view, MapHover hovered = default,
                                 float[] landmarkTextWidths = null, float[] liftTextWidths = null, float[] pisteTextWidths = null)
        {
            if (layoutValid
                && Mathf.Approximately(layoutZoom, view.Zoom)
                && Mathf.Approximately(layoutCenter.x, view.CenterUv.x)
                && Mathf.Approximately(layoutCenter.y, view.CenterUv.y)
                && Mathf.Approximately(layoutViewW, localView.width)
                && Mathf.Approximately(layoutViewH, localView.height)
                && layoutHoverKind == hovered.Kind
                && layoutHoverIndex == hovered.Index)
            {
                return;
            }

            layoutValid = true;
            layoutZoom = view.Zoom;
            layoutCenter = view.CenterUv;
            layoutViewW = localView.width;
            layoutViewH = localView.height;
            layoutHoverKind = hovered.Kind;
            layoutHoverIndex = hovered.Index;

            occupied.Clear();

            // 1. Reserve fixed map chrome (compass, scale bar, zoom buttons).
            occupied.Add(new MapObb(new Vector2(41f, 45f), 62f, 70f, 0f));
            occupied.Add(new MapObb(new Vector2(114f, localView.height - 32f), 208f, 44f, 0f));
            occupied.Add(new MapObb(new Vector2(localView.width - 104f, localView.height - 32f), 192f, 44f, 0f));

            // 2. Reserve all visible landmark icons.
            for (int i = 0; i < Landmarks.Length; i++)
            {
                var lm = Landmarks[i];
                var pos = LandmarkLocalPosition(i, localView, mapAspect, view);
                if (!InsideRect(pos, localView, 16f, 16f)) continue;
                bool isHov = hovered.Kind == MapHoverKind.Landmark && hovered.Index == i;
                bool major = lm.Kind is MapLandmarkKind.Summit or MapLandmarkKind.Village or MapLandmarkKind.HeliDrop;
                float size = isHov ? 30f : major ? 26f : 22f;
                occupied.Add(new MapObb(pos, size + 4f, size + 4f, 0f));
            }

            // 3. Reserve all visible lift bottom station icons.
            for (int l = 0; l < Lifts.Length; l++)
            {
                var bot = LiftLocalPosition(l, localView, mapAspect, view);
                if (!InsideRect(bot, localView, 14f, 14f)) continue;
                bool isHov = hovered.Kind == MapHoverKind.Lift && hovered.Index == l;
                float badge = isHov ? 24f : 19f;
                occupied.Add(new MapObb(bot, badge + 4f, badge + 4f, 0f));
            }

            // 4. Place visible landmark labels around their icons without overlapping icons or chrome.
            bool showSubLabels = view.Zoom >= 1.65f;
            for (int k = 0; k < Landmarks.Length * 2; k++)
            {
                int i = k % Landmarks.Length;
                var lm = Landmarks[i];
                bool isHov = hovered.Kind == MapHoverKind.Landmark && hovered.Index == i;
                bool major = lm.Kind is MapLandmarkKind.Summit or MapLandmarkKind.Village or MapLandmarkKind.HeliDrop;
                if (major != k < Landmarks.Length) continue;       // summits and villages are named first
                var pos = LandmarkLocalPosition(i, localView, mapAspect, view);
                if (!(major || isHov || showSubLabels) || !InsideRect(pos, localView, 16f, 16f))
                {
                    LandmarkLabels[i] = default;
                    continue;
                }

                float size = isHov ? 30f : major ? 26f : 22f;
                float textW = landmarkTextWidths != null ? landmarkTextWidths[i] : EstimateTextWidth(lm.ShortLabel, 15f);
                float pillW = textW + 14f;
                float pillH = 22f;
                float halfW = pillW * 0.5f;
                float halfH = pillH * 0.5f;
                float gapY = size * 0.5f + 4f + halfH;
                float gapX = size * 0.5f + 5f + halfW;

                Vector2 bestCenter = ClampToView(new Vector2(pos.x, pos.y + gapY), halfW, halfH, localView);
                bool foundFree = false;
                float bestPenalty = float.MaxValue;

                for (int c = 0; c < 8; c++)
                {
                    Vector2 cand = c switch
                    {
                        0 => new Vector2(pos.x, pos.y + gapY),
                        1 => new Vector2(pos.x, pos.y - gapY),
                        2 => new Vector2(pos.x + gapX, pos.y),
                        3 => new Vector2(pos.x - gapX, pos.y),
                        4 => new Vector2(pos.x + gapX * 0.85f, pos.y - gapY * 0.85f),
                        5 => new Vector2(pos.x - gapX * 0.85f, pos.y - gapY * 0.85f),
                        6 => new Vector2(pos.x + gapX * 0.85f, pos.y + gapY * 0.85f),
                        _ => new Vector2(pos.x - gapX * 0.85f, pos.y + gapY * 0.85f)
                    };
                    cand = ClampToView(cand, halfW, halfH, localView);
                    var obb = new MapObb(cand, pillW + 2f, pillH + 2f, 0f);
                    if (!AnyOverlap(obb))
                    {
                        bestCenter = cand;
                        foundFree = true;
                        break;
                    }
                    int hits = CountOverlaps(obb);
                    float pen = hits * 1000f + c;
                    if (pen < bestPenalty)
                    {
                        bestPenalty = pen;
                        bestCenter = cand;
                    }
                }

                // A lesser place with nowhere free for its name shows its icon alone until it is pointed at.
                if (!foundFree && !major && !isHov)
                {
                    LandmarkLabels[i] = default;
                    continue;
                }

                LandmarkLabels[i] = new MapLabelPlacement
                {
                    Visible = true,
                    Center = bestCenter,
                    Width = pillW,
                    Height = pillH,
                    AngleDeg = 0f
                };
                if (foundFree || bestPenalty < 2000f)
                    occupied.Add(new MapObb(bestCenter, pillW + 2f, pillH + 2f, 0f));
            }

            // 5. Place visible lift labels along their cable with perpendicular nudge if needed.
            bool showDragNames = view.Zoom >= 2.6f;
            for (int l = 0; l < Lifts.Length; l++)
            {
                var lift = Lifts[l];
                bool isHov = hovered.Kind == MapHoverKind.Lift && hovered.Index == l;
                bool showName = isHov || (lift.Kind == LiftKind.Gondola && view.Zoom >= 1.4f)
                    || (lift.Kind == LiftKind.Chair && (view.Zoom >= 1.8f || lift.LengthMetres > 900f && view.Zoom >= 1.4f))
                    || showDragNames;
                if (!showName)
                {
                    LiftLabels[l] = default;
                    continue;
                }

                float textW = liftTextWidths != null ? liftTextWidths[l] : EstimateTextWidth(lift.Name, 14f);
                float pillW = textW + 13f + 14f;
                float pillH = 21f;
                var bot = view.UvToLocal(lift.BottomUv, localView, mapAspect);
                var top = view.UvToLocal(lift.TopUv, localView, mapAspect);
                var seg = top - bot;
                var perp = seg.sqrMagnitude > 1e-4f ? new Vector2(-seg.y, seg.x).normalized : Vector2.up;

                // A name with nowhere free to go waits for the pointer rather than covering another.
                if (TryPlaceAlongLine(bot, top, perp, lift.AngleDeg, pillW, pillH, localView, LiftFracs, out var placed)
                    && (isHov || CountOverlaps(new MapObb(placed.Center, placed.Width + 2f, placed.Height + 2f, placed.AngleDeg)) == 0))
                {
                    LiftLabels[l] = placed;
                    occupied.Add(new MapObb(placed.Center, placed.Width + 2f, placed.Height + 2f, placed.AngleDeg));
                }
                else
                {
                    LiftLabels[l] = default;
                }
            }

            // 6. Place visible piste labels (shortest runs first so short pistes claim space before long ones slide).
            bool showRoads = view.Zoom >= 2.9f, showRuns = view.Zoom >= 1.4f;      // with every mountain in the frame, only places are named
            for (int idx = 0; idx < pisteOrder.Length; idx++)
            {
                int p = pisteOrder[idx];
                var piste = Pistes[p];
                bool isHov = hovered.Kind == MapHoverKind.Piste && hovered.Index == p;
                if (!isHov && (!showRuns || piste.Grade == Grade.Road && !showRoads))
                {
                    PisteLabels[p] = default;
                    continue;
                }

                float textW = pisteTextWidths != null ? pisteTextWidths[p] : EstimateTextWidth(piste.BadgeText, 15f);
                float pillW = textW + 10f + 16f;
                float pillH = 23f;

                if (TryPlaceAlongPiste(piste, pillW, pillH, localView, mapAspect, view, out var placed)
                    && (isHov || CountOverlaps(new MapObb(placed.Center, placed.Width + 2f, placed.Height + 2f, placed.AngleDeg)) == 0))
                {
                    PisteLabels[p] = placed;
                    occupied.Add(new MapObb(placed.Center, placed.Width + 2f, placed.Height + 2f, placed.AngleDeg));
                }
                else
                {
                    PisteLabels[p] = default;
                }
            }
        }

        bool TryPlaceAlongLine(Vector2 a, Vector2 b, Vector2 perp, float angleDeg, float pillW, float pillH,
                               Rect localView, float[] fracs, out MapLabelPlacement result)
        {
            bool anyInside = false;
            float bestScore = float.MaxValue;
            result = default;

            for (int pass = 0; pass < 2; pass++)
            {
                float angle = pass == 0 ? angleDeg : 0f;
                float flatPenalty = pass == 0 ? 0f : 22f;
                for (int fi = 0; fi < fracs.Length; fi++)
                {
                    float t = fracs[fi];
                    var anchor = Vector2.Lerp(a, b, t);
                    for (int oi = 0; oi < PerpOffsets.Length; oi++)
                    {
                        float off = PerpOffsets[oi];
                        var cand = anchor + perp * off;
                        var obb = new MapObb(cand, pillW + 2f, pillH + 2f, angle);
                        var ext = obb.HalfExtentsAabb;
                        if (cand.x - ext.x < 4f || cand.x + ext.x > localView.width - 4f
                            || cand.y - ext.y < 4f || cand.y + ext.y > localView.height - 4f)
                            continue;
                        anyInside = true;
                        int hits = CountOverlaps(obb);
                        float score = hits * 10000f + Mathf.Abs(t - 0.5f) * 35f + Mathf.Abs(off) * 1.2f + flatPenalty;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            result = new MapLabelPlacement
                            {
                                Visible = true,
                                Center = cand,
                                Width = pillW,
                                Height = pillH,
                                AngleDeg = angle
                            };
                        }
                    }
                }
                if (bestScore < 10000f) return true;
            }
            return anyInside;
        }

        bool TryPlaceAlongPiste(MapPisteInfo piste, float pillW, float pillH,
                                Rect localView, float mapAspect, MapViewport view, out MapLabelPlacement result)
        {
            bool anyInside = false;
            float bestScore = float.MaxValue;
            result = default;
            var pts = piste.UvPoints;
            if (pts == null || pts.Length < 2) return false;

            for (int pass = 0; pass < 2; pass++)
            {
                float flatPenalty = pass == 0 ? 0f : 20f;
                for (int fi = 0; fi < PisteFracs.Length; fi++)
                {
                    float t = PisteFracs[fi];
                    float f = t * (pts.Length - 1);
                    int i0 = Mathf.Clamp((int)f, 0, pts.Length - 2);
                    var p0 = view.UvToLocal(pts[i0], localView, mapAspect);
                    var p1 = view.UvToLocal(pts[i0 + 1], localView, mapAspect);
                    var anchor = Vector2.Lerp(p0, p1, f - i0);
                    var dir = p1 - p0;
                    float localAngle = 0f;
                    Vector2 perp = Vector2.up;
                    if (dir.sqrMagnitude > 1e-4f)
                    {
                        float a = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                        if (a > 90f) a -= 180f;
                        else if (a < -90f) a += 180f;
                        localAngle = Mathf.Clamp(a, -38f, 38f);
                        perp = new Vector2(-dir.y, dir.x).normalized;
                    }
                    float angle = pass == 0 ? localAngle : 0f;

                    for (int oi = 0; oi < PerpOffsets.Length; oi++)
                    {
                        float off = PerpOffsets[oi];
                        var cand = anchor + perp * off;
                        var obb = new MapObb(cand, pillW + 2f, pillH + 2f, angle);
                        var ext = obb.HalfExtentsAabb;
                        if (cand.x - ext.x < 4f || cand.x + ext.x > localView.width - 4f
                            || cand.y - ext.y < 4f || cand.y + ext.y > localView.height - 4f)
                            continue;
                        anyInside = true;
                        int hits = CountOverlaps(obb);
                        float score = hits * 10000f + Mathf.Abs(t - 0.5f) * 30f + Mathf.Abs(off) * 1.15f + flatPenalty;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            result = new MapLabelPlacement
                            {
                                Visible = true,
                                Center = cand,
                                Width = pillW,
                                Height = pillH,
                                AngleDeg = angle
                            };
                        }
                    }
                }
                if (bestScore < 10000f) return true;
            }
            return anyInside;
        }

        bool AnyOverlap(in MapObb obb)
        {
            for (int i = 0; i < occupied.Count; i++)
                if (MapObb.Overlaps(obb, occupied[i])) return true;
            return false;
        }

        int CountOverlaps(in MapObb obb)
        {
            int count = 0;
            for (int i = 0; i < occupied.Count; i++)
                if (MapObb.Overlaps(obb, occupied[i])) count++;
            return count;
        }

        static bool InsideRect(Vector2 p, Rect r, float padX, float padY) =>
            p.x >= padX && p.x <= r.width - padX && p.y >= padY && p.y <= r.height - padY;

        static Vector2 ClampToView(Vector2 center, float halfW, float halfH, Rect r) => new(
            Mathf.Clamp(center.x, 4f + halfW, Mathf.Max(4f + halfW, r.width - 4f - halfW)),
            Mathf.Clamp(center.y, 4f + halfH, Mathf.Max(4f + halfH, r.height - 4f - halfH)));

        public static string FormatMetres(float metres) =>
            $"{Mathf.RoundToInt(metres).ToString("N0", Turkish)} m";

        /// <summary>
        /// Where a click on the map takes you: near the top of a run, to its start; on a lift,
        /// to whichever station is nearer the click; otherwise where the element itself says.
        /// </summary>
        public int StationFor(in MapHover hover, Vector2 uv)
        {
            var at = MapData.FromMap(uv);
            if (hover.Kind == MapHoverKind.Piste && hover.Index >= 0 && hover.Index < MountainShape.Pistes.Length)
            {
                var run = MountainShape.Pistes[hover.Index];
                run.Project(at, out float along, out _);
                if (along < run.Length * 0.3f) return Stations.PisteTop(hover.Index);
            }
            else if (hover.Kind == MapHoverKind.Lift && hover.Index >= 0 && hover.Index < MountainShape.Lifts.Length)
            {
                var lift = MountainShape.Lifts[hover.Index];
                if ((at - lift.Top).sqrMagnitude < (at - lift.Bottom).sqrMagnitude) return Stations.LiftTop(hover.Index);
            }
            return hover.StationIndex;
        }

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
                float spreadWeight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.25f, 2.35f, view.Zoom));
                p += lm.OverviewSpreadDir * (lm.OverviewSpreadPx * spreadWeight);
            }
            return p;
        }

        static float OverviewWeight(MapViewport view) => 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.25f, 2.35f, view.Zoom));

        /// <summary>Screen-local position of a lift's icon: its foot, or on the overview a little aside where several feet meet.</summary>
        public Vector2 LiftLocalPosition(int index, Rect viewport, float mapAspect, MapViewport view) =>
            view.UvToLocal(Lifts[index].BottomUv, viewport, mapAspect) + Lifts[index].OverviewSpreadPx * OverviewWeight(view);

        /// <summary>Moves lift icons that would cover each other, or a landmark, apart until none does.</summary>
        void SpreadLiftIcons()
        {
            var page = new Rect(0f, 0f, 1280f, 840f);
            var whole = MapViewport.CreateDefault();
            var feet = new Vector2[Lifts.Length];
            for (int l = 0; l < feet.Length; l++) feet[l] = whole.UvToLocal(Lifts[l].BottomUv, page, MapData.Aspect);
            static Vector2 Apart(Vector2 a, Vector2 b, float gap)
            {
                var d = a - b;
                float x = gap - Mathf.Abs(d.x), y = gap - Mathf.Abs(d.y);
                if (x <= 0f || y <= 0f) return Vector2.zero;
                return x < y ? new Vector2(d.x >= 0f ? x : -x, 0f) : new Vector2(0f, d.y >= 0f ? y : -y);
            }
            for (int pass = 0; pass < 200; pass++)
            {
                bool moved = false;
                for (int a = 0; a < feet.Length; a++)
                {
                    for (int b = 0; b < a; b++)
                    {
                        var push = Apart(feet[a], feet[b], 21f);
                        if (push == Vector2.zero) continue;
                        feet[a] += push * 0.52f;
                        feet[b] -= push * 0.52f;
                        moved = true;
                    }
                    for (int i = 0; i < Landmarks.Length; i++)
                    {
                        var push = Apart(feet[a], LandmarkLocalPosition(i, page, MapData.Aspect, whole), 24f);
                        if (push == Vector2.zero) continue;
                        feet[a] += push * 1.02f;
                        moved = true;
                    }
                }
                if (!moved) break;
            }
            for (int l = 0; l < feet.Length; l++) Lifts[l].OverviewSpreadPx = feet[l] - whole.UvToLocal(Lifts[l].BottomUv, page, MapData.Aspect);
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
                // Its name on the map answers the pointer as the icon does.
                if (layoutValid && OnLabel(LandmarkLabels[i], localMouse)) d = Mathf.Min(d, 0f);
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
                var bot = LiftLocalPosition(l, viewport, mapAspect, view);
                var top = view.UvToLocal(lift.TopUv, viewport, mapAspect);
                var mid = view.UvToLocal(lift.MidUv, viewport, mapAspect);
                float dBot = Vector2.Distance(localMouse, bot);
                float dMid = Vector2.Distance(localMouse, mid);
                float dLine = DistancePointToSegment(localMouse, bot, top) + 5f;
                float d = Mathf.Min(dBot, Mathf.Min(dMid + 2f, dLine));
                if (layoutValid && LiftLabels[l].Visible)
                {
                    float dLbl = OnLabel(LiftLabels[l], localMouse) ? LabelHit : Vector2.Distance(localMouse, LiftLabels[l].Center) * 0.78f;
                    if (dLbl < d) d = dLbl;
                }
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
                if (layoutValid && PisteLabels[p].Visible)
                {
                    float dLbl = OnLabel(PisteLabels[p], localMouse) ? LabelHit : Vector2.Distance(localMouse, PisteLabels[p].Center) * 0.75f;
                    if (dLbl < d) d = dLbl;
                }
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
                    GameSettings.T("Uzunluk", "Length"), lift.LengthText,
                    GameSettings.T("Yükseliş", "Rise"), lift.RiseText,
                    lift.AltitudeText, GameSettings.T("Tıkla: yakın istasyona ışınlan", "Click: teleport to the nearer station"),
                    new Color(0.24f, 0.34f, 0.48f), lift.MidUv,
                    liftKind: lift.Kind);
            }

            if (bestPiste >= 0)
            {
                var piste = Pistes[bestPiste];
                return new MapHover(
                    MapHoverKind.Piste, bestPiste, piste.StationIndex,
                    piste.Name, piste.GradeLabel,
                    GameSettings.T("Uzunluk", "Length"), piste.LengthText,
                    GameSettings.T("İrtifa Farkı", "Elevation Drop"), piste.DropText,
                    piste.AltitudeText, GameSettings.T("Tıkla: pist başına ışınlan", "Click: teleport to the piste"),
                    MapData.RunColour(piste.Grade), piste.LabelUv);
            }

            return default;
        }

        // The pointer on a drawn name: closer than any line can be, so a long name is picked
        // along its whole length (not only near its middle) and a run or cable passing under
        // it does not take the click.
        const float LabelHit = -3f;

        /// <summary>Whether a point lies on a placed (possibly tilted) name, as it is drawn.</summary>
        static bool OnLabel(in MapLabelPlacement label, Vector2 point)
        {
            if (!label.Visible) return false;
            var d = point - label.Center;
            float rad = label.AngleDeg * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
            // Same axes as MapObb and the drawing's rotation: local x along (cos, sin).
            float along = d.x * cos + d.y * sin, across = -d.x * sin + d.y * cos;
            return Mathf.Abs(along) <= label.Width * 0.5f + 1f && Mathf.Abs(across) <= label.Height * 0.5f + 1f;
        }

        public static Color LandmarkAccent(MapLandmarkKind kind) => kind switch
        {
            MapLandmarkKind.Summit => new Color(0.22f, 0.56f, 0.88f),
            MapLandmarkKind.Village => new Color(0.78f, 0.44f, 0.22f),
            MapLandmarkKind.Casino => new Color(0.86f, 0.64f, 0.14f),
            MapLandmarkKind.Cafe => new Color(0.72f, 0.42f, 0.18f),
            MapLandmarkKind.Helipad => new Color(0.18f, 0.62f, 0.72f),
            MapLandmarkKind.Sport => new Color(0.36f, 0.66f, 0.42f),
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
