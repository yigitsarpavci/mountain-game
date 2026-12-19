using UnityEngine;

namespace Mountain
{
    /// <summary>What a falling body lands on. Asked about a point in the world.</summary>
    public interface IFallGround
    {
        /// <summary>The height of the snow under (or over) a point, and which way it faces there.</summary>
        void Sample(Vector3 at, out float height, out Vector3 normal);
    }

    /// <summary>A part of the body striking the snow: where, how hard (m/s) and which joint.</summary>
    public struct FallImpact
    {
        public Vector3 Point;
        public float Speed;
        public int Joint;
    }

    /// <summary>
    /// A small position-based ragdoll: fifteen points held apart by bones of fixed length,
    /// with knees and elbows that only bend the right way, falling, hitting the snow and
    /// sliding on it. No scene needed, the same start always gives the same fall, and nothing
    /// is allocated once it exists.
    /// </summary>
    public class FallRagdoll
    {
        public const int Hip = 0, Chest = 1, Head = 2, ShoulderL = 3, ShoulderR = 4, ElbowL = 5, ElbowR = 6,
                         HandL = 7, HandR = 8, HipL = 9, HipR = 10, KneeL = 11, KneeR = 12, FootL = 13, FootR = 14;
        public const int Count = 15;

        const int Substeps = 4, Iterations = 7, MostImpacts = 6;
        const float Gravity = 9.81f, Bounce = 0.1f, BouncesFrom = 2.2f, MostSpeed = 40f;
        /// <summary>How fast a part may move against the rest of the body, m/s: past this a limb whips round like a broken one.</summary>
        const float MostFlail = 6.5f;
        public const float DigInAfter = 1.4f;      // s of sliding before the body manages to dig in

        static readonly float[] Mass = { 12f, 16f, 5f, 5f, 5f, 2.5f, 2.5f, 1.6f, 1.6f, 7f, 7f, 5f, 5f, 4.6f, 4.6f };
        /// <summary>How thick the body is round each point, m: the point never comes nearer the snow.</summary>
        public static readonly float[] Radius = { 0.13f, 0.15f, 0.16f, 0.1f, 0.1f, 0.065f, 0.065f, 0.05f, 0.05f, 0.11f, 0.11f, 0.075f, 0.075f, 0.09f, 0.09f };
        // Sliding friction on snow: smooth jacket/pelvis carry momentum while gloves and knees catch and induce rolls.
        static readonly float[] Friction = { 0.54f, 0.54f, 0.48f, 0.58f, 0.58f, 0.68f, 0.68f, 0.78f, 0.78f, 0.56f, 0.56f, 0.72f, 0.72f, 0.56f, 0.56f };
        // Internal damping scale per joint: distal limbs flop more freely, but not so freely that constraint energy launches the body (below ~0.7 a tree hit could pop the rider 3 m up).
        static readonly float[] LimbDamp = { 1f, 1f, 0.9f, 0.95f, 0.95f, 0.8f, 0.8f, 0.8f, 0.8f, 0.95f, 0.95f, 0.8f, 0.8f, 0.8f, 0.8f };
        // Maximum burial depth into waist-deep powder (powder = 1): trunk and limbs sink noticeably while the head stays clear.
        static readonly float[] PowderSink = { 0.14f, 0.14f, 0.045f, 0.12f, 0.12f, 0.11f, 0.11f, 0.10f, 0.10f, 0.14f, 0.14f, 0.12f, 0.12f, 0.12f, 0.12f };

        public const float NeckLength = 0.206f, ShoulderOut = 0.2354f, HipOut = 0.12f;

        readonly struct Link
        {
            public readonly int A, B;
            public readonly float Min, Max;
            public Link(int a, int b, float min, float max) { A = a; B = b; Min = min; Max = max; }
            public Link(int a, int b, float length) : this(a, b, length, length) { }
        }

