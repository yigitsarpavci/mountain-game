using System;
using UnityEngine;

namespace Mountain
{
    public enum LiftPassTier
    {
        DayPass = 0,
        ValleyPass = 1,
        AlpinePass = 2,
        SummitPass = 3,
        MountainMaster = 4
    }

    public readonly struct LiftPassStatus
    {
        public readonly LiftPassTier Tier;
        public readonly int Points;
        public readonly int TierMinPoints;
        public readonly int NextTierPoints;
        public readonly int DiscoveredPistes;
        public readonly int TotalPistes;
        public readonly int RiddenLifts;
        public readonly int TotalLifts;
        public readonly int MedalStars;
        public readonly int MaxMedalStars;

        public float Progress01 => NextTierPoints <= TierMinPoints
            ? 1f
            : Mathf.Clamp01((Points - TierMinPoints) / (float)(NextTierPoints - TierMinPoints));

        public LiftPassStatus(
            LiftPassTier tier, int points, int tierMin, int nextMin,
            int discoveredPistes, int totalPistes,
            int riddenLifts, int totalLifts,
            int medalStars, int maxMedalStars)
        {
            Tier = tier;
            Points = points;
            TierMinPoints = tierMin;
            NextTierPoints = nextMin;
            DiscoveredPistes = discoveredPistes;
            TotalPistes = totalPistes;
            RiddenLifts = riddenLifts;
            TotalLifts = totalLifts;
            MedalStars = medalStars;
            MaxMedalStars = maxMedalStars;
        }
    }

    /// <summary>
    /// Pressure-free Alpine Lift Pass & Mountain Mastery progression (Idea #18).
    /// Inspired by Grand Mountain Adventure's lift pass tiers without restricting free-roam/Zen access:
    /// discovering runs, riding lifts, earning challenge medals and skiing vertical metres raise your pass tier.
    /// </summary>
    public static class LiftPassProgression
    {
        const string PistePrefix = "mountain.pass.piste.";
        const string LiftPrefix = "mountain.pass.lift.";
        const string TierPrefix = "mountain.pass.tier.";

        public static readonly int[] TierThresholds = { 0, 150, 400, 800, 1400 };
        public const int PointsPerPiste = 30;
        public const int PointsPerLift = 35;
        public const int PointsPerMedalStar = 45;

        public static event Action<LiftPassTier> TierUpgraded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => TierUpgraded = null;

        public static string TierName(LiftPassTier tier) => tier switch
        {
            LiftPassTier.DayPass => GameSettings.T("Günlük Kart", "Day Pass"),
            LiftPassTier.ValleyPass => GameSettings.T("Vadi Kartı", "Valley Pass"),
            LiftPassTier.AlpinePass => GameSettings.T("Bölge Kartı", "Alpine Pass"),
            LiftPassTier.SummitPass => GameSettings.T("Zirve Kartı", "Summit Pass"),
            _ => GameSettings.T("Dağ Ustası", "Mountain Master")
        };

        public static Color TierColor(LiftPassTier tier) => tier switch
        {
            LiftPassTier.DayPass => AlpinePalette.Ice,
            LiftPassTier.ValleyPass => AlpinePalette.Success,
            LiftPassTier.AlpinePass => AlpinePalette.FocusBlue,
            LiftPassTier.SummitPass => AlpinePalette.Orange,
            _ => AlpinePalette.Warning
        };

        public static LiftPassTier TierForPoints(int points)
        {
            for (int i = TierThresholds.Length - 1; i >= 0; i--)
                if (points >= TierThresholds[i]) return (LiftPassTier)i;
            return LiftPassTier.DayPass;
        }

        static string PisteKey(MapId map, int idx) => $"{PistePrefix}{map}.{idx}";
        static string LiftKey(MapId map, int idx) => $"{LiftPrefix}{map}.{idx}";
        static string SavedTierKey(MapId map) => $"{TierPrefix}{map}";

        public static bool IsPisteDiscovered(MapId map, int pisteIndex) =>
            pisteIndex >= 0 && PlayerPrefs.GetInt(PisteKey(map, pisteIndex), 0) != 0;

        public static bool IsLiftRidden(MapId map, int liftIndex) =>
            liftIndex >= 0 && PlayerPrefs.GetInt(LiftKey(map, liftIndex), 0) != 0;

