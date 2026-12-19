using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>The modelled rider gear: wardrobe choices, how they travel and how they are fitted.</summary>
    public class GearTests
    {
        [Test]
        public void PackAndGaiterDefaultOffAndSurvivePacking()
        {
            var d = RiderStyle.Default;
            Assert.IsFalse(d.Backpack, "the pack is a wardrobe choice, off by default");
            Assert.IsFalse(d.NeckGaiter);

            var s = RiderStyle.Default;
            s.Headwear = HeadwearStyle.PomBeanie;
            s.NeckGaiter = true;
            s.Backpack = true;
            s.JacketSwatch = 9;
            s.AccentSwatch = 14;
            s.Pack(out uint bits, out byte shape);
            var back = RiderStyle.Unpack(bits, shape);
            Assert.AreEqual(HeadwearStyle.PomBeanie, back.Headwear);
            Assert.IsTrue(back.NeckGaiter);
            Assert.IsTrue(back.Backpack);
            Assert.AreEqual(9, back.JacketSwatch, "the older fields keep their bits");
            Assert.AreEqual(14, back.AccentSwatch);
            // Height and build travel in 4 bits each, so they come back snapped to the wire grid (a
            // default 1.0 m scale becomes 1.005): the struct equality is exact, so compare the rest
            // field by field and the wire form of the result bit for bit.
            Assert.AreEqual(s.Height, back.Height, (RiderStyle.MaxHeight - RiderStyle.MinHeight) / 30f + 1e-4f);
            Assert.AreEqual(s.Build, back.Build, 1f / 30f + 1e-4f);
            s.Height = back.Height;
            s.Build = back.Build;
            Assert.AreEqual(s, back);
            back.Pack(out uint again, out byte shapeAgain);
            Assert.AreEqual(bits, again);
            Assert.AreEqual(shape, shapeAgain);
        }

        [Test]
        public void OlderPacketsWithoutTheNewBitsReadAsNoGaiterNoPack()
        {
            var s = RiderStyle.Default;
            s.Headwear = HeadwearStyle.None;
            s.Pack(out uint bits, out byte shape);
            Assert.AreEqual(0u, bits & ((1u << 26) | (1u << 27)));
            var back = RiderStyle.Unpack(bits, shape);
            Assert.IsFalse(back.Backpack);
            Assert.IsFalse(back.NeckGaiter);
            Assert.AreEqual(HeadwearStyle.None, back.Headwear);
        }

        [Test]
        public void NewStyleBitsTravelThroughTheWire()
        {
            var s = RiderStyle.Default;
            s.Backpack = true;
            s.NeckGaiter = true;
            s.Headwear = HeadwearStyle.PomBeanie;
            s.Pack(out uint bits, out byte shape);
            Assert.IsTrue(PoseWire.RoundTripStyle(bits, shape, out uint outBits, out byte outShape, out _));
            Assert.AreEqual(bits, outBits);
            Assert.AreEqual(shape, outShape);
        }

        [Test]
        public void ThePackChangesTheShellAndEquality()
        {
            var a = RiderStyle.Default;
            var b = a;
            b.Backpack = true;
            Assert.IsFalse(a.SameShellShape(b), "the coat's straps depend on the pack");
            Assert.AreNotEqual(a, b);
            var c = a;
            c.NeckGaiter = true;
            Assert.AreNotEqual(a, c);
            Assert.IsTrue(a.SameShellShape(c), "a gaiter does not reshape the coat");
        }

        [Test]
        public void NpcsWearPacksGaitersAndBothBeanies()
        {
            int packs = 0, gaiters = 0, beanies = 0, poms = 0;
            const int people = 400;
            for (int seed = 0; seed < people; seed++)
            {
                var s = RiderStyle.ForNpc(seed);
                if (s.Backpack) packs++;
                if (s.NeckGaiter) gaiters++;
                if (s.Headwear == HeadwearStyle.Beanie) beanies++;
                if (s.Headwear == HeadwearStyle.PomBeanie) poms++;
            }
            Assert.That(packs, Is.InRange(people * 15 / 100, people * 35 / 100), "about one in four wears a pack");
            Assert.That(gaiters, Is.InRange(people / 10, people * 28 / 100), "about one in five a gaiter");
            Assert.Greater(beanies, 0);
            Assert.Greater(poms, 0);
        }

        [Test]
        public void HeadwearChoicesSwitchTheModelledGroups()
        {
            HeadwearBuilder.Visible(HeadwearStyle.Helmet, false, out bool helmet, out bool goggles, out bool beanie, out bool pom, out bool gaiter);
            Assert.IsTrue(helmet && goggles && !beanie && !pom && !gaiter);
            HeadwearBuilder.Visible(HeadwearStyle.Beanie, true, out helmet, out goggles, out beanie, out pom, out gaiter);
            Assert.IsTrue(!helmet && goggles && beanie && !pom && gaiter, "goggles go over a beanie too");
            HeadwearBuilder.Visible(HeadwearStyle.PomBeanie, false, out helmet, out goggles, out beanie, out pom, out gaiter);
            Assert.IsTrue(!helmet && goggles && !beanie && pom);
            HeadwearBuilder.Visible(HeadwearStyle.None, false, out helmet, out goggles, out beanie, out pom, out gaiter);
            Assert.IsTrue(!helmet && !goggles && !beanie && !pom);
        }

        [Test]
        public void ModelledHeadGroupsAreSwitchedByName()
        {
            var root = new GameObject("Head");
            GameObject Child(string name)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root.transform, false);
                return go;
            }
            var helmet = Child(HeadwearBuilder.GearHelmetName);
            var goggles = Child(HeadwearBuilder.GearGogglesName);
            var beanie = Child(HeadwearBuilder.GearBeanieName);
            var pom = Child(HeadwearBuilder.GearPomBeanieName);
            var gaiter = Child(HeadwearBuilder.GearGaiterName);
            var hair = Child("Hair");
            hair.AddComponent<MeshFilter>();
            var hairMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            hair.AddComponent<MeshRenderer>().sharedMaterial = hairMat;
            Material beanieMat = null;
            try
            {
                HeadwearBuilder.Apply(root, HeadwearStyle.PomBeanie, false, hairMat, ref beanieMat, true);
                Assert.IsFalse(helmet.activeSelf);
                Assert.IsTrue(goggles.activeSelf);
                Assert.IsFalse(beanie.activeSelf);
                Assert.IsTrue(pom.activeSelf);
                Assert.IsTrue(gaiter.activeSelf);
                Assert.IsFalse(hair.activeSelf, "hair is tucked under the pom beanie");
                Assert.IsNull(root.transform.Find("RuntimeBeanie"), "modelled heads never get the knitted stand-in");

                HeadwearBuilder.Apply(root, HeadwearStyle.Helmet, false, hairMat, ref beanieMat, false);
                Assert.IsTrue(helmet.activeSelf);
                Assert.IsTrue(goggles.activeSelf);
                Assert.IsFalse(pom.activeSelf);
                Assert.IsFalse(gaiter.activeSelf);

                HeadwearBuilder.Apply(root, HeadwearStyle.None, false, hairMat, ref beanieMat, false);
                Assert.IsFalse(helmet.activeSelf);
                Assert.IsFalse(goggles.activeSelf);
                Assert.IsNotNull(root.transform.Find("RuntimeCrownHair"));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(hairMat);
                if (beanieMat) Object.DestroyImmediate(beanieMat);
            }
        }

        [Test]
        public void PoleModelFitsTheStretchedUnitSpace()
        {
            var toBone = GearFit.PoleToBone();
            Assert.Greater(toBone.determinant, 0f, "the flip must not turn the pole inside out");

            // The grip centre lands at the hand end, the carbide tip at the far end (+1 up the stretched cylinder).
            var grip = toBone.MultiplyPoint3x4(Vector3.zero);
            var tip = toBone.MultiplyPoint3x4(new Vector3(0f, -GearFit.ModelPoleLength, 0f));
            Assert.AreEqual(-1f, grip.y, 0.02f);
            Assert.AreEqual(1f, tip.y, 0.02f);

            // Drawn with RiderAnimator's pole scale, the model is the game's pole length and width.
            var scale = new Vector3(GearFit.PoleWidth, GearFit.PoleHalfHeight, GearFit.PoleWidth);
            Assert.AreEqual(RiderPoser.PoleLength, (tip.y - grip.y) * scale.y, 0.01f);
            var shaftSide = toBone.MultiplyPoint3x4(new Vector3(0.0075f, -0.5f, 0f));
            Assert.AreEqual(0.0075f, shaftSide.x * scale.x, 1e-4f, "its width is kept");
        }

        [Test]
        public void GripSitsInsideTheCurledGloveOnTheInnerSide()
        {
            var left = GearFit.GripInGlove(true);
            var right = GearFit.GripInGlove(false);
            Assert.AreEqual(-left.x, right.x, 1e-6f, "the hands are mirrored");
            Assert.Greater(left.x, 0f, "the left hand curls toward the body (+x)");
            Assert.Less(left.y, 0f, "the fingers are below the wrist");
            Assert.Less(Mathf.Abs(left.magnitude - 0.08f), 0.03f);
        }

        [Test]
        public void GripRollTurnsTheFistAxisOntoThePole()
        {
            // A forearm pointing down (glove identity-ish); the pole leans out to the side and forward.
            var rot = Quaternion.identity;
            var pole = new Vector3(0.5f, -0.6f, 0.4f);
            float roll = GearFit.GripRoll(rot, pole);
            var turned = rot * Quaternion.Euler(0f, roll, 0f);
            var fist = turned * Vector3.forward;
            var flatPole = new Vector3(pole.x, 0f, pole.z).normalized;
            var flatFist = new Vector3(fist.x, 0f, fist.z).normalized;
            Assert.Greater(Vector3.Dot(flatFist, flatPole), 0.99f, "the fist axis lines up with the pole seen along the forearm");
            Assert.LessOrEqual(Mathf.Abs(roll), 90.01f, "folded: the fist never turns right round");
        }

        [Test]
        public void GripRollDoesNothingWhenThePoleRunsAlongTheForearm()
        {
            Assert.AreEqual(0f, GearFit.GripRoll(Quaternion.identity, Vector3.down), 1e-4f);
            Assert.AreEqual(0f, GearFit.GripRoll(Quaternion.identity, Vector3.zero), 1e-4f);
        }

        [Test]
        public void ModelledBindingRidesOnTheDeckUnderTheAnkle()
        {
            var body = new GameObject("Body").transform;
            var skiGo = new GameObject("Ski", typeof(MeshFilter), typeof(MeshRenderer));
            skiGo.transform.SetParent(body, false);
            var ski = skiGo.AddComponent<SkiShape>();
            var mount = new GameObject("Binding").transform;
            mount.SetParent(skiGo.transform, false);
            ski.bindings = false;
            ski.bindingModel = mount;
            try
            {
                ski.Shape(body, new Vector3(0.1f, RiderPoser.AnkleHeight, 0.2f), 0f, 0f, 0f, null);
                Assert.AreEqual(0.1f, mount.localPosition.x, 0.01f);
                Assert.AreEqual(0.2f, mount.localPosition.z, 0.02f, "under the ankle");
                Assert.That(mount.localPosition.y, Is.InRange(0.0f, 0.08f), "on the top sheet, a little sunk");
                Assert.Greater(Vector3.Dot(mount.localRotation * Vector3.forward, Vector3.forward), 0.97f, "+z toward the tip");
                Assert.Greater(Vector3.Dot(mount.localRotation * Vector3.up, Vector3.up), 0.97f);
            }
            finally
            {
                Object.DestroyImmediate(body.gameObject);
            }
        }

        [Test]
        public void PackIsHiddenUntilWorn()
        {
            var go = new GameObject("Rider");
            var pack = new GameObject("Pack").transform;
            pack.SetParent(go.transform, false);
            var animator = go.AddComponent<RiderAnimator>();
            animator.backpack = pack;
            try
            {
                Assert.IsFalse(animator.wearBackpack, "off by default");
                Assert.IsFalse(animator.gloveGrip, "the grip shift only applies to the modelled gloves");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
