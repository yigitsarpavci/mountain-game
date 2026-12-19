using System;
using UnityEngine;

namespace Mountain
{
    public enum MedalTier { None = 0, Bronze = 1, Silver = 2, Gold = 3 }

    public enum ChallengeMetric
    {
        TopSpeedKmh,
        CleanVerticalM,
        RunTrickPoints,
        CleanAirSeconds,
        PowderSurfSeconds,
        RailGrindSeconds,
        CleanPisteDistanceM,
        RaceCleanFinishSeconds   // lower is better
    }

    /// <summary>Definition of one short, repeatable alpine challenge (Idea #27).</summary>
    public readonly struct ChallengeDef
    {
        public readonly string Id;
        public readonly string TitleTr, TitleEn;
        public readonly string DescTr, DescEn;
        public readonly ChallengeMetric Metric;
        public readonly float Bronze, Silver, Gold;
        public readonly bool LowerIsBetter;

        public string Title => GameSettings.T(TitleTr, TitleEn);
        public string Description => GameSettings.T(DescTr, DescEn);

        public ChallengeDef(
            string id, string titleTr, string titleEn, string descTr, string descEn,
            ChallengeMetric metric, float bronze, float silver, float gold, bool lowerIsBetter = false)
        {
            Id = id;
            TitleTr = titleTr; TitleEn = titleEn;
            DescTr = descTr; DescEn = descEn;
            Metric = metric;
            Bronze = bronze; Silver = silver; Gold = gold;
            LowerIsBetter = lowerIsBetter;
        }

        public MedalTier Evaluate(float value)
        {
            if (value <= 0f) return MedalTier.None;
            if (LowerIsBetter)
            {
                if (value <= Gold) return MedalTier.Gold;
                if (value <= Silver) return MedalTier.Silver;
                if (value <= Bronze) return MedalTier.Bronze;
                return MedalTier.None;
            }
            if (value >= Gold) return MedalTier.Gold;
            if (value >= Silver) return MedalTier.Silver;
            if (value >= Bronze) return MedalTier.Bronze;
            return MedalTier.None;
        }

        public float NextTarget(MedalTier current) => current switch
        {
            MedalTier.None => Bronze,
            MedalTier.Bronze => Silver,
            MedalTier.Silver => Gold,
            _ => Gold
        };

        public string FormatValue(float value) => Metric switch
        {
            ChallengeMetric.TopSpeedKmh => $"{Mathf.RoundToInt(GameSettings.ShownSpeed(value))} {GameSettings.SpeedUnit.ToLowerInvariant()}",
            ChallengeMetric.CleanVerticalM => $"{Mathf.RoundToInt(value)} m",
            ChallengeMetric.RunTrickPoints => $"{Mathf.RoundToInt(value)} " + GameSettings.T("puan", "pts"),
            ChallengeMetric.CleanAirSeconds => $"{value:0.0} " + GameSettings.T("sn", "s"),
            ChallengeMetric.PowderSurfSeconds => $"{value:0.0} " + GameSettings.T("sn", "s"),
            ChallengeMetric.RailGrindSeconds => $"{value:0.0} " + GameSettings.T("sn", "s"),
            ChallengeMetric.CleanPisteDistanceM => $"{Mathf.RoundToInt(value)} m",
            ChallengeMetric.RaceCleanFinishSeconds => value > 0f ? RaceCourses.Clock(value) : "-",
            _ => $"{value:0.#}"
        };
    }

    /// <summary>One lightweight, pressure-free daily goal tied to today's calendar seed.</summary>
    public readonly struct DailyGoalDef
    {
        public readonly string Id;
        public readonly string TitleTr, TitleEn;
        public readonly ChallengeMetric Metric;
        public readonly float Target;
        public readonly int CoinReward;

        public string Title => GameSettings.T(TitleTr, TitleEn);

        public DailyGoalDef(string id, string titleTr, string titleEn, ChallengeMetric metric, float target, int coinReward)
        {
            Id = id;
            TitleTr = titleTr; TitleEn = titleEn;
            Metric = metric;
            Target = target;
            CoinReward = coinReward;
        }
    }

    /// <summary>Live per-run counters updated without allocations while skiing/boarding.</summary>
    public struct RunGoalSnapshot
    {
        public float TopSpeedKmh;
        public float CleanVerticalM;
        public float RunTrickPoints;
        public float BestCleanAirSeconds;
        public float PowderSurfSeconds;
        public float RailGrindSeconds;
        public float CleanPisteDistanceM;
        public float BestRaceSeconds;
        public float CurrentAirSeconds;

