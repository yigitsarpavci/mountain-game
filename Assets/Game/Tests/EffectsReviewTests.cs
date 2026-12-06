using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain.Tests
{
    /// <summary>Checks on the shaders, sounds and effects after the graphics and audio review.</summary>
    public class EffectsReviewTests
    {
        static readonly string[] OwnShaders =
        {
            "Mountain/Snow", "Mountain/Surface", "Mountain/SnowTrack", "Mountain/Sky", "Mountain/DistantPeaks",
            "Mountain/LampGlow", "Mountain/Flag", "Mountain/SignText", "Hidden/Mountain/SunShafts"
        };

        static bool HasLightMode(Shader shader, string lightMode)
        {
            var tag = new ShaderTagId("LightMode");
            for (int i = 0; i < shader.passCount; i++)
                if (string.Equals(shader.FindPassTagValue(i, tag).name, lightMode, System.StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        [Test]
        public void OwnShadersCompile()
        {
            foreach (var name in OwnShaders)
            {
                var shader = Shader.Find(name);
                Assert.IsNotNull(shader, name + " is missing");
                Assert.IsFalse(ShaderUtil.ShaderHasError(shader), name + " has compile errors");
            }
        }

        [Test]
        public void SnowHasItsOwnDepthAndShadowPasses()
        {
            // Its own passes (not URP Lit's, through UsePass) keep the snow SRP-Batcher friendly.
            var snow = Shader.Find("Mountain/Snow");
            Assert.IsNotNull(snow);
            foreach (var mode in new[] { "UniversalForward", "ShadowCaster", "DepthOnly", "DepthNormals" })
                Assert.IsTrue(HasLightMode(snow, mode), "snow lacks " + mode);
        }

        [Test]
        public void FlagsAreInTheDepthNormalsTexture()
        {
            var flag = Shader.Find("Mountain/Flag");
            Assert.IsNotNull(flag);
            Assert.IsTrue(HasLightMode(flag, "DepthNormals"));
        }

        [Test]
        public void NearAndFarTakeComplementaryPixels()
        {
            Assert.AreEqual(0u, DistanceCuller.FadeCode(1f, false), "whole: not fading");
            // Share of the screen a code keeps: 0 is whole, otherwise the low byte.
            uint Kept(uint code) => code == 0u ? 255u : code & 255u;
            for (int step = 0; step <= 100; step++)
            {
                DistanceCuller.FadeCodes(step / 100f, out uint near, out uint far);
                Assert.AreEqual(255u, Kept(near) + Kept(far), "every pixel drawn exactly once at " + step + "%");
                if (far != 0u) Assert.AreNotEqual(0u, far & 256u, "the far picture takes the other pixels");
                if (near != 0u && Kept(near) > 0u) Assert.AreEqual(0u, near & 256u);
            }
            Assert.AreEqual(0u, DistanceCuller.FadeCode(0f, false) & 255u, "a share of nothing hides");
            Assert.AreNotEqual(0u, DistanceCuller.FadeCode(0f, false));
        }

        [Test]
        public void ZonesDissolveOverSeveralSteps()
        {
            var culler = new GameObject("Culler").AddComponent<DistanceCuller>();
            var near = new GameObject("Near").AddComponent<MeshRenderer>();
            var far = new GameObject("Far").AddComponent<MeshRenderer>();
            culler.zones = new[]
            {
                new DistanceCuller.Zone
                {
                    bounds = new Bounds(Vector3.zero, Vector3.one * 20f), distance = 50f,
                    near = new Renderer[] { near }, far = new Renderer[] { far }
                }
            };
            try
            {
                culler.Apply(new Vector3(55f, 0f, 0f), 0.25f);      // first look: at once
                Assert.IsTrue(near.enabled);
                Assert.IsFalse(far.enabled);
                Assert.AreEqual(0u, near.GetShaderUserValue());

                culler.Apply(new Vector3(200f, 0f, 0f), 0.25f);     // part way
                Assert.IsTrue(near.enabled);
                Assert.IsTrue(far.enabled, "both drawn while they dissolve");
                Assert.AreNotEqual(0u, near.GetShaderUserValue());

                for (int i = 0; i < 4; i++) culler.Apply(new Vector3(200f, 0f, 0f), 0.25f);
                Assert.IsFalse(near.enabled);
                Assert.IsTrue(far.enabled);
                Assert.AreEqual(0u, far.GetShaderUserValue(), "settled: no dissolve left");
            }
            finally
            {
                Object.DestroyImmediate(culler.gameObject);
                Object.DestroyImmediate(near.gameObject);
                Object.DestroyImmediate(far.gameObject);
                Shader.DisableKeyword(DistanceCuller.FadeKeyword);
            }
        }

        [Test]
        public void ASilentLoopTakesANewClipAtOnce()
        {
            var a = AudioClip.Create("A", 4410, 1, 44100, false);
            var b = AudioClip.Create("B", 4410, 1, 44100, false);
            var holder = new GameObject("Voice Holder");
            try
            {
                var voice = Voice3D.Make("Voice", holder.transform, Vector3.zero, a, 70f);
                voice.Clip = b;
                Assert.AreSame(b, voice.Clip);
                Assert.AreSame(b, voice.GetComponent<AudioSource>().clip, "nothing sounding, so nothing to fade out");
            }
            finally
            {
                Object.DestroyImmediate(holder);
                Object.DestroyImmediate(a);
                Object.DestroyImmediate(b);
            }
        }
    }
}