        static readonly Link[] Links =
        {
            // The trunk.
            new(Hip, Chest, RiderPoser.Torso), new(Chest, ShoulderL, ShoulderOut), new(Chest, ShoulderR, ShoulderOut),
            new(ShoulderL, ShoulderR, 0.46f), new(Hip, ShoulderL, 0.523f), new(Hip, ShoulderR, 0.523f),
            new(Hip, HipL, HipOut), new(Hip, HipR, HipOut), new(HipL, HipR, HipOut * 2f),
            new(HipL, Chest, 0.534f), new(HipR, Chest, 0.534f),
            new(ShoulderL, HipL, 0.47f, 0.51f), new(ShoulderR, HipR, 0.47f, 0.51f),     // the waist twists only so far
            // The neck bends, but the head never folds back onto the shoulders.
            new(Chest, Head, NeckLength), new(Hip, Head, 0.645f, 0.726f),
            new(Head, ShoulderL, 0.25f, 0.34f), new(Head, ShoulderR, 0.25f, 0.34f),
            // Arms and legs, and how far they fold.
            new(ShoulderL, ElbowL, RiderPoser.UpperArm), new(ElbowL, HandL, RiderPoser.ForeArm),
            new(ShoulderR, ElbowR, RiderPoser.UpperArm), new(ElbowR, HandR, RiderPoser.ForeArm),
            new(ShoulderL, HandL, 0.2f, 0.612f), new(ShoulderR, HandR, 0.2f, 0.612f),
            new(HipL, KneeL, RiderPoser.Thigh), new(KneeL, FootL, RiderPoser.Shin),
            new(HipR, KneeR, RiderPoser.Thigh), new(KneeR, FootR, RiderPoser.Shin),
            new(HipL, FootL, 0.36f, 0.89f), new(HipR, FootR, 0.36f, 0.89f),
            // Parts that cannot pass through each other.
            new(KneeL, KneeR, 0.16f, 0.65f), new(FootL, FootR, 0.18f, 9f), new(Chest, KneeL, 0.3f, 9f), new(Chest, KneeR, 0.3f, 9f),
            new(Chest, HandL, 0.2f, 9f), new(Chest, HandR, 0.2f, 9f), new(Chest, ElbowL, 0.22f, 9f), new(Chest, ElbowR, 0.22f, 9f),
            new(Hip, ElbowL, 0.22f, 9f), new(Hip, ElbowR, 0.22f, 9f),
            new(Head, HandL, 0.18f, 9f), new(Head, HandR, 0.18f, 9f), new(Head, KneeL, 0.24f, 9f), new(Head, KneeR, 0.24f, 9f),
            new(Chest, FootL, 0.34f, 9f), new(Chest, FootR, 0.34f, 9f)
        };

        // Positions are kept from where the fall began: far from the world's middle, floats are too coarse.
        readonly Vector3[] pos = new Vector3[Count], prev = new Vector3[Count], before = new Vector3[Count];
        readonly Vector3[] groundAt = new Vector3[Count], groundUp = new Vector3[Count], incoming = new Vector3[Count];
        readonly Vector3[] drawn = new Vector3[Count];
        readonly float[] pushed = new float[Count], quiet = new float[Count];
        readonly FallImpact[] impacts = new FallImpact[MostImpacts];
        IFallGround ground;
        Vector3 origin;

        /// <summary>0 limp .. 1 holding itself together, curled a little as someone awake does.</summary>
        public float Tone { get; set; }
        /// <summary>When true, samples MountainShape.Powder to bury and cushion tumbles in deep powder.</summary>
        public bool UseMountainPowder { get => useMountainPowder ?? Application.isPlaying; set => useMountainPowder = value; }
        bool? useMountainPowder;   // unset: decided when first read (never in a constructor, which Unity forbids)
        /// <summary>Optional deterministic powder sampler (0..1) for tests; overrides MountainShape.Powder when set.</summary>
        public System.Func<Vector3, float> PowderOverride { get; set; }
        /// <summary>Current snow powder depth under the tumbling body, 0..1.</summary>
        public float PowderDepth { get; private set; }
        public float Time { get; private set; }
        /// <summary>The whole body's speed, m/s.</summary>
        public Vector3 Velocity { get; private set; }
        /// <summary>The average speed of the points, which also counts flailing and rolling.</summary>
        public float Restless { get; private set; }
        /// <summary>How many points are on the snow.</summary>
        public int Contacts { get; private set; }
        public int ImpactCount { get; private set; }
        public FallImpact Impact(int i) => impacts[i];