        public float ValueOf(ChallengeMetric metric) => metric switch
        {
            ChallengeMetric.TopSpeedKmh => TopSpeedKmh,
            ChallengeMetric.CleanVerticalM => CleanVerticalM,
            ChallengeMetric.RunTrickPoints => RunTrickPoints,
            ChallengeMetric.CleanAirSeconds => BestCleanAirSeconds,
            ChallengeMetric.PowderSurfSeconds => PowderSurfSeconds,
            ChallengeMetric.RailGrindSeconds => RailGrindSeconds,
            ChallengeMetric.CleanPisteDistanceM => CleanPisteDistanceM,
            ChallengeMetric.RaceCleanFinishSeconds => BestRaceSeconds,
            _ => 0f
        };
    }

    /// <summary>
    /// Manages curated short challenges and 3 daily run goals per map.
    /// Offline PlayerPrefs persistence, zero reward spam, silent in Zen mode.
    /// </summary>
    public static class RunChallenges
    {
        const string BestPrefix = "mountain.challenge.best.";
        const string MedalPrefix = "mountain.challenge.medal.";
        const string DailyDonePrefix = "mountain.dailygoal.done.";

        public static readonly ChallengeDef[] Catalog =
        {
            new("speed_sprint",
                "Hız Denemesi", "Speed Sprint",
                "Düşmeden hızlan.", "Go fast, don't fall.",
                ChallengeMetric.TopSpeedKmh, 72f, 92f, 112f),
            new("vertical_flow",
                "Uzun İniş", "Long Descent",
                "Düşmeden aşağı in.", "Ski down without falling.",
                ChallengeMetric.CleanVerticalM, 140f, 300f, 520f),
            new("trick_line",
                "Numara Serisi", "Trick Line",
                "Tek inişte numara puanı topla.", "Score tricks in one run.",
                ChallengeMetric.RunTrickPoints, 500f, 1400f, 2800f),
            new("big_air",
                "Büyük Atlayış", "Big Air",
                "Havada kal, temiz in.", "Stay up, land clean.",
                ChallengeMetric.CleanAirSeconds, 1.3f, 2.0f, 2.8f),
            new("powder_surf",
                "Toz Kar", "Powder",
                "Toz karda düşmeden kay.", "Ski deep powder without falling.",
                ChallengeMetric.PowderSurfSeconds, 6f, 14f, 24f),
            new("rail_balance",
                "Ray Ustası", "Rail Rider",
                "Raylarda süre topla.", "Build up time on the rails.",
                ChallengeMetric.RailGrindSeconds, 2.0f, 5.0f, 9.5f),
            new("clean_carve",
                "Temiz Pist", "Clean Piste Run",
                "Pistte düşmeden kay.", "Ski the pistes without falling.",
                ChallengeMetric.CleanPisteDistanceM, 450f, 950f, 1650f),
            new("race_medal",
                "Parkur Madalyası", "Race Medal",
                "Bir parkuru hedef sürede bitir.", "Beat the target time on any course.",
                ChallengeMetric.RaceCleanFinishSeconds, 58f, 44f, 34f, lowerIsBetter: true)
        };

        static readonly DailyGoalDef[] DailyPool =
        {
            new("dg_speed", "80 km/sa hıza çık", "Reach 80 km/h", ChallengeMetric.TopSpeedKmh, 80f, 60),
            new("dg_vert", "Düşmeden 220 m in", "Descend 220 m cleanly", ChallengeMetric.CleanVerticalM, 220f, 75),
            new("dg_trick", "Tek inişte 800 puan", "Score 800 trick points", ChallengeMetric.RunTrickPoints, 800f, 80),
            new("dg_air", "1,6 sn havada kal, temiz in", "Land a 1.6 s jump", ChallengeMetric.CleanAirSeconds, 1.6f, 70),
            new("dg_pow", "8 sn toz karda kay", "Ski powder for 8 s", ChallengeMetric.PowderSurfSeconds, 8f, 75),
            new("dg_carve", "Pistte düşmeden 700 m kay", "Ski 700 m of piste cleanly", ChallengeMetric.CleanPisteDistanceM, 700f, 65),
            new("dg_rail", "2,5 sn rayda kay", "Grind rails for 2.5 s", ChallengeMetric.RailGrindSeconds, 2.5f, 85)
        };

        public static event Action<ChallengeDef, MedalTier> MedalEarned;
        public static event Action<DailyGoalDef> DailyGoalCompleted;

