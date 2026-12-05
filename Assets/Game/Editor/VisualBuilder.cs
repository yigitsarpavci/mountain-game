using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Mountain.EditorTools
{
    /// <summary>The look: sky, picture processing, render quality, distant peaks and floodlights.</summary>
    static class VisualBuilder
    {
        const int LightMapWide = 2048, LightMapDeep = 1024;

        public static Material MakeSky(string folder)
        {
            string path = $"{folder}/Sky.mat";
            var sky = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!sky)
            {
                sky = new Material(Shader.Find("Mountain/Sky"));
                AssetDatabase.CreateAsset(sky, path);
            }
            RenderSettings.skybox = sky;
            return sky;
        }

        /// <summary>Switches the snow to its own shader and bakes where the floodlights fall.</summary>
        public static void SetUpSnow(string folder, Material snow, List<(Vector3 foot, Vector3 aim)> posts)
        {
            snow.shader = Shader.Find("Mountain/Snow");

            var area = MountainShape.Map;
            var values = new float[LightMapWide * LightMapDeep];
            float across = (area.MaxX - area.MinX) / LightMapWide, down = (area.MaxZ - area.MinZ) / LightMapDeep;
            int reachX = Mathf.CeilToInt(PisteLighting.Reach / across), reachZ = Mathf.CeilToInt(PisteLighting.Reach / down);
            foreach (var (foot, aim) in posts)
            {
                // The brightest spot is between the post and the middle of the run.
                var centre = Vector3.Lerp(foot, aim, 0.7f);
                int cx = Mathf.RoundToInt((centre.x - area.MinX) / across);
                int cz = Mathf.RoundToInt((centre.z - area.MinZ) / down);
                for (int y = Mathf.Max(0, cz - reachZ); y < Mathf.Min(LightMapDeep, cz + reachZ); y++)
                for (int x = Mathf.Max(0, cx - reachX); x < Mathf.Min(LightMapWide, cx + reachX); x++)
                {
                    float dx = (x - cx) * across, dz = (y - cz) * down;
                    float add = PisteLighting.Falloff(Mathf.Sqrt(dx * dx + dz * dz));
                    int i = y * LightMapWide + x;
                    values[i] = Mathf.Min(1f, values[i] + add * 0.8f);
                }
            }

            var map = new Texture2D(LightMapWide, LightMapDeep, TextureFormat.R8, true, true)
            {
                name = "PisteLight", wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color[values.Length];
            for (int i = 0; i < values.Length; i++) pixels[i] = new Color(values[i], 0f, 0f);
            map.SetPixels(pixels);
            map.Apply();
            string path = $"{folder}/PisteLight.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(map, path);

            snow.SetTexture("_PisteLight", map);
            // Where the picture lies on the ground: its corner, and one over its size.
            snow.SetVector("_PisteLightRect", new Vector4(area.MinX, area.MinZ, 1f / (area.MaxX - area.MinX), 1f / (area.MaxZ - area.MinZ)));
            EditorUtility.SetDirty(snow);
        }

        /// <summary>Ski tracks and boot prints are snow too, so the floodlights light them as well.</summary>
        public static void SetUpTracks(Material track, Material snow)
        {
            // The tracks keep their own shader, which sinks them into the snow as grooves.
            track.SetTexture("_PisteLight", snow.GetTexture("_PisteLight"));
            track.SetVector("_PisteLightRect", snow.GetVector("_PisteLightRect"));
            EditorUtility.SetDirty(track);
        }

        public static void BuildFloodlights(string folder, List<(Vector3 foot, Vector3 aim)> posts,
                                            RiderMotor rider, EnvironmentController environment, Material steel)
        {
            string path = $"{folder}/LampGlow.mat";
            var glow = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!glow)
            {
                glow = new Material(Shader.Find("Mountain/LampGlow"));
                AssetDatabase.CreateAsset(glow, path);
            }

            var parent = new GameObject("Floodlights").transform;
            var heads = new List<Vector3>();
            var aims = new List<Vector3>();
            foreach (var (foot, aim) in posts)
            {
                var toward = Vector3.ProjectOnPlane(aim - foot, Vector3.up).normalized;
                var root = new GameObject("Floodlight").transform;
                root.SetParent(parent);
                root.SetPositionAndRotation(foot, Quaternion.LookRotation(toward));
                float height = PisteLighting.PostHeight;
                var post = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, root, steel,
                    new Vector3(0f, height * 0.5f, 0f), new Vector3(0.16f, height * 0.5f, 0.16f));
                post.gameObject.isStatic = true;
                var box = PrototypeSceneBuilder.Part(PrimitiveType.Cube, root, steel,
                    new Vector3(0f, height, 0.3f), new Vector3(0.75f, 0.26f, 0.5f));
                box.localRotation = Quaternion.Euler(28f, 0f, 0f);
                var lens = PrototypeSceneBuilder.Part(PrimitiveType.Cube, root, glow,
                    new Vector3(0f, height - 0.13f, 0.37f), new Vector3(0.62f, 0.06f, 0.38f));
                lens.localRotation = box.localRotation;
                // A glowing strip on the back too, so lit lamps can be seen from up the hill.
                PrototypeSceneBuilder.Part(PrimitiveType.Cube, root, glow,
                    new Vector3(0f, height + 0.14f, 0.2f), new Vector3(0.66f, 0.07f, 0.12f));
                heads.Add(foot + Vector3.up * height + toward * 0.6f);
                aims.Add(aim);
            }

            var pool = new GameObject("Nearby Lamps").AddComponent<NearbyLamps>();
            pool.rider = rider;
            pool.environment = environment;
            pool.heads = heads.ToArray();
            pool.aims = aims.ToArray();
            pool.lights = new Light[6];
            for (int i = 0; i < pool.lights.Length; i++)
            {
                var light = new GameObject("Lamp Light").AddComponent<Light>();
                light.transform.SetParent(pool.transform);
                light.type = LightType.Spot;
                light.color = new Color(1f, 0.86f, 0.62f);
                light.range = 36f;
                light.spotAngle = 110f;
                light.innerSpotAngle = 60f;
                light.enabled = false;
                pool.lights[i] = light;
            }
        }

        /// <summary>
        /// Noise folded about its middle and sharpened, octave on octave, each riding on the one
        /// below: it makes crests, spurs and the gullies between them, as a real range has.
        /// </summary>
        static float Ridged(float x, float z)
        {
            float sum = 0f, size = 0.5f, carried = 1f;
            for (int octave = 0; octave < 5; octave++)
            {
                float fold = 1f - Mathf.Abs(Mathf.PerlinNoise(x, z) * 2f - 1f);
                fold *= fold * carried;
                carried = Mathf.Clamp01(fold * 2.2f);
                sum += fold * size;
                size *= 0.52f;
                x = x * 2.07f + 11.3f;
                z = z * 2.07f + 5.9f;
            }
            return Mathf.Clamp01(sum * 1.15f);
        }

        /// <summary>Mountain ranges all round, so the world does not end at the edge of the map.</summary>
        public static void BuildDistantPeaks(string folder, Material rock)
        {
            const int around = 1500, rings = 70;
            var vertices = new Vector3[around * rings];
            var triangles = new List<int>();
            for (int r = 0; r < rings; r++)
            for (int a = 0; a < around; a++)
            {
                float angle = a * Mathf.PI * 2f / around;
                float t = r / (rings - 1f);
                float cx = Mathf.Cos(angle), cz = Mathf.Sin(angle);
                // Round the whole map, however wide: nearer north and south than east and west.
                var land = MountainShape.Map;
                float middle = (land.MinX + land.MaxX) * 0.5f;
                float out_ = Mathf.Lerp(0f, 1700f, t);
                float x = middle + cx * ((land.MaxX - land.MinX) * 0.5f + 1200f + out_), z = cz * (land.MaxZ + 1700f + out_);
                // Some stretches of the horizon carry great massifs, others low saddles.
                float massif = Mathf.SmoothStep(0.25f, 1f, Mathf.PerlinNoise(cx * 2.3f + 40f, cz * 2.3f + 40f) * 1.35f - 0.1f);
                float ridges = Ridged(x / 760f + 31.7f, z / 760f + 17.2f);
                // Two crests, one behind the other, so near spurs stand against farther summits.
                float front = Mathf.Exp(-Mathf.Pow((t - 0.3f) / 0.17f, 2f)), back = Mathf.Exp(-Mathf.Pow((t - 0.74f) / 0.2f, 2f));
                float shape = Mathf.Max(front * 0.66f, back);
                float foot = Mathf.Sin(Mathf.Clamp01(t * 1.04f) * Mathf.PI);
                // The feet stay high enough to meet the far snow, so no summit seems to float.
                float height = -940f + foot * 520f + shape * (150f + massif * 380f + ridges * 620f)
                               + (Ridged(x / 190f + 3.3f, z / 190f + 71f) - 0.4f) * 85f * foot;
                vertices[r * around + a] = new Vector3(x, height, z);
            }
            for (int r = 0; r < rings - 1; r++)
            for (int a = 0; a < around; a++)
            {
                int i = r * around + a, j = r * around + (a + 1) % around;
                triangles.AddRange(new[] { i, j, i + around, j, j + around, i + around });
            }

            var mesh = new Mesh { name = "DistantPeaks", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.triangles = triangles.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            string path = $"{folder}/DistantPeaks.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);

            var go = new GameObject("Distant Peaks");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = rock;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>Filmic tone, a soft glow on bright things, a little contrast and a vignette.</summary>
        public static void SetUpPicture(string folder, Camera camera)
        {
            string path = $"{folder}/Picture.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            T Add<T>() where T : VolumeComponent
            {
                var component = profile.Add<T>(true);
                component.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(component, profile);
                return component;
            }
            // ACES, as film and real cameras roll off bright snow, with the exposure raised to
            // keep snow white; cool shade and warm sunlight, as at altitude.
            Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
            var bloom = Add<Bloom>();
            bloom.threshold.Override(1.0f);
            bloom.intensity.Override(0.5f);
            bloom.scatter.Override(0.7f);
            var grade = Add<ColorAdjustments>();
            grade.postExposure.Override(0.4f);
            grade.contrast.Override(12f);
            grade.saturation.Override(4f);
            var balance = Add<WhiteBalance>();
            balance.temperature.Override(-1f);
            var tone = Add<SplitToning>();
            tone.shadows.Override(new Color(0.47f, 0.51f, 0.6f));
            tone.highlights.Override(new Color(0.62f, 0.56f, 0.48f));
            tone.balance.Override(25f);
            var vignette = Add<Vignette>();
            vignette.intensity.Override(0.18f);
            vignette.smoothness.Override(0.5f);
            EditorUtility.SetDirty(profile);

            var volume = new GameObject("Picture").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            volume.sharedProfile = profile;

            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.None;      // MSAA handles the edges without a second pass
        }

        /// <summary>Longer, sharper shadows and smoother edges. The phone and web profile stays lighter.</summary>
        public static void SetUpQuality()
        {
            UniversalRenderPipelineAsset Tune(string name, float shadows, int msaa, float scale)
            {
                var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>($"Assets/Settings/{name}.asset");
                if (!asset) return null;
                asset.shadowDistance = shadows;
                asset.msaaSampleCount = msaa;
                asset.renderScale = scale;
                EditorUtility.SetDirty(asset);
                return asset;
            }
            var desktop = Tune("PC_RPAsset", 150f, 4, 1f);
            var light = Tune("Mobile_RPAsset", 60f, 1, 1f);     // 4x edges and HDR are for the desktop only
            // One 1024 map stretched over 70 m made shadows of blocks about 14 cm across. A sharper
            // map, a close-up slice of its own and soft edges bring that to about 2 cm near the rider.
            if (light) Shadows(light, 2048, 2, SoftShadowQuality.Low);
            if (!desktop) return;
            // The widest filter: edges as soft as a real shadow's, with no steps in them.
            Shadows(desktop, 2048, 3, SoftShadowQuality.High);
            desktop.cascadeBorder = 0.2f;
            // Each cascade draws its shadow casters afresh. Three do: about 18, 54 and 150 m.
            desktop.shadowCascadeCount = 3;
            desktop.cascade3Split = new Vector2(0.12f, 0.36f);
            // Nothing here looks through itself, so no copy of the picture is needed.
            desktop.supportsCameraOpaqueTexture = false;
        }

        /// <summary>
        /// Shadow sharpness. The pipeline asset offers these only to its inspector, so they are
        /// written through its saved fields.
        /// </summary>
        static void Shadows(UniversalRenderPipelineAsset asset, int resolution, int cascades, SoftShadowQuality quality)
        {
            var saved = new SerializedObject(asset);
            saved.FindProperty("m_MainLightShadowmapResolution").intValue = resolution;
            saved.FindProperty("m_ShadowCascadeCount").intValue = cascades;
            saved.FindProperty("m_SoftShadowsSupported").boolValue = true;
            saved.FindProperty("m_SoftShadowQuality").intValue = (int)quality;
            if (cascades == 2) saved.FindProperty("m_Cascade2Split").floatValue = 0.22f;
            saved.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }
    }
}
