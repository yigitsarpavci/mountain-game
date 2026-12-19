using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Resort metadata and pure resort-life scheduling math:
    /// official piste numbers, hub names, ski time estimates, junction discovery, avalanche scale,
    /// night grooming window, and apres-ski energy curve. Pure logic, easy to unit-test.
    /// </summary>
    public static class ResortCatalog
    {

        public readonly struct JunctionInfo
        {
            public readonly Vector2 Position;
            public readonly int PisteA;
            public readonly float AlongA;
            public readonly int PisteB;
            public readonly float AlongB;

            public JunctionInfo(Vector2 position, int pisteA, float alongA, int pisteB, float alongB)
            {
                Position = position;
                PisteA = pisteA;
                AlongA = alongA;
                PisteB = pisteB;
                AlongB = alongB;
            }
        }

        public readonly struct AvalancheInfo
        {
            public readonly int Level;          // 1..5 European avalanche danger scale
            public readonly string TitleTr, TitleEn;
            public readonly string AdviceTr;
            public readonly Color Colour;

            public AvalancheInfo(int level, string titleTr, string titleEn, string adviceTr, Color colour)
            {
                Level = level;
                TitleTr = titleTr; TitleEn = titleEn;
                AdviceTr = adviceTr;
                Colour = colour;
            }
        }

        /// <summary>The number on a run's markers: its place in the list of runs.</summary>
        public static string RunNumber(int index) => (index + 1).ToString();

        /// <summary>Where a run comes out: the lift whose foot is by its end, or the village there.</summary>
        public static string DestinationFor(Piste run)
        {
            var map = MountainShape.Map;
            var end = run.Points[^1];
            var site = map.SiteNear(end);
            if ((site.At - end).magnitude < site.Radius + 90f) return SignTranslations.Localize(site.Name);
            string best = null;
            float nearest = 140f * 140f;
            foreach (var lift in map.Lifts)
            {
                float d = (lift.Bottom - end).sqrMagnitude;
                if (d < nearest) { nearest = d; best = lift.Name; }
            }
            return best != null ? SignTranslations.Localize(best) : GameSettings.T("Vadi İstasyonu", "Valley Station");
        }

        /// <summary>The part of the resort a place lies in.</summary>
        public static string HubName(Vector2 worldAt)
        {
            var map = MountainShape.Map;
            string At(string name, Vector2 at) => $"{SignTranslations.Localize(name)} · {Mathf.RoundToInt(map.Altitude(MountainShape.Height(at.x, at.y)) / 10f) * 10} m";
            var site = map.SiteNear(worldAt);
            if ((site.At - worldAt).magnitude < site.Radius + 220f) return At(site.Name, site.At);
            if (worldAt.magnitude < 90f) return At(map.SpawnName, map.Spawn);
            foreach (var summit in map.Summits)
                if ((summit.at - worldAt).magnitude < 120f) return At(summit.name, summit.at);
            return ZirveMap.PeakAt(worldAt.x, worldAt.y) switch
            {
                1 => GameSettings.T("Akdoruk yamacı", "Akdoruk slopes"),
                2 => GameSettings.T("Karadoruk yamacı", "Karadoruk slopes"),
                3 => GameSettings.T("Gündoğdu yamacı", "Sunrise slopes"),
                _ => GameSettings.T("Zirve yamacı", "Summit slopes")
            };
        }

        /// <summary>Colour representing a piste's European grade (blue, red, black, park green, orange ski road).</summary>
        public static Color GradeColor(Grade grade) => grade switch
        {
            Grade.Blue => new Color(0.11f, 0.42f, 0.86f),
            Grade.Red => new Color(0.82f, 0.14f, 0.12f),
            Grade.Black => new Color(0.10f, 0.11f, 0.13f),
            Grade.Park => new Color(0.14f, 0.62f, 0.28f),
            _ => new Color(0.90f, 0.44f, 0.08f)
        };

        /// <summary>Estimated recreational ski time in whole minutes for a remaining distance along a run.</summary>
        public static int EstimateSkiMinutes(float distanceMeters, Grade grade)
        {
            float metersPerMinute = grade switch
            {
                Grade.Blue => 260f,
                Grade.Red => 300f,
                Grade.Black => 220f,
                Grade.Park => 240f,
                _ => 290f
            };
            if (distanceMeters <= 0f) return 1;
            return Mathf.Max(1, Mathf.CeilToInt(distanceMeters / metersPerMinute));
        }

        /// <summary>Formats a compact distance + ski time marker string (e.g. "850 m • 3 dk" or "1.4 km • 5 dk").</summary>
        public static string FormatDistanceTime(float distanceMeters, Grade grade)
        {
            int mins = EstimateSkiMinutes(distanceMeters, grade);
            if (distanceMeters >= 1000f)
                return $"{distanceMeters * 0.001f:0.0} km • {mins} " + GameSettings.T("dk", "min");
            int rounded = Mathf.Max(50, Mathf.RoundToInt(distanceMeters / 50f) * 50);
            return $"{rounded} m • {mins} " + GameSettings.T("dk", "min");
        }

        /// <summary>
        /// European 5-level avalanche danger classification driven by weather (Clear/Cloudy/Snowing/Blizzard/Foggy).
        /// </summary>
        public static AvalancheInfo AvalancheFor(Weather weather) => weather switch
        {
            Weather.Clear => new(2, "2 · ORTA", "2 · MODERATE", "Dik yamaçlarda dikkatli olun\nPist dışına çıkmayın", new Color(0.94f, 0.82f, 0.14f)),
            Weather.Cloudy => new(2, "2 · ORTA", "2 · MODERATE", "Rüzgar birikintilerine dikkat\nİşaretli pistlerde kalın", new Color(0.94f, 0.82f, 0.14f)),
            Weather.Foggy => new(3, "3 · BELİRGİN", "3 · CONSIDERABLE", "Görüş düşük · Pist dışına çıkmayın\nDağ Kurtarma: 112", new Color(0.94f, 0.48f, 0.08f)),
            Weather.Snowing => new(3, "3 · BELİRGİN", "3 · CONSIDERABLE", "Taze kar birikimi · Çığ riski\nPist dışı kapalıdır", new Color(0.94f, 0.48f, 0.08f)),
            _ => new(4, "4 · YÜKSEK", "4 · HIGH", "Yüksek çığ tehlikesi!\nÜst pist dışı kesinlikle kapalı", new Color(0.86f, 0.12f, 0.10f))
        };

        /// <summary>True when snowcats (ratracs) should be out grooming pistes (dusk, night, and pre-open dawn).</summary>
        public static bool IsGroomingTime(float hours, float night) =>
            night >= 0.25f || hours >= 16.4f || hours <= 7.6f;

        /// <summary>True when cold-hour snowmaking cannons on lower runs run at full capacity.</summary>
        public static bool IsColdSnowmakingTime(float hours, float night, Weather weather) =>
            night >= 0.15f || hours >= 15.8f || hours <= 9.0f || weather is Weather.Snowing or Weather.Blizzard;

        /// <summary>
        /// Apres-ski bar music energy 0..1 across the 24-hour clock: gentle background in the morning,
        /// ramping up from 14:30 into peak apres-ski (16:00–22:30), mellowing late at night.
        /// </summary>
        public static float ApresSkiLevel(float hours)
        {
            float h = SkyState.WrapHour(hours);
            if (h >= 15.5f && h <= 22.5f) return 1f;
            if (h > 13.5f && h < 15.5f) return Mathf.Lerp(0.45f, 1f, (h - 13.5f) / 2f);
            if (h > 22.5f) return Mathf.Lerp(1f, 0.42f, (h - 22.5f) / 1.5f);
            if (h < 2.0f) return Mathf.Lerp(0.42f, 0.22f, h / 2.0f);
            return 0.45f;
        }

        /// <summary>
        /// Discovers major piste junctions where two runs cross or merge, filtered by minimum spacing
        /// so trail map boards stay clean and uncluttered.
        /// </summary>
        public static List<JunctionInfo> FindJunctions(Piste[] pistes, float minSpacing = 65f, int maxCount = 14)
        {
            var result = new List<JunctionInfo>();
            if (pistes == null || pistes.Length < 2) return result;
            float minSq = minSpacing * minSpacing;

            for (int i = 0; i < pistes.Length && result.Count < maxCount; i++)
            {
                var a = pistes[i];
                if (a == null || a.Length < 60f) continue;
                for (int j = i + 1; j < pistes.Length && result.Count < maxCount; j++)
                {
                    var b = pistes[j];
                    if (b == null || b.Length < 60f) continue;

                    bool wasClose = false;
                    for (float s = 48f; s < a.Length - 28f; s += 10f)
                    {
                        var pt = a.PointAt(s);
                        b.Project(pt, out float alongB, out float sideways);
                        bool close = Mathf.Abs(sideways) < 13f && alongB > 12f && alongB < b.Length - 22f;
                        if (close && !wasClose)
                        {
                            bool spaced = true;
                            for (int k = 0; k < result.Count; k++)
                            {
                                if ((result[k].Position - pt).sqrMagnitude < minSq)
                                {
                                    spaced = false;
                                    break;
                                }
                            }
                            if (spaced)
                            {
                                result.Add(new JunctionInfo(pt, i, s, j, alongB));
                                if (result.Count >= maxCount) break;
                            }
                        }
                        wasClose = close;
                    }
                }
            }
            return result;
        }
    }
}
