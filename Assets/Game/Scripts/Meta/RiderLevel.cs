using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The rider's level: every point ever scored counts, in any run, and is never lost. Each level pays coins, and some
    /// skis, prints, designs and colour sets only open at one. What is already owned or worn is never taken away.
    /// </summary>
    public static class RiderLevel
    {
        const string Key = "mountain.level.points";
        public const int Most = 50;

        static int points = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => points = -1;

        /// <summary>All points scored so far.</summary>
        public static int Points => points >= 0 ? points : points = Mathf.Max(0, PlayerPrefs.GetInt(Key, 0));
        public static int Level => LevelAt(Points);
        /// <summary>How far through the present level, 0..1 (1 at the last).</summary>
        public static float Progress => ProgressAt(Points);

        /// <summary>The points a level starts at: 0, 500, 1500, 3000, 5000...</summary>
        public static int StartOf(int level) => 250 * Mathf.Clamp(level, 1, Most) * (Mathf.Clamp(level, 1, Most) - 1);

        public static int LevelAt(int scored)
        {
            int level = 1;
            while (level < Most && scored >= StartOf(level + 1)) level++;
            return level;
        }

        public static float ProgressAt(int scored)
        {
            int level = LevelAt(scored);
            if (level >= Most) return 1f;
            int from = StartOf(level);
            return Mathf.Clamp01((scored - from) / (float)(StartOf(level + 1) - from));
        }

        /// <summary>Coins paid for reaching a level.</summary>
        public static int Pay(int level) => 50 * level;

        /// <summary>Points kept from before there were levels count the first time, without a fuss.</summary>
        public static void Found(int kept)
        {
            if (kept <= 0 || !Application.isPlaying || PlayerPrefs.HasKey(Key)) return;
            points = kept;
            PlayerPrefs.SetInt(Key, kept);
        }

        /// <summary>Counts points just scored, and pays and tells of each level they reach.</summary>
        public static void Add(int scored)
        {
            if (scored <= 0 || !Application.isPlaying) return;
            int before = Level;
            points = Points + scored;
            PlayerPrefs.SetInt(Key, points);
            int now = Level;
            if (now == before) return;
            int pay = 0;
            var opened = new List<string>();
            for (int level = before + 1; level <= now; level++) { pay += Pay(level); Opens(level, opened); }
            Wallet.Earn(pay);
            PlayerPrefs.Save();
            string more = opened.Count == 0 ? "" : GameSettings.T("\nYeni: ", "\nUnlocked: ") + string.Join(", ", opened.Count > 3 ? opened.GetRange(0, 3) : opened)
                          + (opened.Count > 3 ? GameSettings.T($" ve {opened.Count - 3} parça daha", $" and {opened.Count - 3} more") : "");
            UiToast.Show(GameSettings.T($"Seviye {now}", $"Level {now}") + more, ToastKind.Success, 5f);
        }

        // ---------- what opens when ----------

        public static int ForSkis(SkiKind kind) => kind switch { SkiKind.Park => 2, SkiKind.Powder => 3, SkiKind.Touring => 5, SkiKind.Race => 6, _ => 1 };

        /// <summary>The first few prints are free, then one a level.</summary>
        public static int ForPrint(int index) => index <= 3 ? 1 : index - 2;

        /// <summary>The dearer something in the shop, the later it opens.</summary>
        public static int ForPrice(int price) => price <= 250 ? 1 : Mathf.Min(12, 1 + (price - 1) / 250);

        /// <summary>Names everything that opens at a level.</summary>
        public static void Opens(int level, List<string> into)
        {
            if (level < 2) return;
            foreach (SkiKind kind in System.Enum.GetValues(typeof(SkiKind)))
                if (ForSkis(kind) == level) into.Add(GameSettings.T($"{SkiKinds.Name(kind)} kayağı", $"{SkiKinds.Name(kind)} skis"));
            for (int i = 0; i < FabricPrints.All.Length; i++)
                if (ForPrint(i) == level) into.Add(GameSettings.T(FabricPrints.All[i].NameTr, FabricPrints.All[i].NameEn));
            foreach (var design in GearDesigns.All)
                if (design.price > 0 && ForPrice(design.price) == level) into.Add(SignTranslations.Localize(design.name));
            foreach (var set in RiderLook.Palettes)
                if (set.price > 0 && ForPrice(set.price) == level) into.Add(SignTranslations.Localize(set.name));
        }
    }
}
