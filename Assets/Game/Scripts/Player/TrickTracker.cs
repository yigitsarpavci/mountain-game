using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    public readonly struct TrickResult
    {
        public readonly string Name;
        public readonly int Points;
        public TrickResult(string name, int points) { Name = name; Points = points; }
    }

    /// <summary>Records what happens during one jump and scores it. No scene needed.</summary>
    public class TrickTracker
    {
        public float Spin { get; private set; }     // degrees, positive = right
        public float Flip { get; private set; }     // degrees, positive = forward
        public float GrabTime { get; private set; }
        public GrabKind BestGrab { get; private set; }
        public float BestGrabTime { get; private set; }
        public float MaxTweak { get; private set; }

        readonly float[] grabDurations = new float[13];
        GrabKind currentGrab;
        /// <summary>The grab or air style held last in this jump.</summary>
        public GrabKind CurrentGrab => currentGrab;
        float currentGrabHold;

        /// <summary>Tweak style intensity (0..1) growing the longer a grab is held continuously.</summary>
        public static float TweakOf(float holdSeconds) => Mathf.Clamp01((holdSeconds - 0.35f) / 0.75f);

        /// <summary>Turkish-friendly display label for a grab style.</summary>
        public static string GrabName(GrabKind style) => style switch
        {
            GrabKind.Safety => GameSettings.T("Safety tutuş", "Safety grab"),
            GrabKind.Nose => GameSettings.T("Nose tutuş", "Nose grab"),
            GrabKind.Tail => GameSettings.T("Tail tutuş", "Tail grab"),
            GrabKind.Mute => GameSettings.T("Mute tutuş", "Mute grab"),
            GrabKind.Japan => GameSettings.T("Japan tutuş", "Japan grab"),
            GrabKind.Critical => GameSettings.T("Critical tutuş", "Critical grab"),
            GrabKind.Eagle => "Spread Eagle",
            GrabKind.Daffy => "Daffy",
            GrabKind.BackScratcher => "Backscratcher",
            GrabKind.IronCross => "Iron Cross",
            GrabKind.Twister => "Twister",
            GrabKind.Shifty => "Shifty",
            _ => GameSettings.T("Tutuş", "Grab")
        };

        public void AddSpin(float degrees) => Spin += degrees;
        public void AddFlip(float degrees) => Flip += degrees;
        public void AddGrab(float seconds) => GrabTime += seconds;

        /// <summary>Adds grab hold time for a specific grab style and updates tweak intensity.</summary>
        public void AddGrab(float seconds, GrabKind style)
        {
            GrabTime += seconds;
            RecordGrabStyle(style, seconds);
        }

        /// <summary>
        /// Tracks which grab style is held and how deeply it is tweaked without double-counting
        /// <see cref="GrabTime"/> when another caller already invokes <see cref="AddGrab(float)"/>.
        /// </summary>
        public void RecordGrabStyle(GrabKind style, float dt)
        {
            if (dt <= 0f || style == GrabKind.None)
            {
                currentGrab = GrabKind.None;
                currentGrabHold = 0f;
                return;
            }
            if (style == currentGrab) currentGrabHold += dt;
            else { currentGrab = style; currentGrabHold = dt; }
            int idx = (int)style;
            if (idx > 0 && idx < grabDurations.Length)
            {
                grabDurations[idx] += dt;
                if (grabDurations[idx] > BestGrabTime)
                {
                    BestGrabTime = grabDurations[idx];
                    BestGrab = style;
                }
            }
            MaxTweak = Mathf.Max(MaxTweak, TweakOf(currentGrabHold));
        }

        public void Reset()
        {
            Spin = Flip = GrabTime = BestGrabTime = MaxTweak = currentGrabHold = 0f;
            BestGrab = currentGrab = GrabKind.None;
            System.Array.Clear(grabDurations, 0, grabDurations.Length);
        }

        /// <summary>How far the body is from upright, 0..180 degrees.</summary>
        public float FlipError => Mathf.Abs(Mathf.DeltaAngle(Flip, 0f));

        /// <summary>Brings the body round to upright, however far over it is.</summary>
        public void Right(float maxStep) => Flip = Mathf.MoveTowards(Flip, Mathf.Round(Flip / 360f) * 360f, maxStep);

        /// <summary>When the player lets go close to upright, finish the rotation for them.</summary>
        public void SettleFlip(float maxStep)
        {
            if (FlipError <= 25f) Flip = Mathf.MoveTowards(Flip, Mathf.Round(Flip / 360f) * 360f, maxStep);
        }

        public TrickResult Evaluate()
        {
            var names = new List<string>();
            int points = 0;

            int flips = Mathf.RoundToInt(Mathf.Abs(Flip) / 360f), parts = 0;
            int turns = Mathf.Abs(Spin) >= 150f ? Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(Spin) / 180f)) : 0;
            if (flips > 0 && turns >= 3)
            {
                // Flipping and spinning at once, off axis, has a name of its own.
                string count = flips == 1 ? "" : flips == 2 ? GameSettings.T("Çift ", "Double ") : flips + "x ";
                names.Add(count + (Flip > 0f ? "Misty " : "Cork ") + turns * 180);
                points += 400 * flips + 100 * turns + 150 * flips;
                parts = 2;
            }
            else if (flips > 0)
            {
                string count = flips == 1 ? "" : flips == 2 ? GameSettings.T("Çift ", "Double ") : flips + "x ";
                names.Add(count + (Flip > 0f ? GameSettings.T("Ön takla", "Frontflip") : GameSettings.T("Arka takla", "Backflip")));
                points += 400 * flips;
                parts++;
            }

            if (turns > 0 && parts < 2)
            {
                names.Add((turns * 180).ToString());
                points += 100 * turns;
                parts++;
            }

            if (GrabTime >= 0.35f)
            {
                string grabLabel = GrabName(BestGrab);
                int grabBonus = BestGrab switch
                {
                    GrabKind.Japan or GrabKind.Critical => 40,
                    GrabKind.Mute or GrabKind.Nose or GrabKind.Tail => 20,
                    GrabKind.Daffy or GrabKind.IronCross or GrabKind.Twister => 30,
                    _ => 0
                };
                int tweakBonus = BestGrab != GrabKind.None ? Mathf.RoundToInt(MaxTweak * 10f) * 10 : 0;
                if (BestGrab != GrabKind.None && MaxTweak >= 0.45f) grabLabel = GameSettings.T("Stil ", "Style ") + grabLabel;
                names.Add(grabLabel);
                points += 100 + Mathf.RoundToInt(GrabTime * 10f) * 10 + grabBonus + tweakBonus;
                parts++;
                // Going from one into another in the same jump: every one that was really held counts.
                for (int k = 1; k < grabDurations.Length; k++)
                {
                    if (k == (int)BestGrab || grabDurations[k] < 0.25f) continue;
                    names.Add(GrabName((GrabKind)k));
                    points += 120;
                    parts++;
                }
            }

            if (parts > 1) points = Mathf.RoundToInt(points * 1.5f);
            return new TrickResult(string.Join(" + ", names), points);
        }
    }
}