        static int pinnedChallengeIndex = -1;
        static RunGoalSnapshot liveRun;
        static readonly DailyGoalDef[] todayBuffer = new DailyGoalDef[3];
        static int todayBufferDayKey = -1;

        public static ref readonly RunGoalSnapshot Live => ref liveRun;
        public static int PinnedChallengeIndex
        {
            get => pinnedChallengeIndex;
            set => pinnedChallengeIndex = value >= 0 && value < Catalog.Length ? value : -1;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            MedalEarned = null;
            DailyGoalCompleted = null;
            pinnedChallengeIndex = -1;
            liveRun = default;
            todayBufferDayKey = -1;
        }

        public static void ResetLiveRun() => liveRun = default;

        /// <summary>Updates live snapshot from pure telemetry values (testable without scene).</summary>
        public static void StepLive(
            ref RunGoalSnapshot snap,
            float dt,
            float speedKmh,
            float descentDeltaM,
            float planarDistM,
            bool onGroomedPiste,
            bool inDeepPowder,
            bool grinding,
            bool airborne,
            bool crashed,
            int newlyAwardedPoints)
        {
            if (dt < 0f) dt = 0f;
            if (crashed)
            {
                // Clean-run streak metrics reset on fall; best speed/air/race already recorded persist for the session.
                snap.CleanVerticalM = 0f;
                snap.CleanPisteDistanceM = 0f;
                snap.PowderSurfSeconds = 0f;
                snap.CurrentAirSeconds = 0f;
                return;
            }

            if (speedKmh > snap.TopSpeedKmh && speedKmh < 220f)
                snap.TopSpeedKmh = speedKmh;

            if (descentDeltaM > 0f)
                snap.CleanVerticalM += descentDeltaM;

            if (newlyAwardedPoints > 0)
                snap.RunTrickPoints += newlyAwardedPoints;

            if (onGroomedPiste && planarDistM > 0f)
                snap.CleanPisteDistanceM += planarDistM;

            if (inDeepPowder && speedKmh > 12f)
                snap.PowderSurfSeconds += dt;

            if (grinding)
                snap.RailGrindSeconds += dt;

            if (airborne)
            {
                snap.CurrentAirSeconds += dt;
            }
            else if (snap.CurrentAirSeconds > 0f)
            {
                if (snap.CurrentAirSeconds > snap.BestCleanAirSeconds && snap.CurrentAirSeconds < 30f)
                    snap.BestCleanAirSeconds = snap.CurrentAirSeconds;
                snap.CurrentAirSeconds = 0f;
            }
        }

        public static void RecordRaceFinish(float totalSeconds, int missedGates, MapId mapId, int dayKey)
        {
            if (totalSeconds <= 0f || missedGates > 0) return;
            if (liveRun.BestRaceSeconds <= 0f || totalSeconds < liveRun.BestRaceSeconds)
                liveRun.BestRaceSeconds = totalSeconds;
            CommitSnapshot(mapId, dayKey, notify: true);
        }

        public static void SetLiveSnapshot(in RunGoalSnapshot snap) => liveRun = snap;

        /// <summary>3 deterministic daily goals for a given YYYYMMDD dayKey (no allocations after first call per day).</summary>
        public static DailyGoalDef[] GoalsForDay(int dayKey)
        {
            if (todayBufferDayKey == dayKey) return todayBuffer;
            todayBufferDayKey = dayKey;
            uint h = (uint)dayKey * 2654435761u;
            int n = DailyPool.Length;
            int i0 = (int)(h % (uint)n);
            int i1 = (i0 + 1 + (int)((h >> 8) % (uint)(n - 1))) % n;
            int i2 = (i1 + 1 + (int)((h >> 16) % (uint)(n - 2))) % n;
            if (i2 == i0) i2 = (i2 + 1) % n;
            todayBuffer[0] = DailyPool[i0];
            todayBuffer[1] = DailyPool[i1];
            todayBuffer[2] = DailyPool[i2];
            return todayBuffer;
        }

        public static DailyGoalDef[] TodayGoals() => GoalsForDay(DailyConditions.DayKeyFor(DateTime.Now.Date));

        static string BestKey(MapId map, string id) => $"{BestPrefix}{map}.{id}";
        static string MedalKey(MapId map, string id) => $"{MedalPrefix}{map}.{id}";
        static string DailyKey(int dayKey, string id) => $"{DailyDonePrefix}{dayKey}.{id}";

