using UnityEngine;
namespace Mountain
{
    /// <summary>Something held in the right hand and brought to the mouth now and then.</summary>
    public enum Emote { None, Beer, HotDrink, Food, Cigarette, Marshmallow }

    public static class EmoteInfo
    {
        public static float Duration(Emote e) => e == Emote.Cigarette ? 26f : e == Emote.Food ? 14f : 18f;

        /// <summary>
        /// 0..1: how far the hand is toward the mouth at a moment of the emote. It rests low,
        /// lifts, stays a while and comes down again, over and over.
        /// </summary>
        public static float Raise(float time)
        {
            const float cycle = 4.2f;
            float t = time % cycle;
            if (t < 0.9f) return 0f;
            if (t < 1.5f) return Smooth((t - 0.9f) / 0.6f);
            if (t < 2.6f) return 1f;
            if (t < 3.2f) return 1f - Smooth((t - 2.6f) / 0.6f);
            return 0f;
        }

        /// <summary>
        /// Eating: a quick bite (up, a moment at the mouth, down) and then a longer while
        /// chewing with the hand low over the plate. Drinks are sipped slower and held longer.
        /// </summary>
        public static float Raise(float time, Emote e)
        {
            if (e != Emote.Food) return Raise(time);
            const float cycle = 3.6f;
            float t = time % cycle;
            if (t < 0.5f) return 0f;
            if (t < 0.9f) return Smooth((t - 0.5f) / 0.4f);
            if (t < 1.2f) return 1f;
            if (t < 1.65f) return 1f - Smooth((t - 1.2f) / 0.45f);
            return 0f;
        }

        /// <summary>0..1, how hard the jaw is working: chewing after each bite.</summary>
        public static float Chew(float time, Emote e)
        {
            if (e != Emote.Food) return 0f;
            float t = time % 3.6f;
            if (t < 1.3f || t > 3.3f) return 0f;
            return Mathf.Max(0f, Mathf.Sin((t - 1.3f) * 9.5f)) * Mathf.Clamp01((3.3f - t) * 2f);
        }

        // ---------- A marshmallow on a stick ----------

        /// <summary>Seconds over the fire until it is golden, until it catches, and until it is charcoal.</summary>
        public const float GoldenAt = 11f, BurningAt = 21f, CharcoalAt = 29f;
        /// <summary>Seconds eating takes, and the bites in it.</summary>
        public const float EatingTakes = 8.2f;
        public const int Bites = 3;
        const float FirstBite = 1.3f, BiteEvery = 2.3f;

        public static Color MarshmallowColour(float roasted)
        {
            var white = new Color(0.96f, 0.94f, 0.89f);
            var golden = new Color(0.80f, 0.53f, 0.24f);
            var brown = new Color(0.34f, 0.17f, 0.07f);
            var black = new Color(0.045f, 0.035f, 0.03f);
            if (roasted < GoldenAt) return Color.Lerp(white, golden, Smooth(Mathf.Clamp01(roasted / GoldenAt)));
            if (roasted < BurningAt) return Color.Lerp(golden, brown, (roasted - GoldenAt) / (BurningAt - GoldenAt));
            return Color.Lerp(brown, black, Mathf.Clamp01((roasted - BurningAt) / (CharcoalAt - BurningAt)));
        }

        /// <summary>Bites taken so far, for a time since eating began.</summary>
        public static int Bitten(float eating) =>
            eating < FirstBite ? 0 : Mathf.Min(Bites, 1 + (int)((eating - FirstBite) / BiteEvery));

        /// <summary>0..1, how near the mouth it is: brought up, bitten, a little away while chewing.</summary>
        public static float MarshmallowRaise(float eating)
        {
            if (eating <= 0f) return 0f;
            float up = Smooth(Mathf.Clamp01(eating / 1.1f)) * (1f - Smooth(Mathf.Clamp01((eating - EatingTakes + 1.2f) / 1.2f)));
            float t = eating - FirstBite;
            if (t <= 0f) return up;
            t %= BiteEvery;
            float away = Smooth(Mathf.Clamp01((t - 0.15f) / 0.45f)) * (1f - Smooth(Mathf.Clamp01((t - BiteEvery + 0.55f) / 0.5f)));
            return up * (1f - 0.35f * away);
        }

        public static float MarshmallowChew(float eating)
        {
            float t = eating - FirstBite;
            if (t < 0.2f || eating > EatingTakes) return 0f;
            t %= BiteEvery;
            return t < 0.2f || t > 1.8f ? 0f : Mathf.Max(0f, Mathf.Sin((t - 0.2f) * 9.5f));
        }

        static float Smooth(float x) => x * x * (3f - 2f * x);

        public static string Name(Emote e) => e switch
        {
            Emote.Beer => GameSettings.T("İçki", "Drink"), Emote.HotDrink => GameSettings.T("Sıcak içecek", "Hot drink"), Emote.Food => GameSettings.T("Atıştırma", "Snack"),
            Emote.Cigarette => GameSettings.T("Sigara", "Cigarette"), Emote.Marshmallow => GameSettings.T("Marşmelov", "Marshmallow"), _ => ""
        };
    }
}