        public Vector3 Joint(int i) => pos[i] + origin;
        public Vector3 JointVelocity(int i) => (pos[i] - prev[i]) * (Substeps / lastStep);
        float lastStep = 0.02f;

        public static void Read(in RiderPose p, Vector3[] into)
        {
            into[Hip] = p.Hip; into[Chest] = p.Chest; into[Head] = p.Head;
            into[ShoulderL] = p.ShoulderL; into[ShoulderR] = p.ShoulderR; into[ElbowL] = p.ElbowL; into[ElbowR] = p.ElbowR;
            into[HandL] = p.HandL; into[HandR] = p.HandR; into[HipL] = p.HipL; into[HipR] = p.HipR;
            into[KneeL] = p.KneeL; into[KneeR] = p.KneeR; into[FootL] = p.FootL; into[FootR] = p.FootR;
        }

        /// <summary>Turns the points into a pose anyone can draw: which way the hips, chest and face point.</summary>
        public static RiderPose Write(Vector3[] j)
        {
            var p = new RiderPose
            {
                Free = true,
                Hip = j[Hip], Chest = j[Chest], Head = j[Head],
                ShoulderL = j[ShoulderL], ShoulderR = j[ShoulderR], ElbowL = j[ElbowL], ElbowR = j[ElbowR],
                HandL = j[HandL], HandR = j[HandR], HipL = j[HipL], HipR = j[HipR],
                KneeL = j[KneeL], KneeR = j[KneeR], FootL = j[FootL], FootR = j[FootR]
            };
            var spine = (j[Chest] - j[Hip]).normalized;
            p.PelvisFacing = Facing(j[HipR] - j[HipL], spine);
            p.ChestFacing = Facing(j[ShoulderR] - j[ShoulderL], spine);
            var neck = (j[Head] - j[Chest]).normalized;
            var face = Vector3.ProjectOnPlane(p.ChestFacing * Vector3.forward, neck);
            p.Gaze = face.sqrMagnitude > 1e-4f ? face.normalized : p.ChestFacing * Vector3.forward;
            p.KneeHint = p.PelvisFacing * Vector3.forward;
            p.PoleTipL = j[HandL];
            p.PoleTipR = j[HandR];
            return p;
        }

        static Quaternion Facing(Vector3 right, Vector3 up)
        {
            var forward = Vector3.Cross(right, up);
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.Cross(Vector3.right, up);
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
            return Quaternion.LookRotation(forward.normalized, up);
        }

        /// <summary>
        /// Starts a fall from a pose in the world, each point already moving at its own speed.
        /// </summary>
        public void Begin(Vector3 at, Vector3[] joints, Vector3[] velocities, float tone, IFallGround snow)
        {
            ground = snow;
            origin = at;
            Tone = tone;
            Time = 0f;
            PowderDepth = 0f;
            ImpactCount = Contacts = 0;
            lastStep = 0.02f;
            for (int i = 0; i < Count; i++)
            {
                pos[i] = prev[i] = joints[i] - origin;
                quiet[i] = 0f;
            }
            Sample();
            // The pose it starts from is settled into the ragdoll's own shape without any of
            // that turning into speed, and lifted clear of the snow.
            for (int n = 0; n < 12; n++) { Bones(); Limits(); }
            float sunk = 0f;
            for (int i = 0; i < Count; i++) sunk = Mathf.Max(sunk, Radius[i] - Above(i, pos[i]));
            float h = lastStep / Substeps;
            var mean = Vector3.zero;
            float total = 0f;
            for (int i = 0; i < Count; i++)
            {
                pos[i].y += sunk;
                prev[i] = pos[i] - velocities[i] * h;
                before[i] = pos[i];
                mean += velocities[i] * Mass[i];
                total += Mass[i];
            }
            Velocity = mean / total;
            Restless = Velocity.magnitude;
        }

