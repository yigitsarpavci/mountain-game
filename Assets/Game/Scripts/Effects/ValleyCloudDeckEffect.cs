using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain
{
    /// <summary>
    /// Renders soft 3D alpine cloud layers:
    /// 1) Morning valley fog / thermal cloud inversion sitting over the valley floor,
    ///    gorgeous from the summit at sunrise and gently enveloping lower runs.
    /// 2) Peak-wrapping cloud wreaths that drift around high summits in cloudy/stormy weather.
    /// Zero per-frame allocations; created at runtime by EnvironmentController.
    /// </summary>
    public class ValleyCloudDeckEffect : MonoBehaviour
    {
        static readonly int CloudColorId = Shader.PropertyToID("_CloudColor");
        static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");
        static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        static readonly int NoiseScaleId = Shader.PropertyToID("_NoiseScale");
        static readonly int DriftId = Shader.PropertyToID("_Drift");
        static readonly int CoverageId = Shader.PropertyToID("_Coverage");

        Mesh discMesh;
        MeshRenderer valleyLower, valleyUpper, peakWreathLower, peakWreathUpper;
        Material valleyLowerMat, valleyUpperMat, peakLowerMat, peakUpperMat;

        public float ValleyCeilingY { get; private set; }

        public static ValleyCloudDeckEffect Create(Transform parent)
        {
            var go = new GameObject("Alpine Cloud Decks");
            go.transform.SetParent(parent, false);
            var deck = go.AddComponent<ValleyCloudDeckEffect>();
            deck.Build();
            return deck;
        }

        void Build()
        {
            var shader = Shader.Find("Mountain/ValleyCloud");
            if (!shader) return;

            discMesh = BuildCloudDiscMesh(radius: 1f, rings: 4, segments: 24);
            var map = MountainShape.Map;
            float villageY = MountainShape.VillageHeight;
            ValleyCeilingY = villageY + 42f;
            float summitY = MountainShape.Height(map.Spawn.x, map.Spawn.y);
            var centre = new Vector2((map.MinX + map.MaxX) * 0.5f, (map.MinZ + map.MaxZ) * 0.5f);

            float across = Mathf.Max(map.MaxX - map.MinX, map.MaxZ - map.MinZ) * 0.5f;      // the sea of cloud fills the whole valley
            // Two offset valley cloud inversion layers create a deep, billowing sea of clouds.
            valleyLower = MakeLayer("Valley Inversion Lower", shader, new Vector3(centre.x, villageY + 14f, centre.y),
                                    across + 700f, 0.0017f, out valleyLowerMat);
            valleyUpper = MakeLayer("Valley Inversion Upper", shader, new Vector3(centre.x, villageY + 42f, centre.y),
                                    across + 1000f, 0.0013f, out valleyUpperMat);

            // Peak-wrapping cloud bands sitting near the high summit shoulders.
            var peakCentre = map.Spawn;
            peakWreathLower = MakeLayer("Peak Cloud Wreath Lower", shader, new Vector3(peakCentre.x, summitY - 38f, peakCentre.y),
                                        1550f, 0.0028f, out peakLowerMat);
            peakWreathUpper = MakeLayer("Peak Cloud Wreath Upper", shader, new Vector3(peakCentre.x, summitY + 18f, peakCentre.y),
                                        1800f, 0.0022f, out peakUpperMat);
        }

        MeshRenderer MakeLayer(string name, Shader shader, Vector3 position, float radius, float noiseScale, out Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.position = position;
            go.transform.localScale = new Vector3(radius, 1f, radius);

            mat = new Material(shader) { name = name + "Mat" };
            mat.SetFloat(NoiseScaleId, noiseScale);

            go.AddComponent<MeshFilter>().sharedMesh = discMesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.enabled = false;
            return renderer;
        }

        public void Apply(in SkyState sky, Vector3 wind, bool indoors)
        {
            if (!valleyLower) return;

            var drift = new Vector4(wind.x * 0.0022f + 0.004f, wind.z * 0.0022f + 0.002f, 0f, 0f);
            Color cloudLit = Color.Lerp(Color.Lerp(sky.Sky, Color.white, 0.62f),
                                        new Color(0.24f, 0.30f, 0.44f), sky.Night * 0.85f);
            Color cloudShade = Color.Lerp(sky.Ambient * 1.15f, sky.Sky * 0.82f, 0.45f);

            // Morning valley inversion sea of clouds.
            float inv = indoors ? 0f : sky.ValleyInversion;
            UpdateLayer(valleyLower, valleyLowerMat, inv * 0.62f, 0.72f, cloudLit, cloudShade, drift);
            UpdateLayer(valleyUpper, valleyUpperMat, inv * 0.46f, 0.54f, cloudLit, cloudShade, drift * 1.35f);

            // Peak-wrapping cloud wreaths in cloudy / snowing / blizzard / foggy weather.
            float peak = indoors ? 0f : Mathf.Clamp01((sky.PeakCloudCover - 0.14f) / 0.86f);
            Color peakLit = Color.Lerp(cloudLit, sky.Sky * 1.05f, sky.Whiteout * 0.5f);
            UpdateLayer(peakWreathLower, peakLowerMat, peak * 0.48f, Mathf.Lerp(0.35f, 0.78f, peak), peakLit, cloudShade, drift * 1.8f);
            UpdateLayer(peakWreathUpper, peakUpperMat, peak * 0.38f, Mathf.Lerp(0.28f, 0.68f, peak), peakLit, cloudShade, drift * 2.2f);
        }

        static void UpdateLayer(MeshRenderer renderer, Material mat, float opacity, float coverage,
                                Color lit, Color shade, Vector4 drift)
        {
            bool visible = opacity > 0.01f;
            if (renderer.enabled != visible) renderer.enabled = visible;
            if (!visible) return;
            mat.SetColor(CloudColorId, lit);
            mat.SetColor(ShadowColorId, shade);
            mat.SetFloat(OpacityId, Mathf.Clamp01(opacity));
            mat.SetFloat(CoverageId, Mathf.Clamp01(coverage));
            mat.SetVector(DriftId, drift);
        }

        static Mesh BuildCloudDiscMesh(float radius, int rings, int segments)
        {
            int vertCount = 1 + rings * segments;
            var verts = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var tris = new int[segments * 3 + (rings - 1) * segments * 6];

            verts[0] = Vector3.zero;
            uvs[0] = new Vector2(0.5f, 0.5f);
            int idx = 1;
            for (int r = 1; r <= rings; r++)
            {
                float frac = r / (float)rings;
                float rad = frac * radius;
                for (int s = 0; s < segments; s++)
                {
                    float ang = s * Mathf.PI * 2f / segments;
                    float cx = Mathf.Cos(ang), cz = Mathf.Sin(ang);
                    verts[idx] = new Vector3(cx * rad, 0f, cz * rad);
                    uvs[idx] = new Vector2(0.5f + cx * 0.5f * frac, 0.5f + cz * 0.5f * frac);
                    idx++;
                }
            }

            int t = 0;
            for (int s = 0; s < segments; s++)
            {
                int next = (s + 1) % segments;
                tris[t++] = 0;
                tris[t++] = 1 + next;
                tris[t++] = 1 + s;
            }
            for (int r = 1; r < rings; r++)
            {
                int inner = 1 + (r - 1) * segments;
                int outer = 1 + r * segments;
                for (int s = 0; s < segments; s++)
                {
                    int next = (s + 1) % segments;
                    tris[t++] = inner + s; tris[t++] = inner + next; tris[t++] = outer + s;
                    tris[t++] = inner + next; tris[t++] = outer + next; tris[t++] = outer + s;
                }
            }

            var mesh = new Mesh { name = "AlpineCloudDisc" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        void OnDestroy()
        {
            if (valleyLowerMat) Destroy(valleyLowerMat);
            if (valleyUpperMat) Destroy(valleyUpperMat);
            if (peakLowerMat) Destroy(peakLowerMat);
            if (peakUpperMat) Destroy(peakUpperMat);
            if (discMesh) Destroy(discMesh);
        }
    }
}