        public static float BestValue(MapId map, string id) => PlayerPrefs.GetFloat(BestKey(map, id), 0f);
        public static MedalTier EarnedMedal(MapId map, string id) => (MedalTier)Mathf.Clamp(PlayerPrefs.GetInt(MedalKey(map, id), 0), 0, 3);
        public static bool IsDailyDone(int dayKey, string goalId) => PlayerPrefs.GetInt(DailyKey(dayKey, goalId), 0) != 0;

        /// <summary>Total medal stars on this map (Bronze=1, Silver=2, Gold=3).</summary>
        public static int TotalMedalStars(MapId map)
        {
            int stars = 0;
            for (int i = 0; i < Catalog.Length; i++)
                stars += (int)EarnedMedal(map, Catalog[i].Id);
            return stars;
        }

        public static int CompletedCount(MapId map)
        {
            int count = 0;
            for (int i = 0; i < Catalog.Length; i++)
                if (EarnedMedal(map, Catalog[i].Id) > MedalTier.None) count++;
            return count;
        }

        /// <summary>Evaluates live snapshot against challenges & daily goals and persists improvements.</summary>
        public static void CommitSnapshot(MapId map, int dayKey, bool notify)
        {
            bool zen = GameSettings.Hud == GameSettings.HudMode.Off;
            bool dirty = false;

            for (int i = 0; i < Catalog.Length; i++)
            {
                var def = Catalog[i];
                float val = liveRun.ValueOf(def.Metric);
                if (val <= 0f) continue;

                float prevBest = BestValue(map, def.Id);
                bool better = def.LowerIsBetter ? (prevBest <= 0f || val < prevBest) : (val > prevBest);
                if (better)
                {
                    PlayerPrefs.SetFloat(BestKey(map, def.Id), val);
                    dirty = true;
                }

                var prevMedal = EarnedMedal(map, def.Id);
                var nowMedal = def.Evaluate(val);
                if (nowMedal > prevMedal)
                {
                    PlayerPrefs.SetInt(MedalKey(map, def.Id), (int)nowMedal);
                    dirty = true;
                    int reward = nowMedal switch { MedalTier.Bronze => 50, MedalTier.Silver => 100, _ => 175 };
                    Wallet.Earn(reward);
                    MedalEarned?.Invoke(def, nowMedal);
                    if (notify && !zen)
                    {
                        UiToast.Show(
                            $"{def.Title} · {MedalName(nowMedal)} (+{reward} " + GameSettings.T("kar parası", "coins") + ")",
                            ToastKind.Success, 3.6f);
                    }
                }
            }

            var goals = GoalsForDay(dayKey);
            for (int i = 0; i < goals.Length; i++)
            {
                var g = goals[i];
                if (IsDailyDone(dayKey, g.Id)) continue;
                float val = liveRun.ValueOf(g.Metric);
                if (val < g.Target) continue;

                PlayerPrefs.SetInt(DailyKey(dayKey, g.Id), 1);
                dirty = true;
                Wallet.Earn(g.CoinReward);
                DailyGoalCompleted?.Invoke(g);
                if (notify && !zen)
                {
                    UiToast.Show(
                        GameSettings.T($"Günün hedefi tamamlandı: {g.TitleTr} (+{g.CoinReward})",
                                       $"Daily goal complete: {g.TitleEn} (+{g.CoinReward})"),
                        ToastKind.Success, 3.5f);
                }
            }

            if (dirty) PlayerPrefs.Save();
        }

        public static string MedalName(MedalTier tier) => tier switch
        {
            MedalTier.Bronze => GameSettings.T("Bronz", "Bronze"),
            MedalTier.Silver => GameSettings.T("Gümüş", "Silver"),
            MedalTier.Gold => GameSettings.T("Altın", "Gold"),
            _ => "-"
        };

        /// <summary>Returns the first unfinished daily goal for compact HUD tracking, or -1 if all done.</summary>
        public static int NextUnfinishedDailyIndex(int dayKey)
        {
            var goals = GoalsForDay(dayKey);
            for (int i = 0; i < goals.Length; i++)
                if (!IsDailyDone(dayKey, goals[i].Id)) return i;
            return -1;
        }

        /// <summary>Clears stored challenge records and daily completions (for tests/reset).</summary>
        public static void ClearFor(MapId map, int dayKey)
        {
            for (int i = 0; i < Catalog.Length; i++)
            {
                PlayerPrefs.DeleteKey(BestKey(map, Catalog[i].Id));
                PlayerPrefs.DeleteKey(MedalKey(map, Catalog[i].Id));
            }
            for (int i = 0; i < DailyPool.Length; i++)
                PlayerPrefs.DeleteKey(DailyKey(dayKey, DailyPool[i].Id));
            liveRun = default;
        }
    }
}