        /// <summary>Height of a point above its patch of snow, straight out from the slope.</summary>
        float Above(int i, Vector3 p) => Vector3.Dot(p - groundAt[i], groundUp[i]);

        float SamplePowder(Vector3 world)
        {
            if (PowderOverride != null) return Mathf.Clamp01(PowderOverride(world));
            return UseMountainPowder ? Mathf.Clamp01(MountainShape.Powder(world.x, world.z)) : 0f;
        }

        float SinkAmount(int i)
        {
            if (PowderDepth <= 1e-4f) return 0f;
            float settle = Mathf.Clamp01(0.45f + 0.55f * (1f - Mathf.Clamp01(Velocity.magnitude / 11f)));
            return PowderDepth * PowderSink[i] * settle;
        }

        void Sample()
        {
            for (int i = 0; i < Count; i++)
            {
                var world = pos[i] + origin;
                ground.Sample(world, out float height, out var normal);
                groundAt[i] = new Vector3(world.x, height, world.z) - origin;
                groundUp[i] = normal.y > 0.2f ? normal : Vector3.up;
            }
            PowderDepth = SamplePowder((pos[Hip] + pos[Chest]) * 0.5f + origin);
        }

        public void Step(float dt)
        {
            if (dt <= 1e-5f) return;
            ImpactCount = 0;
            for (int i = 0; i < Count; i++) before[i] = pos[i];
            Sample();
            float h = dt / Substeps, previous = lastStep / Substeps;
            lastStep = dt;
            // Muscles damp the flailing; the longer it slides, the better the heels and elbows dig in.
            float digging = Mathf.Max(0f, Time - DigInAfter);
            float inner = 1.5f + 2.4f * Tone + digging * 0.5f;
            int contacts = 0;
            for (int s = 0; s < Substeps; s++)
            {
                var mean = Vector3.zero;
                float total = 0f;
                for (int i = 0; i < Count; i++)
                {
                    var v = (pos[i] - prev[i]) / previous;
                    incoming[i] = v;
                    mean += v * Mass[i];
                    total += Mass[i];
                }
                mean /= total;
                previous = h;
                for (int i = 0; i < Count; i++)
                {
                    float limbFactor = Mathf.Lerp(LimbDamp[i], 1f, Mathf.Clamp01(Tone * 0.7f + digging * 0.45f));
                    var own = incoming[i] - mean;
                    float flail = own.magnitude;
                    if (flail > MostFlail) own *= Mathf.Lerp(1f, MostFlail / flail, 0.35f);
                    var v = mean + own * Mathf.Max(0f, 1f - inner * limbFactor * h);
                    v *= 1f - 0.04f * h;                    // the air
                    v.y -= Gravity * h;
                    if (v.sqrMagnitude > MostSpeed * MostSpeed) v = v.normalized * MostSpeed;
                    incoming[i] = v;
                    prev[i] = pos[i];
                    pos[i] += v * h;
                    pushed[i] = 0f;
                }
                Muscles();
                for (int n = 0; n < Iterations; n++)
                {
                    Bones();
                    Limits();
                    Collide();
                }
                contacts = 0;
                for (int i = 0; i < Count; i++)
                {
                    quiet[i] -= h;
                    if (pushed[i] <= 0f) continue;
                    contacts++;
                    Rub(i, h, digging);
                }
            }
            Time += dt;
            Contacts = contacts;
            var all = Vector3.zero;
            float mass = 0f, restless = 0f;
            for (int i = 0; i < Count; i++)
            {
                // A last guard: a point that ever stops being a number goes back where it was.
                if (!(pos[i].sqrMagnitude < 1e10f)) pos[i] = prev[i] = before[i];
                var moved = (pos[i] - before[i]) / dt;
                all += moved * Mass[i];
                restless += moved.magnitude * Mass[i];
                mass += Mass[i];
            }
            Velocity = all / mass;
            Restless = restless / mass;
        }

