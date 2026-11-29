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

        public void AddSpin(float degrees) => Spin += degrees;
        public void AddFlip(float degrees) => Flip += degrees;
        public void AddGrab(float seconds) => GrabTime += seconds;
        public void Reset() => Spin = Flip = GrabTime = 0f;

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

            int flips = Mathf.RoundToInt(Mathf.Abs(Flip) / 360f);
            if (flips > 0)
            {
                string count = flips == 1 ? "" : flips == 2 ? "Çift " : flips + "x ";
                names.Add(count + (Flip > 0f ? "Ön takla" : "Arka takla"));
                points += 400 * flips;
            }

            if (Mathf.Abs(Spin) >= 150f)
            {
                int halves = Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(Spin) / 180f));
                names.Add((halves * 180).ToString());
                points += 100 * halves;
            }

            if (GrabTime >= 0.35f)
            {
                names.Add("Tutuş");
                points += 100 + Mathf.RoundToInt(GrabTime * 10f) * 10;
            }

            if (names.Count > 1) points = Mathf.RoundToInt(points * 1.5f);
            return new TrickResult(string.Join(" + ", names), points);
        }
    }
}
