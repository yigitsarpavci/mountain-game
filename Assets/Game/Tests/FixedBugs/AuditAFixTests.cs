using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    /// <summary>Regression tests for the denetim-a review pass (UI, Village, Lifts, Npc).</summary>
    public class AuditAFixTests
    {
        [Test]
        public void PropBatcher_BakeAfterLateAdd_KeepsEarlierInstances()
        {
            var go = new GameObject("batcher");
            try
            {
                var batcher = go.AddComponent<InstancedPropBatcher>();
                var mesh = ResortProps.PrimitiveMesh(PrimitiveType.Cube);
                var mat = ResortProps.Surface("AuditATest", Color.white);
                for (int i = 0; i < 5; i++)
                    batcher.Add(mesh, mat, Matrix4x4.TRS(new Vector3(i * 10f, 0f, 0f), Quaternion.identity, Vector3.one), 100f);
                batcher.Bake(160f);
                Assert.AreEqual(5, batcher.InstanceCount);

                // Another group added later, and one more into the first: the next bake must not wipe anything.
                batcher.Add(mesh, mat, Matrix4x4.TRS(new Vector3(500f, 0f, 0f), Quaternion.identity, Vector3.one), 100f);
                batcher.Add(mesh, mat, Matrix4x4.identity, 200f);
                batcher.Bake(160f);
                Assert.AreEqual(7, batcher.InstanceCount);

                batcher.Bake(160f);     // nothing new: unchanged
                Assert.AreEqual(7, batcher.InstanceCount);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void MenuTransition_WorksWithoutAnExistingCanvasGroup()
        {
            var go = new GameObject("page", typeof(RectTransform));
            try
            {
                var transition = go.AddComponent<MenuTransition>();
                Assert.DoesNotThrow(() => transition.Play(Vector2.zero, new Vector2(-20f, 0f)));
                Assert.IsNotNull(go.GetComponent<CanvasGroup>());
                Assert.AreEqual(0f, go.GetComponent<CanvasGroup>().alpha);
                var fade = new GameObject("fade", typeof(RectTransform)).AddComponent<BackdropFade>();
                try { Assert.DoesNotThrow(() => fade.FadeIn()); }
                finally { Object.DestroyImmediate(fade.gameObject); }
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void HudVectorElements_IgnoreNaN()
        {
            var arc = new SpeedArcElement();
            arc.SetFill(float.NaN);
            var fill = typeof(SpeedArcElement).GetField("fill", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsFalse(float.IsNaN((float)fill.GetValue(arc)));

            var bar = new AltitudeBarElement();
            bar.SetProgress(float.NaN);
            var progress = typeof(AltitudeBarElement).GetField("progress", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsFalse(float.IsNaN((float)progress.GetValue(bar)));
        }
    }
}
