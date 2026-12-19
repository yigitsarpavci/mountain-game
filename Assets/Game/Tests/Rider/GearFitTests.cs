using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>
    /// kirpma: fit and clipping guards. A walk, a climb and a shouldered-skis walk are sampled through
    /// the whole cycle and the legs are checked against the jacket shell (synthetic rig, same builder
    /// as the game), so the hem never sits inside a thigh or a knee.
    /// </summary>
    public class GearFitTests
    {
        const float ThighRadius = 0.072f;   // the synthetic trousers' own radius
        const float CalfRadius = 0.058f;

        static LooseClothBuilder.Landmarks Marks()
        {
            var lm = LooseClothBuilder.Landmarks.Default();
            lm.pelvisIdx = 0; lm.spine1Idx = 1; lm.spine3Idx = 2; lm.neckIdx = 3;
            lm.thighLIdx = 4; lm.thighRIdx = 5; lm.calfLIdx = 6; lm.calfRIdx = 7;
            return lm;
        }

        static Mesh SyntheticBody()
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var sub = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };
            void Cyl(int si, Vector3 bot, Vector3 top, float radius, int rings, int sides, int lo, int hi)
            {
                int start = verts.Count;
                for (int r = 0; r < rings; r++)
                {
                    float t = r / (rings - 1f);
                    var c = Vector3.Lerp(bot, top, t);
                    for (int s = 0; s < sides; s++)
                    {
                        float a = s * Mathf.PI * 2f / sides;
                        var n = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                        verts.Add(c + n * radius); norms.Add(n); uvs.Add(new Vector2(s / (float)sides, 0.1f + 0.8f * t));
                        weights.Add(new BoneWeight { boneIndex0 = t < 0.5f ? lo : hi, weight0 = 1f });
                    }
                }
                for (int r = 0; r < rings - 1; r++)
                for (int s = 0; s < sides; s++)
                {
                    int n = (s + 1) % sides;
                    int a0 = start + r * sides + s, b0 = start + r * sides + n, a1 = a0 + sides, b1 = b0 + sides;
                    sub[si].Add(a0); sub[si].Add(a1); sub[si].Add(b0); sub[si].Add(b0); sub[si].Add(a1); sub[si].Add(b1);
                }
            }
            Cyl(0, new Vector3(0f, 1.48f, -0.025f), new Vector3(0f, 1.72f, -0.025f), 0.08f, 4, 8, 3, 3);
            Cyl(1, new Vector3(0f, 0.89f, -0.025f), new Vector3(0f, 1.45f, -0.025f), 0.185f, 8, 12, 0, 2);
            Cyl(2, new Vector3(-0.105f, 0.24f, -0.055f), new Vector3(-0.105f, 0.94f, -0.025f), ThighRadius, 8, 10, 6, 4);
            Cyl(2, new Vector3(0.105f, 0.24f, -0.055f), new Vector3(0.105f, 0.94f, -0.025f), ThighRadius, 8, 10, 7, 5);
            Cyl(3, new Vector3(0f, 1.32f, -0.025f), new Vector3(0f, 1.46f, -0.025f), 0.15f, 3, 12, 2, 2);
            Cyl(4, new Vector3(-0.105f, 0.195f, -0.075f), new Vector3(-0.105f, 0.24f, -0.055f), 0.075f, 3, 10, 6, 6);
            Cyl(4, new Vector3(0.105f, 0.195f, -0.075f), new Vector3(0.105f, 0.24f, -0.055f), 0.075f, 3, 10, 7, 7);
            var mesh = new Mesh { name = "GearFitSynthetic" };
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs);
            mesh.boneWeights = weights.ToArray();
            var binds = new Matrix4x4[8];
            for (int i = 0; i < 8; i++) binds[i] = Matrix4x4.identity;
            mesh.bindposes = binds;
            mesh.subMeshCount = 5;
            for (int s = 0; s < 5; s++) mesh.SetTriangles(sub[s], s);
            mesh.RecalculateBounds();
            return mesh;
        }

        static float SegDist(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return Vector3.Distance(p, a + ab * t);
        }

        /// <summary>The jacket vertices skinned to the pose: pelvis/spine move with the hips, thighs swing about their hips.</summary>
        static Vector3[] Skin(Mesh shell, in RiderPose pose, in LooseClothBuilder.Landmarks lm)
        {
            var restL = lm.thighL;
            var restR = new Vector3(-lm.thighL.x, lm.thighL.y, lm.thighL.z);
            var restHip = (restL + restR) * 0.5f;
            var mats = new Matrix4x4[8];
            var pelvis = Matrix4x4.Translate(pose.Hip - restHip);
            var lean = Quaternion.FromToRotation(Vector3.up, (pose.Chest - pose.Hip).normalized);
            var spine = Matrix4x4.Translate(pose.Hip) * Matrix4x4.Rotate(lean) * Matrix4x4.Translate(-restHip);
            mats[0] = pelvis; mats[1] = spine; mats[2] = spine; mats[3] = spine;
            Matrix4x4 Thigh(Vector3 rest, Vector3 hip, Vector3 knee) =>
                Matrix4x4.Translate(hip) * Matrix4x4.Rotate(Quaternion.FromToRotation(Vector3.down, (knee - hip).normalized)) * Matrix4x4.Translate(-rest);
            mats[4] = Thigh(restL, pose.HipL, pose.KneeL);
            mats[5] = Thigh(restR, pose.HipR, pose.KneeR);
            mats[6] = mats[4]; mats[7] = mats[5];

            var v = shell.vertices;
            var w = shell.boneWeights;
            var res = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var bw = w[i];
                var p = Vector3.zero;
                float sum = 0f;
                void Add(int b, float wt) { if (wt <= 0f) return; p += wt * (Vector3)mats[b].MultiplyPoint3x4(v[i]); sum += wt; }
                Add(bw.boneIndex0, bw.weight0); Add(bw.boneIndex1, bw.weight1);
                Add(bw.boneIndex2, bw.weight2); Add(bw.boneIndex3, bw.weight3);
                res[i] = sum > 0f ? p / sum : v[i];
            }
            return res;
        }

        static IEnumerable<PoseInput> Gaits()
        {
            for (int k = 0; k < 24; k++)
            {
                float ph = k / 24f * Mathf.PI * 2f;
                yield return new PoseInput { Walk = 1f, WalkPhase = ph };
                yield return new PoseInput { Walk = 1f, WalkPhase = ph, SkiBoots = 1f };
                yield return new PoseInput { Walk = 1f, WalkPhase = ph, SkiBoots = 1f, ShoulderCarry = 1f };
                yield return new PoseInput { Walk = 1f, WalkPhase = ph, Climb = 1f };
            }
        }

        [Test]
        public void TheShinStaysInTheBootInEveryPose()
        {
            const float tau = Mathf.PI * 2f;
            var poses = new (string name, System.Func<float, PoseInput> at, int under)[]      // under: 0 nothing, 1 skis, 2 a board
            {
                ("stand", t => new PoseInput { SkiBoots = 1f }, 0),
                ("walk", t => new PoseInput { Walk = 0.95f, WalkPhase = t * tau, SkiBoots = 1f }, 0),
                ("run", t => new PoseInput { Walk = 2f, WalkPhase = t * tau, SkiBoots = 1f }, 0),
                ("climb", t => new PoseInput { Walk = 0.8f, WalkPhase = t * tau, SkiBoots = 1f, Climb = 1f }, 0),
                ("sit", t => new PoseInput { Sit = 1f }, 0),
                ("sledge", t => new PoseInput { Sit = 1f, Sledging = true }, 0),
                ("horse", t => new PoseInput { Mounted = true, Bounce = 0.05f * Mathf.Sin(t * tau) }, 0),
                ("atv", t => new PoseInput { Atv = true }, 0),
                ("fly on foot", t => new PoseInput { Air = 1f }, 0),
                ("chair", t => new PoseInput { Sit = 1f, Chair = true, Skiing = true }, 1),
                ("ski", t => new PoseInput { Skiing = true, Tuck = t }, 1),
                ("carve", t => new PoseInput { Skiing = true, Edge = t * 2f - 1f, Lean = (t * 2f - 1f) * 38f, CarveL = t * 1.5f - 0.75f, CarveR = t * 1.5f - 0.75f }, 1),
                ("brake", t => new PoseInput { Skiing = true, Brake = t }, 1),
                ("pole", t => new PoseInput { Skiing = true, Push = 1f, PushPhase = t }, 1),
                ("skate", t => new PoseInput { Skiing = true, Push = 1f, PushPhase = t, Poleless = 1f }, 1),
                ("side step", t => new PoseInput { Skiing = true, Push = 1f, PushPhase = t, Poleless = 1f, SideStep = 1f, Herringbone = 1f }, 1),
                ("herringbone", t => new PoseInput { Skiing = true, Push = 1f, PushPhase = t, Herringbone = 1f }, 1),
                ("jump", t => new PoseInput { Skiing = true, Air = 1f }, 1),
                ("board", t => new PoseInput { Skiing = true, Board = true, Tuck = t }, 2),
            };
            foreach (var (name, at, under) in poses)
                for (float t = 0f; t < 1f; t += 0.04f)
                {
                    var p = RiderPoser.Compute(at(t));
                    foreach (bool left in new[] { true, false })
                    {
                        var shin = left ? p.KneeL - p.FootL : p.KneeR - p.FootR;
                        float yaw = left || under == 2 ? p.SkiYawL : p.SkiYawR, roll = left || under == 2 ? p.SkiRollL : p.SkiRollR, pitch = left ? p.FootPitchL : p.FootPitchR;
                        var boot = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, under == 0 ? 0f : -roll);
                        if (under == 0) boot = BootFit.Follow(boot * Quaternion.Euler(-pitch, 0f, 0f), shin, BootFit.Free);
                        else if (under == 1) boot = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, -roll - BootFit.RollOver(boot, shin, BootFit.OnSki));
                        else boot *= Quaternion.Euler(0f, left ? 80f : 95f, 0f);
                        var shaft = boot * BootFit.Cuff(boot, shin) * (Quaternion.Euler(BootFit.Lean, 0f, 0f) * Vector3.up);
                        Assert.Less(Vector3.Angle(shaft, shin), 10f, $"{name} at {t:F2}, {(left ? "left" : "right")}");
                    }
                }
        }

        [Test]
        public void TheTrouserLegStandsOutsideTheBootAllRound()
        {
            // Every point a strap or buckle could have over the hem line ends up under the cloth.
            for (float a = 0f; a < 6.28f; a += 0.2f)
                for (float h = BootFit.HemLow + 0.02f; h < 0.16f; h += 0.01f)
                {
                    var shaft = Quaternion.Euler(BootFit.Lean, 0f, 0f);
                    var at = BootFit.Slim(BootFit.Ankle + shaft * new Vector3(Mathf.Cos(a) * 0.11f, h, Mathf.Sin(a) * 0.11f));
                    var p = Quaternion.Inverse(shaft) * (at - BootFit.Ankle);
                    if (BootFit.CuffShare(at) > 0.5f) Assert.Less(new Vector2(p.x, p.z).magnitude, BootFit.HemRadius - 0.012f);
                }
            var source = SyntheticBody();
            var lm = Marks();
            foreach (ClothingFit fit in System.Enum.GetValues(typeof(ClothingFit)))
            {
                var style = RiderStyle.Default;
                style.PantsFit = fit;
                var shells = LooseClothBuilder.BuildShells(source, Matrix4x4.identity, lm, style);
                float lowest = 9f;
                foreach (var v in shells.PantsMesh.vertices)
                {
                    float side = v.x >= 0f ? 1f : -1f;
                    var ankle = new Vector3(side * Mathf.Abs(lm.footL.x), lm.footL.y, lm.footL.z);
                    var up = (new Vector3(side * Mathf.Abs(lm.calfL.x), lm.calfL.y, lm.calfL.z) - ankle).normalized;
                    float h = Vector3.Dot(v - ankle, up);
                    lowest = Mathf.Min(lowest, h);
                    if (h < BootFit.HemHigh) Assert.Greater(Vector3.Cross(v - ankle, up).magnitude, BootFit.HemRadius - 0.002f, $"{fit} at {h:F3}");
                }
                Assert.That(lowest, Is.EqualTo(BootFit.HemLow).Within(0.012f), $"{fit}: the hem ends on the cuff");
                Object.DestroyImmediate(shells.TopMesh); Object.DestroyImmediate(shells.PantsMesh);
            }
            Object.DestroyImmediate(source);
        }

        [Test]
        public void SkisOnTheShoulderPassBesideTheHeadAndLieUnderTheHand()
        {
            foreach (float walk in new[] { 0f, 1f })
                for (float phase = 0f; phase < 6.28f; phase += 0.4f)
                {
                    var p = RiderPoser.Compute(new PoseInput { Walk = walk, WalkPhase = phase, SkiBoots = 1f, ShoulderCarry = 1f });
                    RiderAnimator.ShoulderLine(p, out var middle, out var along);
                    Assert.Less(along.y, -0.1f, "tips point a little down");
                    float Off(Vector3 at) => Vector3.Cross(at - middle, along).magnitude;
                    Assert.Greater(Off(p.Head), 0.17f, $"clear of the head, walk {walk} phase {phase:F1}");
                    Assert.Less(Off(p.HandR), 0.13f, $"the hand lies on them, walk {walk} phase {phase:F1}");
                    Assert.Less(Off(p.ShoulderR), 0.15f, "they rest on the shoulder");
                }
        }

        [Test]
        public void CarryingGoesRoundAllWaysAndABoardSkipsTheShoulder()
        {
            var style = CarryStyle.Hand;
            for (int i = 0; i < 4; i++) style = RiderMotor.After(style, MoveKind.Ski);
            Assert.AreEqual(CarryStyle.Hand, style);
            Assert.AreEqual(CarryStyle.Shoulder, RiderMotor.After(CarryStyle.Hand, MoveKind.Ski));
            Assert.AreEqual(CarryStyle.Back, RiderMotor.After(CarryStyle.Hand, MoveKind.Snowboard));
        }

        [Test]
        public void WalkingAndClimbingNeverPutThighsOrKneesThroughTheJacketShell()
        {
            var source = SyntheticBody();
            var lm = Marks();
            try
            {
                foreach (var top in new[] { TopStyle.Jacket, TopStyle.Hoodie, TopStyle.TallTee })
                foreach (var fit in new[] { ClothingFit.Regular, ClothingFit.Baggy, ClothingFit.Oversized })
                {
                    var style = RiderStyle.Default;
                    style.Top = top; style.JacketFit = fit; style.PantsFit = fit;
                    style.Pants = fit == ClothingFit.Regular ? PantsStyle.Straight : PantsStyle.Baggy;
                    var shells = LooseClothBuilder.BuildShells(source, Matrix4x4.identity, lm, style);
                    try
                    {
                        float worst = 99f; string where = "";
                        foreach (var input in Gaits())
                        {
                            var pose = RiderPoser.Compute(input);
                            var skinned = Skin(shells.TopMesh, pose, lm);
                            foreach (var p in skinned)
                            {
                                float d = Mathf.Min(SegDist(p, pose.HipL, pose.KneeL) - ThighRadius, SegDist(p, pose.HipR, pose.KneeR) - ThighRadius);
                                d = Mathf.Min(d, Mathf.Min(SegDist(p, pose.KneeL, pose.FootL), SegDist(p, pose.KneeR, pose.FootR)) - CalfRadius);
                                if (d < worst) { worst = d; where = $"{top}/{fit} walk={input.WalkPhase:F2} boots={input.SkiBoots} climb={input.Climb} carry={input.ShoulderCarry}"; }
                            }
                        }
                        Assert.GreaterOrEqual(worst, -0.03f, "the jacket hem sinks into a leg by " + (-worst) + " m at " + where);
                    }
                    finally
                    {
                        Object.DestroyImmediate(shells.TopMesh);
                        Object.DestroyImmediate(shells.PantsMesh);
                    }
                }
            }
            finally { Object.DestroyImmediate(source); }
        }

        [Test]
        public void TheStiffBootWalkKeepsItsKneesLow()
        {
            float worstKneeRise = 0f;
            for (int k = 0; k < 48; k++)
            {
                var p = RiderPoser.Compute(new PoseInput { Walk = 1f, WalkPhase = k / 48f * Mathf.PI * 2f, SkiBoots = 1f });
                worstKneeRise = Mathf.Max(worstKneeRise, p.KneeL.y - 0.5f, p.KneeR.y - 0.5f);
                Assert.Less(p.FootL.y, RiderPoser.AnkleHeight + 0.2f, "boots shuffle, they do not stomp");
                Assert.Less(p.FootR.y, RiderPoser.AnkleHeight + 0.2f);
            }
            Assert.Less(worstKneeRise, 0.3f);
        }

        [Test]
        public void EveryHeadwearGaiterPackAndFitCombinationKeepsAConsistentKit()
        {
            foreach (HeadwearStyle hw in System.Enum.GetValues(typeof(HeadwearStyle)))
            foreach (bool gaiter in new[] { false, true })
            {
                HeadwearBuilder.Visible(hw, gaiter, out bool helmet, out bool goggles, out bool beanie, out bool pom, out bool g);
                Assert.LessOrEqual((helmet ? 1 : 0) + (beanie ? 1 : 0) + (pom ? 1 : 0), 1, "one hat at a time: " + hw);
                Assert.AreEqual(hw != HeadwearStyle.None, goggles, "goggles sit over a helmet or a beanie, not on a bare head");
                Assert.AreEqual(gaiter, g);
            }
            foreach (ClothingFit fit in System.Enum.GetValues(typeof(ClothingFit)))
            foreach (float build in new[] { 0f, 0.5f, 1f })
            foreach (float height in new[] { RiderStyle.MinHeight, 1f, RiderStyle.MaxHeight })
            {
                var s = RiderStyle.Default;
                s.JacketFit = fit; s.PantsFit = fit; s.Build = build; s.Height = height; s.Backpack = true;
                s.Pack(out uint bits, out byte shape);
                var back = RiderStyle.Unpack(bits, shape);
                Assert.AreEqual(fit, back.JacketFit);
                Assert.IsTrue(back.Backpack);
                // the pack rides out with the coat (RiderLook.packPush), never through it or far off it
                float push = (back.BuildScale - 1.01f) * 0.09f + (RiderStyle.FitAmount(back.JacketFit) - 0.35f) * 0.04f;
                Assert.That(push, Is.InRange(-0.03f, 0.06f));
            }
        }
    }
}
