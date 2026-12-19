using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class FallTests
    {
        const float Dt = 0.02f;

        /// <summary>An even slope that falls away toward +z, the way the rider faces.</summary>
        public class Slope : IFallGround
        {
            readonly float grade;
            public readonly Vector3 Up;
            public Slope(float degrees)
            {
                grade = Mathf.Tan(degrees * Mathf.Deg2Rad);
                Up = new Vector3(0f, 1f, grade).normalized;
            }
            public float Height(Vector3 at) => -grade * at.z;
            public void Sample(Vector3 at, out float height, out Vector3 normal)
            {
                height = Height(at);
                normal = Up;
            }
            /// <summary>How far a point stands out from the snow.</summary>
            public float Above(Vector3 p) => (p.y - Height(p)) * Up.y;
        }

        public static FallStart Start(FallCause cause, float speed, int seed = 1, MoveKind kind = MoveKind.Ski) => new()
        {
            Kind = kind, Cause = cause, Frame = Quaternion.identity, Velocity = new Vector3(0f, 0f, speed),
            HitNormal = Vector3.back, HitPoint = new Vector3(0.2f, 1f, 0.5f), Seed = seed,
            Impact = cause == FallCause.HardLanding ? 13f : 0f
        };

        public static RiderFall Begin(in FallStart start, IFallGround ground, float pitched = 0f)
        {
            var pose = RiderPoser.Compute(new PoseInput { Skiing = start.Kind == MoveKind.Ski, Mounted = start.Kind == MoveKind.Horse });
            if (pitched != 0f)
            {
                // Turned about the middle of the body, as a flip leaves it.
                var turn = Quaternion.Euler(pitched, 0f, 0f);
                var pivot = new Vector3(0f, 0.9f, 0f);
                Vector3 T(Vector3 v) => pivot + turn * (v - pivot);
                pose.Hip = T(pose.Hip); pose.Chest = T(pose.Chest); pose.Head = T(pose.Head);
                pose.HipL = T(pose.HipL); pose.HipR = T(pose.HipR); pose.KneeL = T(pose.KneeL); pose.KneeR = T(pose.KneeR);
                pose.FootL = T(pose.FootL); pose.FootR = T(pose.FootR);
                pose.ShoulderL = T(pose.ShoulderL); pose.ShoulderR = T(pose.ShoulderR);
                pose.ElbowL = T(pose.ElbowL); pose.ElbowR = T(pose.ElbowR); pose.HandL = T(pose.HandL); pose.HandR = T(pose.HandR);
            }
            var fall = new RiderFall();
            fall.Begin(pose, start, ground);
            return fall;
        }

        static void AssertSound(in RiderPose p, Slope ground, string when)
        {
            void Bone(Vector3 a, Vector3 b, float length) => Assert.AreEqual(length, Vector3.Distance(a, b), 2e-3f, "bone length " + when);
            Bone(p.Hip, p.Chest, RiderPoser.Torso);
            Bone(p.Chest, p.Head, FallRagdoll.NeckLength);
            Bone(p.HipL, p.KneeL, RiderPoser.Thigh); Bone(p.KneeL, p.FootL, RiderPoser.Shin);
            Bone(p.HipR, p.KneeR, RiderPoser.Thigh); Bone(p.KneeR, p.FootR, RiderPoser.Shin);
            Bone(p.ShoulderL, p.ElbowL, RiderPoser.UpperArm); Bone(p.ElbowL, p.HandL, RiderPoser.ForeArm);
            Bone(p.ShoulderR, p.ElbowR, RiderPoser.UpperArm); Bone(p.ElbowR, p.HandR, RiderPoser.ForeArm);
            foreach (var joint in new[] { p.Hip, p.Chest, p.HipL, p.HipR, p.ShoulderL, p.ShoulderR, p.KneeL, p.KneeR,
                                          p.FootL, p.FootR, p.ElbowL, p.ElbowR, p.HandL, p.HandR })
            {
                Assert.IsFalse(float.IsNaN(joint.x + joint.y + joint.z), "not a number " + when);
                Assert.Greater(ground.Above(joint), 0.025f, "under the snow " + when);
            }
            Assert.Greater(ground.Above(p.Head), 0.12f, "the head never sinks " + when);
        }

        [Test]
        public void EveryFallKeepsItsBonesStaysOnTheSnowAndGetsUp(
            [Values(FallCause.LostBalance, FallCause.CaughtEdge, FallCause.FlipLanding, FallCause.HardLanding, FallCause.HitObstacle)] FallCause cause,
            [Values(0f, 22f, 36f)] float slope)
        {
            var ground = new Slope(slope);
            for (int seed = 1; seed <= 4; seed++)
            {
                var start = Start(cause, cause == FallCause.LostBalance ? 1f : 4f + seed * 5f, seed);
                if (cause == FallCause.FlipLanding) { start.FlipRate = seed % 2 == 0 ? 360f : -360f; start.FlipError = seed % 2 == 0 ? 100f : -100f; }
                var fall = Begin(start, ground, cause == FallCause.FlipLanding ? start.FlipError : 0f);
                var last = fall.Pose(1f);
                int steps = 0;
                while (fall.Active && steps++ < 1600)
                {
                    fall.Step(Dt);
                    last = fall.Pose(1f);
                    AssertSound(last, ground, $"{cause} seed {seed} at {fall.Time:F2}s");
                    if (steps % 7 == 0) AssertSound(fall.Pose(0.5f), ground, "between steps");
                }
                Assert.IsFalse(fall.Active, $"{cause} on {slope} degrees ends");
                Assert.Greater(ground.Above(last.Hip), 0.85f, "up on the feet");
                // Upright means standing out from the SNOW (the get-up ends along the slope normal), so measure the
                // head above the hip along that normal; world-vertical shrinks by cos(slope), which made the
                // old 0.55 m world-y bar fail on 36 degrees for a perfectly standing rider.
                Assert.Greater(Vector3.Dot(last.Head - last.Hip, ground.Up), 0.55f, "upright");
                var feet = (last.FootL + last.FootR) * 0.5f;
                Assert.Less(Vector2.Distance(new Vector2(feet.x, feet.z), new Vector2(fall.Root.x, fall.Root.z)), 0.3f, "standing where the rider counts as being");
            }
        }

        [Test]
        public void KneesAndElbowsOnlyBendTheRightWayAndTheNeckDoesNotFold(
            [Values(FallCause.CaughtEdge, FallCause.HardLanding, FallCause.HitObstacle)] FallCause cause)
        {
            var points = new Vector3[FallRagdoll.Count];
            int checks = 0, wrong = 0;
            float worst = 0f;
            for (int seed = 1; seed <= 8; seed++)
            {
                var fall = Begin(Start(cause, 4f + seed * 2.5f, seed), new Slope(20f));
                for (int n = 0; n < 700 && fall.Active && !fall.GettingUp; n++)
                {
                    fall.Step(Dt);
                    if (fall.GettingUp) break;
                    var p = fall.Pose(1f);
                    FallRagdoll.Read(p, points);
                    FallRagdoll.Frame(points, out var right, out var up, out var forward);
                    void Joint(Vector3 root, Vector3 mid, Vector3 end, Vector3 way)
                    {
                        float bend = Vector3.Dot(Vector3.ProjectOnPlane(mid - root, (end - root).normalized), way);
                        checks++;
                        if (bend < -0.05f) wrong++;
                        worst = Mathf.Min(worst, bend);
                    }
                    Joint(p.HipL, p.KneeL, p.FootL, FallRagdoll.KneeWay((p.FootL - p.HipL).normalized, right, forward));
                    Joint(p.HipR, p.KneeR, p.FootR, FallRagdoll.KneeWay((p.FootR - p.HipR).normalized, right, forward));
                    Joint(p.ShoulderL, p.ElbowL, p.HandL, FallRagdoll.ElbowWay((p.HandL - p.ShoulderL).normalized, right, up, forward));
                    Joint(p.ShoulderR, p.ElbowR, p.HandR, FallRagdoll.ElbowWay((p.HandR - p.ShoulderR).normalized, right, up, forward));
                    Assert.Less(Vector3.Angle(p.Chest - p.Hip, p.Head - p.Chest), 85f, "the neck does not fold");
                }
            }
            Assert.Less(wrong, checks * 0.01f, $"{wrong} of {checks} joints bent the wrong way, worst {worst:F2} m");
            Assert.Greater(worst, -0.16f, "and none far");
        }

        /// <summary>Runs a fall until the body has settled; returns how far along the slope it got.</summary>
        static float Slid(FallStart start, float slope, out RiderFall fall)
        {
            fall = Begin(start, new Slope(slope));
            for (int n = 0; n < 1600 && fall.Active && !fall.GettingUp; n++) fall.Step(Dt);
            return fall.Root.z;
        }

        [Test]
        public void FasterFallsSlideFurther([Values(0f, 20f)] float slope)
        {
            float slow = 0f, quick = 0f, flatOut = 0f;
            for (int seed = 1; seed <= 4; seed++)
            {
                slow += Slid(Start(FallCause.CaughtEdge, 5f, seed), slope, out _);
                quick += Slid(Start(FallCause.CaughtEdge, 12f, seed), slope, out _);
                flatOut += Slid(Start(FallCause.CaughtEdge, 20f, seed), slope, out _);
            }
            Assert.Greater(quick, slow * 1.5f);
            Assert.Greater(flatOut, quick * 1.3f);
        }

        [Test]
        public void SteepSnowCarriesTheBodyMuchFurther()
        {
            float flat = Slid(Start(FallCause.CaughtEdge, 10f, 3), 0f, out var onFlat);
            float steep = Slid(Start(FallCause.CaughtEdge, 10f, 3), 36f, out var onSteep);
            Assert.Greater(steep, flat * 2f);
            Assert.Greater(onSteep.Time, onFlat.Time);
        }

        static Vector3[] Run(FallStart start, float seconds)
        {
            var fall = Begin(start, new Slope(15f));
            var points = new Vector3[FallRagdoll.Count];
            for (float t = 0f; t < seconds; t += Dt) fall.Step(Dt);
            FallRagdoll.Read(fall.Pose(1f), points);
            return points;
        }

        static float Apart(Vector3[] a, Vector3[] b)
        {
            float sum = 0f;
            for (int i = 0; i < a.Length; i++) sum += Vector3.Distance(a[i], b[i]);
            return sum / a.Length;
        }

        [Test]
        public void TheSameStartFallsTheSameAndEveryOtherStartDifferently()
        {
            var start = Start(FallCause.CaughtEdge, 10f, 5);
            Assert.Less(Apart(Run(start, 1f), Run(start, 1f)), 1e-5f, "repeatable");
            var other = start;
            other.Seed = 6;
            Assert.Greater(Apart(Run(start, 1f), Run(other, 1f)), 0.1f, "chance differs");
            Assert.Greater(Apart(Run(start, 1f), Run(Start(FallCause.CaughtEdge, 15f, 5), 1f)), 0.3f, "speed matters");
            Assert.Greater(Apart(Run(start, 1f), Run(Start(FallCause.HitObstacle, 10f, 5), 1f)), 0.5f, "cause matters");
            Assert.Greater(Apart(Run(start, 1f), Run(Start(FallCause.HardLanding, 10f, 5), 1f)), 0.2f, "a collapse is its own");
        }

        [Test]
        public void ATreeStopsTheRiderDeadAndThrowsThemBackButASledgeRiderGoesOn()
        {
            float edge = Slid(Start(FallCause.CaughtEdge, 12f, 2), 0f, out _);
            float tree = Slid(Start(FallCause.HitObstacle, 12f, 2), 0f, out _);
            Assert.Less(tree, 0.5f, "back off the tree, not through it");
            Assert.Greater(edge, 5f);
            float sledge = Slid(Start(FallCause.HitObstacle, 12f, 2, MoveKind.Sled), 0f, out var fall);
            Assert.Greater(sledge, 1.5f, "pitched on over the front");
            Assert.IsTrue(fall.Gear[RiderFall.Mount].Loose);
        }

        [Test]
        public void AGentleSlipKeepsTheSkisOnAndAHardCrashThrowsThemOff()
        {
            var gentle = Begin(Start(FallCause.LostBalance, 1.5f, 4), new Slope(10f));
            for (int n = 0; n < 50; n++) gentle.Step(Dt);
            for (int i = 0; i < RiderFall.Mount; i++) Assert.IsFalse(gentle.Gear[i].Loose, "nothing comes off sitting down");

            var ground = new Slope(15f);
            var hard = Begin(Start(FallCause.HitObstacle, 18f, 4), ground);
            for (int n = 0; n < 250; n++)
            {
                hard.Step(Dt);
                for (int i = 0; i < RiderFall.Mount; i++)
                    if (hard.Gear[i].Loose) Assert.Greater(ground.Above(hard.Gear[i].Position), 0f, "loose gear stays on the snow");
            }
            for (int i = 0; i < RiderFall.Mount; i++) Assert.IsTrue(hard.Gear[i].Loose, "skis and poles are gone");
            Assert.Greater(Vector3.Distance(hard.Gear[RiderFall.SkiLeft].Position, hard.Gear[RiderFall.SkiRight].Position), 0.3f,
                           "each goes its own way");
            Assert.Less(hard.Gear[RiderFall.SkiLeft].Velocity.magnitude, 6f, "and slows down");
        }

        [Test]
        public void ABadFallTakesLongerThanASitDown()
        {
            float Duration(FallStart start)
            {
                var fall = Begin(start, new Slope(0f));
                for (int n = 0; n < 1600 && fall.Active; n++) fall.Step(Dt);
                return fall.Time;
            }
            float sit = Duration(Start(FallCause.LostBalance, 1f, 9)), crash = Duration(Start(FallCause.CaughtEdge, 20f, 9));
            Assert.Greater(crash, sit + 1f);
            Assert.Less(sit, 6f);
        }

        [Test]
        public void GettingUpStartsFromHoweverTheBodyEndedUp()
        {
            var seen = new System.Collections.Generic.HashSet<FallRest>();
            for (int seed = 1; seed <= 40; seed++)
            {
                var start = Start(seed % 3 == 0 ? FallCause.LostBalance : seed % 3 == 1 ? FallCause.CaughtEdge : FallCause.HitObstacle,
                                  seed % 3 == 0 ? 1f : 6f + seed % 7, seed);
                var fall = Begin(start, new Slope(10f));
                var before = fall.Pose(1f);
                for (int n = 0; n < 1600 && !fall.GettingUp; n++)
                {
                    before = fall.Pose(1f);
                    fall.Step(Dt);
                }
                seen.Add(fall.Rest);
                Assert.Less(Vector3.Distance(before.Chest, fall.Pose(1f).Chest), 0.25f, "no jump as getting up begins");
                var earlier = fall.Pose(1f);
                while (fall.Active)
                {
                    fall.Step(Dt);
                    var now = fall.Pose(1f);
                    Assert.Less(Vector3.Distance(earlier.Chest, now.Chest), 0.2f, "rises smoothly");
                    Assert.Less(Vector3.Distance(earlier.Head, now.Head), 0.25f, "head moves smoothly");
                    Assert.Less(Vector3.Distance(earlier.FootL, now.FootL) + Vector3.Distance(earlier.FootR, now.FootR), 0.4f, "no leg jumps");
                    Assert.Less(Vector3.Distance(earlier.HandL, now.HandL) + Vector3.Distance(earlier.HandR, now.HandR), 0.4f, "no arm jumps");
                    earlier = now;
                }
            }
            Assert.GreaterOrEqual(seen.Count, 3, "falls end lying different ways: " + string.Join(",", seen));
        }

        [Test]
        public void BlockingStopsTheSlide()
        {
            var fall = Begin(Start(FallCause.CaughtEdge, 15f), new Slope(0f));
            for (int n = 0; n < 15; n++) fall.Step(Dt);
            fall.Block(Vector3.back * 0.3f);
            float at = fall.Root.z;
            fall.Step(Dt);
            Assert.Less(fall.Ragdoll.Velocity.z, 4f, "the speed into it is gone");
            Assert.Less(fall.Root.z - at, 0.1f, "no longer going into it");
        }

        [Test]
        public void VehicleKnocksAreAllDifferentAndDieAway()
        {
            (float pitch, float roll, float yaw) Knock(Vector3 away, float speed, float side, float chance)
            {
                var jolt = new VehicleJolt();
                jolt.Hit(away, speed, side, chance);
                float pitch = 0f, roll = 0f, yaw = 0f;
                for (int n = 0; n < 150; n++)
                {
                    yaw += jolt.Step(Dt);
                    if (Mathf.Abs(jolt.Pitch) > Mathf.Abs(pitch)) pitch = jolt.Pitch;
                    if (Mathf.Abs(jolt.Roll) > Mathf.Abs(roll)) roll = jolt.Roll;
                }
                Assert.Less(Mathf.Abs(jolt.Pitch) + Mathf.Abs(jolt.Roll), 0.5f, "settles again");
                return (pitch, roll, yaw);
            }
            var head = Knock(Vector3.back, 10f, 0f, 0.5f);
            Assert.Greater(head.pitch, 3f, "the nose digs in");
            var right = Knock(Vector3.back, 10f, 0.6f, 0.5f);
            var left = Knock(Vector3.back, 10f, -0.6f, 0.5f);
            Assert.Greater(right.yaw, 2f);
            Assert.Less(left.yaw, -2f);
            Assert.Greater(Mathf.Abs(Knock(Vector3.left, 10f, 0.6f, 0.5f).roll), Mathf.Abs(head.roll) + 2f, "a side blow rolls it");
            Assert.Greater(Knock(Vector3.back, 16f, 0f, 0.5f).pitch, Knock(Vector3.back, 5f, 0f, 0.5f).pitch);
        }

        [Test]
        public void DeepPowder_BuriesBodySlightlyAndSlowsSlideFasterThanHardpack()
        {
            var slope = new Slope(12f);
            var hard = Begin(Start(FallCause.CaughtEdge, 14f, seed: 3), slope);
            hard.PowderOverride = _ => 0f;

            var powder = Begin(Start(FallCause.CaughtEdge, 14f, seed: 3), slope);
            powder.PowderOverride = _ => 1f;

            float minHardHip = float.MaxValue, minPowderHip = float.MaxValue, minPowderHead = float.MaxValue;
            for (int n = 0; n < 600 && (hard.Active || powder.Active); n++)
            {
                if (hard.Active && !hard.GettingUp)
                {
                    hard.Step(Dt);
                    minHardHip = Mathf.Min(minHardHip, slope.Above(hard.Pose(1f).Hip));
                }
                if (powder.Active && !powder.GettingUp)
                {
                    powder.Step(Dt);
                    var p = powder.Pose(1f);
                    minPowderHip = Mathf.Min(minPowderHip, slope.Above(p.Hip));
                    minPowderHead = Mathf.Min(minPowderHead, slope.Above(p.Head));
                }
            }

            Assert.Less(minPowderHip, minHardHip - 0.04f, "Deep powder should bury hips deeper into the snow");
            Assert.Greater(minPowderHead, 0.06f, "Head stays clear above the powder surface");
            Assert.Less(powder.Root.z, hard.Root.z * 0.85f, "Deep powder drag should stop the tumble shorter than hardpack");

            // Rising out of powder still finishes cleanly on the feet.
            int guard = 0;
            while (powder.Active && guard++ < 600) powder.Step(Dt);
            Assert.IsFalse(powder.Active, "Rider still gets up cleanly out of deep powder");
            Assert.Greater(slope.Above(powder.Pose(1f).Hip), 0.85f, "Stands back up on the surface");
        }
    }
}
