using UnityEngine;

namespace Mountain
{
    public enum SkiKind : byte { AllMountain = 0, Piste = 1, Powder = 2, Race = 3, Park = 4, Touring = 5 }

    /// <summary>
    /// The kinds of ski in the wardrobe: each a shape of its own and numbers of its own. The all-mountain ski is the
    /// game's own tuning; the others give something up for what they are good at.
    /// </summary>
    public static class SkiKinds
    {
        public const int Count = 6;

        public readonly struct Shape
        {
            public readonly float HalfLength, Waist, End, TipRise, TailRise, Mount;
            public Shape(float halfLength, float waist, float end, float tipRise, float tailRise, float mount)
            {
                HalfLength = halfLength; Waist = waist; End = end; TipRise = tipRise; TailRise = tailRise; Mount = mount;
            }
        }

        static readonly Shape[] shapes =
        {
            new(0.90f, 0.048f, 0.082f, 0.13f, 0f, 0.10f),
            new(0.86f, 0.037f, 0.064f, 0.10f, 0f, 0.10f),
            new(0.94f, 0.060f, 0.073f, 0.20f, 0.07f, 0.08f),
            new(0.96f, 0.034f, 0.052f, 0.09f, 0f, 0.12f),
            new(0.87f, 0.045f, 0.062f, 0.14f, 0.12f, 0.02f),
            new(0.87f, 0.044f, 0.062f, 0.13f, 0.02f, 0.10f)
        };

        public static string Name(SkiKind kind) => kind switch
        {
            SkiKind.Piste => GameSettings.T("Pist", "Piste"),
            SkiKind.Powder => GameSettings.T("Bol kar", "Powder"),
            SkiKind.Race => GameSettings.T("Yarış", "Race"),
            SkiKind.Park => GameSettings.T("Park", "Park"),
            SkiKind.Touring => GameSettings.T("Tur", "Touring"),
            _ => GameSettings.T("Her yer", "All-mountain")
        };

        public static string Says(SkiKind kind) => kind switch
        {
            SkiKind.Piste => GameSettings.T("Pistte hızlı, kenarı sağlam. Bol karda batar.",
                                            "Fast with a strong edge on piste. Sinks in powder."),
            SkiKind.Powder => GameSettings.T("Bol karda yüzer. Sert pistte ağır kalır.",
                                             "Floats in powder. Slow on hardpack."),
            SkiKind.Race => GameSettings.T("En hızlısı. Geniş döner, pist dışını sevmez.",
                                           "The fastest. Wide turns, hates going off piste."),
            SkiKind.Park => GameSettings.T("Yüksek zıplar, çabuk döner, sert inişi kaldırır. Düzde yavaş.",
                                           "Big pop, quick spins, soft landings. Lower top speed."),
            SkiKind.Touring => GameSettings.T("Yokuş yukarı en hızlısı. İnişte biraz yavaş.",
                                              "The best climber. A little slower downhill."),
            _ => GameSettings.T("Her karda iş görür.",
                                "Does a bit of everything.")
        };

        /// <summary>The numbers of one kind, starting from the all-mountain ones.</summary>
        public static SkiSettings Settings(SkiKind kind, SkiSettings basis)
        {
            var s = basis.Copy();
            switch (kind)
            {
                case SkiKind.Piste:
                    s.hardPace = 1.11f; s.softPace = 0.995f;
                    s.edgeGrip *= 1.2f; s.brakeGrip *= 1.08f; s.carveAccel *= 1.16f; s.edgeEngageRate *= 1.22f;
                    s.sidecutRadius = 13.5f; s.skiWidth = 0.074f; s.powderFloat = 0.8f; s.jumpSpeed *= 0.95f;
                    break;
                case SkiKind.Powder:
                    s.hardPace = 0.86f; s.softPace = 1.14f;
                    s.edgeGrip *= 0.8f; s.carveAccel *= 0.86f; s.edgeEngageRate *= 0.8f; s.turnRateSlow *= 0.93f;
                    s.sidecutRadius = 21f; s.skiWidth = 0.120f; s.powderFloat = 1.3f;
                    break;
                case SkiKind.Race:
                    s.hardPace = 1.2f; s.softPace = 1.04f;
                    s.edgeGrip *= 1.32f; s.brakeGrip *= 1.12f; s.carveAccel *= 1.2f; s.edgeEngageRate *= 1.08f;
                    s.turnRateSlow *= 0.84f; s.turnRateFast *= 0.9f; s.sidecutRadius = 24f;
                    s.skiWidth = 0.068f; s.powderFloat = 0.72f; s.jumpSpeed *= 0.85f; s.airSpinRate *= 0.8f; s.flipRate *= 0.85f;
                    break;
                case SkiKind.Park:
                    s.hardPace = 0.94f; s.softPace = 0.88f;
                    s.edgeGrip *= 0.92f; s.jumpSpeed *= 1.24f; s.airSpinRate *= 1.25f; s.flipRate *= 1.18f;
                    s.flipTolerance += 9f; s.crashImpact += 2f; s.crashAngle += 8f; s.sidecutRadius = 17f; s.skiWidth = 0.09f;
                    break;
                case SkiKind.Touring:
                    s.hardPace = 0.93f; s.softPace = 0.94f;
                    s.edgeGrip *= 0.92f; s.pushAccel *= 1.5f; s.pushMaxSpeed *= 1.3f; s.jumpSpeed *= 0.92f; s.skiWidth = 0.089f; s.powderFloat = 1.06f;
                    break;
            }
            return s;
        }

        /// <summary>Five marks out of five for the wardrobe: piste, powder, turning, jumping, climbing. Read from the numbers themselves.</summary>
        public static float[] Marks(SkiKind kind)
        {
            SkiSettings a = new(), s = Settings(kind, a);
            static float Of(float ratio, float spread) => Mathf.Clamp(3f + Mathf.Log(ratio) * spread, 0.6f, 5f);
            return new[]
            {
                Of(s.hardPace * Mathf.Pow(s.edgeGrip / a.edgeGrip, 0.25f), 8f),
                Of(s.softPace * Mathf.Pow(s.skiWidth * s.powderFloat / a.skiWidth, 0.1f), 7.5f),
                Of(s.edgeEngageRate / a.edgeEngageRate * Mathf.Sqrt(s.turnRateSlow / a.turnRateSlow), 6f),
                Of(s.jumpSpeed / a.jumpSpeed * Mathf.Sqrt(s.airSpinRate / a.airSpinRate), 6f),
                Of(s.pushAccel / a.pushAccel * Mathf.Sqrt(s.pushMaxSpeed / a.pushMaxSpeed), 3.7f)
            };
        }

        /// <summary>Gives a figure's two skis the shape of the kind.</summary>
        public static void Fit(RiderAnimator animator, SkiKind kind)
        {
            if (!animator) return;
            var form = shapes[Mathf.Clamp((int)kind, 0, Count - 1)];
            foreach (var ski in new[] { animator.skiL, animator.skiR })
            {
                if (!ski) continue;
                ski.halfLength = form.HalfLength; ski.waistHalfWidth = form.Waist; ski.endHalfWidth = form.End;
                ski.tipRise = form.TipRise; ski.tailRise = form.TailRise; ski.mountOffset = form.Mount;
            }
        }
    }
}
