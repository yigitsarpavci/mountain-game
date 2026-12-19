using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Mountain
{
    /// <summary>
    /// Shafts of sunlight through gaps in ridges, trees and cloud ("god rays"), screen-space:
    /// the bright open sky is picked out at a quarter of the resolution, smeared toward the
    /// sun in three passes, and added back over the picture. Desktop only: it is added to the
    /// PC renderer and does nothing at night, in thick weather or with the sun behind you.
    /// </summary>
    public class SunShaftsFeature : ScriptableRendererFeature
    {
        [System.Serializable]
        public class Settings
        {
            public Shader shader;
            [Range(0f, 3f)] public float intensity = 0.9f;
            [Range(0.5f, 1f)] public float decay = 0.94f;
            [Range(0f, 1f)] public float threshold = 0.55f;
            public RenderPassEvent when = RenderPassEvent.BeforeRenderingPostProcessing;
        }

        /// <summary>Set by the weather: 0 turns the shafts off (night, cloud, blizzard).</summary>
        public static float Strength = 1f;

        // Domain reload may be off: a new Play session must not start with the last session's weather.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Strength = 1f;

        public Settings settings = new();
        Material material;
        Pass pass;

        public override void Create()
        {
            if (!settings.shader) settings.shader = Shader.Find("Hidden/Mountain/SunShafts");
            if (settings.shader && !material) material = CoreUtils.CreateEngineMaterial(settings.shader);
            pass = new Pass(material, settings) { renderPassEvent = settings.when };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!material || Strength <= 0.01f) return;
            var type = renderingData.cameraData.cameraType;
            if (type != CameraType.Game) return;
            pass.ConfigureInput(ScriptableRenderPassInput.Depth);
            renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(material);

        class Pass : ScriptableRenderPass
        {
            static readonly int SunId = Shader.PropertyToID("_SunScreen"),
                                ParamsId = Shader.PropertyToID("_ShaftParams"),
                                ColourId = Shader.PropertyToID("_ShaftColour"),
                                DepthId = Shader.PropertyToID("_ShaftDepth"),
                                StepId = Shader.PropertyToID("_ShaftStep");

            readonly Material material;
            readonly Settings settings;

            public Pass(Material material, Settings settings)
            {
                this.material = material;
                this.settings = settings;
                requiresIntermediateTexture = true;
            }

            class PassData
            {
                public TextureHandle source, depth;
                public Material material;
                public int shaderPass;
                public float step;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                var cameraData = frame.Get<UniversalCameraData>();
                var lightData = frame.Get<UniversalLightData>();
                if (resources.isActiveTargetBackBuffer) return;
                int main = lightData.mainLightIndex;
                if (main < 0) return;
                var light = lightData.visibleLights[main];
                if (light.lightType != LightType.Directional) return;

                // Where the sun is on the screen; off it a little is still fine, the glow reaches in.
                var camera = cameraData.camera;
                Vector3 toSun = -(Vector3)light.localToWorldMatrix.GetColumn(2);
                if (toSun.y < -0.02f) return;           // below the horizon
                var viewport = camera.WorldToViewportPoint(camera.transform.position + toSun * 1000f);
                if (viewport.z <= 0f) return;           // behind us
                float off = Mathf.Max(Mathf.Abs(viewport.x - 0.5f), Mathf.Abs(viewport.y - 0.5f));
                float facing = Mathf.Clamp01(1f - (off - 0.5f) / 0.6f);
                // Low sun throws the longest, strongest beams.
                float low = Mathf.Lerp(1.25f, 0.75f, Mathf.Clamp01(toSun.y / 0.8f));
                float strength = settings.intensity * facing * low * Strength;
                if (strength < 0.01f) return;

                var colour = light.finalColor;
                float peak = Mathf.Max(colour.r, Mathf.Max(colour.g, colour.b));
                if (peak > 1e-4f) colour /= peak;
                material.SetVector(SunId, new Vector4(viewport.x, viewport.y, camera.aspect, 0f));
                material.SetVector(ParamsId, new Vector4(strength, settings.decay, settings.threshold, 0f));
                material.SetColor(ColourId, colour);

                var desc = resources.cameraColor.GetDescriptor(graph);
                desc.width = Mathf.Max(1, desc.width / 4);
                desc.height = Mathf.Max(1, desc.height / 4);
                desc.depthBufferBits = DepthBits.None;
                desc.msaaSamples = MSAASamples.None;
                desc.clearBuffer = false;
                desc.filterMode = FilterMode.Bilinear;
                desc.name = "Sun Shafts A";
                var a = graph.CreateTexture(desc);
                desc.name = "Sun Shafts B";
                var b = graph.CreateTexture(desc);

                Draw(graph, "Sun Shafts: sky", resources.cameraColor, resources.cameraDepthTexture, a, 0, 0f);
                // Three smears of falling reach: together they cover the screen.
                Draw(graph, "Sun Shafts: smear 1", a, TextureHandle.nullHandle, b, 1, 1f);
                Draw(graph, "Sun Shafts: smear 2", b, TextureHandle.nullHandle, a, 1, 0.33f);
                Draw(graph, "Sun Shafts: smear 3", a, TextureHandle.nullHandle, b, 1, 0.11f);
                Draw(graph, "Sun Shafts: add", b, TextureHandle.nullHandle, resources.cameraColor, 2, 0f);
            }

            void Draw(RenderGraph graph, string name, TextureHandle source, TextureHandle depth, TextureHandle target, int shaderPass, float step)
            {
                using var builder = graph.AddRasterRenderPass<PassData>(name, out var data);
                data.source = source;
                data.depth = depth;
                data.material = material;
                data.shaderPass = shaderPass;
                data.step = step;
                builder.UseTexture(source);
                if (depth.IsValid()) builder.UseTexture(depth);
                builder.SetRenderAttachment(target, 0);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (PassData d, RasterGraphContext context) =>
                {
                    if (d.depth.IsValid()) d.material.SetTexture(DepthId, d.depth);
                    // Recorded into the command list, so each smear keeps its own reach: all the
                    // passes share one material, whose own values are only read when they run.
                    context.cmd.SetGlobalFloat(StepId, d.step);
                    Blitter.BlitTexture(context.cmd, d.source, new Vector4(1f, 1f, 0f, 0f), d.material, d.shaderPass);
                });
            }
        }
    }
}
