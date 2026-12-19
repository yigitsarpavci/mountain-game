using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>EditMode tests for baggy cloth shelling, cloth coefficients, headwear, style packing and sync.</summary>
    public class ClothTests
    {
        [Test]
        public void LooseClothesAreLooseInTheBodyAndSnugAtHemCollarAndCuff()
        {
            const float hem = 0.85f, neck = 1.5f;
            Assert.Less(LooseClothBuilder.BodyLooseness(hem, hem, neck, false), 0.06f, "gathered hem");
            Assert.Less(LooseClothBuilder.BodyLooseness(neck, hem, neck, false), 0.01f, "collar");
            Assert.Greater(LooseClothBuilder.BodyLooseness(1.1f, hem, neck, false), 0.95f, "body");
            Assert.AreEqual(0.5f, LooseClothBuilder.BodyLooseness(hem, hem, neck, true), 0.02f, "a tee's hem is open");
            Assert.Greater(LooseClothBuilder.LegLooseness(0.5f), 0.99f, "knee");
            Assert.Less(LooseClothBuilder.LegLooseness(1f), 0.11f, "ankle");
        }

        [Test]
        public void RiderStylePackUnpackRoundTripsAllCustomisationFields()
        {
            var original = new RiderStyle
            {
                JacketFit = ClothingFit.Oversized,
                PantsFit = ClothingFit.Baggy,
                Top = TopStyle.TallTee,
                Pants = PantsStyle.Cargo,
                Headwear = HeadwearStyle.Beanie,
                Height = 1.06f,
                Build = 0.8f,
                SkinTone = 4,
                UseCustomColors = true,
                JacketSwatch = 9,
                PantsSwatch = 13,
                AccentSwatch = 15
            };

            original.Pack(out uint bits, out byte body);
            var restored = RiderStyle.Unpack(bits, body);

            Assert.AreEqual(original.JacketFit, restored.JacketFit);
            Assert.AreEqual(original.PantsFit, restored.PantsFit);
            Assert.AreEqual(original.Top, restored.Top);
            Assert.AreEqual(original.Pants, restored.Pants);
            Assert.AreEqual(original.Headwear, restored.Headwear);
            Assert.AreEqual(original.SkinTone, restored.SkinTone);
            Assert.AreEqual(original.UseCustomColors, restored.UseCustomColors);
            Assert.AreEqual(original.JacketSwatch, restored.JacketSwatch);
            Assert.AreEqual(original.PantsSwatch, restored.PantsSwatch);
            Assert.AreEqual(original.AccentSwatch, restored.AccentSwatch);
            Assert.AreEqual(original.Height, restored.Height, 0.012f);
            Assert.AreEqual(original.Build, restored.Build, 0.07f);

            // Default skin tone (-1) also round-trips cleanly.
            var def = RiderStyle.Default;
            def.Pack(out uint dBits, out byte dBody);
            var dRestored = RiderStyle.Unpack(dBits, dBody);
            Assert.AreEqual(RiderStyle.DefaultSkinTone, dRestored.SkinTone);
            Assert.IsFalse(dRestored.UseCustomColors);
        }

        [Test]
        public void RiderStateWireRoundTripPreservesPackedStyleAndRejectsOldFormat()
        {
            var wanted = new RiderStyle
            {
                JacketFit = ClothingFit.Oversized,
                PantsFit = ClothingFit.Regular,
                Top = TopStyle.Hoodie,
                Pants = PantsStyle.Cargo,
                Headwear = HeadwearStyle.None,
                Height = 0.94f,
                Build = 0.2f,
                SkinTone = 2,
                UseCustomColors = true,
                JacketSwatch = 5,
                PantsSwatch = 11,
                AccentSwatch = 0
            };
            wanted.Pack(out uint bits, out byte body);

            Assert.IsTrue(PoseWire.RoundTripStyle(bits, body, out uint readBits, out byte readBody, out int byteLength));
            Assert.Less(byteLength, 1100);
            Assert.AreEqual(bits, readBits);
            Assert.AreEqual(body, readBody);
            var unpacked = RiderStyle.Unpack(readBits, readBody);
            Assert.AreEqual(TopStyle.Hoodie, unpacked.Top);
            Assert.AreEqual(PantsStyle.Cargo, unpacked.Pants);
            Assert.AreEqual(HeadwearStyle.None, unpacked.Headwear);
            Assert.AreEqual(2, unpacked.SkinTone);
            Assert.IsTrue(unpacked.UseCustomColors);

            // Old format (3) must be rejected cleanly.
            Assert.IsFalse(PoseWire.AcceptsStateFormat(3));
            Assert.IsFalse(PoseWire.AcceptsStateFormat(4));
            Assert.IsFalse(PoseWire.AcceptsStateFormat(5));
        }

        [Test]
        public void PantsPrintTravelsInExtrasByteAndDefaultsToNone()
        {
            for (byte print = 0; print <= RiderStyle.FabricPrintCount; print++)
            {
                var style = RiderStyle.Default;
                style.PantsPrint = print;
                style.JacketPrint = (byte)(RiderStyle.FabricPrintCount - print);
                style.Pack(out uint bits, out byte body, out byte extras);
                Assert.AreEqual(0, extras & 0xF0, "spare bits stay zero");
                Assert.IsTrue(PoseWire.RoundTripExtras(extras, 0f, out byte readExtras, out _));
                Assert.AreEqual(extras, readExtras);
                var back = RiderStyle.Unpack(bits, body, readExtras);
                Assert.AreEqual(print, back.PantsPrint);
                Assert.AreEqual(style.JacketPrint, back.JacketPrint);
            }
            Assert.AreEqual(0, RiderStyle.Unpack(0u, 0, 0).PantsPrint, "extras 0 = no print");
            Assert.AreEqual(0, RiderStyle.Unpack(0u, 0).PantsPrint, "old two-argument Unpack = no print");
            Assert.AreEqual(3, RiderStyle.Unpack(0u, 0, 0xF3).PantsPrint, "spare bits are ignored");
        }

        [Test]
        public void SinkDepthQuantizesToAboutFourMillimetres()
        {
            Assert.AreEqual(0, RiderState.QuantizeSink(-1f));
            Assert.AreEqual(0, RiderState.QuantizeSink(float.NaN));
            Assert.AreEqual(255, RiderState.QuantizeSink(5f));
            Assert.AreEqual(1f, RiderState.DequantizeSink(255), 1e-5f);
            foreach (float m in new[] { 0f, 0.015f, 0.12f, 0.333f, 0.78f, 1f })
            {
                Assert.IsTrue(PoseWire.RoundTripExtras(0, m, out _, out float back));
                Assert.AreEqual(m, back, 0.002f, $"sink {m}");
            }
        }

        [Test]
        public void BaggyAndOversizedFitsExpandShellAndLengthenHemOverPants()
        {
            var source = MakeSyntheticCharacterMesh();
            var lm = MakeSyntheticLandmarks();
            try
            {
                var tight = RiderStyle.Default;
                tight.JacketFit = ClothingFit.Tight;
                tight.PantsFit = ClothingFit.Tight;
                tight.Top = TopStyle.Jacket;
                tight.Pants = PantsStyle.Straight;

                var oversized = tight;
                oversized.JacketFit = ClothingFit.Oversized;
                oversized.PantsFit = ClothingFit.Oversized;
                oversized.Pants = PantsStyle.Baggy;

                var tallTee = oversized;
                tallTee.Top = TopStyle.TallTee;

                var rTight = LooseClothBuilder.BuildShells(source, Matrix4x4.identity, lm, tight);
                var rOver = LooseClothBuilder.BuildShells(source, Matrix4x4.identity, lm, oversized);
                var rTee = LooseClothBuilder.BuildShells(source, Matrix4x4.identity, lm, tallTee);
                try
                {
                    Assert.Greater(rTight.TopMesh.vertexCount, 0);
                    Assert.Greater(rTight.PantsMesh.vertexCount, 0);
                    Assert.Less(rOver.TopHemMinY, rTight.TopHemMinY - 0.02f, "oversized jacket is a little longer");
                    Assert.Greater(rOver.TopHemMinY, rTight.TopHemMinY - 0.10f, "but is gathered on the hips, not a skirt");
                    Assert.Less(rTee.TopHemMinY, rOver.TopHemMinY - 0.05f, "tall tee hangs even lower than oversized jacket");
                    Assert.AreEqual(rTight.PantsHemMinY, rOver.PantsHemMinY, 0.01f, "every fit ends at the boot's cuff, so the boot never comes through");

                    float tightWaistR = MaxRadiusInBand(rTight.TopMesh.vertices, lm.trunkZ, 0.85f, 1.05f, 0.30f);
                    float overWaistR = MaxRadiusInBand(rOver.TopMesh.vertices, lm.trunkZ, 0.65f, 1.05f, 0.35f);
                    float overPantsHipR = MaxRadiusInBand(rOver.PantsMesh.vertices, lm.trunkZ, 0.72f, 0.96f, 0.35f);
                    Assert.Greater(overWaistR, tightWaistR + 0.03f, "oversized jacket pushes outward");
                    Assert.Greater(overWaistR, overPantsHipR + 0.01f, "jacket hem clears baggy pants underneath");

                    float tightCuffR = MaxLegRadius(rTight.PantsMesh.vertices, lm.footL, 0.08f, 0.22f);
                    float overCuffR = MaxLegRadius(rOver.PantsMesh.vertices, lm.footL, 0.08f, 0.22f);   // above it the spare cloth stacks up on the boot
                    Assert.AreEqual(tightCuffR, overCuffR, 0.02f, "every fit is gathered round the boot's cuff");
                    float tightCalfR = MaxLegRadius(rTight.PantsMesh.vertices, lm.footL, 0.36f, 0.52f);
                    float overCalfR = MaxLegRadius(rOver.PantsMesh.vertices, lm.footL, 0.36f, 0.52f);
                    Assert.Greater(overCalfR, tightCalfR + 0.02f, "baggy trousers are roomy above the boot");

                    // Skin weights remain normalised to 1.0.
                    foreach (var bw in rOver.TopMesh.boneWeights)
                        Assert.AreEqual(1f, bw.weight0 + bw.weight1 + bw.weight2 + bw.weight3, 1e-3f);
                    foreach (var bw in rOver.PantsMesh.boneWeights)
                        Assert.AreEqual(1f, bw.weight0 + bw.weight1 + bw.weight2 + bw.weight3, 1e-3f);
                }
                finally
                {
                    Object.DestroyImmediate(rTight.TopMesh);
                    Object.DestroyImmediate(rTight.PantsMesh);
                    Object.DestroyImmediate(rOver.TopMesh);
                    Object.DestroyImmediate(rOver.PantsMesh);
                    Object.DestroyImmediate(rTee.TopMesh);
                    Object.DestroyImmediate(rTee.PantsMesh);
                }
            }
            finally
            {
                Object.DestroyImmediate(source);
            }
        }

        [Test]
        public void HoodieAddsRestingHoodAndCargoAddsOuterThighPockets()
        {
            var source = MakeSyntheticCharacterMesh();
            var lm = MakeSyntheticLandmarks();
            try
            {
                var baseStyle = RiderStyle.Default;
                baseStyle.Top = TopStyle.Jacket;
                baseStyle.Pants = PantsStyle.Straight;

                var hoodCargo = baseStyle;
                hoodCargo.Top = TopStyle.Hoodie;
                hoodCargo.Pants = PantsStyle.Cargo;

                var rBase = LooseClothBuilder.BuildShells(source, Matrix4x4.identity, lm, baseStyle);
                var rHC = LooseClothBuilder.BuildShells(source, Matrix4x4.identity, lm, hoodCargo);
                try
                {
                    Assert.Greater(rHC.TopMesh.vertexCount, rBase.TopMesh.vertexCount + 100, "hoodie adds hood + drawstring geometry");
                    Assert.Greater(rHC.PantsMesh.vertexCount, rBase.PantsMesh.vertexCount + 20, "cargo adds side pocket boxes");
                    Assert.Greater(rHC.PantsMesh.GetTriangles(1).Length, 0, "cargo pocket top flaps use accent submesh");

                    bool hasBackHoodVert = false;
                    foreach (var v in rHC.TopMesh.vertices)
                        if (v.y > lm.spine3Y && v.z < lm.trunkZ - 0.14f) { hasBackHoodVert = true; break; }
                    Assert.IsTrue(hasBackHoodVert, "hoodie hood sits draped behind the neck/upper back");
                }
                finally
                {
                    Object.DestroyImmediate(rBase.TopMesh);
                    Object.DestroyImmediate(rBase.PantsMesh);
                    Object.DestroyImmediate(rHC.TopMesh);
                    Object.DestroyImmediate(rHC.PantsMesh);
                }
            }
            finally
            {
                Object.DestroyImmediate(source);
            }
        }

        [Test]
        public void EachTopStyleBuildsADifferentShellAndHoodieShowsFromTheFront()
        {
            var source = MakeSyntheticCharacterMesh();
            var lm = MakeSyntheticLandmarks();
            var meshes = new List<Mesh>();
            try
            {
                var counts = new Dictionary<TopStyle, int>();
                var hashes = new Dictionary<TopStyle, Vector3>();
                foreach (TopStyle top in System.Enum.GetValues(typeof(TopStyle)))
                {
                    var style = RiderStyle.Default;
                    style.Top = top;
                    var r = LooseClothBuilder.BuildShells(source, Matrix4x4.identity, lm, style);
                    meshes.Add(r.TopMesh); meshes.Add(r.PantsMesh);
                    counts[top] = r.TopMesh.vertexCount;
                    var sum = Vector3.zero;
                    foreach (var v in r.TopMesh.vertices) sum += v;
                    hashes[top] = sum;
                    if (top == TopStyle.Hoodie)
                    {
                        // A cowl collar stands in front of / beside the neck, not only a hood behind it.
                        int front = 0;
                        foreach (var v in r.TopMesh.vertices)
                            if (v.y > lm.neckY - 0.06f && v.y < lm.neckY + 0.04f && v.z > lm.trunkZ + 0.05f) front++;
                        Assert.Greater(front, 10, "hoodie has cowl geometry visible from the front");
                    }
                }
                Assert.AreNotEqual(counts[TopStyle.Jacket], counts[TopStyle.Hoodie], "hoodie differs from jacket");
                Assert.AreNotEqual(hashes[TopStyle.Jacket], hashes[TopStyle.TallTee], "tall tee differs from jacket");
                Assert.AreNotEqual(hashes[TopStyle.Hoodie], hashes[TopStyle.TallTee], "hoodie differs from tall tee");
            }
            finally
            {
                foreach (var m in meshes) Object.DestroyImmediate(m);
                Object.DestroyImmediate(source);
            }
        }

        [Test]
        public void HeadOnlyMeshStripsBodyClothingSubmeshes()
        {
            var source = MakeSyntheticCharacterMesh();
            var lm = MakeSyntheticLandmarks();
            var headOnly = LooseClothBuilder.BuildHeadOnlyMesh(source, Matrix4x4.identity, lm);
            try
            {
                Assert.AreEqual(1, headOnly.subMeshCount);
                Assert.Greater(headOnly.vertexCount, 0);
                Assert.Less(headOnly.vertexCount, source.vertexCount);
                foreach (var v in headOnly.vertices)
                    Assert.Greater(v.y, lm.neckY - 0.10f, "only head and neck vertices remain");
            }
            finally
            {
                Object.DestroyImmediate(headOnly);
                Object.DestroyImmediate(source);
            }
        }

        [Test]
        public void ClothCoefficientsPinShouldersAndWaistWhileFreeingHemsHoodAndCuffs()
        {
            var lm = MakeSyntheticLandmarks();
            var style = RiderStyle.Default;
            style.JacketFit = ClothingFit.Baggy;
            style.PantsFit = ClothingFit.Baggy;
            style.Top = TopStyle.Hoodie;

            var topSampleVerts = new[]
            {
                new Vector3(0.08f, lm.neckY - 0.02f, lm.trunkZ + 0.08f),    // 0: shoulder/collar (pinned)
                new Vector3(0.10f, lm.spine3Y, lm.trunkZ + 0.12f),          // 1: upper chest (pinned)
                new Vector3(0.10f, lm.pelvisY - 0.18f, lm.trunkZ + 0.16f),  // 2: bottom hem (free)
                new Vector3(0.0f, lm.neckY - 0.06f, lm.trunkZ - 0.19f),     // 3: resting hoodie hood (free)
                new Vector3(-0.48f, lm.lowerArmL.y, lm.lowerArmL.z)         // 4: loose forearm sleeve (free)
            };
            var topC = LooseClothBuilder.ComputeTopClothCoefficients(topSampleVerts, Matrix4x4.identity, lm, style, lm.pelvisY - 0.18f, lm.elbowX);
            Assert.AreEqual(0f, topC[0].maxDistance, 1e-5f, "collar pinned");
            Assert.AreEqual(0f, topC[1].maxDistance, 1e-5f, "chest pinned");
            Assert.Less(topC[2].maxDistance, 0.01f, "the gathered hem stays on the hips");
            Assert.Greater(topC[3].maxDistance, 0.03f, "hood moves");
            Assert.Greater(topC[4].maxDistance, 0.015f, "loose sleeve moves");

            // TallTee base layer beyond elbow stays pinned while short sleeve cuff moves.
            var teeStyle = style;
            teeStyle.Top = TopStyle.TallTee;
            float cutX = lm.elbowX + 0.03f;
            var teeVerts = new[]
            {
                new Vector3(-cutX, lm.lowerArmL.y, lm.lowerArmL.z),         // 0: open tee cuff (free)
                new Vector3(-(cutX + 0.15f), lm.handL.y, lm.handL.z)        // 1: fitted base layer (pinned)
            };
            var teeC = LooseClothBuilder.ComputeTopClothCoefficients(teeVerts, Matrix4x4.identity, lm, teeStyle, lm.pelvisY - 0.25f, cutX);
            Assert.Greater(teeC[0].maxDistance, 0.02f, "tall-tee cuff moves");
            Assert.AreEqual(0f, teeC[1].maxDistance, 1e-5f, "thermal base layer stays pinned");

            var pantsVerts = new[]
            {
                new Vector3(0.11f, lm.pelvisY, lm.trunkZ),                  // 0: waist (pinned)
                new Vector3(0.11f, lm.kneeY + 0.15f, lm.trunkZ),            // 1: above the knee (sags)
                new Vector3(0.11f, lm.ankleY + 0.06f, lm.footL.z)           // 2: flared boot cuff (free)
            };
            var pantsC = LooseClothBuilder.ComputePantsClothCoefficients(pantsVerts, Matrix4x4.identity, lm, style, lm.ankleY + 0.03f);
            Assert.AreEqual(0f, pantsC[0].maxDistance, 1e-5f, "waist pinned");
            Assert.Less(pantsC[1].maxDistance, 0.035f, "above the knee the leg only sags a little");
            Assert.Less(pantsC[2].maxDistance, 0.01f, "the cuff is gathered on the boot and stays there");
        }

        [Test]
        public void HeadwearBuilderSwitchesBetweenHelmetBeanieAndNoneKeepingHair()
        {
            var root = new GameObject("HeadGroup");
            var helmet = new GameObject("Helmet"); helmet.transform.SetParent(root.transform, false);
            var goggles = new GameObject("GoggleLens"); goggles.transform.SetParent(root.transform, false);
            var dark = new GameObject("Dark"); dark.transform.SetParent(root.transform, false);
            var hair = new GameObject("Hair", typeof(MeshFilter), typeof(MeshRenderer));
            hair.transform.SetParent(root.transform, false);
            var hairMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            hair.GetComponent<MeshRenderer>().sharedMaterial = hairMat;
            var accentMat = new Material(hairMat.shader);
            Material beanieMat = null;

            try
            {
                HeadwearBuilder.Apply(root, HeadwearStyle.Helmet, false, accentMat, ref beanieMat);
                Assert.IsTrue(helmet.activeSelf);
                Assert.IsTrue(goggles.activeSelf);
                Assert.IsFalse(hair.activeSelf, "hair is tucked under a helmet (it used to poke through)");

                HeadwearBuilder.Apply(root, HeadwearStyle.Beanie, false, accentMat, ref beanieMat);
                Assert.IsFalse(helmet.activeSelf);
                Assert.IsFalse(goggles.activeSelf);
                Assert.IsFalse(dark.activeSelf);
                Assert.IsFalse(hair.activeSelf, "hair is tucked under the beanie");
                var beanie = root.transform.Find("RuntimeBeanie");
                Assert.IsNotNull(beanie);
                Assert.IsTrue(beanie.gameObject.activeSelf);
                Assert.Greater(beanie.GetComponent<MeshFilter>().sharedMesh.vertexCount, 100);

                HeadwearBuilder.Apply(root, HeadwearStyle.None, false, accentMat, ref beanieMat);
                Assert.IsFalse(helmet.activeSelf);
                Assert.IsFalse(beanie.gameObject.activeSelf);
                Assert.IsTrue(hair.activeSelf);
                var crown = root.transform.Find("RuntimeCrownHair");
                Assert.IsNotNull(crown);
                Assert.IsTrue(crown.gameObject.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(hairMat);
                Object.DestroyImmediate(accentMat);
                if (beanieMat) Object.DestroyImmediate(beanieMat);
            }
        }

        [Test]
        public void BodyTubeProfileScaleExpandsCrossSectionWithoutJointMotion()
        {
            var go = new GameObject("TubeTest");
            try
            {
                var tube = go.AddComponent<BodyTube>();
                tube.sides = 8;
                tube.rings = 6;
                tube.profile = new[] { new Vector2(0.15f, 0.12f), new Vector2(0.15f, 0.12f) };
                tube.Shape(Vector3.zero, new Vector3(0f, 0.3f, 0f), new Vector3(0f, 0.6f, 0f), Vector3.right);
                float baseWidth = go.GetComponent<MeshFilter>().sharedMesh.bounds.size.x;

                tube.profileScale = new Vector2(1.25f, 1.15f);
                tube.Shape(Vector3.zero, new Vector3(0f, 0.3f, 0f), new Vector3(0f, 0.6f, 0f), Vector3.right);
                float scaledWidth = go.GetComponent<MeshFilter>().sharedMesh.bounds.size.x;

                Assert.AreEqual(baseWidth * 1.25f, scaledWidth, 1e-3f);
            }
            finally
            {
                var mf = go.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh) Object.DestroyImmediate(mf.sharedMesh);
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SkinWeightSmoothingSoftensSharpJointTransitions()
        {
            var source = MakeSyntheticCharacterMesh();
            var lm = MakeSyntheticLandmarks();
            try
            {
                var tight = RiderStyle.Default;
                tight.PantsFit = ClothingFit.Tight;
                tight.Pants = PantsStyle.Straight;

                var baggy = tight;
                baggy.PantsFit = ClothingFit.Oversized;
                baggy.Pants = PantsStyle.Baggy;

                var rTight = LooseClothBuilder.BuildShells(source, Matrix4x4.identity, lm, tight);
                var rBaggy = LooseClothBuilder.BuildShells(source, Matrix4x4.identity, lm, baggy);
                try
                {
                    int blendedTight = 0, blendedBaggy = 0;
                    foreach (var bw in rTight.PantsMesh.boneWeights)
                        if (bw.weight1 > 0.05f) blendedTight++;
                    foreach (var bw in rBaggy.PantsMesh.boneWeights)
                        if (bw.weight1 > 0.05f) blendedBaggy++;

                    Assert.AreEqual(0, blendedTight, "tight fit keeps original sharp bone weights");
                    Assert.Greater(blendedBaggy, 0, "baggy fit smooths skin weights across joint boundaries");
                }
                finally
                {
                    Object.DestroyImmediate(rTight.TopMesh);
                    Object.DestroyImmediate(rTight.PantsMesh);
                    Object.DestroyImmediate(rBaggy.TopMesh);
                    Object.DestroyImmediate(rBaggy.PantsMesh);
                }
            }
            finally
            {
                Object.DestroyImmediate(source);
            }
        }

        [Test]
        public void SwatchesAndSkinTonesAreCompleteAndNearestSwatchMatches()
        {
            Assert.AreEqual(RiderStyle.SwatchCount, RiderLook.Swatches.Length);
            Assert.AreEqual(RiderStyle.SkinToneCount, RiderLook.SkinTones.Length);
            for (int i = 0; i < RiderLook.Swatches.Length; i++)
                Assert.AreEqual(i, RiderLook.NearestSwatch(RiderLook.Swatches[i].color));
        }

        // ---------- synthetic rig helpers for pure EditMode geometry tests ----------

        static LooseClothBuilder.Landmarks MakeSyntheticLandmarks()
        {
            var lm = LooseClothBuilder.Landmarks.Default();
            lm.pelvisIdx = 0; lm.spine1Idx = 1; lm.spine3Idx = 2; lm.neckIdx = 3;
            lm.thighLIdx = 4; lm.thighRIdx = 5; lm.calfLIdx = 6; lm.calfRIdx = 7;
            return lm;
        }

        static Mesh MakeSyntheticCharacterMesh()
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var sub = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };

            void AddCylinder(int subIdx, Vector3 bot, Vector3 top, float radius, int rings, int sides, int boneLow, int boneHigh)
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
                        verts.Add(c + n * radius);
                        norms.Add(n);
                        uvs.Add(new Vector2(s / (float)sides, 0.1f + 0.8f * t));
                        weights.Add(new BoneWeight { boneIndex0 = t < 0.5f ? boneLow : boneHigh, weight0 = 1f });
                    }
                }
                for (int r = 0; r < rings - 1; r++)
                for (int s = 0; s < sides; s++)
                {
                    int n = (s + 1) % sides;
                    int a0 = start + r * sides + s, b0 = start + r * sides + n;
                    int a1 = a0 + sides, b1 = b0 + sides;
                    sub[subIdx].Add(a0); sub[subIdx].Add(a1); sub[subIdx].Add(b0);
                    sub[subIdx].Add(b0); sub[subIdx].Add(a1); sub[subIdx].Add(b1);
                }
            }

            // Sub 0: head/neck skin
            AddCylinder(0, new Vector3(0f, 1.48f, -0.025f), new Vector3(0f, 1.72f, -0.025f), 0.08f, 4, 8, 3, 3);
            // Sub 1: jacket trunk (outer hip radius 0.185 m, clearing tight trousers as on SkinDresser)
            AddCylinder(1, new Vector3(0f, 0.89f, -0.025f), new Vector3(0f, 1.45f, -0.025f), 0.185f, 8, 12, 0, 2);
            // Sub 2: trousers (left and right legs + hip)
            AddCylinder(2, new Vector3(-0.105f, 0.24f, -0.055f), new Vector3(-0.105f, 0.94f, -0.025f), 0.072f, 8, 10, 6, 4);
            AddCylinder(2, new Vector3(0.105f, 0.24f, -0.055f), new Vector3(0.105f, 0.94f, -0.025f), 0.072f, 8, 10, 7, 5);
            // Sub 3: jacket accent yoke
            AddCylinder(3, new Vector3(0f, 1.32f, -0.025f), new Vector3(0f, 1.46f, -0.025f), 0.15f, 3, 12, 2, 2);
            // Sub 4: pant snow gaiter cuffs
            AddCylinder(4, new Vector3(-0.105f, 0.195f, -0.075f), new Vector3(-0.105f, 0.24f, -0.055f), 0.075f, 3, 10, 6, 6);
            AddCylinder(4, new Vector3(0.105f, 0.195f, -0.075f), new Vector3(0.105f, 0.24f, -0.055f), 0.075f, 3, 10, 7, 7);

            var mesh = new Mesh { name = "SyntheticSkier" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.boneWeights = weights.ToArray();
            var binds = new Matrix4x4[8];
            for (int i = 0; i < 8; i++) binds[i] = Matrix4x4.identity;
            mesh.bindposes = binds;
            mesh.subMeshCount = 5;
            for (int s = 0; s < 5; s++) mesh.SetTriangles(sub[s], s);
            mesh.RecalculateBounds();
            return mesh;
        }

        static float MaxRadiusInBand(Vector3[] verts, float trunkZ, float minY, float maxY, float maxAbsX)
        {
            float maxR = 0f;
            foreach (var v in verts)
            {
                if (v.y < minY || v.y > maxY || Mathf.Abs(v.x) > maxAbsX) continue;
                float r = new Vector2(v.x, v.z - trunkZ).magnitude;
                if (r > maxR) maxR = r;
            }
            return maxR;
        }

        static float MaxLegRadius(Vector3[] verts, Vector3 footL, float minY, float maxY)
        {
            float maxR = 0f;
            foreach (var v in verts)
            {
                if (v.x > 0f || v.y < minY || v.y > maxY) continue;
                float r = new Vector2(v.x - footL.x, v.z - footL.z).magnitude;
                if (r > maxR) maxR = r;
            }
            return maxR;
        }
    }
}
