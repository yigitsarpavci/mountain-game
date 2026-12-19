using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class PerfTests
    {
        static Renderer Picture(string name) => new GameObject(name).AddComponent<MeshRenderer>();

        // The graphics setting stretches every distance; a game played in the editor leaves it set.
        float savedScale;
        [SetUp] public void PlainDistances() { savedScale = DistanceCuller.DetailScale; DistanceCuller.DetailScale = 1f; }
        [TearDown] public void PutScaleBack() => DistanceCuller.DetailScale = savedScale;

        [Test]
        public void InstancesSplitByDistanceFromTheEye()
        {
            var all = new Matrix4x4[4];
            float[] xs = { 10f, 200f, 50f, 51f };
            for (int i = 0; i < 4; i++) all[i] = Matrix4x4.Translate(new Vector3(xs[i], 0f, 0f));
            var near = new Matrix4x4[4]; var far = new Matrix4x4[4];
            int n = TreeInstancer.Split(all, 0, 4, Vector3.zero, 50.5f, near, far, out int f);
            Assert.AreEqual(2, n);
            Assert.AreEqual(2, f);
            Assert.AreEqual(10f, near[0].m03);
            Assert.AreEqual(50f, near[1].m03);
            Assert.AreEqual(200f, far[0].m03);
            Assert.AreEqual(51f, far[1].m03);
            // A chunk in the middle of the list is read from its start.
            n = TreeInstancer.Split(all, 2, 2, Vector3.zero, 100f, near, far, out f);
            Assert.AreEqual(2, n);
            Assert.AreEqual(0, f);
        }

        [Test]
        public void AZoneLeftMustBeLeftALittleFurther()
        {
            Assert.IsTrue(DistanceCuller.IsNear(99f * 99f, 100f, false));
            Assert.IsFalse(DistanceCuller.IsNear(102f * 102f, 100f, false));
            Assert.IsTrue(DistanceCuller.IsNear(102f * 102f, 100f, true), "no flicker at the edge");
            Assert.IsFalse(DistanceCuller.IsNear(110f * 110f, 100f, true));
        }

        [Test]
        public void NearAndFarPicturesTakeTurns()
        {
            var culler = new GameObject("Culler").AddComponent<DistanceCuller>();
            Renderer near = Picture("Near"), far = Picture("Far");
            culler.zones = new[]
            {
                new DistanceCuller.Zone
                {
                    bounds = new Bounds(Vector3.zero, Vector3.one * 20f), distance = 50f,
                    near = new[] { near }, far = new[] { far }
                }
            };
            try
            {
                culler.Apply(new Vector3(55f, 0f, 0f));      // 45 m from the box's side
                Assert.IsTrue(near.enabled);
                Assert.IsFalse(far.enabled);
                culler.Apply(new Vector3(200f, 0f, 0f));
                Assert.IsFalse(near.enabled);
                Assert.IsTrue(far.enabled);
                culler.Apply(Vector3.zero);
                Assert.IsTrue(near.enabled);
                Assert.IsFalse(far.enabled);
            }
            finally
            {
                Object.DestroyImmediate(culler.gameObject);
                Object.DestroyImmediate(near.gameObject);
                Object.DestroyImmediate(far.gameObject);
            }
        }

        [Test]
        public void AZoneWithNothingFarJustHidesItsPictures()
        {
            var culler = new GameObject("Culler").AddComponent<DistanceCuller>();
            var near = Picture("Near");
            culler.zones = new[] { new DistanceCuller.Zone { bounds = new Bounds(Vector3.zero, Vector3.zero), distance = 80f, near = new[] { near } } };
            try
            {
                culler.Apply(new Vector3(0f, 0f, 81f));
                Assert.IsFalse(near.enabled);
                culler.Apply(new Vector3(0f, 0f, 79f));
                Assert.IsTrue(near.enabled);
            }
            finally
            {
                Object.DestroyImmediate(culler.gameObject);
                Object.DestroyImmediate(near.gameObject);
            }
        }
    }
}
