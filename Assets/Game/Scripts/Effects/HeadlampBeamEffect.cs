using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain
{
    /// <summary>
    /// Renders a soft volumetric light cone attached to the rider's headlamp at night,
    /// cutting through cold mountain air, fog, and falling snow without scene edits.
    /// </summary>
    public class HeadlampBeamEffect : MonoBehaviour
    {
        static readonly int BeamColorId = Shader.PropertyToID("_BeamColor");
        static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        static readonly int HazeDensityId = Shader.PropertyToID("_HazeDensity");

        Mesh coneMesh;
        Material beamMaterial;
        MeshRenderer beamRenderer;

        public float CurrentIntensity { get; private set; }

        public static HeadlampBeamEffect AttachTo(Light headlamp)
        {
            if (!headlamp) return null;
            var existing = headlamp.GetComponentInChildren<HeadlampBeamEffect>(true);
            if (existing) return existing;

            var go = new GameObject("Headlamp Beam");
            go.transform.SetParent(headlamp.transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, 0.06f);
            go.transform.localRotation = Quaternion.identity;
            var effect = go.AddComponent<HeadlampBeamEffect>();
            effect.Build(headlamp);
            return effect;
        }

        void Build(Light headlamp)
        {
            float length = Mathf.Clamp(headlamp.range * 0.48f, 14f, 26f);
            float halfAngleRad = Mathf.Clamp(headlamp.spotAngle * 0.44f, 16f, 36f) * Mathf.Deg2Rad;
            float farRadius = Mathf.Tan(halfAngleRad) * length;

            coneMesh = BuildConeMesh(nearRadius: 0.055f, farRadius: farRadius, length: length, sides: 24, rings: 5);

            var shader = Shader.Find("Mountain/HeadlampBeam");
            if (!shader) return;
            beamMaterial = new Material(shader) { name = "HeadlampBeamRuntime" };

            var filter = gameObject.AddComponent<MeshFilter>();
            filter.sharedMesh = coneMesh;

            beamRenderer = gameObject.AddComponent<MeshRenderer>();
            beamRenderer.sharedMaterial = beamMaterial;
            beamRenderer.shadowCastingMode = ShadowCastingMode.Off;
            beamRenderer.receiveShadows = false;
            beamRenderer.lightProbeUsage = LightProbeUsage.Off;
            beamRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            beamRenderer.enabled = false;
        }

        /// <summary>Updates cone visibility, colour, and atmospheric air-scatter density.</summary>
        public void Apply(float lampGlow, float hazeDensity, Color beamColor, bool indoors)
        {
            if (!beamRenderer || !beamMaterial) return;
            float intensity = indoors ? 0f : Mathf.Clamp01(lampGlow) * 0.24f;
            CurrentIntensity = intensity;
            bool visible = intensity > 0.002f;
            if (beamRenderer.enabled != visible) beamRenderer.enabled = visible;
            if (!visible) return;

            beamMaterial.SetColor(BeamColorId, beamColor);
            beamMaterial.SetFloat(IntensityId, intensity);
            beamMaterial.SetFloat(HazeDensityId, Mathf.Clamp(hazeDensity, 0.25f, 2f));
        }

        /// <summary>Creates an open truncated cone along +Z with smooth normals and lengthwise UV.y in [0, 1].</summary>
        public static Mesh BuildConeMesh(float nearRadius, float farRadius, float length, int sides = 24, int rings = 5)
        {
            sides = Mathf.Max(8, sides);
            rings = Mathf.Max(2, rings);
            int stride = sides + 1;
            int vertCount = stride * (rings + 1);
            var verts = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var tris = new int[sides * rings * 6];

            float slopeZ = -(farRadius - nearRadius) / Mathf.Max(length, 0.01f);
            for (int r = 0; r <= rings; r++)
            {
                float v = r / (float)rings;
                float z = v * length;
                float radius = Mathf.Lerp(nearRadius, farRadius, v);
                for (int s = 0; s <= sides; s++)
                {
                    float u = s / (float)sides;
                    float ang = u * Mathf.PI * 2f;
                    float cx = Mathf.Cos(ang), sy = Mathf.Sin(ang);
                    int idx = r * stride + s;
                    verts[idx] = new Vector3(cx * radius, sy * radius, z);
                    normals[idx] = new Vector3(cx, sy, slopeZ).normalized;
                    uvs[idx] = new Vector2(u, v);
                }
            }

            int t = 0;
            for (int r = 0; r < rings; r++)
            for (int s = 0; s < sides; s++)
            {
                int a = r * stride + s;
                int b = a + 1;
                int c = a + stride;
                int d = c + 1;
                tris[t++] = a; tris[t++] = c; tris[t++] = b;
                tris[t++] = b; tris[t++] = c; tris[t++] = d;
            }

            var mesh = new Mesh { name = "HeadlampBeamCone" };
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        void OnDestroy()
        {
            if (beamMaterial) Destroy(beamMaterial);
            if (coneMesh) Destroy(coneMesh);
        }
    }
}
