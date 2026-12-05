using UnityEngine;
namespace Mountain
{
    /// <summary>Something held in the right hand and brought to the mouth now and then.</summary>
    public enum Emote { None, Beer, HotDrink, Food, Cigarette }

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

        static float Smooth(float x) => x * x * (3f - 2f * x);

        public static string Name(Emote e) => e switch
        {
            Emote.Beer => "İçki", Emote.HotDrink => "Sıcak içecek", Emote.Food => "Atıştırma",
            Emote.Cigarette => "Sigara", _ => ""
        };
    }
}
