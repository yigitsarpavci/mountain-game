using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain
{
    /// <summary>
    /// Shared lightweight runtime meshes, SRP-batchable / GPU-instanced materials, world-space
    /// signage text builder, and distance-culled instanced prop renderer for resort life.
    /// Zero per-frame heap allocations.
    /// </summary>
    public static class ResortProps
    {
        static Mesh cubeMesh, cylinderMesh, sphereMesh, capsuleMesh, quadMesh;
        static readonly Dictionary<string, Material> materials = new();
        static readonly Dictionary<string, Material> glows = new();
        static Shader surfaceShader, lampGlowShader, signTextShader;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            materials.Clear();
            glows.Clear();
            cubeMesh = cylinderMesh = sphereMesh = capsuleMesh = quadMesh = null;
            surfaceShader = lampGlowShader = signTextShader = null;
        }

        public static Mesh PrimitiveMesh(PrimitiveType type)
        {
            switch (type)
            {
                case PrimitiveType.Cube: return cubeMesh ? cubeMesh : cubeMesh = GrabMesh(PrimitiveType.Cube);
                case PrimitiveType.Cylinder: return cylinderMesh ? cylinderMesh : cylinderMesh = GrabMesh(PrimitiveType.Cylinder);
                case PrimitiveType.Sphere: return sphereMesh ? sphereMesh : sphereMesh = GrabMesh(PrimitiveType.Sphere);
                case PrimitiveType.Capsule: return capsuleMesh ? capsuleMesh : capsuleMesh = GrabMesh(PrimitiveType.Capsule);
                default: return quadMesh ? quadMesh : quadMesh = GrabMesh(PrimitiveType.Quad);
            }
        }

        static Mesh GrabMesh(PrimitiveType type)
        {
            var tmp = GameObject.CreatePrimitive(type);
            var mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(tmp);
            return mesh;
        }

        static Shader SurfaceShader()
        {
            if (surfaceShader) return surfaceShader;
            surfaceShader = Shader.Find("Mountain/Surface");
            if (!surfaceShader) surfaceShader = Shader.Find("Universal Render Pipeline/Lit");
            if (!surfaceShader) surfaceShader = Shader.Find("Standard");
            return surfaceShader;
        }

        static Shader GlowShader()
        {
            if (lampGlowShader) return lampGlowShader;
            lampGlowShader = Shader.Find("Mountain/LampGlow");
            if (!lampGlowShader) lampGlowShader = SurfaceShader();
            return lampGlowShader;
        }

        /// <summary>Shared instanced Mountain/Surface material, cached by key.</summary>
        public static Material Surface(string key, Color color, float smoothness = 0.25f, float metallic = 0f, Color? emission = null)
        {
            if (materials.TryGetValue(key, out var mat) && mat) return mat;
            var shader = SurfaceShader();
            mat = new Material(shader)
            {
                name = "Resort_" + key,
                enableInstancing = true,
                hideFlags = HideFlags.HideAndDontSave
            };
            mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (emission.HasValue && mat.HasProperty("_EmissionColor"))
            {
                mat.SetColor("_EmissionColor", emission.Value);
                mat.EnableKeyword("_EMISSION");
            }
            materials[key] = mat;
            return mat;
        }

        /// <summary>Shared emissive LampGlow material (dim by day, bright at night).</summary>
        public static Material Lamp(string key, Color dayColor, Color nightColor)
        {
            if (glows.TryGetValue(key, out var mat) && mat) return mat;
            var shader = GlowShader();
            mat = new Material(shader)
            {
                name = "ResortLamp_" + key,
                enableInstancing = true,
                hideFlags = HideFlags.HideAndDontSave
            };
            if (mat.HasProperty("_DayColor")) mat.SetColor("_DayColor", dayColor);
            if (mat.HasProperty("_NightColor")) mat.SetColor("_NightColor", nightColor);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", dayColor);
            glows[key] = mat;
            return mat;
        }

        /// <summary>Creates a textured unlit/surface material for trail maps and boards.</summary>
        public static Material Textured(string name, Texture2D texture, float smoothness = 0.15f)
        {
            var shader = SurfaceShader();
            var mat = new Material(shader)
            {
                name = "ResortTex_" + name,
                enableInstancing = true,
                hideFlags = HideFlags.HideAndDontSave
            };
            mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", texture);
            else mat.mainTexture = texture;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Variation")) mat.SetFloat("_Variation", 0f);
            return mat;
        }

        /// <summary>Spawns a lightweight primitive mesh part without a collider (unless requested).</summary>
        public static Transform Part(Transform parent, PrimitiveType type, Material mat, Vector3 localPos, Vector3 localScale,
                                     Quaternion? localRot = null, ShadowCastingMode shadows = ShadowCastingMode.On, bool collider = false)
        {
            var go = new GameObject(type.ToString());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot ?? Quaternion.identity;
            go.transform.localScale = localScale;
            go.AddComponent<MeshFilter>().sharedMesh = PrimitiveMesh(type);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows;
            if (collider) go.AddComponent<BoxCollider>();
            return go.transform;
        }

        /// <summary>Spawns a rod between two local points.</summary>
        public static Transform Rod(Transform parent, Material mat, Vector3 from, Vector3 to, float thick,
                                    ShadowCastingMode shadows = ShadowCastingMode.Off)
        {
            var diff = to - from;
            float len = diff.magnitude;
            if (len < 1e-4f) return parent;
            return Part(parent, PrimitiveType.Cube, mat, (from + to) * 0.5f,
                        new Vector3(thick, thick, len), Quaternion.LookRotation(diff), shadows);
        }

        /// <summary>World-space depth-tested sign lettering matching SignBuilder.</summary>
        public static TextMesh SignLabel(Transform parent, string text, Vector3 localPos, float yaw, float size, Color? color = null,
                                         TextAnchor anchor = TextAnchor.MiddleCenter, TextAlignment align = TextAlignment.Center,
                                         string english = null)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var tm = go.AddComponent<TextMesh>();
            tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.text = text;
            english ??= SignTranslations.English(text);
            if (!string.IsNullOrEmpty(text) && english != text) go.AddComponent<LocalizedSign>().Set(text, english);
            tm.fontSize = 84;
            tm.characterSize = size / 8.4f;
            tm.anchor = anchor;
            tm.alignment = align;
            tm.fontStyle = FontStyle.Bold;
            tm.color = color ?? new Color(0.93f, 0.90f, 0.82f);
            if (!signTextShader) signTextShader = Shader.Find("Mountain/SignText");
            if (signTextShader)
            {
                var st = go.AddComponent<SignText>();
                st.shader = signTextShader;
                st.enabled = false;
                st.enabled = true;
            }
            var mr = go.GetComponent<MeshRenderer>();
            if (mr) mr.shadowCastingMode = ShadowCastingMode.Off;
            return tm;
        }

        /// <summary>Ground-aligned transform on the snow facing a flat direction.</summary>
        public static void PlaceOnSnow(Transform t, Vector2 at, Vector2 flatForward, bool alignNormal = false, float sink = 0f)
        {
            var pos = SnowSurface.OnSnow(at);
            var up = alignNormal ? MountainShape.Normal(at.x, at.y, 1f) : Vector3.up;
            var dir = flatForward.sqrMagnitude > 1e-4f ? new Vector3(flatForward.x, 0f, flatForward.y).normalized : Vector3.forward;
            var fwd = Vector3.ProjectOnPlane(dir, up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            t.SetPositionAndRotation(pos - up * sink, Quaternion.LookRotation(fwd.normalized, up));
        }
    }

    /// <summary>
    /// Draws large batches of static resort props (piste marker poles/discs, queue maze posts,
    /// closed-run bamboo poles, racked skis) via GPU instancing grouped by spatial cell with
    /// distance culling — zero per-frame allocations and minimal draw calls on M2 MacBook Air.
    /// </summary>
    public class InstancedPropBatcher : MonoBehaviour
    {
        const int MaxPerDraw = 511;

        class Group
        {
            public Mesh mesh;
            public Material material;
            public ShadowCastingMode shadows;
            public float drawDistance;
            public readonly List<Matrix4x4> builder = new();
            public Cell[] cells;
        }

        struct Cell
        {
            public Bounds bounds;
            public Matrix4x4[] matrices;
        }

        readonly List<Group> groups = new();
        readonly Dictionary<(Mesh, Material, ShadowCastingMode, float), Group> lookup = new();
        Camera cachedCam;
        MapDefinition builtFor;
        bool baked;

        public void BindMap(MapDefinition map) => builtFor = map;

        public void Add(Mesh mesh, Material material, Matrix4x4 matrix, float drawDistance = 360f,
                        ShadowCastingMode shadows = ShadowCastingMode.Off)
        {
            if (!mesh || !material) return;
            var key = (mesh, material, shadows, drawDistance);
            if (!lookup.TryGetValue(key, out var g))
            {
                g = new Group { mesh = mesh, material = material, shadows = shadows, drawDistance = drawDistance };
                groups.Add(g);
                lookup[key] = g;
            }
            g.builder.Add(matrix);
            baked = false;
        }

        /// <summary>Packs all added matrices into spatial cells (~160 m) for fast distance culling.</summary>
        public void Bake(float cellSize = 160f)
        {
            var bucket = new Dictionary<Vector2Int, List<Matrix4x4>>();
            foreach (var g in groups)
            {
                // Nothing new for this group: keep what an earlier bake packed (a later Add must not wipe it).
                if (g.builder.Count == 0 && g.cells != null) continue;
                bucket.Clear();
                // Fold the earlier cells back in, so a bake after a late Add loses nothing.
                if (g.cells != null)
                    foreach (var old in g.cells) g.builder.AddRange(old.matrices);
                for (int i = 0; i < g.builder.Count; i++)
                {
                    var m = g.builder[i];
                    var key = new Vector2Int(Mathf.FloorToInt(m.m03 / cellSize), Mathf.FloorToInt(m.m23 / cellSize));
                    if (!bucket.TryGetValue(key, out var list)) bucket[key] = list = new List<Matrix4x4>();
                    list.Add(m);
                }
                g.cells = new Cell[bucket.Count];
                int idx = 0;
                foreach (var kv in bucket)
                {
                    var arr = kv.Value.ToArray();
                    var first = new Vector3(arr[0].m03, arr[0].m13, arr[0].m23);
                    var b = new Bounds(first, Vector3.one * 3f);
                    for (int k = 1; k < arr.Length; k++)
                        b.Encapsulate(new Vector3(arr[k].m03, arr[k].m13, arr[k].m23));
                    b.Expand(4f);
                    g.cells[idx++] = new Cell { bounds = b, matrices = arr };
                }
                g.builder.Clear();
            }
            baked = true;
        }

        public int GroupCount => groups.Count;

        /// <summary>Instances packed so far (baked cells plus those still waiting for a bake).</summary>
        public int InstanceCount
        {
            get
            {
                int n = 0;
                foreach (var g in groups)
                {
                    n += g.builder.Count;
                    if (g.cells != null) foreach (var c in g.cells) n += c.matrices.Length;
                }
                return n;
            }
        }

        void LateUpdate()
        {
            if (builtFor != null && !ReferenceEquals(MountainShape.Map, builtFor)) return;
            if (!baked) Bake();
            if (groups.Count == 0) return;
            if (!cachedCam) cachedCam = Camera.main;
            Vector3 eye = cachedCam ? cachedCam.transform.position : Vector3.zero;
            bool cull = cachedCam;
            int layer = gameObject.layer;

            for (int i = 0; i < groups.Count; i++)
            {
                var g = groups[i];
                if (g.cells == null || !g.mesh || !g.material) continue;
                float dist = g.drawDistance * DistanceCuller.DetailScale;
                float distSq = dist * dist;

                var rp = new RenderParams(g.material)
                {
                    shadowCastingMode = g.shadows,
                    receiveShadows = true,
                    layer = layer
                };

                for (int c = 0; c < g.cells.Length; c++)
                {
                    var cell = g.cells[c];
                    if (cull && cell.bounds.SqrDistance(eye) > distSq) continue;
                    rp.worldBounds = cell.bounds;
                    int total = cell.matrices.Length;
                    for (int start = 0; start < total; start += MaxPerDraw)
                        Graphics.RenderMeshInstanced(rp, g.mesh, 0, cell.matrices, Mathf.Min(MaxPerDraw, total - start), start);
                }
            }
        }
    }
}
