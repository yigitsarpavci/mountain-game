using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The jet rig worn over the wingsuit in the backpack's place (modelled in Tools/Blender/rider_jet.py): a faired container
    /// with two small turbines, and their fire. Held by WingsuitVisual; the same for you and for other players.
    /// </summary>
    public class JetVisual
    {
        const float Wide = 0.043f;
        static readonly Vector3 Nozzle = new(0.158f, -0.228f, -0.008f);
        static Mesh rig, plume;

        readonly GameObject root;
        readonly MeshRenderer model;
        readonly MeshRenderer[] fires = new MeshRenderer[2];
        readonly Material[] parts = new Material[6];       // shell, trim, carbon, metal, dark, glow: as rider_jet.py numbers them
        readonly Material fire;
        readonly Light glow;
        readonly Voice3D roar;
        float power;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => rig = plume = null;

        public JetVisual()
        {
            if (!rig && ClothesPattern.Load("JetRig") is { } pattern)
            {
                rig = pattern.Make("Jet Rig", 6, p => (int)p, Matrix4x4.identity, new int[SkinBody.Names.Length], new[] { Matrix4x4.identity }, skin: true);
                rig.boneWeights = null;
                rig.bindposes = null;
            }
            if (!plume) plume = Plume();
            var surface = Shader.Find("Mountain/Surface");
            Material Part(string name, Color colour, float smooth, float metal = 0f)
            {
                var m = new Material(surface) { name = "Jet " + name + " Runtime" };
                m.SetColor("_BaseColor", colour); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
                return m;
            }
            parts[0] = Part("Shell", Color.grey, 0.62f);
            parts[1] = Part("Trim", Color.white, 0.62f);
            parts[2] = Part("Carbon", new Color(0.055f, 0.057f, 0.064f), 0.7f);
            parts[3] = Part("Metal", new Color(0.56f, 0.53f, 0.49f), 0.66f, 0.75f);
            parts[4] = Part("Dark", new Color(0.025f, 0.025f, 0.028f), 0.3f);
            parts[5] = Part("Glow", new Color(0.9f, 0.5f, 0.25f), 0.3f);
            fire = new Material(Shader.Find("Mountain/Jet")) { name = "Jet Fire Runtime" };
            root = new GameObject("Wingsuit Jets");
            root.AddComponent<MeshFilter>().sharedMesh = rig;
            model = root.AddComponent<MeshRenderer>();
            model.sharedMaterials = parts;
            for (int i = 0; i < 2; i++)
            {
                var flame = new GameObject("Jet Fire");
                flame.transform.SetParent(root.transform, false);
                flame.transform.SetLocalPositionAndRotation(new Vector3(i == 0 ? -Nozzle.x : Nozzle.x, Nozzle.y, Nozzle.z), Quaternion.LookRotation(Vector3.up, Vector3.back));
                flame.AddComponent<MeshFilter>().sharedMesh = plume;
                fires[i] = flame.AddComponent<MeshRenderer>();
                fires[i].sharedMaterial = fire;
                fires[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                fires[i].enabled = false;
            }
            glow = new GameObject("Jet Glow").AddComponent<Light>();
            glow.transform.SetParent(root.transform, false);
            glow.transform.localPosition = new Vector3(0f, -0.6f, -0.5f);
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.62f, 0.3f);
            glow.range = 3.2f;
            glow.enabled = false;
            roar = Voice3D.Make("Jet Roar", root.transform, Vector3.zero, SoundBank.Get("wind-blizzard"), 112f);
            root.SetActive(false);
        }

        public void Paint(Color shell, Color trim)
        {
            parts[0].SetColor("_BaseColor", shell);
            parts[1].SetColor("_BaseColor", trim);
        }

        public void Hide() { if (root && root.activeSelf) { root.SetActive(false); power = 0f; } }

        /// <summary>On the back, where a backpack's origin would be; unseen through its wearer's own eyes.</summary>
        public void Place(Transform pack, bool ownEyes)
        {
            if (!root.activeSelf) root.SetActive(true);
            root.transform.SetPositionAndRotation(pack.position, pack.rotation);
            root.transform.localScale = pack.lossyScale;
            model.enabled = !ownEyes;
        }

        public void Burn(bool lit, float dt)
        {
            power = Mathf.MoveTowards(power, lit ? 1f : 0f, dt * (lit ? 5f : 3f));
            bool on = power > 0.01f;
            for (int i = 0; i < 2; i++) fires[i].enabled = on && model.enabled;
            glow.enabled = on;
            if (on)
            {
                fire.SetFloat("_Power", power);
                glow.intensity = power * (0.55f + 0.1f * Mathf.Sin(Time.time * 47f));
            }
            // The turbines idle in flight and glow as they light.
            parts[5].SetColor("_EmissionColor", new Color(1f, 0.42f, 0.12f) * (0.5f + 4f * power));
            roar.level = 0.10f + power * 0.8f;
            roar.Pitch = 1.15f + 0.7f * power;
        }

        public void Destroy()
        {
            if (root) Object.Destroy(root);
            foreach (var m in parts) if (m) Object.Destroy(m);
            if (fire) Object.Destroy(fire);
        }

        static Mesh Plume()
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            foreach (var (radius, length, inner) in new[] { (Wide * 0.72f, 1.15f, 0f), (Wide * 0.46f, 0.85f, 1f) })
            {
                const int Around = 14, Along = 8; int start = v.Count;
                for (int j = 0; j <= Along; j++)
                for (int i = 0; i <= Around; i++)
                {
                    float y = j / (float)Along, a = i * Mathf.PI * 2f / Around, r = radius * (1f + 0.5f * Mathf.Sin(y * Mathf.PI * 0.7f)) * Mathf.Sqrt(1f - y * 0.98f);
                    v.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, -y * length)); uv.Add(new Vector2(inner, y));
                }
                for (int j = 0; j < Along; j++)
                for (int i = 0; i < Around; i++)
                { int q = start + j * (Around + 1) + i; t.AddRange(new[] { q, q + 1, q + Around + 1, q + 1, q + Around + 2, q + Around + 1 }); }
            }
            var mesh = new Mesh { name = "Jet Plume" };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0); mesh.RecalculateNormals();
            mesh.bounds = new Bounds(new Vector3(0f, 0f, -0.6f), new Vector3(0.4f, 0.4f, 1.5f));
            return mesh;
        }
    }
}
