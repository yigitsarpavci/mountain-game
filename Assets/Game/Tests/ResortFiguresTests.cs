using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>The resort groups' people use the crowd's skinned figure pipeline, never primitive capsule bodies.</summary>
    public class ResortFiguresTests
    {
        static string Source(string relative) =>
            System.IO.File.ReadAllText(System.IO.Path.Combine(Application.dataPath, "Game/Scripts", relative));

        [Test]
        public void ResortLifeNpcAndApresSkiPeopleAreNotBuiltFromCapsulesOrSpheres()
        {
            string life = Source("Npc/ResortLifeNpc.cs");
            string apres = Source("Village/ApresSkiLife.cs");
            foreach (var src in new[] { life, apres })
            {
                StringAssert.Contains("ResortFigures.Make", src);
                StringAssert.DoesNotContain("PrimitiveType.Capsule, jacket", src);
                StringAssert.DoesNotContain("\"Torso\"", src);
                StringAssert.DoesNotContain("new GameObject(\"Head\")", src);
            }
        }

        [Test]
        public void FigureRootCarriesFarMeshAndNoPrimitiveBody()
        {
            var parent = new GameObject("test").transform;
            try
            {
                var f = ResortFigures.Make(parent, "Kid", 5, 0.65f);
                Assert.AreEqual(0.65f, f.root.localScale.y, 1e-4f);
                Assert.IsNotNull(f.root.GetComponent<MeshFilter>());
                Assert.AreEqual(0, f.root.childCount, "no capsule/sphere parts under a figure root");
                Assert.IsNull(f.puppet);
            }
            finally { Object.DestroyImmediate(parent.gameObject); }
        }

        [Test]
        public void TickWithoutCrowdHidesInsteadOfThrowing()
        {
            var parent = new GameObject("test").transform;
            try
            {
                var f = ResortFigures.Make(parent, "P", 0);
                if (ResortFigures.Available) Assert.Pass("a crowd exists in this scene");
                f.Tick(1f, 100f, default, MoveKind.Walk, 0.016f, ResortFigures.Far.Stand);
                Assert.IsNull(f.puppet);
                Assert.IsFalse(f.root.GetComponent<MeshRenderer>().enabled);
            }
            finally { Object.DestroyImmediate(parent.gameObject); }
        }
    }
}
