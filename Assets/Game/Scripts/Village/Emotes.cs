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

        static float Smooth(float x) => x * x * (3f - 2f * x);

        public static string Name(Emote e) => e switch
        {
            Emote.Beer => "İçki", Emote.HotDrink => "Sıcak içecek", Emote.Food => "Atıştırma",
            Emote.Cigarette => "Sigara", _ => ""
        };
    }
}
