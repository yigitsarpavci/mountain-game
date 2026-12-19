using UnityEngine;

namespace Mountain
{
    /// <summary>The wheel turns, the ball runs round the rim the other way, drops and settles in a pocket.</summary>
    public class RouletteStation : CasinoStation
    {
        public const float SpinTime = 4.6f;
        public const float RimRadius = 0.43f, PocketRadius = 0.28f, RimHeight = 0.095f, PocketHeight = 0.045f;

        /// <summary>The order of the numbers round a one-zero wheel.</summary>
        public static readonly int[] Order =
            { 0, 32, 15, 19, 4, 21, 2, 25, 17, 34, 6, 27, 13, 36, 11, 30, 8, 23, 10, 5, 24, 16, 33, 1, 20, 14, 31, 9, 22, 18, 29, 7, 28, 12, 35, 3, 26 };

        public Transform wheel, ball;           // the ball is a child of the wheel's parent
        public Transform[] betSpots;            // on the cloth, one for each place: see RouletteBet.Spot
        public TextMesh display;

        float began = -100f, wheelAngle, ballAngle, fromBall;
        int number, paid;
        bool landed = true;
        Transform stake;

        public override bool Busy => Time.time - began < SpinTime;

        /// <summary>The angle, on the wheel, of a number's pocket (degrees).</summary>
        public static float PocketAngle(int value) => Mathf.Max(0, System.Array.IndexOf(Order, value)) * 360f / Order.Length;

        public void Spin(int result, int payout, RouletteBet bet, int amount)
        {
            number = result;
            paid = payout;
            began = Time.time;
            landed = false;
            fromBall = ballAngle;
            if (display) display.text = "...";
            if (stake) Destroy(stake.gameObject);
            if (!floor || betSpots == null || betSpots.Length == 0) return;
            // A cloth built before the bets were added has fewer places: the stake goes on its first.
            var place = betSpots[bet.Spot >= 0 && bet.Spot < betSpots.Length ? bet.Spot : 0];
            if (!place) return;
            stake = floor.Stack(place.position, amount);
            floor.Sound(CasinoSounds.Kind.Chips, place.position, 0.8f);
            if (wheel) floor.Sound(CasinoSounds.Kind.Ball, wheel.position, 1f, 0.5f);
        }

        /// <summary>Where the ball is round the wheel's own face while it runs: it ends on the pocket.</summary>
        public static float BallAngle(float progress, float from, float pocket)
        {
            // Several turns backwards, slowing, to finish exactly on the pocket.
            float back = 360f * 7f + Mathf.Repeat(from - pocket, 360f);
            float eased = 1f - Mathf.Pow(1f - Mathf.Clamp01(progress), 2.2f);
            return from - back * eased;
        }

        void Update()
        {
            // Idle and out of sight (far from the camera): nothing to animate. A spin always plays out.
            if (landed && !Busy && FarFromCamera()) return;
            float t = Mathf.Clamp01((Time.time - began) / SpinTime);
            float speed = Busy ? Mathf.Lerp(230f, 28f, t) : 28f;
            wheelAngle = Mathf.Repeat(wheelAngle + speed * Time.deltaTime, 360f);
            if (wheel) wheel.localRotation = Quaternion.Euler(0f, wheelAngle, 0f);

            ballAngle = BallAngle(t, fromBall, PocketAngle(number));
            if (t >= 1f) ballAngle = PocketAngle(number);
            // Rolls high on the rim, then rattles down into the pockets.
            float drop = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 0.9f, t));
            float rattle = drop * (1f - drop) * Mathf.Abs(Mathf.Sin(t * 90f)) * 0.07f;
            float radius = Mathf.Lerp(RimRadius, PocketRadius, drop), height = Mathf.Lerp(RimHeight, PocketHeight, drop) + rattle;
            if (wheel && ball) ball.position = wheel.TransformPoint(Quaternion.Euler(0f, ballAngle, 0f) * new Vector3(0f, 0f, radius) + Vector3.up * height);

            if (landed || Busy) return;
            landed = true;
            if (display) display.text = number.ToString();
            if (!floor || !stake) return;
            if (paid > 0)
            {
                floor.SpillChips(stake.position, paid);
                floor.Sound(CasinoSounds.Kind.Win, stake.position, 0.8f, 0.3f);
            }
            else floor.Sweep(stake, transform.position + Vector3.up * 0.8f);
            stake = paid > 0 ? stake : null;
        }
    }
}