        /// <summary>What happens where a point meets the snow: a little bounce, momentum-carrying slide, and soft powder drag.</summary>
        void Rub(int i, float h, float digging)
        {
            var up = groundUp[i];
            float into = Vector3.Dot(incoming[i], up);
            var v = (pos[i] - prev[i]) / h;
            float rising = Vector3.Dot(v, up);
            var along = v - up * rising;
            float bounce = Bounce * (1f - 0.85f * PowderDepth);
            float outward = into < -BouncesFrom ? -into * bounce : Mathf.Clamp(rising, 0f, 0.4f);
            if (into < -BouncesFrom && quiet[i] <= 0f)
            {
                quiet[i] = 0.25f;
                Note(pos[i] + origin - up * Radius[i], -into, i);
            }
            // The harder it is pressed on the snow, the more the snow takes from the slide;
            // deep powder cushions bounce and ploughs strongly against sliding momentum.
            float press = Mathf.Max(pushed[i] / h, into < -BouncesFrom ? -into * 0.5f : 0f);
            float loss = (Friction[i] + digging * 0.32f + PowderDepth * 0.22f) * press;
            float speed = along.magnitude;
            along = speed <= loss ? Vector3.zero : along * ((speed - loss) / speed);
            along *= Mathf.Max(0f, 1f - (0.42f + PowderDepth * 2.4f) * h);      // snow ploughed up ahead of it
            prev[i] = pos[i] - (along + up * outward) * h;
        }

        void Note(Vector3 point, float speed, int joint)
        {
            int at = ImpactCount;
            if (at >= MostImpacts)
            {
                at = 0;
                for (int k = 1; k < MostImpacts; k++) if (impacts[k].Speed < impacts[at].Speed) at = k;
                if (impacts[at].Speed >= speed) return;
            }
            else ImpactCount++;
            impacts[at] = new FallImpact { Point = point, Speed = speed, Joint = joint };
        }

        void Collide()
        {
            for (int i = 0; i < Count; i++)
            {
                float sunk = (Radius[i] - SinkAmount(i)) - Above(i, pos[i]);
                if (sunk <= 0f) continue;
                pos[i] += groundUp[i] * sunk;
                pushed[i] += sunk;
            }
        }

        void Bones()
        {
            for (int k = 0; k < Links.Length; k++)
            {
                var link = Links[k];
                var between = pos[link.B] - pos[link.A];
                float length = between.magnitude;
                float wanted = Mathf.Clamp(length, link.Min, link.Max);
                if (length < 1e-5f || Mathf.Abs(wanted - length) < 1e-6f) continue;
                float a = 1f / Mass[link.A], b = 1f / Mass[link.B];
                var move = between * ((length - wanted) / (length * (a + b)));
                pos[link.A] += move * a;
                pos[link.B] -= move * b;
            }
        }

        /// <summary>Which way the trunk's right and front are, and up along the spine.</summary>
        public static void Frame(Vector3[] j, out Vector3 right, out Vector3 up, out Vector3 forward)
        {
            up = (j[Chest] - j[Hip]).normalized;
            var across = j[HipR] - j[HipL] + (j[ShoulderR] - j[ShoulderL]);
            forward = Vector3.Cross(across, up);
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            right = Vector3.Cross(up, forward);
        }

        /// <summary>Which way a knee has to point for a leg lying along a direction.</summary>
        public static Vector3 KneeWay(Vector3 along, Vector3 right, Vector3 forward)
        {
            var way = Vector3.Cross(along, right) + forward * Mathf.Abs(Vector3.Dot(along, right));
            return Vector3.ProjectOnPlane(way, along).normalized;
        }

