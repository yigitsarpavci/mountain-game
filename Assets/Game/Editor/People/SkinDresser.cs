using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Tailors the Quaternius CC0 character rig (Assets/ThirdParty/Quaternius) into a proper
    /// winter skier: untouched sculpted head, neck, eyes and brows; insulated ski trousers
    /// with a smooth seat and boot-top snow cuffs; and a quilted two-tone ski jacket with a
    /// colour-blocked shoulder yoke, stand-up collar, front zip and a draped lower skirt that
    /// hangs cleanly outside the trousers instead of clinging to the body.
    /// </summary>
    public static class SkinDresser
    {
        const string Root = "Assets/ThirdParty/Quaternius/";

        const float BootCut = 0.195f, GaiterTop = 0.235f;      // the cuff reaches down into the boot top: no gap shows the snow through the leg
        const float TrouserTop = 0.955f;
        const float JacketWaist = 1.05f, SkirtTrimTop = 0.92f, SkirtHem = 0.885f;
        const float JacketLoft = 0.022f, SleeveLoft = 0.017f, TrouserLoft = 0.016f;
        const float ZipHalfWidth = 0.0065f;

        static readonly Dictionary<string, Mesh> made = new();
        public static string DressLog = "";

        /// <summary>Clears what was made in an earlier build (the assets are made again).</summary>
        public static void Forget() { made.Clear(); ClothesPattern.Forget(); }

        public static SkinBody Dress(string folder, Transform body, RiderAnimator animator, bool female,
                                     Material jacket, Material pants, Material accent, Material gear,
                                     System.Func<string, Color, float, Material> material,
                                     bool shadows, bool far = false, bool simple = false)
        {
            string who = female ? "Female" : "Male";
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Root + $"Superhero_{who}_FullBody.fbx");
            if (!source) { Debug.LogError("Quaternius body missing: " + who); return null; }
            LimitTextures();

            var model = Object.Instantiate(source, body, false);
            model.name = female ? "Skin Kadın" : "Skin Erkek";
            // The model faces -z; the game's figures face +z.
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            model.transform.localScale = Vector3.one;

            var skin = material(female ? "BodySkinF" : "BodySkin", Color.white, 0.28f);
            bool real = ClothesPattern.Load(who + "-skin") != null;        // the heads made in Blender from the MakeHuman base (CC0)
            if (real)
            {
                skin.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{HeadRoot}RiderHead_{who}.jpg"));
                skin.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{HeadRoot}RiderHead_{who}_Normal.png"));
                skin.SetFloat("_BumpScale", 0.8f);
                skin.SetFloat("_Smoothness", 0.34f);
                skin.EnableKeyword("_NORMALMAP");
            }
            else skin.SetTexture("_BaseMap", Load<Texture2D>(female ? "Textures/T_Superhero_Female_Dark_BaseColor.png" : "Textures/T_Superhero_Male_Ligh.png"));
            var normal = Load<Texture2D>(female ? "Textures/T_Superhero_Female_Normal.png" : "Textures/T_Superhero_Male_Normal.png");
            if (normal && !real)
            {
                skin.SetTexture("_BumpMap", normal);
                skin.EnableKeyword("_NORMALMAP");
            }

            SkinnedMeshRenderer main = null;
            SkinnedMeshRenderer eyesRenderer = null;
            foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!main || r.sharedMesh.vertexCount > main.sharedMesh.vertexCount) main = r;
                if (r.name.Contains("Eye") && !r.name.Contains("brow")) eyesRenderer = r;
            }

            // Anchor the head origin from the actual eyeballs so both male and female skulls,
            // brows and chins sit at the exact same place inside the helmet.
            Vector3 headOrigin = HeadOrigin(main, eyesRenderer);

            var faceExtra = new List<Renderer>();
            if (real) RealFace(folder, who, female, simple, far, model, main, body, material, faceExtra);
            var childRenderers = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            foreach (var r in childRenderers)
            {
                if (r == main)
                {
                    r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    r.updateWhenOffscreen = false;
                    r.skinnedMotionVectors = !far;      // or the upscaler smears a figure that moves against the snow
                    continue;
                }
                if (far || real)
                {
                    if (!faceExtra.Contains(r)) Object.DestroyImmediate(r.gameObject);
                    continue;
                }
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.updateWhenOffscreen = false;
                r.skinnedMotionVectors = !far;
                bool eyes = r.name.Contains("Eye") && !r.name.Contains("brow");
                var m = material(eyes ? (female ? "BodyEyesF" : "BodyEyes") : (female ? "BodyBrowsF" : "BodyBrows"),
                                 Color.white, eyes ? 0.88f : 0.18f);
                m.SetTexture("_BaseMap", Load<Texture2D>(eyes ? "Textures/T_Eye_Brown.png" : "Textures/T_Hair_1_BaseColor.png"));
                if (!eyes)
                    m.SetColor("_BaseColor", female ? new Color(0.12f, 0.08f, 0.06f) : new Color(0.24f, 0.16f, 0.11f));
                r.sharedMaterial = m;
                faceExtra.Add(r);
            }

            main.sharedMesh = real ? Worn(folder, who, female, simple || far, main, body) : Dressed(folder, who, female, main, body);
            main.sharedMaterials = new[] { skin, jacket, pants, accent, gear };

            var skinBody = model.AddComponent<SkinBody>();
            skinBody.bones = new Transform[SkinBody.Names.Length];
            var all = model.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < SkinBody.Names.Length; i++)
                foreach (var t in all)
                    if (t.name == SkinBody.Names[i]) { skinBody.bones[i] = t; break; }
            skinBody.Capture(body, headOrigin, faceExtra.ToArray());

            var list = new List<SkinBody>(animator.skins ?? new SkinBody[0]) { skinBody };
            animator.skins = list.ToArray();
            return skinBody;
        }

        /// <summary>Switches off the procedural tube body and any leftover procedural face skin.</summary>
        public static void HideOldBody(RiderAnimator animator, ICollection<Material> faceSkin)
        {
            foreach (var t in new Component[] { animator.torso, animator.legL, animator.legR, animator.armL, animator.armR })
                if (t) t.gameObject.SetActive(false);
            foreach (var t in new[] { animator.pelvis, animator.kneeL, animator.kneeR, animator.neck })
                if (t) t.gameObject.SetActive(false);
            if (animator.joints != null)
                foreach (var t in animator.joints) if (t) t.gameObject.SetActive(false);
            if (faceSkin != null && faceSkin.Count > 0)
                foreach (var r in animator.head.GetComponentsInChildren<MeshRenderer>(true))
                    if (faceSkin.Contains(r.sharedMaterial))
                        r.gameObject.SetActive(false);
        }

        const string HeadRoot = "Assets/Game/Models/Rider/Textures/";

        static Matrix4x4 BodyToMesh(SkinnedMeshRenderer main, Transform body)
        {
            var baked = new Mesh();
            main.BakeMesh(baked, true);
            var place = new List<Vector3>();
            foreach (var v in baked.vertices) place.Add(body.InverseTransformPoint(main.transform.TransformPoint(v)));
            Object.DestroyImmediate(baked);
            return FitAffine(place, main.sharedMesh.vertices);
        }

        static Mesh Keep(string path, Mesh mesh)
        {
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            made[path] = mesh;
            return mesh;
        }

        /// <summary>Eyes, brows and lashes of the new heads, as renderers of their own on the same bones.</summary>
        static void RealFace(string folder, string who, bool female, bool simple, bool far, GameObject model, SkinnedMeshRenderer main, Transform body,
                             System.Func<string, Color, float, Material> material, List<Renderer> into)
        {
            if (far) return;
            foreach (var key in simple ? new[] { "eyes", "brows" } : new[] { "eyes", "brows", "lashes" })
            {
                string name = $"{who}-{key}{(simple ? "-lo" : "")}", path = $"{folder}/Face {name}.asset";
                var pattern = ClothesPattern.Load(name);
                if (pattern == null) continue;
                if (!made.TryGetValue(path, out var mesh) || !mesh)
                    mesh = Keep(path, pattern.Make("Face " + name, 1, _ => 0, BodyToMesh(main, body), ClothesPattern.BoneMap(main.bones), main.sharedMesh.bindposes, skin: true));
                var go = new GameObject("Face " + key);
                go.transform.SetParent(main.transform.parent, false);
                go.transform.SetLocalPositionAndRotation(main.transform.localPosition, main.transform.localRotation);
                go.transform.localScale = main.transform.localScale;
                var r = go.AddComponent<SkinnedMeshRenderer>();
                r.sharedMesh = mesh;
                r.bones = main.bones;
                r.rootBone = main.rootBone;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.skinnedMotionVectors = !far;
                bool eyes = key == "eyes";
                var m = material($"Body{char.ToUpper(key[0])}{key[1..]}{(female ? "F" : "")}", eyes || key == "lashes" ? Color.white : new Color(0.9f, 0.82f, 0.75f), eyes ? 0.93f : 0.15f);
                m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{HeadRoot}Rider{char.ToUpper(key[0])}{key[1..]}_{who}.png"));
                if (eyes)
                {
                    m.EnableKeyword("_ALPHATEST_ON");
                    m.SetFloat("_Cutoff", 0.5f);
                }
                else
                {
                    m.shader = Shader.Find("Mountain/FaceHair");
                    m.renderQueue = -1;
                }
                m.SetFloat("_Cull", eyes ? 2f : 0f);
                m.SetFloat("_Variation", 0f);
                r.sharedMaterial = m;
                into.Add(r);
            }
        }

        /// <summary>Head, jacket and trousers in one mesh (skin, jacket, trousers, accent, gear): what figures wear until the game dresses them, and for good when they are frozen.</summary>
        static Mesh Worn(string folder, string who, bool female, bool simple, SkinnedMeshRenderer main, Transform body)
        {
            string path = $"{folder}/Skin {who}{(simple ? " Simple" : "")}.asset";
            if (made.TryGetValue(path, out var known) && known) return known;
            var toMesh = BodyToMesh(main, body);
            var map = ClothesPattern.BoneMap(main.bones);
            var poses = main.sharedMesh.bindposes;
            var style = RiderStyle.Default;
            var room = new ClothesPattern.Room(ClothesPattern.Load(ClothesPattern.TopName(female, style, simple)), 1f, 0.2f, -0.03f);
            Mesh Piece(string name, System.Func<ClothesPattern.Part, int> pick) => ClothesPattern.Load(name).Make(name, 5, pick, toMesh, map, poses, under: name.Contains("-Pants-") ? room : null);
            var pieces = new[]
            {
                Piece($"{who}-skin{(simple ? "-lo" : "")}", _ => 0),
                Piece(ClothesPattern.TopName(female, style, simple), p => p switch { ClothesPattern.Part.Accent => 3, ClothesPattern.Part.Gear => 4, ClothesPattern.Part.Harness => -1, _ => 1 }),
                Piece(ClothesPattern.PantsName(female, style, simple), p => p switch { ClothesPattern.Part.Accent => 3, ClothesPattern.Part.Gear => 4, ClothesPattern.Part.CargoPocket => -1, ClothesPattern.Part.CargoStrap => -1, _ => 2 })
            };
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var worn = new List<Vector4>();
            var weights = new List<BoneWeight>();
            var triangles = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };
            var one = new List<Vector4>();
            var places = new List<Vector4>();
            foreach (var piece in pieces)
            {
                int from = vertices.Count;
                vertices.AddRange(piece.vertices);
                normals.AddRange(piece.normals);
                uv.AddRange(piece.uv);
                piece.GetUVs(3, one);
                // The head is skin, not cloth: no weave, no hung folds.
                if (piece == pieces[0]) for (int i = 0; i < one.Count; i++) one[i] = Vector4.zero;
                worn.AddRange(one);
                piece.GetUVs(5, one);
                if (one.Count == 0) for (int i = 0; i < piece.vertexCount; i++) one.Add(Vector4.zero);
                places.AddRange(one);
                weights.AddRange(piece.boneWeights);
                for (int s = 0; s < 5; s++) foreach (int t in piece.GetTriangles(s)) triangles[s].Add(t + from);
                Object.DestroyImmediate(piece);
            }
            var mesh = new Mesh { name = $"Skin {who}{(simple ? " Simple" : "")}", indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.SetUVs(3, worn);
            mesh.SetUVs(5, places);
            mesh.boneWeights = weights.ToArray();
            mesh.bindposes = poses;
            mesh.subMeshCount = 5;
            for (int s = 0; s < 5; s++) mesh.SetTriangles(triangles[s], s);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            DressLog = $"{mesh.name}: verts={vertices.Count} tris={mesh.triangles.Length / 3}";
            return Keep(path, mesh);
        }

        static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(Root + path);

        /// <summary>The 4K source textures are far more than a figure a few metres away needs.</summary>
        static void LimitTextures()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { HeadRoot.TrimEnd('/') }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is not TextureImporter importer) continue;
                bool bumps = path.Contains("_Normal"), hairs = path.Contains("Brows") || path.Contains("Lashes"), face = path.EndsWith(".jpg");
                bool mane = path.Contains("RiderHair");
                int size = face ? 2048 : bumps || mane ? 1024 : 512;
                if (importer.maxTextureSize == size && (importer.textureType == TextureImporterType.NormalMap) == bumps && importer.mipMapsPreserveCoverage == mane && (!hairs || importer.alphaTestReferenceValue == 0.5f)) continue;
                importer.maxTextureSize = size;
                importer.anisoLevel = face ? 4 : 1;
                if (bumps) importer.textureType = TextureImporterType.NormalMap;
                importer.alphaIsTransparency = hairs || mane;
                importer.mipMapsPreserveCoverage = mane;        // the hair is cut out; brows and lashes are blended
                importer.alphaTestReferenceValue = mane ? 0.4f : 0.5f;
                importer.SaveAndReimport();
            }
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root + "Textures" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is not TextureImporter importer) continue;
                int want = path.Contains("Superhero") ? 1024 : 512;
                bool isNormal = path.Contains("Normal");
                if (importer.maxTextureSize == want && (importer.textureType == TextureImporterType.NormalMap) == isNormal) continue;
                importer.maxTextureSize = want;
                if (isNormal) importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
            }
        }

        /// <summary>Finds the helmet's head origin in world space from the character's eyes (or skull fallback).</summary>
        static Vector3 HeadOrigin(SkinnedMeshRenderer main, SkinnedMeshRenderer eyes)
        {
            if (eyes && eyes.sharedMesh)
            {
                var bakedEyes = new Mesh();
                eyes.BakeMesh(bakedEyes, true);
                var eMin = Vector3.positiveInfinity;
                var eMax = Vector3.negativeInfinity;
                foreach (var v in bakedEyes.vertices)
                {
                    var w = eyes.transform.TransformPoint(v);
                    eMin = Vector3.Min(eMin, w);
                    eMax = Vector3.Max(eMax, w);
                }
                Object.DestroyImmediate(bakedEyes);
                if (eMin.x < float.PositiveInfinity)
                {
                    var eyeCentre = (eMin + eMax) * 0.5f;
                    // Put the eyes at (0, +0.005, +0.072) in head space so brows clear the helmet rim
                    // and the chin sits cleanly above the strap on both male and female figures.
                    var forward = main.transform.root.forward;
                    var up = Vector3.up;
                    return eyeCentre - up * 0.005f - forward * 0.072f;
                }
            }
            return main.transform.position + Vector3.up * 1.69f;
        }

        static BoneWeight SingleBone(int bone) => new() { boneIndex0 = Mathf.Max(0, bone), weight0 = 1f };

        static BoneWeight Blend(BoneWeight a, BoneWeight b, float t)
        {
            t = Mathf.Clamp01(t);
            var sum = new Dictionary<int, float>();
            void Add(int bone, float w) { if (w > 1e-5f) sum[bone] = (sum.TryGetValue(bone, out var v) ? v : 0f) + w; }
            Add(a.boneIndex0, a.weight0 * (1f - t)); Add(a.boneIndex1, a.weight1 * (1f - t));
            Add(a.boneIndex2, a.weight2 * (1f - t)); Add(a.boneIndex3, a.weight3 * (1f - t));
            Add(b.boneIndex0, b.weight0 * t); Add(b.boneIndex1, b.weight1 * t);
            Add(b.boneIndex2, b.weight2 * t); Add(b.boneIndex3, b.weight3 * t);
            var order = new List<KeyValuePair<int, float>>(sum);
            order.Sort((x, y) => y.Value.CompareTo(x.Value));
            float total = 0f;
            for (int i = 0; i < order.Count && i < 4; i++) total += order[i].Value;
            if (total <= 0f) return a;
            var r = new BoneWeight();
            if (order.Count > 0) { r.boneIndex0 = order[0].Key; r.weight0 = order[0].Value / total; }
            if (order.Count > 1) { r.boneIndex1 = order[1].Key; r.weight1 = order[1].Value / total; }
            if (order.Count > 2) { r.boneIndex2 = order[2].Key; r.weight2 = order[2].Value / total; }
            if (order.Count > 3) { r.boneIndex3 = order[3].Key; r.weight3 = order[3].Value / total; }
            return r;
        }

        static BoneWeight MakeSkirtWeight(int pelvis, int thighL, int thighR, Vector3 p)
        {
            // In body space: -x is left (thigh_l), +x is right (thigh_r), +z is front.
            // Front hem lifts smoothly with the thighs when crouching or sitting; back tail
            // stays mostly on the pelvis so it covers the lower back in a deep ski tuck.
            float front = Mathf.SmoothStep(-0.07f, 0.06f, p.z);
            float thighShare = Mathf.Lerp(0.16f, 0.72f, front);
            float rightShare = Mathf.SmoothStep(-0.075f, 0.075f, p.x);
            float wL = thighShare * (1f - rightShare);
            float wR = thighShare * rightShare;
            float wP = 1f - thighShare;
            var bw = new BoneWeight();
            var list = new List<(int idx, float w)>
            {
                (Mathf.Max(0, pelvis), wP),
                (Mathf.Max(0, thighL), wL),
                (Mathf.Max(0, thighR), wR)
            };
            list.Sort((a, b) => b.w.CompareTo(a.w));
            float sum = list[0].w + list[1].w + list[2].w;
            bw.boneIndex0 = list[0].idx; bw.weight0 = list[0].w / sum;
            bw.boneIndex1 = list[1].idx; bw.weight1 = list[1].w / sum;
            bw.boneIndex2 = list[2].idx; bw.weight2 = list[2].w / sum;
            return bw;
        }

        static Matrix4x4 FitAffine(IReadOnlyList<Vector3> from, IReadOnlyList<Vector3> to)
        {
            var pp = Matrix4x4.zero;
            var tp = Matrix4x4.zero;
            for (int i = 0; i < from.Count && i < to.Count; i++)
            {
                var p = new Vector4(from[i].x, from[i].y, from[i].z, 1f);
                var t = new Vector4(to[i].x, to[i].y, to[i].z, 1f);
                for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                {
                    pp[r, c] += p[r] * p[c];
                    tp[r, c] += t[r] * p[c];
                }
            }
            return tp * pp.inverse;
        }

        class PartMesh
        {
            public readonly List<Vector3> verts = new();
            public readonly List<Vector3> norms = new();
            public readonly List<Vector2> uvs = new();
            public readonly List<BoneWeight> weights = new();
            public readonly List<Vector3> place = new();
            public List<int> tris = new();

            public static PartMesh CopyFrom(Vector3[] srcV, Vector3[] srcN, Vector2[] srcUv, BoneWeight[] srcW,
                                            List<Vector3> srcP, int[] srcTris, System.Func<Vector3, Vector3, Vector3, bool> keep)
            {
                var pm = new PartMesh();
                var remap = new Dictionary<int, int>();
                int Map(int old)
                {
                    if (remap.TryGetValue(old, out int idx)) return idx;
                    idx = pm.verts.Count;
                    pm.verts.Add(srcV[old]);
                    pm.norms.Add(srcN[old]);
                    pm.uvs.Add(srcUv[old]);
                    pm.weights.Add(srcW[old]);
                    pm.place.Add(srcP[old]);
                    remap[old] = idx;
                    return idx;
                }
                for (int t = 0; t < srcTris.Length; t += 3)
                {
                    int a = srcTris[t], b = srcTris[t + 1], c = srcTris[t + 2];
                    if (!keep(srcP[a], srcP[b], srcP[c])) continue;
                    pm.tris.Add(Map(a));
                    pm.tris.Add(Map(b));
                    pm.tris.Add(Map(c));
                }
                return pm;
            }

            public void Cut(System.Func<Vector3, float> side, System.Func<Vector3, bool> where = null)
            {
                float Eval(Vector3 p)
                {
                    float d = side(p);
                    return Mathf.Abs(d) < 1e-5f ? -1e-5f : d;
                }
                var edges = new Dictionary<long, int>();
                int Split(int u, int v)
                {
                    if (u > v) (u, v) = (v, u);
                    long key = ((long)u << 32) | (uint)v;
                    if (edges.TryGetValue(key, out int idx)) return idx;
                    float du = Eval(place[u]), dv = Eval(place[v]);
                    float t = Mathf.Clamp01(du / (du - dv));
                    verts.Add(Vector3.Lerp(verts[u], verts[v], t));
                    norms.Add(Vector3.Lerp(norms[u], norms[v], t).normalized);
                    uvs.Add(Vector2.Lerp(uvs[u], uvs[v], t));
                    weights.Add(Blend(weights[u], weights[v], t));
                    place.Add(Vector3.Lerp(place[u], place[v], t));
                    idx = verts.Count - 1;
                    edges[key] = idx;
                    return idx;
                }
                var next = new List<int>(tris.Count + 512);
                for (int t = 0; t < tris.Count; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    float da = Eval(place[a]), db = Eval(place[b]), dc = Eval(place[c]);
                    bool across = (da > 0f || db > 0f || dc > 0f) && (da < 0f || db < 0f || dc < 0f);
                    if (!across || (where != null && !where((place[a] + place[b] + place[c]) / 3f)))
                    {
                        next.Add(a); next.Add(b); next.Add(c);
                        continue;
                    }
                    for (int r = 0; r < 3 && !((da > 0f) != (db > 0f) && (da > 0f) != (dc > 0f)); r++)
                    {
                        (a, b, c) = (b, c, a);
                        (da, db, dc) = (db, dc, da);
                    }
                    int ab = Split(a, b), ac = Split(a, c);
                    next.Add(a); next.Add(ab); next.Add(ac);
                    next.Add(ab); next.Add(b); next.Add(c);
                    next.Add(ab); next.Add(c); next.Add(ac);
                }
                tris = next;
            }

            public void KeepWhere(System.Func<Vector3, bool> keepCentroid)
            {
                var next = new List<int>(tris.Count);
                for (int t = 0; t < tris.Count; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    if (keepCentroid((place[a] + place[b] + place[c]) / 3f))
                    {
                        next.Add(a); next.Add(b); next.Add(c);
                    }
                }
                tris = next;
            }
        }

        static Mesh Dressed(string folder, string who, bool female, SkinnedMeshRenderer main, Transform body)
        {
            string path = $"{folder}/Skin {who}.asset";
            if (made.TryGetValue(path, out var known) && known) return known;

            var source = main.sharedMesh;
            var baked = new Mesh();
            main.BakeMesh(baked, true);
            var standing = baked.vertices;
            Object.DestroyImmediate(baked);

            var srcVerts = source.vertices;
            var srcNorms = source.normals;
            var srcUvs = source.uv;
            var srcWeights = source.boneWeights;
            var srcTris = source.triangles;
            var srcPlace = new List<Vector3>(standing.Length);
            foreach (var v in standing) srcPlace.Add(body.InverseTransformPoint(main.transform.TransformPoint(v)));

            var toMesh = FitAffine(srcPlace, srcVerts);
            var toMeshRot = FitAffine(srcPlace, srcVerts);

            int BoneIdx(string name) => System.Array.FindIndex(main.bones, b => b && b.name == name);
            int pelvisIdx = BoneIdx("pelvis");
            int spine1Idx = BoneIdx("spine_01");
            int spine3Idx = BoneIdx("spine_03");
            int neckIdx = BoneIdx("neck_01");
            int thighLIdx = BoneIdx("thigh_l");
            int thighRIdx = BoneIdx("thigh_r");

            var neckBone = neckIdx >= 0 ? main.bones[neckIdx] : null;
            var neckPos = neckBone ? body.InverseTransformPoint(neckBone.position) : new Vector3(0f, female ? 1.485f : 1.521f, -0.041f);
            var handBone = System.Array.Find(main.bones, b => b && b.name == "hand_l");
            float wrist = handBone ? Mathf.Abs(body.InverseTransformPoint(handBone.position).x) : (female ? 0.64f : 0.71f);
            float sleeveEnd = wrist - 0.026f;       // tucked inside the 9 cm glove gauntlet; bare hands/fingers removed

            // Oval neckline around the base of the neck (sparing the shoulders and traps).
            float neckCentreZ = neckPos.z + 0.012f;
            float collarRx = female ? 0.064f : 0.073f;
            float collarRz = female ? 0.066f : 0.075f;
            float NeckOval(Vector3 p)
            {
                float dx = p.x / collarRx, dz = (p.z - neckCentreZ) / collarRz;
                return Mathf.Sqrt(dx * dx + dz * dz) - 1f;     // < 0 inside neck, > 0 on shoulders/chest
            }

            // ================================================================
            // 1. SKIN (Submesh 0): untouched Quaternius head and neck only
            // ================================================================
            // The slope of the shoulders behind the neck belongs to the jacket, not the skin.
            bool Trapezius(Vector3 q) => q.z < neckCentreZ + 0.01f && NeckOval(q) > 0.12f && q.y < neckPos.y + 0.11f;
            float skinLow = neckPos.y - 0.045f;
            var skinPart = PartMesh.CopyFrom(srcVerts, srcNorms, srcUvs, srcWeights, srcPlace, srcTris,
                (a, b, c) => (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) > skinLow) && Mathf.Min(Mathf.Abs(a.x), Mathf.Min(Mathf.Abs(b.x), Mathf.Abs(c.x))) < 0.16f);
            // Smooth cone around the neck and head: wider than the skull above, tightening to collarRx*1.12 at the collar base.
            float SkinNeckBound(Vector3 p)
            {
                float headClear = Mathf.SmoothStep(neckPos.y - 0.01f, neckPos.y + 0.05f, p.y) * 0.12f;
                float rx = collarRx * 1.12f + headClear, rz = collarRz * 1.12f + headClear;
                float dx = p.x / rx, dz = (p.z - neckCentreZ) / rz;
                return Mathf.Sqrt(dx * dx + dz * dz) - 1f;
            }
            skinPart.Cut(SkinNeckBound);
            skinPart.Cut(p => p.y - skinLow);
            skinPart.Cut(p => 0.2f - NeckOval(p), p => p.z < neckCentreZ + 0.01f && p.y < neckPos.y + 0.11f);
            skinPart.KeepWhere(p => p.y > skinLow && SkinNeckBound(p) < 0f && !(Trapezius(p) && NeckOval(p) > 0.2f));

            // ================================================================
            // 2. TROUSERS (Submesh 2 + Submesh 4 snow-gaiter cuff)
            // ================================================================
            var pantsPart = PartMesh.CopyFrom(srcVerts, srcNorms, srcUvs, srcWeights, srcPlace, srcTris,
                (a, b, c) => Mathf.Max(a.y, Mathf.Max(b.y, c.y)) > BootCut - 0.05f
                          && Mathf.Min(a.y, Mathf.Min(b.y, c.y)) < TrouserTop + 0.06f
                          && Mathf.Max(Mathf.Abs(a.x), Mathf.Max(Mathf.Abs(b.x), Mathf.Abs(c.x))) < 0.34f);
            pantsPart.Cut(p => p.y - BootCut);
            pantsPart.Cut(p => p.y - GaiterTop);
            pantsPart.Cut(p => p.y - TrouserTop);
            pantsPart.KeepWhere(p => p.y > BootCut && p.y < TrouserTop);

            ShapeTrousers(pantsPart, female, toMeshRot);

            // Measure outer trouser envelope around the hips (y in 0.87..1.04) so the jacket
            // skirt is guaranteed to clear the trousers all the way round.
            const int SkirtBuckets = 36;
            float trunkZ = -0.025f;
            var trouserHipRadius = new float[SkirtBuckets];
            for (int i = 0; i < pantsPart.place.Count; i++)
            {
                var p = pantsPart.place[i];
                if (p.y < SkirtHem - 0.02f || p.y > JacketWaist) continue;
                var d = new Vector2(p.x, p.z - trunkZ);
                int b = AngleBucket(d, SkirtBuckets);
                trouserHipRadius[b] = Mathf.Max(trouserHipRadius[b], d.magnitude);
            }
            for (int pass = 0; pass < 3; pass++)
            {
                var blurred = (float[])trouserHipRadius.Clone();
                for (int b = 0; b < SkirtBuckets; b++)
                    blurred[b] = Mathf.Max(trouserHipRadius[b],
                        0.5f * (trouserHipRadius[(b + 1) % SkirtBuckets] + trouserHipRadius[(b + SkirtBuckets - 1) % SkirtBuckets]));
                trouserHipRadius = blurred;
            }

            // ================================================================
            // 3. JACKET + SLEEVES + SHOULDER YOKE + EXTRUDED SKIRT & COLLAR
            // ================================================================
            // Exclude head triangles above neckPos.y + 0.025 before cutting so NeckOval is 100% smooth with no jumps.
            // But not the slope of the shoulders behind the neck: the trapezius rises above that line
            // there, and leaving it out of the jacket opened two holes either side of the collar.
            var jacketPart = PartMesh.CopyFrom(srcVerts, srcNorms, srcUvs, srcWeights, srcPlace, srcTris,
                (a, b, c) => (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) > JacketWaist - 0.05f || Mathf.Max(Mathf.Abs(a.x), Mathf.Max(Mathf.Abs(b.x), Mathf.Abs(c.x))) > 0.25f)
                          && Mathf.Min(Mathf.Abs(a.x), Mathf.Min(Mathf.Abs(b.x), Mathf.Abs(c.x))) < sleeveEnd + 0.05f
                          && !(Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > neckPos.y + 0.025f && Mathf.Max(Mathf.Abs(a.x), Mathf.Max(Mathf.Abs(b.x), Mathf.Abs(c.x))) < 0.14f
                               && !(Trapezius(a) && Trapezius(b) && Trapezius(c))));

            // Clean continuous cuts: waist loop, sleeve cuffs, and oval neckline.
            jacketPart.Cut(p => p.y - JacketWaist, p => Mathf.Abs(p.x) < 0.30f);
            jacketPart.Cut(p => sleeveEnd - Mathf.Abs(p.x), p => Mathf.Abs(p.x) > 0.35f && p.y > 1.15f);
            jacketPart.Cut(NeckOval, p => p.y > neckPos.y - 0.09f && Mathf.Abs(p.x) < 0.16f);
            jacketPart.KeepWhere(p => (Mathf.Abs(p.x) >= 0.30f || p.y > JacketWaist)
                                   && Mathf.Abs(p.x) < sleeveEnd
                                   && !(p.y > neckPos.y - 0.08f && Mathf.Abs(p.x) < 0.15f && NeckOval(p) < 0f));

            // Shape upper torso and sleeves into a smooth quilted winter coat FIRST, then cut the yoke seam cleanly!
            ShapeJacketUpper(jacketPart, female, neckPos, sleeveEnd, toMeshRot);

            var jacketTriSubmesh = new List<int>(jacketPart.tris.Count / 3 + 512);
            for (int t = 0; t < jacketPart.tris.Count; t += 3) jacketTriSubmesh.Add(1);

            // Cut a razor-sharp curved alpine yoke across chest, shoulders and upper back on the smoothed surface.
            float yokeLine = neckPos.y - (female ? 0.11f : 0.12f);
            float YokeFunc(Vector3 p) => p.y - 0.10f * Mathf.Abs(p.x) - 0.45f * Mathf.Max(0f, Mathf.Abs(p.x) - 0.22f) - yokeLine;
            CutWithTags(jacketPart, ref jacketTriSubmesh, YokeFunc, p => Mathf.Abs(p.x) < 0.42f && p.y > yokeLine - 0.08f);
            for (int t = 0; t < jacketPart.tris.Count; t += 3)
            {
                var c = (jacketPart.place[jacketPart.tris[t]] + jacketPart.place[jacketPart.tris[t + 1]] + jacketPart.place[jacketPart.tris[t + 2]]) / 3f;
                if (Mathf.Abs(c.x) < 0.40f && YokeFunc(c) > 0f) jacketTriSubmesh[t / 3] = 3;
            }

            // Extrude the lower jacket skirt straight down from the clean y = JacketWaist loop
            // over the hips, ending in a crisp accent hem band and dark inner lip.
            ExtrudeJacketSkirt(jacketPart, jacketTriSubmesh, trouserHipRadius, SkirtBuckets, trunkZ,
                               pelvisIdx, spine1Idx, thighLIdx, thighRIdx, toMeshRot);

            // Extrude a structured stand-up ski collar with rolled accent piping round the neckline.
            ExtrudeCollar(jacketPart, jacketTriSubmesh, neckPos, neckCentreZ, collarRx, collarRz,
                          neckIdx, spine3Idx, toMeshRot);

            // Seal the sleeve ends inside the glove gauntlets.
            CapSleeveEnds(jacketPart, jacketTriSubmesh, sleeveEnd, toMeshRot);

            // Cut a crisp front centre zipper down the whole jacket, skirt and collar.
            CutFrontZipper(jacketPart, ref jacketTriSubmesh, toMeshRot);

            // Recompute smooth garment normals across the jacket (keeping crisp underside/zipper creases).
            RecomputeGarmentNormals(jacketPart, toMeshRot);

            // The backpack's harness, laid on the finished coat and skinned with it.
            AddHarness(jacketPart, jacketTriSubmesh, female, neckPos, neckCentreZ, toMeshRot);

            // ================================================================
            // 4. ASSEMBLE FINAL 5-SUBMESH SKINNED ASSET
            // ================================================================
            var outVerts = new List<Vector3>(skinPart.verts.Count + pantsPart.verts.Count + jacketPart.verts.Count);
            var outNorms = new List<Vector3>(outVerts.Capacity);
            var outUvs = new List<Vector2>(outVerts.Capacity);
            var outWeights = new List<BoneWeight>(outVerts.Capacity);
            var subTris = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };

            // Submesh 0: Skin
            outVerts.AddRange(skinPart.verts);
            outNorms.AddRange(skinPart.norms);
            outUvs.AddRange(skinPart.uvs);
            outWeights.AddRange(skinPart.weights);
            subTris[0].AddRange(skinPart.tris);

            // Submesh 2 (Pants) + Submesh 4 (Snow-gaiter cuff)
            int pantsOffset = outVerts.Count;
            outVerts.AddRange(pantsPart.verts);
            outNorms.AddRange(pantsPart.norms);
            outUvs.AddRange(pantsPart.uvs);
            outWeights.AddRange(pantsPart.weights);
            for (int t = 0; t < pantsPart.tris.Count; t += 3)
            {
                int a = pantsPart.tris[t], b = pantsPart.tris[t + 1], c = pantsPart.tris[t + 2];
                float cy = (pantsPart.place[a].y + pantsPart.place[b].y + pantsPart.place[c].y) / 3f;
                int sub = cy < GaiterTop ? 4 : 2;
                subTris[sub].Add(pantsOffset + a);
                subTris[sub].Add(pantsOffset + b);
                subTris[sub].Add(pantsOffset + c);
            }

            // Submeshes 1 (Jacket), 3 (Accent yoke/trim), 4 (Dark zipper & inner lip)
            int jacketOffset = outVerts.Count;
            outVerts.AddRange(jacketPart.verts);
            outNorms.AddRange(jacketPart.norms);
            outUvs.AddRange(jacketPart.uvs);
            outWeights.AddRange(jacketPart.weights);
            for (int t = 0; t < jacketPart.tris.Count; t += 3)
            {
                int sub = jacketTriSubmesh[t / 3];
                subTris[sub].Add(jacketOffset + jacketPart.tris[t]);
                subTris[sub].Add(jacketOffset + jacketPart.tris[t + 1]);
                subTris[sub].Add(jacketOffset + jacketPart.tris[t + 2]);
            }

            DressLog = $"{who}: verts={outVerts.Count} tris={(subTris[0].Count + subTris[1].Count + subTris[2].Count + subTris[3].Count + subTris[4].Count) / 3}";

            var mesh = new Mesh
            {
                name = $"Skin {who}",
                indexFormat = outVerts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            mesh.SetVertices(outVerts);
            mesh.SetNormals(outNorms);
            mesh.SetUVs(0, outUvs);
            mesh.boneWeights = outWeights.ToArray();
            mesh.bindposes = source.bindposes;
            mesh.subMeshCount = 5;
            for (int s = 0; s < 5; s++) mesh.SetTriangles(subTris[s], s);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            MeshUtility.SetMeshCompression(mesh, ModelImporterMeshCompression.Medium);

            if (AssetDatabase.LoadAssetAtPath<Mesh>(path)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            made[path] = mesh;
            return mesh;
        }

        static int AngleBucket(Vector2 d, int buckets)
        {
            float u = Mathf.Atan2(d.y, d.x) / (2f * Mathf.PI) + 0.5f;
            return ((Mathf.FloorToInt(u * buckets) % buckets) + buckets) % buckets;
        }

        static float SampleBucket(float[] table, Vector2 d)
        {
            int n = table.Length;
            float at = (Mathf.Atan2(d.y, d.x) / (2f * Mathf.PI) + 0.5f) * n - 0.5f;
            int b0 = ((Mathf.FloorToInt(at) % n) + n) % n;
            int b1 = (b0 + 1) % n;
            return Mathf.Lerp(table[b0], table[b1], at - Mathf.Floor(at));
        }

        /// <summary>Shapes the lower body into insulated ski pants with no gluteal cleft and clean twill UVs.</summary>
        static void ShapeTrousers(PartMesh pm, bool female, Matrix4x4 toMesh)
        {
            int count = pm.verts.Count;
            if (count == 0) return;

            // Measure back-of-seat depth per height slice so we can bridge smoothly across the butt crack.
            const int SeatSlices = 16;
            var backSeatZ = new float[SeatSlices];
            var frontPelvisZ = new float[SeatSlices];
            for (int s = 0; s < SeatSlices; s++) { backSeatZ[s] = 0f; frontPelvisZ[s] = 0f; }
            for (int i = 0; i < count; i++)
            {
                var p = pm.place[i];
                if (p.y < 0.76f || p.y > TrouserTop) continue;
                int s = Mathf.Clamp(Mathf.FloorToInt(Mathf.InverseLerp(0.76f, TrouserTop, p.y) * (SeatSlices - 1)), 0, SeatSlices - 1);
                if (Mathf.Abs(p.x) > 0.05f && Mathf.Abs(p.x) < 0.14f)
                {
                    backSeatZ[s] = Mathf.Min(backSeatZ[s], p.z);
                    frontPelvisZ[s] = Mathf.Max(frontPelvisZ[s], p.z);
                }
            }

            var targetPlace = pm.place.ToArray();
            for (int i = 0; i < count; i++)
            {
                var p = pm.place[i];
                // 1. Bridge across the gluteal cleft and front groin crease so trousers look tailored, not body-painted.
                if (p.y >= 0.76f)
                {
                    float fs = Mathf.InverseLerp(0.76f, TrouserTop, p.y) * (SeatSlices - 1);
                    int s0 = Mathf.Clamp(Mathf.FloorToInt(fs), 0, SeatSlices - 1);
                    int s1 = Mathf.Min(s0 + 1, SeatSlices - 1);
                    float seatBack = Mathf.Lerp(backSeatZ[s0], backSeatZ[s1], fs - s0);
                    float seatFront = Mathf.Lerp(frontPelvisZ[s0], frontPelvisZ[s1], fs - s0);
                    float rise = Mathf.SmoothStep(0.76f, 0.85f, p.y);
                    if (p.z < -0.01f && Mathf.Abs(p.x) < 0.105f)
                    {
                        float across = 1f - Mathf.SmoothStep(0.02f, 0.105f, Mathf.Abs(p.x));
                        p.z = Mathf.Lerp(p.z, Mathf.Min(p.z, seatBack * 0.96f), across * rise);
                    }
                    else if (p.z > 0.01f && Mathf.Abs(p.x) < 0.085f)
                    {
                        float across = 1f - Mathf.SmoothStep(0.015f, 0.085f, Mathf.Abs(p.x));
                        p.z = Mathf.Lerp(p.z, Mathf.Max(p.z, seatFront * 0.94f), across * rise * 0.85f);
                    }
                }

                // 2. Relaxed ski-trouser leg profile + snow-cuff flare above the ski boot.
                float legSign = p.x >= 0f ? 1f : -1f;
                float legCentreX = legSign * Mathf.Lerp(female ? 0.105f : 0.11f, female ? 0.095f : 0.105f, Mathf.InverseLerp(0.25f, 0.85f, p.y));
                float legCentreZ = Mathf.Lerp(-0.085f, -0.025f, Mathf.InverseLerp(0.25f, 0.85f, p.y));
                if (p.y < 0.86f)
                {
                    var radial = new Vector2(p.x - legCentreX, p.z - legCentreZ);
                    float r = radial.magnitude;
                    if (r > 1e-4f)
                    {
                        // Snow cuff flares slightly toward the boot top (0.075 m) and relaxes the calf.
                        float cuffFlare = Mathf.Lerp(0.076f, 0.066f, Mathf.SmoothStep(BootCut, 0.48f, p.y));
                        float inseamFade = p.y > 0.76f && Mathf.Abs(p.x) < 0.08f ? Mathf.SmoothStep(0.86f, 0.76f, p.y) : 1f;
                        float wantedR = Mathf.Max(r + TrouserLoft * inseamFade, Mathf.Lerp(r, cuffFlare, inseamFade));
                        var moved = new Vector2(legCentreX, legCentreZ) + radial / r * wantedR;
                        p.x = moved.x;
                        p.z = moved.y;
                    }
                }
                else
                {
                    // Hip section: uniform trouser loft, tapering slightly inward at the waist so it tucks cleanly under the jacket.
                    float waistTuck = Mathf.Lerp(1f, -0.5f, Mathf.SmoothStep(0.90f, TrouserTop, p.y));
                    var radial = new Vector2(p.x, p.z + 0.025f);
                    if (radial.sqrMagnitude > 1e-6f)
                    {
                        var moved = new Vector2(0f, -0.025f) + radial.normalized * (radial.magnitude + TrouserLoft * 0.85f * waistTuck);
                        p.x = moved.x;
                        p.z = moved.y;
                    }
                }

                targetPlace[i] = p;
                pm.verts[i] += toMesh.MultiplyVector(p - pm.place[i]);
                pm.place[i] = p;

                // Cylindrical leg UVs so Cloth Twill draws clean weave and side seams.
                var uvRad = p.y < 0.86f ? new Vector2(p.x - legCentreX, p.z - legCentreZ) : new Vector2(p.x, p.z + 0.025f);
                float u = Mathf.Atan2(uvRad.y, uvRad.x) / (2f * Mathf.PI) + 0.5f;
                pm.uvs[i] = new Vector2(u, (p.y - BootCut) * 2.2f);
            }

            // Cap the bottom of the snow gaiter inward at y = BootCut so looking from snow level sees no gap.
            CapHorizontalCut(pm, BootCut, -0.018f, toMesh);
            RecomputeGarmentNormals(pm, toMesh);
        }

        /// <summary>Shapes the upper body and sleeves into a padded quilted ski jacket (smoothing superhero anatomy).</summary>
        static void ShapeJacketUpper(PartMesh pm, bool female, Vector3 neckPos, float sleeveEnd, Matrix4x4 toMesh)
        {
            int count = pm.verts.Count;
            if (count == 0) return;

            float trunkZ = -0.025f;
            const int Slices = 20, Buckets = 32;
            float topY = neckPos.y - 0.02f, botY = JacketWaist;
            var shell = new float[Slices, Buckets];

            // First pass: soften extreme superhero chest/pec peaks and measure the outer trunk envelope.
            var adjusted = pm.place.ToArray();
            for (int i = 0; i < count; i++)
            {
                var p = pm.place[i];
                if (Mathf.Abs(p.x) < 0.23f && p.y >= botY && p.y <= topY)
                {
                    // Tame excessive superhero bust/pec projection so the jacket looks like padded outerwear.
                    float maxFront = female ? 0.100f : 0.106f;
                    if (p.z > maxFront) p.z = maxFront + (p.z - maxFront) * 0.25f;

                    var d = new Vector2(p.x, p.z - trunkZ);
                    int s = Mathf.Clamp(Mathf.FloorToInt(Mathf.InverseLerp(topY, botY, p.y) * (Slices - 1)), 0, Slices - 1);
                    int b = AngleBucket(d, Buckets);
                    shell[s, b] = Mathf.Max(shell[s, b], d.magnitude);
                }
                adjusted[i] = p;
            }

            // Bridge across front cleavage & spine grooves by angularly smoothing and convexifying the shell.
            for (int pass = 0; pass < 5; pass++)
            {
                for (int s = 0; s < Slices; s++)
                {
                    var row = new float[Buckets];
                    for (int b = 0; b < Buckets; b++)
                    {
                        float prev = shell[s, (b + Buckets - 1) % Buckets];
                        float next = shell[s, (b + 1) % Buckets];
                        float prev2 = shell[s, (b + Buckets - 2) % Buckets];
                        float next2 = shell[s, (b + 2) % Buckets];
                        // Bridge valleys between two peaks (such as bust cleavage or shoulder blades).
                        float bridge = Mathf.Max(0.5f * (prev + next), 0.5f * (prev2 + next2) * 0.985f);
                        row[b] = Mathf.Lerp(shell[s, b], Mathf.Max(shell[s, b], bridge), 0.75f);
                    }
                    for (int b = 0; b < Buckets; b++) shell[s, b] = row[b];
                }
            }

            // Hang the jacket smoothly from chest to waist (eliminating superhero under-bust & six-pack hollows).
            for (int b = 0; b < Buckets; b++)
                for (int s = 1; s < Slices; s++)
                    shell[s, b] = Mathf.Max(shell[s, b], shell[s - 1, b] * (female ? 0.972f : 0.982f));

            // Apply trunk envelope + padded jacket loft, and smooth padded sleeve loft tapering into the glove.
            for (int i = 0; i < count; i++)
            {
                var p = adjusted[i];
                float absX = Mathf.Abs(p.x);
                float neckFade = (p.y > neckPos.y - 0.07f && absX < 0.14f)
                    ? Mathf.Clamp01((Mathf.Sqrt(p.x * p.x + (p.z - (neckPos.z + 0.012f)) * (p.z - (neckPos.z + 0.012f))) - 0.065f) / 0.055f)
                    : 1f;

                // The trunk takes the padded envelope; the shoulders and sleeves puff along their
                // normals. Near the top of the envelope the two are blended, not switched: a hard
                // switch left a jagged step across the shoulders behind the collar.
                float below = Mathf.InverseLerp(topY + 0.035f, topY - 0.035f, p.y);
                float trunkWeight = absX < 0.21f && p.y >= botY - 0.005f ? below * below * (3f - 2f * below) : 0f;
                var trunkP = p;
                if (trunkWeight > 0f)
                {
                    var d = new Vector2(p.x, p.z - trunkZ);
                    if (d.sqrMagnitude > 1e-6f)
                    {
                        float fs = Mathf.Clamp(Mathf.InverseLerp(topY, botY, p.y) * (Slices - 1), 0f, Slices - 1);
                        int s0 = Mathf.Clamp(Mathf.FloorToInt(fs), 0, Slices - 1);
                        int s1 = Mathf.Min(s0 + 1, Slices - 1);
                        var row0 = new float[Buckets];
                        var row1 = new float[Buckets];
                        for (int b = 0; b < Buckets; b++) { row0[b] = shell[s0, b]; row1[b] = shell[s1, b]; }
                        float envR = Mathf.Lerp(SampleBucket(row0, d), SampleBucket(row1, d), fs - s0);
                        float armBlend = Mathf.SmoothStep(0.15f, 0.21f, absX);
                        float r = Mathf.Lerp(Mathf.Max(d.magnitude, envR), d.magnitude, armBlend) + JacketLoft * neckFade;
                        var moved = new Vector2(0f, trunkZ) + d.normalized * r;
                        trunkP.x = moved.x;
                        trunkP.z = moved.y;
                    }
                }
                var puffP = p;
                if (trunkWeight < 1f)
                {
                    // Shoulder & sleeve: puff along outward normal, tapering smoothly into the glove cuff.
                    float cuffTaper = Mathf.Lerp(0.28f, 1f, Mathf.SmoothStep(sleeveEnd, sleeveEnd - 0.07f, absX));
                    float loft = Mathf.Lerp(JacketLoft, SleeveLoft, Mathf.SmoothStep(0.18f, 0.28f, absX)) * cuffTaper * neckFade;
                    var worldN = EstimateBodyNormal(pm.norms[i], toMesh);
                    puffP += worldN * loft;
                }
                p = Vector3.Lerp(puffP, trunkP, trunkWeight);

                pm.verts[i] += toMesh.MultiplyVector(p - pm.place[i]);
                pm.place[i] = p;

                // Clean quilted garment UVs: v runs vertically on the trunk (and along the arm on sleeves)
                // so CharacterBuilder's Cloth Quilted texture draws crisp horizontal puffer baffles!
                if (absX < 0.23f)
                {
                    float u = Mathf.Atan2(p.z - trunkZ, p.x) / (2f * Mathf.PI) + 0.5f;
                    pm.uvs[i] = new Vector2(u, (p.y - SkirtHem) / 0.65f);
                }
                else
                {
                    float armY = p.y - (neckPos.y - 0.05f);
                    float u = Mathf.Atan2(p.z - 0.05f, armY) / (2f * Mathf.PI) + 0.5f;
                    pm.uvs[i] = new Vector2(u, (absX - 0.20f) / 0.50f);
                }
            }

            // Light Laplacian normal-smoothing pass to iron out shoulder/armpit transition creases
            // while keeping the waist, sleeve-cuff and neckline boundary rings pinned.
            // Only the neckline ring itself stays pinned (the collar's foot covers it); pinning a
            // wider square round the neck left the shoulders behind it creased and stepped.
            float neckZ = neckPos.z + 0.012f;
            SmoothGarment(pm, 6, p => p.y > JacketWaist + 0.004f && Mathf.Abs(p.x) < sleeveEnd - 0.004f
                                   && !(p.y > neckPos.y - 0.06f && p.x * p.x + (p.z - neckZ) * (p.z - neckZ) < 0.085f * 0.085f));
        }

        static Vector3 EstimateBodyNormal(Vector3 meshNormal, Matrix4x4 toMesh)
        {
            // Since toMesh is an orthogonal rotation + uniform scale, its transpose maps mesh normals back to body space.
            var m = toMesh.transpose;
            var n = new Vector3(
                m.m00 * meshNormal.x + m.m01 * meshNormal.y + m.m02 * meshNormal.z,
                m.m10 * meshNormal.x + m.m11 * meshNormal.y + m.m12 * meshNormal.z,
                m.m20 * meshNormal.x + m.m21 * meshNormal.y + m.m22 * meshNormal.z);
            return n.sqrMagnitude > 1e-6f ? n.normalized : Vector3.forward;
        }

        static void SmoothGarment(PartMesh pm, int passes, System.Func<Vector3, bool> movable)
        {
            int count = pm.verts.Count;
            var weld = WeldMap(pm.verts);
            var adj = new Dictionary<int, HashSet<int>>();
            void Link(int a, int b)
            {
                a = weld[a]; b = weld[b];
                if (a == b) return;
                if (!adj.TryGetValue(a, out var s)) adj[a] = s = new HashSet<int>();
                s.Add(b);
            }
            for (int t = 0; t < pm.tris.Count; t += 3)
            {
                int a = pm.tris[t], b = pm.tris[t + 1], c = pm.tris[t + 2];
                Link(a, b); Link(b, a); Link(b, c); Link(c, b); Link(c, a); Link(a, c);
            }
            var pos = pm.verts.ToArray();
            var pl = pm.place.ToArray();
            for (int p = 0; p < passes; p++)
            {
                var nextPos = (Vector3[])pos.Clone();
                var nextPl = (Vector3[])pl.Clone();
                foreach (var (w, around) in adj)
                {
                    if (!movable(pl[w]) || around.Count < 2) continue;
                    var meanPos = Vector3.zero;
                    var meanPl = Vector3.zero;
                    foreach (int n in around) { meanPos += pos[n]; meanPl += pl[n]; }
                    meanPos /= around.Count;
                    meanPl /= around.Count;
                    nextPos[w] = Vector3.Lerp(pos[w], meanPos, 0.35f);
                    nextPl[w] = Vector3.Lerp(pl[w], meanPl, 0.35f);
                }
                pos = nextPos;
                pl = nextPl;
            }
            for (int i = 0; i < count; i++)
            {
                pm.verts[i] = pos[weld[i]];
                pm.place[i] = pl[weld[i]];
            }
        }

        /// <summary>
        /// Extrudes a clean, watertight ski-jacket skirt from the y = JacketWaist boundary loop
        /// down to SkirtHem over the trousers, with an accent trim band and inward underside lip.
        /// </summary>
        static void ExtrudeJacketSkirt(PartMesh pm, List<int> triSubmesh, float[] trouserHipRadius, int buckets, float trunkZ,
                                       int pelvisIdx, int spine1Idx, int thighLIdx, int thighRIdx, Matrix4x4 toMesh)
        {
            // Find every boundary edge lying on y = JacketWaist.
            var waistEdges = FindBoundaryEdges(pm, p => Mathf.Abs(p.y - JacketWaist) < 0.003f && Mathf.Abs(p.x) < 0.30f);
            if (waistEdges.Count == 0) return;

            // Group duplicate UV-seam vertices at the waist by welded 3D position so every seam moves as one.
            var weld = WeldMap(pm.verts);
            float[] ringHeights = { JacketWaist, 1.01f, 0.965f, SkirtTrimTop, SkirtHem, SkirtHem + 0.004f };
            // Ring 0 is existing waist vertex; rings 1..3 are jacket (submesh 1); ring 3..4 is accent trim (submesh 3);
            // ring 4..5 is dark inner underside lip (submesh 4).
            int[] bandSubmesh = { 1, 1, 1, 3, 4 };
            int rings = ringHeights.Length;

            var ringVertMap = new Dictionary<(int origVert, int r), int>();
            int GetRingVert(int v0, int r)
            {
                if (r == 0) return v0;
                if (ringVertMap.TryGetValue((v0, r), out int existing)) return existing;

                int w = weld[v0];
                var baseP = pm.place[w];
                var baseV = pm.verts[w];
                var baseW = pm.weights[w];

                float y = ringHeights[r];
                bool innerLip = r == rings - 1;
                float tDown = Mathf.InverseLerp(JacketWaist, SkirtHem, innerLip ? SkirtHem : y);

                var d = new Vector2(baseP.x, baseP.z - trunkZ);
                float baseR = d.magnitude;
                var dir = baseR > 1e-5f ? d / baseR : Vector2.up;
                float minClearR = SampleBucket(trouserHipRadius, d) + 0.024f;
                float flaredR = Mathf.Max(baseR + 0.010f * tDown, minClearR);
                float targetR = Mathf.Lerp(baseR, flaredR, Mathf.SmoothStep(0f, 0.35f, tDown));
                if (y <= TrouserTop + 0.01f && !innerLip) targetR = Mathf.Max(targetR, minClearR);
                if (innerLip) targetR -= 0.026f;

                var moved2D = new Vector2(0f, trunkZ) + dir * targetR;
                var newP = new Vector3(moved2D.x, y, moved2D.y);
                var newV = baseV + toMesh.MultiplyVector(newP - baseP);

                var hemWeight = MakeSkirtWeight(pelvisIdx, thighLIdx, thighRIdx, newP);
                var waistWeight = Blend(baseW, SingleBone(spine1Idx >= 0 ? spine1Idx : pelvisIdx), 0.15f);
                var newW = Blend(waistWeight, hemWeight, Mathf.SmoothStep(0f, 1f, tDown));

                float u = Mathf.Atan2(newP.z - trunkZ, newP.x) / (2f * Mathf.PI) + 0.5f;
                var newUv = new Vector2(u, (newP.y - SkirtHem) / 0.65f);

                int idx = pm.verts.Count;
                pm.verts.Add(newV);
                pm.norms.Add(pm.norms[v0]);
                pm.uvs.Add(newUv);
                pm.weights.Add(newW);
                pm.place.Add(newP);
                ringVertMap[(v0, r)] = idx;
                return idx;
            }

            foreach (var (u, v, triOutward) in waistEdges)
            {
                var mid = (pm.place[u] + pm.place[v]) * 0.5f;
                var radialOut = new Vector3(mid.x, 0f, mid.z - trunkZ);
                for (int r = 0; r < rings - 1; r++)
                {
                    int a0 = GetRingVert(u, r), b0 = GetRingVert(v, r);
                    int a1 = GetRingVert(u, r + 1), b1 = GetRingVert(v, r + 1);
                    bool underLip = r == rings - 2;
                    var wantNormal = underLip ? Vector3.down : radialOut;
                    AddOrientedQuad(pm, triSubmesh, a0, b0, b1, a1, wantNormal, toMesh, bandSubmesh[r]);
                }
            }
        }

        /// <summary>Extrudes a neat stand-up ski collar with an accent top roll round the neckline.</summary>
        static void ExtrudeCollar(PartMesh pm, List<int> triSubmesh, Vector3 neckPos, float neckCentreZ,
                                  float collarRx, float collarRz, int neckIdx, int spine3Idx, Matrix4x4 toMesh)
        {
            var neckEdges = FindBoundaryEdges(pm, p => p.y > neckPos.y - 0.085f && Mathf.Abs(p.x) < 0.15f
                && Mathf.Abs(Mathf.Sqrt((p.x / collarRx) * (p.x / collarRx) + ((p.z - neckCentreZ) / collarRz) * ((p.z - neckCentreZ) / collarRz)) - 1f) < 0.08f);
            if (neckEdges.Count == 0) return;

            var weld = WeldMap(pm.verts);
            var collarWeight = Blend(SingleBone(spine3Idx), SingleBone(neckIdx), 0.58f);

            // Ring 0: neckline; Ring 1: mid collar (jacket); Ring 2: outer top (accent); Ring 3: inner top tucked toward neck (accent).
            // A real ski jacket's collar stands up round the neck to just under the jaw.
            float[] upSteps = { 0f, 0.03f, 0.062f, 0.055f };
            float[] outSteps = { 0f, 0.012f, 0.01f, -0.004f };

            // The cut neckline zig-zags with the body's triangles; the rings above it follow a
            // smooth oval and a smooth height (back, sides, front) instead, so the collar's top is clean.
            float frontY = 0f, sideY = 0f, backY = 0f; int nf = 0, ns = 0, nb = 0;
            foreach (var (eu, _, _) in neckEdges)
            {
                var q = pm.place[eu];
                float fz = (q.z - neckCentreZ) / collarRz;
                if (fz > 0.6f) { frontY += q.y; nf++; } else if (fz < -0.6f) { backY += q.y; nb++; } else if (Mathf.Abs(fz) < 0.35f) { sideY += q.y; ns++; }
            }
            sideY = ns > 0 ? sideY / ns : neckPos.y - 0.05f;
            frontY = nf > 0 ? frontY / nf : sideY - 0.02f;
            // The cut dips low at the throat; the collar closes over it nearly as high as at the sides.
            float throatY = frontY;
            frontY = Mathf.Lerp(frontY, sideY, 0.75f);
            backY = nb > 0 ? backY / nb : sideY;
            int[] subSteps = { 1, 3, 3 };

            var ringMap = new Dictionary<(int v, int r), int>();
            int GetVert(int v0, int r)
            {
                if (r == 0) return v0;
                if (ringMap.TryGetValue((v0, r), out int existing)) return existing;
                int w = weld[v0];
                var baseP = pm.place[w];
                var baseV = pm.verts[w];
                var baseW = pm.weights[w];

                var radial = new Vector2(baseP.x, baseP.z - neckCentreZ);
                var dir = radial.sqrMagnitude > 1e-6f ? radial.normalized : Vector2.up;
                // Slightly lower in front under the chin so the chin strap and jaw stay completely clear.
                float frontDip = Mathf.Lerp(1f, 0.9f, Mathf.SmoothStep(0f, 0.06f, baseP.z - neckCentreZ));
                // Where the oval meets the body at this angle, then out and up from there.
                var oval = new Vector2(dir.x * collarRx, dir.y * collarRz);
                float smoothY = sideY + (dir.y > 0f ? frontY - sideY : backY - sideY) * dir.y * dir.y;
                float follow = r == 1 ? 0.8f : 1f;
                var newP = new Vector3(
                    Mathf.Lerp(baseP.x, oval.x, follow) + dir.x * outSteps[r],
                    Mathf.Lerp(baseP.y, smoothY, follow) + upSteps[r] * frontDip,
                    Mathf.Lerp(baseP.z, neckCentreZ + oval.y, follow) + dir.y * outSteps[r]);
                var newV = baseV + toMesh.MultiplyVector(newP - baseP);
                var newW = Blend(baseW, collarWeight, r == 1 ? 0.55f : 0.85f);
                float u = Mathf.Atan2(newP.z - neckCentreZ, newP.x) / (2f * Mathf.PI) + 0.5f;

                int idx = pm.verts.Count;
                pm.verts.Add(newV);
                pm.norms.Add(pm.norms[v0]);
                pm.uvs.Add(new Vector2(u, 0.95f + r * 0.02f));
                pm.weights.Add(newW);
                pm.place.Add(newP);
                ringMap[(v0, r)] = idx;
                return idx;
            }

            // A closed stand-up collar all the way round: built on its own oval rather than on the
            // cut edge, which dips so low at the throat that a collar grown from it stays open in front.
            // Its foot tucks inside the jacket; its top rolls in toward the neck in the accent colour.
            const int Around = 40;
            int refV = neckEdges[0].Item1;
            var refPlace = pm.place[refV];
            var refVert = pm.verts[refV];
            // Foot, flared out over the jacket's yoke so the two read as one piece; then the
            // collar wall in the yoke's colour; then a thin rolled top in the jacket's main colour.
            float[] ringUp = { -0.045f, -0.01f, 0.05f, 0.064f, 0.058f };
            float[] ringOut = { 0.034f, 0.016f, 0.013f, 0.011f, -0.003f };
            int[] ringSub = { 3, 3, 1, 1 };
            var ring = new int[ringUp.Length, Around];
            for (int r = 0; r < ringUp.Length; r++)
                for (int k = 0; k < Around; k++)
                {
                    float ang = k * Mathf.PI * 2f / Around;
                    var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));     // x, z (+z is the front)
                    float baseY = sideY + (dir.y > 0f ? frontY - sideY : backY - sideY) * dir.y * dir.y;
                    // The foot follows the real neckline down at the throat so no skin shows under it.
                    if (r <= 1 && dir.y > 0f) baseY = Mathf.Lerp(baseY, throatY, dir.y * dir.y * (r == 0 ? 1f : 0.5f));
                    float dip = dir.y > 0f ? Mathf.Lerp(1f, 0.9f, dir.y) : 1f;
                    var P = new Vector3(dir.x * (collarRx + ringOut[r]), baseY + ringUp[r] * (r == 0 ? 1f : dip),
                                        neckCentreZ + dir.y * (collarRz + ringOut[r]));
                    int idx = pm.verts.Count;
                    pm.verts.Add(refVert + toMesh.MultiplyVector(P - refPlace));
                    pm.norms.Add(toMesh.MultiplyVector(new Vector3(dir.x, 0f, dir.y)).normalized);
                    pm.uvs.Add(new Vector2(k / (float)Around, 0.92f + r * 0.02f));
                    pm.weights.Add(r == 0 ? SingleBone(spine3Idx) : r == 1 ? Blend(SingleBone(spine3Idx), collarWeight, 0.4f) : collarWeight);
                    pm.place.Add(P);
                    ring[r, k] = idx;
                }
            for (int r = 0; r < ringUp.Length - 1; r++)
                for (int k = 0; k < Around; k++)
                {
                    int n = (k + 1) % Around;
                    float ang = (k + 0.5f) * Mathf.PI * 2f / Around;
                    var outward = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    AddOrientedQuad(pm, triSubmesh, ring[r, k], ring[r, n], ring[r + 1, n], ring[r + 1, k],
                                    r == 3 ? Vector3.up : outward, toMesh, ringSub[r]);
                }
        }

        static void CapSleeveEnds(PartMesh pm, List<int> triSubmesh, float sleeveEnd, Matrix4x4 toMesh)
        {
            var cuffEdges = FindBoundaryEdges(pm, p => Mathf.Abs(Mathf.Abs(p.x) - sleeveEnd) < 0.003f && p.y > 1.1f);
            if (cuffEdges.Count == 0) return;
            var weld = WeldMap(pm.verts);
            var innerMap = new Dictionary<int, int>();
            int GetInner(int v0)
            {
                if (innerMap.TryGetValue(v0, out int existing)) return existing;
                int w = weld[v0];
                var baseP = pm.place[w];
                // Shrink radially toward the forearm axis inside the glove gauntlet.
                var armCentre = new Vector2(baseP.y, baseP.z);
                float sumY = 0f, sumZ = 0f;
                int n = 0;
                foreach (var (cu, _, _) in cuffEdges)
                    if (Mathf.Sign(pm.place[cu].x) == Mathf.Sign(baseP.x)) { sumY += pm.place[cu].y; sumZ += pm.place[cu].z; n++; }
                if (n > 0) armCentre = new Vector2(sumY / n, sumZ / n);
                var newYZ = Vector2.Lerp(new Vector2(baseP.y, baseP.z), armCentre, 0.98f);
                var newP = new Vector3(baseP.x, newYZ.x, newYZ.y);
                int idx = pm.verts.Count;
                pm.verts.Add(pm.verts[w] + toMesh.MultiplyVector(newP - baseP));
                pm.norms.Add(pm.norms[v0]);
                pm.uvs.Add(pm.uvs[v0]);
                pm.weights.Add(pm.weights[w]);
                pm.place.Add(newP);
                innerMap[v0] = idx;
                return idx;
            }
            foreach (var (u, v, _) in cuffEdges)
            {
                var want = new Vector3(Mathf.Sign(pm.place[u].x), 0f, 0f);
                AddOrientedQuad(pm, triSubmesh, u, v, GetInner(v), GetInner(u), want, toMesh, 4);
            }
        }

        static void CapHorizontalCut(PartMesh pm, float cutY, float inset, Matrix4x4 toMesh)
        {
            var edges = FindBoundaryEdges(pm, p => Mathf.Abs(p.y - cutY) < 0.003f);
            if (edges.Count == 0) return;
            var weld = WeldMap(pm.verts);
            var innerMap = new Dictionary<int, int>();
            int GetInner(int v0)
            {
                if (innerMap.TryGetValue(v0, out int existing)) return existing;
                int w = weld[v0];
                var baseP = pm.place[w];
                float cx = baseP.x >= 0f ? 0.108f : -0.108f, cz = -0.085f;
                var d = new Vector2(baseP.x - cx, baseP.z - cz);
                var moved = new Vector2(cx, cz) + (d.sqrMagnitude > 1e-6f ? d.normalized * Mathf.Max(0.02f, d.magnitude + inset) : Vector2.zero);
                var newP = new Vector3(moved.x, cutY + 0.003f, moved.y);
                int idx = pm.verts.Count;
                pm.verts.Add(pm.verts[w] + toMesh.MultiplyVector(newP - baseP));
                pm.norms.Add(pm.norms[v0]);
                pm.uvs.Add(pm.uvs[v0]);
                pm.weights.Add(pm.weights[w]);
                pm.place.Add(newP);
                innerMap[v0] = idx;
                return idx;
            }
            var dummy = new List<int>(pm.tris.Count / 3);
            for (int i = 0; i < pm.tris.Count / 3; i++) dummy.Add(2);
            foreach (var (u, v, _) in edges)
                AddOrientedQuad(pm, dummy, u, v, GetInner(v), GetInner(u), Vector3.down, toMesh, 4);
        }

        /// <summary>Cuts a clean vertical front centre zipper down the jacket, collar and skirt.</summary>
        /// <summary>
        /// The backpack's harness: two padded shoulder straps from the bag over the shoulders,
        /// down the chest and back round under the arms, a chest strap and a hip belt with their
        /// buckles. Each point is found on the finished coat and takes the coat's own weights,
        /// so the straps lie on it however the body bends.
        /// </summary>
        static void AddHarness(PartMesh pm, List<int> tags, bool female, Vector3 neckPos, float neckCentreZ, Matrix4x4 toMesh)
        {
            const int Dark = 4, Trim = 3;
            int coat = pm.tris.Count;               // only the coat is looked for, never straps already laid

            bool Hit(Vector3 from, Vector3 dir, out Vector3 at, out Vector3 normal, out BoneWeight weight)
            {
                float best = float.MaxValue, bu = 0f, bv = 0f;
                int found = -1;
                for (int t = 0; t < coat; t += 3)
                {
                    Vector3 a = pm.place[pm.tris[t]], e1 = pm.place[pm.tris[t + 1]] - a, e2 = pm.place[pm.tris[t + 2]] - a;
                    var p = Vector3.Cross(dir, e2);
                    float det = Vector3.Dot(e1, p);
                    if (Mathf.Abs(det) < 1e-10f) continue;
                    var s = from - a;
                    float u = Vector3.Dot(s, p) / det;
                    if (u < -1e-4f || u > 1.0001f) continue;
                    var q = Vector3.Cross(s, e1);
                    float v = Vector3.Dot(dir, q) / det;
                    if (v < -1e-4f || u + v > 1.0001f) continue;
                    float d = Vector3.Dot(e2, q) / det;
                    if (d <= 0f || d >= best) continue;
                    best = d; found = t; bu = u; bv = v;
                }
                at = normal = default;
                weight = default;
                if (found < 0) return false;
                int i = pm.tris[found], j = pm.tris[found + 1], k = pm.tris[found + 2];
                at = from + dir * best;
                normal = Vector3.Cross(pm.place[j] - pm.place[i], pm.place[k] - pm.place[i]).normalized;
                if (Vector3.Dot(normal, dir) > 0f) normal = -normal;
                float uv = bu + bv;
                weight = uv > 1e-4f ? Blend(Blend(pm.weights[j], pm.weights[k], bv / uv), pm.weights[i], Mathf.Clamp01(1f - uv)) : pm.weights[i];
                return true;
            }

            // A ribbon along rays (each a target on the body and the way out from it).
            void Ribbon(List<(Vector3 inside, Vector3 outward)> path, float width, float thick, int submesh, bool closed = false)
            {
                var at = new List<Vector3>();
                var up = new List<Vector3>();
                var weights = new List<BoneWeight>();
                foreach (var (inside, outward) in path)
                    if (Hit(inside + outward * 0.6f, -outward, out var p, out _, out var w))
                    {
                        at.Add(p); up.Add(outward); weights.Add(w);
                    }
                if (at.Count < 3) return;
                // Quilting is bridged, not followed: a strap under tension runs smooth.
                for (int pass = 0; pass < 3; pass++)
                {
                    var was = at.ToArray();
                    for (int i = 0; i < at.Count; i++)
                    {
                        if (!closed && (i == 0 || i == at.Count - 1)) continue;
                        var mean = (was[(i + at.Count - 1) % at.Count] + was[(i + 1) % at.Count]) * 0.5f;
                        float rise = Vector3.Dot(mean - was[i], up[i]);
                        if (rise > 0f) at[i] = was[i] + up[i] * rise;
                    }
                }
                int first = -1, last = -1;
                for (int i = 0; i < at.Count; i++)
                {
                    int before = closed ? (i + at.Count - 1) % at.Count : Mathf.Max(0, i - 1);
                    int after = closed ? (i + 1) % at.Count : Mathf.Min(at.Count - 1, i + 1);
                    var along = (at[after] - at[before]).normalized;
                    var outward = Vector3.ProjectOnPlane(up[i], along).normalized;
                    var across = Vector3.Cross(outward, along).normalized;
                    var corners = new Vector3[4];
                    var cornerWeights = new BoneWeight[4];
                    for (int side = 0; side < 2; side++)
                    {
                        var edge = at[i] + across * (width * (side == 0 ? -0.5f : 0.5f));
                        var w = weights[i];
                        if (Hit(edge + outward * 0.12f, -outward, out var onCoat, out _, out var there) && (onCoat - edge).magnitude < 0.045f)
                        {
                            edge = onCoat;
                            w = there;
                        }
                        corners[side == 0 ? 0 : 3] = edge + outward * 0.002f;
                        corners[side == 0 ? 1 : 2] = edge + outward * (0.004f + thick);
                        cornerWeights[side == 0 ? 0 : 3] = cornerWeights[side == 0 ? 1 : 2] = w;
                    }
                    // Each face has vertices of its own, so the strap's edges stay crisp.
                    int start = pm.verts.Count;
                    void Put(int corner, Vector3 n)
                    {
                        pm.place.Add(corners[corner]);
                        pm.verts.Add(toMesh.MultiplyPoint3x4(corners[corner]));
                        pm.norms.Add(toMesh.MultiplyVector(n).normalized);
                        pm.uvs.Add(Vector2.zero);
                        pm.weights.Add(cornerWeights[corner]);
                    }
                    Put(0, -across); Put(1, -across);
                    Put(1, outward); Put(2, outward);
                    Put(2, across); Put(3, across);
                    if (first < 0) first = start;
                    if (last >= 0)
                        for (int face = 0; face < 3; face++)
                            AddOrientedQuad(pm, tags, last + face * 2, last + face * 2 + 1, start + face * 2 + 1, start + face * 2,
                                            face == 0 ? -across : face == 1 ? outward : across, toMesh, submesh);
                    last = start;
                }
                if (closed)
                    for (int face = 0; face < 3; face++)
                    {
                        var n = Vector3.Normalize(toMesh.inverse.MultiplyVector(pm.norms[first + face * 2]));
                        AddOrientedQuad(pm, tags, last + face * 2, last + face * 2 + 1, first + face * 2 + 1, first + face * 2, n, toMesh, submesh);
                    }
            }

            var forward = Vector3.forward;
            float shoulderX = female ? 0.083f : 0.098f, lowX = female ? 0.12f : 0.14f;
            float arch = neckPos.y - 0.14f, chest = neckPos.y - (female ? 0.135f : 0.15f), low = JacketWaist + 0.13f;
            float middle = neckCentreZ - 0.02f;
            Vector3 Round(float degrees) => new(Mathf.Sin(degrees * Mathf.Deg2Rad), 0f, Mathf.Cos(degrees * Mathf.Deg2Rad));

            foreach (float side in new[] { -1f, 1f })
            {
                var strap = new List<(Vector3, Vector3)>();
                // Up the front of the chest, drawing in towards the neck.
                for (int i = 0; i < 12; i++)
                {
                    float t = i / 12f;
                    float y = Mathf.Lerp(low, arch, t);
                    float x = side * Mathf.Lerp(lowX, shoulderX, Mathf.SmoothStep(0f, 1f, t));
                    strap.Add((new Vector3(x, y, middle), forward));
                }
                // Over the top of the shoulder and down onto the back, into the bag.
                for (int i = 0; i <= 18; i++)
                {
                    float a = Mathf.Lerp(0f, 168f, i / 18f) * Mathf.Deg2Rad;
                    strap.Add((new Vector3(side * shoulderX, arch, middle), new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a))));
                }
                Ribbon(strap, 0.046f, 0.006f, Dark);

                // From the strap's lower end round under the arm to the foot of the bag.
                var under = new List<(Vector3, Vector3)>();
                float from = Mathf.Atan2(lowX, 0.115f) * Mathf.Rad2Deg;
                for (int i = 0; i <= 14; i++)
                {
                    float t = i / 14f;
                    under.Add((new Vector3(0f, low - 0.045f * t, middle), Round(side * Mathf.Lerp(from, 158f, t))));
                }
                Ribbon(under, 0.022f, 0.003f, Dark);

                // The strap's adjuster, where the two meet.
                var adjuster = new List<(Vector3, Vector3)>();
                for (int i = 0; i < 3; i++) adjuster.Add((new Vector3(side * lowX, low + 0.004f + i * 0.012f, middle), forward));
                Ribbon(adjuster, 0.036f, 0.012f, Dark);
            }

            // The chest strap and its buckle.
            float across0 = Mathf.Lerp(shoulderX, lowX, Mathf.Clamp01((arch - chest) / (arch - low)));
            var sternum = new List<(Vector3, Vector3)>();
            for (int i = 0; i <= 14; i++) sternum.Add((new Vector3(Mathf.Lerp(-across0, across0, i / 14f), chest, middle), forward));
            Ribbon(sternum, 0.017f, 0.006f, Dark);
            var clasp = new List<(Vector3, Vector3)>();
            for (int i = 0; i < 3; i++) clasp.Add((new Vector3(-0.019f + i * 0.019f, chest, middle), forward));
            Ribbon(clasp, 0.028f, 0.014f, Trim);

            // The hip belt, all the way round, and its buckle in front.
            float waist = JacketWaist + 0.035f;
            var belt = new List<(Vector3, Vector3)>();
            for (int i = 0; i < 48; i++) belt.Add((new Vector3(0f, waist, -0.02f), Round(i * 7.5f)));
            Ribbon(belt, 0.036f, 0.004f, Dark, true);
            var buckle = new List<(Vector3, Vector3)>();
            for (int i = 0; i < 3; i++) buckle.Add((new Vector3(-0.028f + i * 0.028f, waist, -0.02f), forward));
            Ribbon(buckle, 0.044f, 0.012f, Trim);
        }

        static void CutFrontZipper(PartMesh pm, ref List<int> triSubmesh, Matrix4x4 toMesh)
        {
            // Cut along x = -ZipHalfWidth and x = +ZipHalfWidth on the front (z > 0), preserving submesh tags.
            foreach (float cutX in new[] { -ZipHalfWidth, ZipHalfWidth })
                CutWithTags(pm, ref triSubmesh, p => p.x - cutX, p => p.z > 0.02f && Mathf.Abs(p.x) < 0.08f && p.y > SkirtHem - 0.001f);

            var zipVerts = new HashSet<int>();
            for (int t = 0; t < pm.tris.Count; t += 3)
            {
                int a = pm.tris[t], b = pm.tris[t + 1], c = pm.tris[t + 2];
                var mid = (pm.place[a] + pm.place[b] + pm.place[c]) / 3f;
                if (mid.z > 0.02f && Mathf.Abs(mid.x) < ZipHalfWidth && mid.y > SkirtHem + 0.002f && triSubmesh[t / 3] != 4)
                {
                    triSubmesh[t / 3] = 4;
                    zipVerts.Add(a); zipVerts.Add(b); zipVerts.Add(c);
                }
            }
            // Lift zipper vertices 1.2 mm forward so the zip reads cleanly without z-fighting.
            foreach (int i in zipVerts)
            {
                if (Mathf.Abs(Mathf.Abs(pm.place[i].x) - ZipHalfWidth) < 0.001f) continue;
                var lift = new Vector3(0f, 0f, 0.0015f);
                pm.place[i] += lift;
                pm.verts[i] += toMesh.MultiplyVector(lift);
            }
        }

        static void CutWithTags(PartMesh pm, ref List<int> tags, System.Func<Vector3, float> side, System.Func<Vector3, bool> where)
        {
            float Eval(Vector3 p)
            {
                float d = side(p);
                return Mathf.Abs(d) < 1e-5f ? -1e-5f : d;
            }
            var edges = new Dictionary<long, int>();
            int Split(int u, int v)
            {
                if (u > v) (u, v) = (v, u);
                long key = ((long)u << 32) | (uint)v;
                if (edges.TryGetValue(key, out int idx)) return idx;
                float du = Eval(pm.place[u]), dv = Eval(pm.place[v]);
                float t = Mathf.Clamp01(du / (du - dv));
                pm.verts.Add(Vector3.Lerp(pm.verts[u], pm.verts[v], t));
                pm.norms.Add(Vector3.Lerp(pm.norms[u], pm.norms[v], t).normalized);
                pm.uvs.Add(Vector2.Lerp(pm.uvs[u], pm.uvs[v], t));
                pm.weights.Add(Blend(pm.weights[u], pm.weights[v], t));
                pm.place.Add(Vector3.Lerp(pm.place[u], pm.place[v], t));
                idx = pm.verts.Count - 1;
                edges[key] = idx;
                return idx;
            }
            var nextTris = new List<int>(pm.tris.Count + 256);
            var nextTags = new List<int>(tags.Count + 86);
            for (int t = 0; t < pm.tris.Count; t += 3)
            {
                int tag = tags[t / 3];
                int a = pm.tris[t], b = pm.tris[t + 1], c = pm.tris[t + 2];
                float da = Eval(pm.place[a]), db = Eval(pm.place[b]), dc = Eval(pm.place[c]);
                bool across = (da > 0f || db > 0f || dc > 0f) && (da < 0f || db < 0f || dc < 0f);
                if (!across || !where((pm.place[a] + pm.place[b] + pm.place[c]) / 3f))
                {
                    nextTris.Add(a); nextTris.Add(b); nextTris.Add(c);
                    nextTags.Add(tag);
                    continue;
                }
                for (int r = 0; r < 3 && !((da > 0f) != (db > 0f) && (da > 0f) != (dc > 0f)); r++)
                {
                    (a, b, c) = (b, c, a);
                    (da, db, dc) = (db, dc, da);
                }
                int ab = Split(a, b), ac = Split(a, c);
                nextTris.Add(a); nextTris.Add(ab); nextTris.Add(ac); nextTags.Add(tag);
                nextTris.Add(ab); nextTris.Add(b); nextTris.Add(c); nextTags.Add(tag);
                nextTris.Add(ab); nextTris.Add(c); nextTris.Add(ac); nextTags.Add(tag);
            }
            pm.tris = nextTris;
            tags = nextTags;
        }

        static List<(int u, int v, Vector3 triOutward)> FindBoundaryEdges(PartMesh pm, System.Func<Vector3, bool> onBoundary)
        {
            var weld = WeldMap(pm.verts);
            var edgeCount = new Dictionary<long, int>();
            long Key(int a, int b)
            {
                int wa = weld[a], wb = weld[b];
                return wa < wb ? ((long)wa << 32) | (uint)wb : ((long)wb << 32) | (uint)wa;
            }
            for (int t = 0; t < pm.tris.Count; t += 3)
            {
                int a = pm.tris[t], b = pm.tris[t + 1], c = pm.tris[t + 2];
                foreach (var (u, v) in new[] { (a, b), (b, c), (c, a) })
                {
                    if (weld[u] == weld[v]) continue;
                    long k = Key(u, v);
                    edgeCount[k] = (edgeCount.TryGetValue(k, out int n) ? n : 0) + 1;
                }
            }
            var result = new List<(int u, int v, Vector3 triOutward)>();
            var seen = new HashSet<long>();
            for (int t = 0; t < pm.tris.Count; t += 3)
            {
                int a = pm.tris[t], b = pm.tris[t + 1], c = pm.tris[t + 2];
                var n = Vector3.Cross(pm.place[b] - pm.place[a], pm.place[c] - pm.place[a]);
                foreach (var (u, v) in new[] { (a, b), (b, c), (c, a) })
                {
                    if (weld[u] == weld[v]) continue;
                    long k = Key(u, v);
                    if (edgeCount[k] != 1 || !seen.Add(k)) continue;
                    if (onBoundary(pm.place[u]) && onBoundary(pm.place[v]))
                        result.Add((u, v, n));
                }
            }
            return result;
        }

        static void AddOrientedQuad(PartMesh pm, List<int> triSubmesh, int a0, int b0, int b1, int a1,
                                    Vector3 wantBodyOutward, Matrix4x4 toMesh, int submesh)
        {
            // Check winding in mesh space so normals always point outward regardless of reflection in toMesh.
            var wantMesh = toMesh.MultiplyVector(wantBodyOutward);
            var n = Vector3.Cross(pm.verts[b0] - pm.verts[a0], pm.verts[b1] - pm.verts[a0]);
            if (Vector3.Dot(n, wantMesh) >= 0f)
            {
                pm.tris.Add(a0); pm.tris.Add(b0); pm.tris.Add(b1); triSubmesh.Add(submesh);
                pm.tris.Add(a0); pm.tris.Add(b1); pm.tris.Add(a1); triSubmesh.Add(submesh);
            }
            else
            {
                pm.tris.Add(b0); pm.tris.Add(a0); pm.tris.Add(a1); triSubmesh.Add(submesh);
                pm.tris.Add(b0); pm.tris.Add(a1); pm.tris.Add(b1); triSubmesh.Add(submesh);
            }
        }

        static int[] WeldMap(IReadOnlyList<Vector3> verts)
        {
            var weld = new int[verts.Count];
            var first = new Dictionary<Vector3Int, int>(verts.Count);
            for (int i = 0; i < verts.Count; i++)
            {
                var k = Vector3Int.RoundToInt(verts[i] * 50000f);
                if (!first.TryGetValue(k, out int f)) first[k] = f = i;
                weld[i] = f;
            }
            return weld;
        }

        static void RecomputeGarmentNormals(PartMesh pm, Matrix4x4 toMesh)
        {
            int count = pm.verts.Count;
            if (count == 0) return;
            var weld = WeldMap(pm.verts);
            var accum = new Vector3[count];
            for (int t = 0; t < pm.tris.Count; t += 3)
            {
                int a = weld[pm.tris[t]], b = weld[pm.tris[t + 1]], c = weld[pm.tris[t + 2]];
                var n = Vector3.Cross(pm.verts[b] - pm.verts[a], pm.verts[c] - pm.verts[a]);
                accum[a] += n; accum[b] += n; accum[c] += n;
            }
            float sign = 0f;
            for (int i = 0; i < count; i += 5) sign += Vector3.Dot(accum[weld[i]], pm.norms[i]);
            sign = sign >= 0f ? 1f : -1f;
            for (int i = 0; i < count; i++)
            {
                var n = accum[weld[i]] * sign;
                if (n.sqrMagnitude > 1e-12f) pm.norms[i] = n.normalized;
            }
        }
    }
}
