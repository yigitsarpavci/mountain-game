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

        float phase, blendBounce, pitch;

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

        /// <summary>How the rider should rise and fall with the back, metres.</summary>
        public float SeatBounce { get; private set; }

        void LateUpdate()
        {
            if (!motor || !motor.Body) return;
            var v = motor.Body.linearVelocity;
            float speed = new Vector2(v.x, v.z).magnitude;
            var gait = HorseMotion.GaitAt(speed);
            bool airborne = !motor.Grounded;
            var stepping = gait == Gait.Halt ? Gait.Walk : gait;
            float stride = StrideLength(stepping);
            float turning = Mathf.InverseLerp(12f, 60f, Mathf.Abs(motor.YawRate));
            // Turning on the spot still takes steps.
            float pace = Mathf.Max(speed, turning * 0.9f);
            phase = Mathf.Repeat(phase + pace / stride * Time.deltaTime, 1f);
            float moving = Mathf.Clamp01(pace / 0.8f);

            float duty = Duty(stepping);
            float lift = stepping == Gait.Walk ? 0.1f : stepping == Gait.Trot ? 0.2f : stepping == Gait.Canter ? 0.26f : 0.32f;
            // The back rises and falls twice a stride walking and trotting, once cantering or galloping.
            float beats = stepping is Gait.Walk or Gait.Trot ? 2f : 1f;
            float depth = stepping == Gait.Walk ? 0.02f : stepping == Gait.Trot ? 0.065f : stepping == Gait.Canter ? 0.09f : 0.11f;
            float wave = Mathf.Sin(phase * Mathf.PI * 2f * beats);
            blendBounce = Mathf.Lerp(blendBounce, depth * moving, 1f - Mathf.Exp(-6f * Time.deltaTime));
            float bounce = wave * blendBounce;
            SeatBounce = bounce;
            // Rocking along its length at the canter and gallop; nose up leaping, down landing.
            float wantedPitch = airborne ? Mathf.Clamp(-v.y * 3.2f, -18f, 14f)
                : stepping >= Gait.Canter ? Mathf.Cos(phase * Mathf.PI * 2f) * (stepping == Gait.Gallop ? 5.5f : 4f) * moving : 0f;
            pitch = Mathf.Lerp(pitch, wantedPitch, 1f - Mathf.Exp(-12f * Time.deltaTime));
            var tilt = Quaternion.Euler(pitch, 0f, 0f);
            var pivot = new Vector3(0f, 1.2f, 0f);
            Vector3 On(Vector3 p) => pivot + tilt * (p - pivot) + Vector3.up * bounce;

            var rump = On(new Vector3(0f, 1.24f, -0.72f));
            var belly = On(new Vector3(0f, 1.11f, -0.05f));
            var chest = On(new Vector3(0f, 1.22f, 0.66f));
            barrel.Shape(rump, belly, chest, Vector3.right);
            if (saddle)
            {
                saddle.localPosition = On(new Vector3(0f, 1.42f, -0.1f));
                saddle.localRotation = tilt;
            }

            // The head nods with the walk and stretches out at the gallop; at rest it looks about.
            float stretch = Mathf.InverseLerp(4f, 10.5f, speed);
            float nod = stepping == Gait.Walk ? Mathf.Sin(phase * Mathf.PI * 4f) * 0.055f * moving : bounce * 0.4f;
            float idle = (1f - moving) * (Mathf.PerlinNoise(Time.time * 0.23f, 3.1f) - 0.5f);
            var withers = On(new Vector3(0f, 1.38f, 0.54f));
            var crest = On(Vector3.Lerp(new Vector3(idle * 0.5f, 1.88f, 0.86f), new Vector3(0f, 1.7f, 1.08f), stretch) + Vector3.up * (nod * 0.5f));
            var poll = On(Vector3.Lerp(new Vector3(idle * 0.85f, 2.1f, 1.1f), new Vector3(0f, 1.74f, 1.5f), stretch) + Vector3.up * nod);
            neck.Shape(withers, crest, poll, Vector3.right);
            var down = Quaternion.Euler(Mathf.Lerp(48f, 20f, stretch) + idle * 18f, idle * 40f, 0f) * Vector3.forward;
            var muzzle = poll + down * 0.54f;
            head.Shape(poll - down * 0.04f, poll + down * 0.24f, muzzle, Vector3.right);
            skull.localPosition = poll;
            skull.localRotation = Quaternion.LookRotation(down, Vector3.up);
            var crestLine = Vector3.up * 0.14f - Vector3.forward * 0.07f;
            mane.Shape(withers + crestLine, crest + crestLine, poll + Vector3.up * 0.08f, Vector3.right);

            // The tail swings, and streams out behind at speed.
            float flow = Mathf.InverseLerp(3f, 10f, speed);
            float sway = Mathf.Sin(Time.time * 2.1f) * 0.08f + Mathf.Sin(phase * Mathf.PI * 2f) * 0.06f * moving;
            var root = On(new Vector3(0f, 1.34f, -0.76f));       // starts inside the rump
            tail.Shape(root, root + new Vector3(sway * 0.4f, Mathf.Lerp(-0.14f, 0.04f, flow), -0.36f - 0.1f * flow),
                       root + new Vector3(sway, Mathf.Lerp(-0.76f, -0.38f, flow), -0.46f - 0.4f * flow), Vector3.right);

            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                float x = i % 2 == 0 ? -0.2f : 0.2f;
                var joint = On(new Vector3(x * 0.95f, front ? 1.1f : 1.14f, front ? 0.5f : -0.58f));
                var path = HoofPath(phase - LandsAt(stepping, i), duty);
                float rest = front ? 0.54f : -0.66f;
                var hoof = new Vector3(x, 0.07f + path.y * lift * moving, rest + path.x * stride * moving * 0.9f);
                if (airborne)
                {
                    // Leaping: forelegs tucked, hind legs trailing.
                    hoof = front ? new Vector3(x, 0.55f, rest + 0.18f) : new Vector3(x, 0.32f, rest - 0.4f);
                    hoof = On(hoof);
                }
                float upper = front ? ForeUpper : HindUpper, lower = front ? ForeLower : HindLower;
                // A fore knee bends forward; a hock points backward.
                var knee = RiderPoser.SolveJoint(joint, hoof, upper, lower, front ? new Vector3(0f, 0f, 1f) : new Vector3(0f, 0f, -1f));
                var foot = knee + (hoof - knee).normalized * lower;
                legs[i].Shape(joint + Vector3.up * 0.1f, knee, foot, Vector3.right);
                hooves[i].localPosition = foot + Vector3.down * 0.025f;
                // The toe tips down as a hoof leaves the ground.
                hooves[i].localRotation = Quaternion.Euler(path.y * 45f * moving, 0f, 0f);
            }
        }
    }
}