        /// <summary>Which way an elbow has to point for an arm lying along a direction.</summary>
        public static Vector3 ElbowWay(Vector3 along, Vector3 right, Vector3 up, Vector3 forward)
        {
            var way = Vector3.Cross(right, along) - (forward + up) * (0.7f * Mathf.Abs(Vector3.Dot(along, right)));
            return Vector3.ProjectOnPlane(way, along).normalized;
        }

        void Limits()
        {
            Frame(pos, out var right, out var up, out var forward);
            Hinge(HipL, KneeL, FootL, KneeWay((pos[FootL] - pos[HipL]).normalized, right, forward), 0.03f);
            Hinge(HipR, KneeR, FootR, KneeWay((pos[FootR] - pos[HipR]).normalized, right, forward), 0.03f);
            Hinge(ShoulderL, ElbowL, HandL, ElbowWay((pos[HandL] - pos[ShoulderL]).normalized, right, up, forward), 0.015f);
            Hinge(ShoulderR, ElbowR, HandR, ElbowWay((pos[HandR] - pos[ShoulderR]).normalized, right, up, forward), 0.015f);
            // Hips: a thigh swings far forward, little backward, and not far sideways or across.
            for (int side = 0; side < 2; side++)
            {
                int root = side == 0 ? HipL : HipR, knee = side == 0 ? KneeL : KneeR;
                var outward = side == 0 ? -right : right;
                Cone(root, knee, forward, -0.24f);
                Cone(root, knee, -up, -0.45f);
                Cone(root, knee, -outward, -0.62f);
                Cone(root, knee, outward, -0.26f);
            }
            Cone(ShoulderL, ElbowL, forward, -0.5f);
            Cone(ShoulderR, ElbowR, forward, -0.5f);
            Cone(ShoulderL, ElbowL, -right, -0.3f);
            Cone(ShoulderR, ElbowR, right, -0.3f);
            // The head nods and tips, but never lies on a shoulder blade.
            Cone(Chest, Head, up, 0.62f);
            Cone(Chest, Head, forward, -0.38f);
        }

        /// <summary>Keeps the middle of a limb on its proper side of the line from end to end.</summary>
        void Hinge(int root, int mid, int end, Vector3 way, float least)
        {
            var along = (pos[end] - pos[root]).normalized;
            float bend = Vector3.Dot(Vector3.ProjectOnPlane(pos[mid] - pos[root], along), way);
            if (bend >= least) return;
            var fix = way * (least - bend);
            pos[mid] += fix * 0.6f;
            pos[root] -= fix * 0.2f;
            pos[end] -= fix * 0.3f;
        }

        /// <summary>The bone from root to end keeps at least this much along an axis (-1..1).</summary>
        void Cone(int root, int end, Vector3 axis, float least)
        {
            var bone = pos[end] - pos[root];
            float length = bone.magnitude;
            if (length < 1e-4f) return;
            float along = Vector3.Dot(bone, axis) / length;
            if (along >= least) return;
            var fix = axis * ((least - along) * length * 0.5f);
            float a = 1f / Mass[root], b = 1f / Mass[end];
            pos[end] += fix * (b / (a + b));
            pos[root] -= fix * (a / (a + b));
        }

        /// <summary>Someone awake keeps their knees and elbows bent instead of flopping straight.</summary>
        void Muscles()
        {
            if (Tone <= 0f) return;
            Ease(HipL, FootL, 0.72f); Ease(HipR, FootR, 0.72f);
            Ease(ShoulderL, HandL, 0.44f); Ease(ShoulderR, HandR, 0.44f);
            Ease(Chest, HandL, 0.38f); Ease(Chest, HandR, 0.38f);
            Ease(Chest, KneeL, 0.72f); Ease(Chest, KneeR, 0.72f);
        }

