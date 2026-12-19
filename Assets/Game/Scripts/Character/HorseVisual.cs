using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// A living-looking horse. Body, neck, head, tail and legs are continuous skins reshaped
    /// every frame. Each hoof is placed on its path (flat along the ground while it bears
    /// weight, so it never skates) and the knee or hock follows. The four gaits differ in
    /// their footfall, stride, bounce and how the neck and back move.
    /// </summary>
    [DefaultExecutionOrder(-12)]        // before the rider, who sits on it
    public class HorseVisual : MonoBehaviour
    {
        public RiderMotor motor;
        public BodyTube barrel, neck, head, tail, mane;
        public BodyTube[] legs;             // front left, front right, back left, back right
        public Transform[] hooves;
        public Transform skull, saddle;

        const float ForeUpper = 0.52f, ForeLower = 0.56f, HindUpper = 0.56f, HindLower = 0.57f;

        float phase, blendBounce, pitch, aloft;
        GaitBlend gaits;
        float stood, landing, fallSpeed;
        bool wasAirborne, snorting;
        int seed;
        readonly float[] strideAt = new float[4];
        readonly float[] uneven = new float[4];     // the snow under each hoof, off the level of the horse, m

        /// <summary>Raised as a hoof comes down: which leg, and the speed, m/s.</summary>
        public event System.Action<int, float> HoofLanded;
        /// <summary>Raised now and then while it stands about.</summary>
        public event System.Action Snorted;

        /// <summary>What a horse left standing does to pass the time.</summary>
        public enum Fidget { None, Toss, Paw, LookRound, Graze, Snort }

        /// <summary>
        /// Which fidget it is in the middle of, and how far into it (0 none .. 1 fully). Each
        /// comes at its own moment, and what it will be cannot be guessed from the last.
        /// </summary>
        public static Fidget FidgetAt(float standing, int seed, out float amount, out float since)
        {
            const float slot = 6.5f, length = 2.8f;
            since = Rhythm.Since(standing, seed, slot, length, out int index);
            amount = 0f;
            if (standing < 1.5f || since < 0f || since > length) return Fidget.None;
            var what = (Fidget)(int)(Rhythm.Hash(index, seed + 5) * 6f);
            if (what == Fidget.None) return what;
            amount = Mathf.SmoothStep(0f, 1f, Mathf.Min(since, length - since) / 0.7f);
            return what;
        }

        /// <summary>Footfall: where in the stride each leg lands, by gait.</summary>
        public static float LandsAt(Gait gait, int leg) => gait switch
        {
            Gait.Walk => WalkBeats[leg],
            Gait.Trot => TrotBeats[leg],
            Gait.Canter => CanterBeats[leg],
            _ => GallopBeats[leg]
        };

        // Kept ready made: they are asked for every frame.
        static readonly float[] WalkBeats = { 0.25f, 0.75f, 0f, 0.5f },       // four even beats
                                TrotBeats = { 0f, 0.5f, 0.5f, 0f },           // diagonal pairs
                                CanterBeats = { 0.33f, 0.62f, 0f, 0.33f },    // three beats
                                GallopBeats = { 0.46f, 0.6f, 0f, 0.13f };     // hind pair, then fore pair

        /// <summary>The share of each stride a hoof spends on the ground.</summary>
        public static float Duty(Gait gait) => gait == Gait.Walk ? 0.66f : gait == Gait.Trot ? 0.48f : gait == Gait.Canter ? 0.4f : 0.3f;

        public static float StrideLength(Gait gait) => gait == Gait.Walk ? 1.7f : gait == Gait.Trot ? 2.4f : gait == Gait.Canter ? 3.1f : 4.1f;

        /// <summary>
        /// A hoof's place in its cycle: x = how far ahead of its rest spot (in strides,
        /// positive forward), y = how high it is lifted (0..1).
        /// </summary>
        public static Vector2 HoofPath(float t, float duty)
        {
            t = Mathf.Repeat(t, 1f);
            if (t < duty) return new Vector2(Mathf.Lerp(duty * 0.5f, -duty * 0.5f, t / duty), 0f);
            float u = (t - duty) / (1f - duty);
            return new Vector2(Mathf.Lerp(-duty * 0.5f, duty * 0.5f, Mathf.SmoothStep(0f, 1f, u)), Mathf.Sin(u * Mathf.PI));
        }

        /// <summary>Where a rein is buckled to the bit, in the world; side -1 left, +1 right.</summary>
        public Vector3 Bit(float side) => skull.TransformPoint(new Vector3(side * 0.09f, -0.045f, 0.47f));

        /// <summary>
        /// How far through a leap the horse is: 0 pushing off, 0.5 at the top, 1 about to land. Told from its climb
        /// and the height left to fall, so a long drop only folds out its legs when the snow is near.
        /// </summary>
        public static float LeapAt(float climb, float pushedOff, float height)
        {
            if (climb > 0f) return 0.5f * (1f - Mathf.Clamp01(climb / Mathf.Max(0.1f, pushedOff)));
            float atLanding = Mathf.Sqrt(climb * climb + 2f * 9.81f * Mathf.Max(0f, height));
            return 0.5f + 0.5f * Mathf.Clamp01(-climb / Mathf.Max(0.1f, atLanding));
        }

        /// <summary>
        /// Where a hoof is in a leap, from its resting place (z) and the ground (y). Forelegs: lifted, folded tight to the
        /// chest, reached out to land. Hind legs: thrust out behind, drawn up, carried through.
        /// </summary>
        public static Vector3 LeapHoof(bool front, float leap, float uneven)
        {
            Vector3 push = front ? new Vector3(0f, 0.46f, 0.26f) : new Vector3(0f, 0.04f, -0.62f);
            Vector3 over = front ? new Vector3(0f, 0.7f, 0.12f) : new Vector3(0f, 0.5f, -0.34f);
            Vector3 land = front ? new Vector3(0f, 0.1f, 0.42f) : new Vector3(0f, 0.56f, -0.06f);
            var at = leap < 0.5f ? Vector3.Lerp(push, over, Mathf.SmoothStep(0f, 1f, leap * 2f))
                                 : Vector3.Lerp(over, land, Mathf.SmoothStep(0f, 1f, leap * 2f - 1f));
            return at + new Vector3(0f, uneven, uneven * 2.2f);          // never two legs exactly together
        }

        float aloftHind, leap, leapUp = 4f;

        /// <summary>How the rider should rise and fall with the back, metres.</summary>
        public float SeatBounce { get; private set; }

        void Awake() => seed = Random.Range(1, 10000);

        /// <summary>Used when there is no motor: another player's horse.</summary>
        [System.NonSerialized] public RideFeed feed;

        void LateUpdate()
        {
            if (motor)
            {
                if (!motor.Body) return;
                feed = new RideFeed { Velocity = motor.Body.linearVelocity, Grounded = motor.Grounded, Crashed = motor.Crashed, YawRate = motor.YawRate };
            }
            bool loose = motor && motor.Crashed && motor.Kind == MoveKind.Horse && motor.Fall.Gear[RiderFall.Mount].Loose;
            if (feed.Crashed && !loose) { SeatBounce = 0f; return; }
            if (loose)
            {
                // Place the loose mount before Uneven() samples snow (RiderAnimator runs later).
                float alpha = Mathf.Clamp01((Time.time - Time.fixedTime) / Mathf.Max(1e-4f, Time.fixedDeltaTime));
                transform.SetPositionAndRotation(
                    motor.Fall.Gear[RiderFall.Mount].PositionAt(alpha),
                    motor.Fall.Gear[RiderFall.Mount].RotationAt(alpha));
            }
            var v = loose ? motor.Fall.Gear[RiderFall.Mount].Velocity : feed.Velocity;
            float speed = new Vector2(v.x, v.z).magnitude;
            gaits.Step(speed, Time.deltaTime);
            bool airborne = !loose && !feed.Grounded;
            aloft = Mathf.Lerp(aloft, airborne ? 1f : 0f, 1f - Mathf.Exp(-12f * Time.deltaTime));
            // The forelegs meet the snow first; the hind legs follow through under the belly.
            aloftHind = Mathf.Lerp(aloftHind, airborne ? 1f : 0f, 1f - Mathf.Exp(-(airborne ? 14f : 6.5f) * Time.deltaTime));
            if (airborne)
            {
                if (!wasAirborne) { leapUp = Mathf.Max(1.5f, v.y); leap = 0f; }
                var feet = transform.position;
                leap = Mathf.Max(leap, LeapAt(v.y, leapUp, feet.y - MountainShape.Height(feet.x, feet.z)));
            }
            else if (wasAirborne) phase = LandsAt(Gait.Canter, 0);       // canters on from the landing foreleg
            // Standing is drawn as a walk that has stopped. Everything that differs between two
            // gaits is mixed while the one passes into the other.
            Gait was = gaits.From == Gait.Halt ? Gait.Walk : gaits.From, now = gaits.To == Gait.Halt ? Gait.Walk : gaits.To;
            float over = gaits.Weight;
            float Mixed(float a, float b) => Mathf.Lerp(a, b, over);
            float stride = Mixed(StrideLength(was), StrideLength(now));
            float turning = loose ? 0f : Mathf.InverseLerp(12f, 60f, Mathf.Abs(feed.YawRate));
            // Turning on the spot still takes steps.
            float pace = Mathf.Max(speed, turning * 0.9f);
            // No two strides are quite the same length.
            float even = 1f + (Mathf.PerlinNoise(Time.time * 0.7f, seed * 0.013f) - 0.5f) * 0.12f;
            phase = Mathf.Repeat(phase + pace / (stride * even) * Time.deltaTime, 1f);
            float moving = Mathf.Clamp01(pace / 0.8f);

            float duty = Mixed(Duty(was), Duty(now));
            float lift = Mixed(Lift(was), Lift(now));
            float depth = Mixed(Depth(was), Depth(now));
            float wave = Mixed(Wave(was, phase), Wave(now, phase));
            blendBounce = Mathf.Lerp(blendBounce, depth * moving, 1f - Mathf.Exp(-6f * Time.deltaTime));
            float bounce = wave * blendBounce;
            // Coming down from a leap, the back gives and comes up again.
            if (airborne) fallSpeed = Mathf.Max(0f, -v.y);
            else if (wasAirborne) landing = Mathf.Clamp(fallSpeed * 0.03f, 0f, 0.14f);
            wasAirborne = airborne;
            landing = Mathf.Lerp(landing, 0f, 1f - Mathf.Exp(-6f * Time.deltaTime));
            bounce -= landing;
            float arch = Mathf.Sin(leap * Mathf.PI) * aloft;             // the back rounds over the top of the leap
            SeatBounce = loose ? 0f : bounce + arch * 0.06f;

            stood = !airborne && moving < 0.05f ? stood + Time.deltaTime : 0f;
            var fidget = FidgetAt(stood, seed, out float busy, out float since);
            bool blowing = fidget == Fidget.Snort && since > 0.5f;
            if (blowing && !snorting) Snorted?.Invoke();
            snorting = blowing;
            float toss = fidget == Fidget.Toss ? busy * Mathf.Sin(since * 7.5f) : 0f;
            float graze = fidget == Fidget.Graze ? busy : 0f;
            float round = fidget == Fidget.LookRound ? busy * (Rhythm.Hash(seed, 12) < 0.5f ? -1f : 1f) : 0f;
            float blow = fidget == Fidget.Snort ? busy * Mathf.Sin(since * 11f) * Mathf.Exp(-since) : 0f;
            // Rocking along its length at the canter and gallop; nose up leaping, down landing.
            float wantedPitch = airborne ? Mathf.Lerp(-21f, 17f, Mathf.SmoothStep(0f, 1f, leap))
                : Mathf.Cos(phase * Mathf.PI * 2f) * Mixed(Rock(was), Rock(now)) * moving;
            pitch = Mathf.Lerp(pitch, wantedPitch, 1f - Mathf.Exp(-12f * Time.deltaTime));
            var tilt = Quaternion.Euler(pitch, 0f, 0f);
            var pivot = new Vector3(0f, 1.2f, 0f);
            Vector3 On(Vector3 p) => pivot + tilt * (p - pivot) + Vector3.up * bounce;

            var rump = On(new Vector3(0f, 1.24f, -0.72f));
            rump += Vector3.down * (arch * 0.05f);
            var belly = On(new Vector3(0f, 1.11f + arch * 0.07f, -0.05f));
            var chest = On(new Vector3(0f, 1.22f, 0.66f));
            barrel.Shape(rump, belly, chest, Vector3.right);
            if (saddle)
            {
                saddle.localPosition = On(new Vector3(0f, 1.42f, -0.1f));
                saddle.localRotation = tilt;
            }

            // The head nods with the walk and stretches out at the gallop; at rest it looks about.
            float stretch = Mathf.InverseLerp(4f, 10.5f, speed);
            float walkNod = Mathf.Sin(phase * Mathf.PI * 4f) * 0.055f * moving;
            float nod = Mixed(was == Gait.Walk ? walkNod : bounce * 0.4f, now == Gait.Walk ? walkNod : bounce * 0.4f)
                        + toss * 0.13f + blow * 0.06f;
            float idle = (1f - moving) * (Mathf.PerlinNoise(Time.time * 0.23f, 3.1f) - 0.5f) + round * 0.55f;
            var withers = On(new Vector3(0f, 1.38f, 0.54f));
            var crest = On(Vector3.Lerp(new Vector3(idle * 0.5f, 1.88f, 0.86f), new Vector3(0f, 1.7f, 1.08f), stretch) + Vector3.up * (nod * 0.5f));
            var poll = On(Vector3.Lerp(new Vector3(idle * 0.85f, 2.1f, 1.1f), new Vector3(0f, 1.74f, 1.5f), stretch) + Vector3.up * nod);
            // Over a leap the neck comes up to lift the forehand, reaches out and down over the top, and up again to land.
            crest = Vector3.Lerp(crest, On(Vector3.Lerp(new Vector3(0f, 1.84f, 0.92f), new Vector3(0f, 1.6f, 1.12f), arch)), aloft);
            poll = Vector3.Lerp(poll, On(Vector3.Lerp(new Vector3(0f, 2.02f, 1.22f), new Vector3(0f, 1.58f, 1.56f), arch)), aloft);
            // Nosing down at the snow.
            crest += new Vector3(0f, -0.36f, 0.14f) * graze;
            poll += new Vector3(0f, -0.95f, 0.26f) * graze;
            neck.Shape(withers, crest, poll, Vector3.right);
            var down = Quaternion.Euler(Mathf.Lerp(48f, 20f, stretch) + idle * 18f + graze * 22f - toss * 16f, idle * 40f, 0f) * Vector3.forward;
            var muzzle = poll + down * 0.54f;
            head.Shape(poll - down * 0.04f, poll + down * 0.24f, muzzle, Vector3.right);
            skull.localPosition = poll;
            skull.localRotation = Quaternion.LookRotation(down, Vector3.up);
            var crestLine = Vector3.up * 0.14f - Vector3.forward * 0.07f;
            mane.Shape(withers + crestLine, crest + crestLine, poll + Vector3.up * 0.08f, Vector3.right);

            // The tail swings, and streams out behind at speed.
            float flow = Mathf.InverseLerp(3f, 10f, speed);
            float swish = Rhythm.Since(Time.time, seed + 31, 4.5f, 1.1f, out int flick);
            swish = swish > 0f && swish < 1.1f ? Mathf.Sin(swish * 11f) * Mathf.Sin(swish / 1.1f * Mathf.PI)
                                                 * (0.1f + 0.2f * Rhythm.Hash(flick, seed)) : 0f;
            float sway = (Mathf.PerlinNoise(Time.time * 0.9f, 6.3f) - 0.5f) * 0.2f + swish
                         + Mathf.Sin(phase * Mathf.PI * 2f) * 0.06f * moving;
            var root = On(new Vector3(0f, 1.34f, -0.76f));       // starts inside the rump
            tail.Shape(root, root + new Vector3(sway * 0.4f, Mathf.Lerp(-0.14f, 0.04f, flow), -0.36f - 0.1f * flow),
                       root + new Vector3(sway, Mathf.Lerp(-0.76f, -0.38f, flow), -0.46f - 0.4f * flow), Vector3.right);

            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                float x = i % 2 == 0 ? -0.2f : 0.2f;
                var joint = On(new Vector3(x * 0.95f, front ? 1.1f : 1.14f, front ? 0.5f : -0.58f));
                float into = Mathf.Repeat(phase - GaitBlend.Around(LandsAt(was, i), LandsAt(now, i), over), 1f);
                bool landed = into < strideAt[i] - 0.5f && !airborne && moving > 0.5f;
                strideAt[i] = into;
                var path = HoofPath(into, duty);
                float rest = front ? 0.54f : -0.66f;
                var hoof = new Vector3(x, 0.07f + path.y * lift * moving, rest + path.x * stride * moving * 0.9f);
                // Each hoof finds the snow where it falls, over bumps and hollows.
                uneven[i] = Mathf.Lerp(uneven[i], airborne ? 0f : Uneven(x, rest), 1f - Mathf.Exp(-18f * Time.deltaTime));
                hoof.y += uneven[i];
                // Left standing, it paws at the snow with a forefoot, or rests a hind one on its toe.
                if (fidget == Fidget.Paw && i == (seed & 1))
                {
                    float scrape = Mathf.Sin(since * 6.5f);
                    hoof += new Vector3(0f, Mathf.Max(0f, scrape) * 0.22f, scrape * 0.17f + 0.08f) * busy;
                }
                float restHind = stood > 4f && i == 2 + ((int)(stood / 17f) + seed) % 2
                    ? Mathf.SmoothStep(0f, 1f, Mathf.Min(stood % 17f, 17f - stood % 17f) - 1f) : 0f;
                hoof += new Vector3(0f, 0.05f, 0.1f) * restHind;
                float up = front ? aloft : aloftHind;
                if (up > 0.001f)
                {
                    var leaping = On(LeapHoof(front, leap, i % 2 == 0 ? 0.03f : -0.03f) + new Vector3(x, 0f, rest));
                    hoof = Vector3.Lerp(hoof, leaping, Mathf.SmoothStep(0f, 1f, up));
                }
                float upper = front ? ForeUpper : HindUpper, lower = front ? ForeLower : HindLower;
                // A fore knee bends forward; a hock points backward.
                var knee = RiderPoser.SolveJoint(joint, hoof, upper, lower, front ? new Vector3(0f, 0f, 1f) : new Vector3(0f, 0f, -1f));
                var foot = knee + (hoof - knee).normalized * lower;
                legs[i].Shape(joint + Vector3.up * 0.1f, knee, foot, Vector3.right);
                hooves[i].localPosition = foot + Vector3.down * 0.025f;
                // The toe tips down as a hoof leaves the ground.
                hooves[i].localRotation = Quaternion.Euler(path.y * 45f * moving + restHind * 35f, 0f, 0f);
                // Announced after the hoof is placed, so tracks land directly under it.
                if (landed && !loose) HoofLanded?.Invoke(i, speed);
            }
        }

        static float Lift(Gait g) => g == Gait.Walk ? 0.1f : g == Gait.Trot ? 0.2f : g == Gait.Canter ? 0.26f : 0.32f;
        static float Depth(Gait g) => g == Gait.Walk ? 0.02f : g == Gait.Trot ? 0.065f : g == Gait.Canter ? 0.09f : 0.11f;
        static float Rock(Gait g) => g == Gait.Gallop ? 5.5f : g == Gait.Canter ? 4f : 0f;
        // The back rises and falls twice a stride walking and trotting, once cantering or galloping.
        static float Wave(Gait g, float phase) => Mathf.Sin(phase * Mathf.PI * 2f * (g is Gait.Walk or Gait.Trot ? 2f : 1f));

        /// <summary>How far the snow under a spot lies above or below the horse's own level, m.</summary>
        float Uneven(float x, float z)
        {
            var middle = transform.position;
            var spot = transform.TransformPoint(new Vector3(x, 0f, z));
            float off = MountainShape.Height(spot.x, spot.z) - MountainShape.Height(middle.x, middle.z) - (spot.y - middle.y);
            // On a floor or a deck the bare mountain says nothing about it.
            return Mathf.Abs(off) > 0.35f ? 0f : Mathf.Clamp(off, -0.1f, 0.12f);
        }
    }
}