        /// <summary>Marks a piste as discovered on first visit; returns true if newly discovered.</summary>
        public static bool DiscoverPiste(MapId map, int pisteIndex, string pisteName, bool notify = true)
        {
            if (pisteIndex < 0 || IsPisteDiscovered(map, pisteIndex)) return false;
            PlayerPrefs.SetInt(PisteKey(map, pisteIndex), 1);
            PlayerPrefs.Save();
            if (notify && GameSettings.Hud != GameSettings.HudMode.Off && !string.IsNullOrEmpty(pisteName))
            {
                UiToast.Show(
                    GameSettings.T($"Yeni pist: {pisteName}", $"New piste: {pisteName}"),
                    ToastKind.Info, 2.8f);
            }
            CheckTierUpgrade(MountainShape.Map, notify);
            return true;
        }

        /// <summary>Marks a lift as ridden; returns true if newly ridden.</summary>
        public static bool RecordLiftRide(MapId map, int liftIndex, string liftName, bool notify = true)
        {
            if (liftIndex < 0 || IsLiftRidden(map, liftIndex)) return false;
            PlayerPrefs.SetInt(LiftKey(map, liftIndex), 1);
            PlayerPrefs.Save();
            if (notify && GameSettings.Hud != GameSettings.HudMode.Off && !string.IsNullOrEmpty(liftName))
            {
                UiToast.Show(
                    GameSettings.T($"Yeni lift: {liftName}", $"New lift: {liftName}"),
                    ToastKind.Info, 2.8f);
            }
            CheckTierUpgrade(MountainShape.Map, notify);
            return true;
        }

        /// <summary>Computes the full lift pass status for a mountain.</summary>
        public static LiftPassStatus Evaluate(MapDefinition map, float careerDescentM = -1f)
        {
            var id = map != null ? map.Id : MapId.Zirve;
            int totalPistes = map != null && map.Pistes != null ? map.Pistes.Length : 0;
            int totalLifts = map != null && map.Lifts != null ? map.Lifts.Length : 0;

            int discoveredPistes = 0;
            for (int i = 0; i < totalPistes; i++)
                if (IsPisteDiscovered(id, i)) discoveredPistes++;

            int riddenLifts = 0;
            for (int i = 0; i < totalLifts; i++)
                if (IsLiftRidden(id, i)) riddenLifts++;

            int stars = RunChallenges.TotalMedalStars(id);
            int maxStars = RunChallenges.Catalog.Length * 3;
            float descent = careerDescentM >= 0f ? careerDescentM : PlayerStats.Descent;
            int descentBonus = Mathf.Min(300, Mathf.FloorToInt(descent / 50f) * 5);

            int points = discoveredPistes * PointsPerPiste
                       + riddenLifts * PointsPerLift
                       + stars * PointsPerMedalStar
                       + descentBonus;

            var tier = TierForPoints(points);
            int tierIdx = (int)tier;
            int tierMin = TierThresholds[tierIdx];
            int nextMin = tierIdx + 1 < TierThresholds.Length ? TierThresholds[tierIdx + 1] : tierMin;

            return new LiftPassStatus(
                tier, points, tierMin, nextMin,
                discoveredPistes, totalPistes,
                riddenLifts, totalLifts,
                stars, maxStars);
        }

        public static void CheckTierUpgrade(MapDefinition map, bool notify = true)
        {
            if (map == null) return;
            var status = Evaluate(map);
            int saved = PlayerPrefs.GetInt(SavedTierKey(map.Id), 0);
            if ((int)status.Tier <= saved) return;

            PlayerPrefs.SetInt(SavedTierKey(map.Id), (int)status.Tier);
            PlayerPrefs.Save();
            TierUpgraded?.Invoke(status.Tier);
            if (notify && GameSettings.Hud != GameSettings.HudMode.Off)
            {
                UiToast.Show(
                    GameSettings.T($"Yeni dağ kartı: {TierName(status.Tier)}", $"New lift pass: {TierName(status.Tier)}"),
                    ToastKind.Success, 4.0f);
            }
        }

        /// <summary>Clears lift pass discovery records for a map (for tests/reset).</summary>
        public static void ClearFor(MapDefinition map)
        {
            if (map == null) return;
            if (map.Pistes != null)
                for (int i = 0; i < map.Pistes.Length; i++) PlayerPrefs.DeleteKey(PisteKey(map.Id, i));
            if (map.Lifts != null)
                for (int i = 0; i < map.Lifts.Length; i++) PlayerPrefs.DeleteKey(LiftKey(map.Id, i));
            PlayerPrefs.DeleteKey(SavedTierKey(map.Id));
        }
    }
}