        void Ease(int a, int b, float length)
        {
            var between = pos[b] - pos[a];
            float now = between.magnitude;
            if (now < 1e-4f) return;
            float ia = 1f / Mass[a], ib = 1f / Mass[b];
            var move = between * ((now - length) / (now * (ia + ib)) * 0.012f * Tone);
            pos[a] += move * ia;
            pos[b] -= move * ib;
        }

        /// <summary>Something solid pushed the whole body by this much: it moves, and stops going that way.</summary>
        public void Block(Vector3 push)
        {
            var away = push.normalized;
            float hardest = 0f;
            for (int i = 0; i < Count; i++)
            {
                var step = pos[i] - prev[i];
                float against = Vector3.Dot(step, away);
                if (against < 0f)
                {
                    hardest = Mathf.Max(hardest, -against * Substeps / lastStep);
                    step -= away * (against * 1.2f);        // a little comes back
                }
                pos[i] += push;
                before[i] += push;
                prev[i] = pos[i] - step;
            }
            if (hardest > 3f) Note(Joint(Chest), hardest, Chest);
        }

        /// <summary>The pose between the last two steps (alpha 0..1), with every bone its true length.</summary>
        public RiderPose Pose(float alpha)
        {
            for (int i = 0; i < Count; i++) drawn[i] = Vector3.Lerp(before[i], pos[i], alpha);
            for (int n = 0; n < Count; n++) Rectify(drawn, n, groundAt[Order[n]], groundUp[Order[n]], SinkAmount(Order[n]));
            for (int i = 0; i < Count; i++) drawn[i] += origin;
            return Write(drawn);
        }

        // Each point hangs from one before it in the list below, at a fixed distance.
        static readonly int[] Parent = { -1, Hip, Chest, Chest, Chest, ShoulderL, ShoulderR, ElbowL, ElbowR, Hip, Hip, HipL, HipR, KneeL, KneeR };
        static readonly float[] Bone =
        {
            0f, RiderPoser.Torso, NeckLength, ShoulderOut, ShoulderOut, RiderPoser.UpperArm, RiderPoser.UpperArm,
            RiderPoser.ForeArm, RiderPoser.ForeArm, HipOut, HipOut, RiderPoser.Thigh, RiderPoser.Thigh, RiderPoser.Shin, RiderPoser.Shin
        };
        // The order they are put right in: every parent before its children.
        static readonly int[] Order = { Hip, Chest, Head, ShoulderL, ShoulderR, HipL, HipR, ElbowL, ElbowR, KneeL, KneeR, HandL, HandR, FootL, FootR };

        /// <summary>
        /// Gives one bone (the n-th in parent-first order) its exact length. If its far end
        /// would be in the snow, the bone swings up out of it instead of shortening.
        /// </summary>
        static void Rectify(Vector3[] j, int n, Vector3 snow, Vector3 up, float sink = 0f)
        {
            int i = Order[n];
            float clear = Radius[i] * 0.85f - sink;
            if (Parent[i] < 0)
            {
                float low = clear - Vector3.Dot(j[i] - snow, up);
                if (low > 0f) j[i] += up * low;
                return;
            }
            var root = j[Parent[i]];
            var way = j[i] - root;
            way = way.sqrMagnitude > 1e-8f ? way.normalized : Vector3.up;
            float least = Mathf.Min(1f, (clear - Vector3.Dot(root - snow, up)) / Bone[i]);
            float rise = Vector3.Dot(way, up);
            if (rise < least)
            {
                var flat = way - up * rise;
                flat = flat.sqrMagnitude > 1e-8f ? flat.normalized : Vector3.Cross(up, Vector3.right).normalized;
                way = flat * Mathf.Sqrt(Mathf.Max(0f, 1f - least * least)) + up * least;
            }
            j[i] = root + way * Bone[i];
        }

        /// <summary>Rectifies a whole set of points over one flat patch of snow.</summary>
        public static void Rectify(Vector3[] j, Vector3 snow, Vector3 up, float powder = 0f)
        {
            for (int n = 0; n < Count; n++) Rectify(j, n, snow, up, powder * PowderSink[Order[n]]);
        }
    }
}
