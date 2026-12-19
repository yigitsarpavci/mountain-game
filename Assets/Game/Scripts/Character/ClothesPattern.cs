using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain
{
    /// <summary>
    /// Clothes and heads made in Blender (Tools/Blender/rider_clothes.py, rider_head.py), read from their small files:
    /// shapes in the body's rest pose with weights by <see cref="SkinBody.Bone"/>. The folds in the clothes are what a
    /// cloth solver left when the garment was hung on this very skeleton.
    /// </summary>
    public class ClothesPattern
    {
        /// <summary>What a triangle belongs to, as rider_clothes.py numbers it.</summary>
        public enum Part : byte { Main, Accent, Gear, Harness, CargoPocket, CargoStrap }

        public Vector3[] Vertices, Normals;
        public Vector2[] Uv;
        /// <summary>For Surface.shader: sky seen (x), freedom to swing (y), place on the pattern in metres (z, w).</summary>
        public Vector4[] Worn;
        public byte[] Bones;        // four a vertex
        public Vector4[] Weights;
        public int[] Triangles;
        public Part[] Parts;        // one a triangle

        const string Folder = "Rider/";
        static readonly Dictionary<string, ClothesPattern> known = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Forget() => known.Clear();

        public static ClothesPattern Load(string name)
        {
            if (known.TryGetValue(name, out var p)) return p;
            var file = Resources.Load<TextAsset>(Folder + name);
            p = file ? Read(file.bytes) : null;
            if (file) Resources.UnloadAsset(file);
            known[name] = p;
            return p;
        }

        public static string TopName(bool female, in RiderStyle style, bool simple) =>
            $"{(female ? "Female" : "Male")}-{style.Top}-{Roominess(style.JacketFit, false)}{(simple ? "-lo" : "")}";

        public static string PantsName(bool female, in RiderStyle style, bool simple) =>
            $"{(female ? "Female" : "Male")}-Pants-{Roominess(style.PantsFit, style.Pants == PantsStyle.Baggy)}{(simple ? "-lo" : "")}";

        /// <summary>Which of the three cuts a fit wears.</summary>
        public static int Roominess(ClothingFit fit, bool wider) =>
            Mathf.Min(2, (fit switch { ClothingFit.Tight => 0, ClothingFit.Regular => 0, ClothingFit.Baggy => 1, _ => 2 }) + (wider ? 1 : 0));

        static ClothesPattern Read(byte[] b)
        {
            if (b.Length < 12 || b[0] != 'R' || b[1] != 'C') return null;
            int at = 4;
            int Int() { int v = System.BitConverter.ToInt32(b, at); at += 4; return v; }
            float Short(float per) { float v = System.BitConverter.ToInt16(b, at) / per; at += 2; return v; }
            int n = Int(), m = Int();
            var p = new ClothesPattern
            {
                Vertices = new Vector3[n], Normals = new Vector3[n], Uv = new Vector2[n], Worn = new Vector4[n],
                Bones = new byte[n * 4], Weights = new Vector4[n], Triangles = new int[m * 3], Parts = new Part[m]
            };
            for (int i = 0; i < n; i++) p.Vertices[i] = new Vector3(Short(16000f), Short(16000f), Short(16000f));
            for (int i = 0; i < n; i++) { p.Normals[i] = new Vector3((sbyte)b[at], (sbyte)b[at + 1], (sbyte)b[at + 2]).normalized; at += 3; }
            for (int i = 0; i < n; i++) p.Uv[i] = new Vector2(Short(8000f), Short(8000f));
            for (int i = 0; i < n; i++) p.Worn[i] = new Vector4(b[at + i] / 230f, b[at + n + i] / 255f, p.Uv[i].x * 2f, p.Uv[i].y * 2f);
            at += n * 2;
            System.Array.Copy(b, at, p.Bones, 0, n * 4);
            at += n * 4;
            for (int i = 0; i < n; i++, at += 4) p.Weights[i] = new Vector4(b[at], b[at + 1], b[at + 2], b[at + 3]) / 255f;
            for (int i = 0; i < m * 3; i++, at += 2) p.Triangles[i] = System.BitConverter.ToUInt16(b, at);
            for (int i = 0; i < m; i++) p.Parts[i] = (Part)b[at + i];
            return p;
        }

        /// <summary>
        /// The mesh for one figure. pick says which submesh a part goes to (below zero leaves it off); boneIndex maps the
        /// pattern's bones to the renderer's. The width of the body moves the cloth out at chest and hips, not the sleeves.
        /// </summary>
        /// <summary>How far a sleeve may stand off the middle of the arm before it is gathered in, at the shoulder and the wrist (m).</summary>
        const float SleeveTop = 0.085f, SleeveEnd = 0.055f;

        /// <summary>A point of a sleeve with most of its slack taken up.</summary>
        public static Vector3 Gathered(Vector3 p, Vector3 shoulder, Vector3 elbow, Vector3 wrist, float share)
        {
            Vector3 On(Vector3 a, Vector3 b, out float t) { var d = b - a; t = Mathf.Clamp01(Vector3.Dot(p - a, d) / Mathf.Max(1e-6f, d.sqrMagnitude)); return a + d * t; }
            var upper = On(shoulder, elbow, out float tu);
            var lower = On(elbow, wrist, out float tl);
            bool below = (p - lower).sqrMagnitude < (p - upper).sqrMagnitude;
            var middle = below ? lower : upper;
            float most = Mathf.Lerp(SleeveTop, SleeveEnd, below ? 0.5f + 0.5f * tl : 0.5f * tu);
            var off = p - middle;
            float r = off.magnitude;
            return r <= most ? p : Vector3.Lerp(p, middle + off * ((most + (r - most) * 0.4f) / r), share);
        }

        public Mesh Make(string name, int submeshes, System.Func<Part, int> pick, Matrix4x4 bodyToMesh, int[] boneIndex, Matrix4x4[] bindposes,
                         float build = 1f, float halfWidth = 0.2f, float midZ = -0.03f, Room under = null, bool skin = false, PackFit pack = null)
        {
            var lists = new List<int>[submeshes];
            for (int i = 0; i < submeshes; i++) lists[i] = new List<int>(Triangles.Length / submeshes);
            var remap = new int[Vertices.Length];
            var kept = new List<int>(Vertices.Length);
            for (int t = 0; t < Parts.Length; t++)
            {
                int into = pick(Parts[t]);
                if (into < 0) continue;
                for (int k = 0; k < 3; k++)
                {
                    int v = Triangles[t * 3 + k];
                    if (remap[v] == 0) { kept.Add(v); remap[v] = kept.Count; }
                    lists[into].Add(remap[v] - 1);
                }
            }
            int n = kept.Count;
            var vertices = new Vector3[n];
            var normals = new Vector3[n];
            var uv = new Vector2[n];
            var worn = new Vector4[n];
            var weights = new BoneWeight[n];
            // Where on the garment each point is, for its panels and seams: across (m), height from pelvis 0 to neck 1 (trousers: sole to waist), depth (m), how much of a sleeve it is.
            var place = skin ? null : new Vector4[n];
            bool trousers = System.Array.IndexOf(Parts, Part.Harness) < 0;         // every top has straps for a pack
            Vector3 Built(Vector3 p)
            {
                float trunk = Mathf.SmoothStep(0f, 1f, (p.y - 0.5f) * 4f);       // not over the boots
                float k = 1f + (build - 1f) * 0.75f * trunk, side = Mathf.Abs(p.x);
                p.x = Mathf.Sign(p.x) * (Mathf.Min(side, halfWidth) * k + Mathf.Max(0f, side - halfWidth));
                if (side < halfWidth * 1.6f) p.z = midZ + (p.z - midZ) * (1f + (build - 1f) * 0.5f * trunk);
                return p;
            }
            pack?.Measure(this, Built);
            // The garments were hung on a body with its arms held out: under them the sleeves sag as a bag. Once the arm comes
            // down and forward that bag stands out sideways, a wing in every hard turn, so it is gathered round the arm.
            var toBody = bodyToMesh.inverse;
            Vector3 Joint(SkinBody.Bone bone) => toBody.MultiplyPoint3x4(bindposes[boneIndex[(int)bone]].inverse.MultiplyPoint3x4(Vector3.zero));
            bool sleeves = !skin && !trousers;
            Vector3 shoulderL = default, elbowL = default, wristL = default, shoulderR = default, elbowR = default, wristR = default;
            if (sleeves)
            {
                shoulderL = Joint(SkinBody.Bone.UpperArmL); elbowL = Joint(SkinBody.Bone.LowerArmL); wristL = Joint(SkinBody.Bone.HandL);
                shoulderR = Joint(SkinBody.Bone.UpperArmR); elbowR = Joint(SkinBody.Bone.LowerArmR); wristR = Joint(SkinBody.Bone.HandR);
            }
            for (int i = 0; i < n; i++)
            {
                int v = kept[i];
                var p = Built(Vertices[v]);
                if (under != null) p = under.Inside(p);
                float sleeve = sleeves ? Sleeve(v) : 0f;
                if (sleeve > 0.01f)
                    p = p.x * shoulderL.x > 0f ? Gathered(p, shoulderL, elbowL, wristL, sleeve) : Gathered(p, shoulderR, elbowR, wristR, sleeve);
                float held = 0f;
                if (pack != null) p = pack.Press(p, out held);
                vertices[i] = bodyToMesh.MultiplyPoint3x4(p);
                normals[i] = bodyToMesh.MultiplyVector(Normals[v]).normalized;
                uv[i] = Uv[v];
                worn[i] = skin ? Vector4.zero : Worn[v];
                worn[i].y *= 1f - 0.75f * sleeve;
                if (trousers && !skin) worn[i].y *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.2f, 0.45f, Vertices[v].y));    // the leg's end rests on the boot
                int b = v * 4;
                if (place != null) place[i] = new Vector4(Vertices[v].x, trousers ? Vertices[v].y / 1.03f : (Vertices[v].y - 0.945f) / 0.56f, Vertices[v].z - midZ, trousers ? -1f : Sleeve(v));
                weights[i] = new BoneWeight
                {
                    boneIndex0 = boneIndex[Bones[b]], weight0 = Weights[v].x, boneIndex1 = boneIndex[Bones[b + 1]], weight1 = Weights[v].y,
                    boneIndex2 = boneIndex[Bones[b + 2]], weight2 = Weights[v].z, boneIndex3 = boneIndex[Bones[b + 3]], weight3 = Weights[v].w
                };
                // What the pack holds down moves with the pack and does not swing.
                if (held > 0.01f)
                {
                    weights[i] = Held(weights[i], boneIndex[(int)PackFit.On], held);
                    worn[i].y *= 1f - held;
                }
            }
            var mesh = new Mesh { name = name, indexFormat = n > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.SetUVs(3, worn);
            if (place != null) mesh.SetUVs(5, place);       // 4 is taken by Unity's motion vectors
            mesh.boneWeights = weights;
            mesh.bindposes = bindposes;
            mesh.subMeshCount = submeshes;
            for (int i = 0; i < submeshes; i++) mesh.SetTriangles(lists[i], i);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        float Sleeve(int v)
        {
            float w = 0f;
            for (int k = 0; k < 4; k++)
                if (Bones[v * 4 + k] is (byte)SkinBody.Bone.UpperArmL or (byte)SkinBody.Bone.LowerArmL or (byte)SkinBody.Bone.HandL
                    or (byte)SkinBody.Bone.UpperArmR or (byte)SkinBody.Bone.LowerArmR or (byte)SkinBody.Bone.HandR) w += Weights[v][k];
            return w;
        }

        static BoneWeight Held(BoneWeight w, int bone, float by)
        {
            var all = new (int bone, float weight)[] { (w.boneIndex0, w.weight0), (w.boneIndex1, w.weight1), (w.boneIndex2, w.weight2), (w.boneIndex3, w.weight3) };
            int slot = System.Array.FindIndex(all, a => a.bone == bone && a.weight > 0f);
            if (slot < 0) { slot = 0; for (int i = 1; i < 4; i++) if (all[i].weight < all[slot].weight) slot = i; all[slot] = (bone, 0f); }
            float sum = 0f;
            for (int i = 0; i < 4; i++) { all[i].weight = all[i].weight * (1f - by) + (i == slot ? by : 0f); sum += all[i].weight; }
            System.Array.Sort(all, (a, b) => b.weight.CompareTo(a.weight));
            return new BoneWeight
            {
                boneIndex0 = all[0].bone, weight0 = all[0].weight / sum, boneIndex1 = all[1].bone, weight1 = all[1].weight / sum,
                boneIndex2 = all[2].bone, weight2 = all[2].weight / sum, boneIndex3 = all[3].bone, weight3 = all[3].weight / sum
            };
        }

        /// <summary>
        /// A backpack against the back of a top: where it sits, the cloth it presses flat under itself, and the hood it lifts, which
        /// then lies over its lid. All in the body's space at rest.
        /// </summary>
        public class PackFit
        {
            /// <summary>The bone the pack hangs on.</summary>
            public const SkinBody.Bone On = SkinBody.Bone.Spine3;
            const float Wide = 0.132f, Low = 0.222f, High = 0.226f, Panel = 0.048f;      // the modelled pack, from its origin
            readonly float middle;
            float plane = -0.18f, hoodLow = float.MaxValue, hoodHigh;

            /// <summary>Its lid ends a finger below the neck.</summary>
            public PackFit(Vector3 neck) => middle = neck.y - High - 0.012f;

            public Vector3 Origin => new(0f, middle, plane - Panel - 0.002f);

            public void Measure(ClothesPattern top, System.Func<Vector3, Vector3> built)
            {
                var harness = new bool[top.Vertices.Length];
                for (int t = 0; t < top.Parts.Length; t++)
                    if (top.Parts[t] == Part.Harness) for (int k = 0; k < 3; k++) harness[top.Triangles[t * 3 + k]] = true;
                var back = new List<float>();
                for (int i = 0; i < harness.Length; i++)
                {
                    var p = built(top.Vertices[i]);
                    if (!harness[i] && Mathf.Abs(p.x) < 0.11f && p.z < -0.08f && p.y > middle - Low && p.y < middle) back.Add(p.z);
                }
                if (back.Count > 0) { back.Sort(); plane = back[back.Count / 2] - 0.006f; }
                for (int i = 0; i < harness.Length; i++)
                {
                    var p = built(top.Vertices[i]);
                    if (harness[i] || !Hood(p)) continue;
                    hoodLow = Mathf.Min(hoodLow, p.y);
                    hoodHigh = Mathf.Max(hoodHigh, p.y);
                }
            }

            /// <summary>Cloth hanging well clear of the back, near the neck.</summary>
            bool Hood(Vector3 p) => p.z < plane - 0.03f && p.y > middle - 0.06f && Mathf.Abs(p.x) < 0.24f;

            public Vector3 Press(Vector3 p, out float held)
            {
                held = 0f;
                if (p.z > plane + 0.03f) return p;
                float side = 1f - Mathf.SmoothStep(0f, 1f, (Mathf.Abs(p.x) - Wide + 0.01f) / 0.045f);
                float lid = middle + High;
                if (hoodLow < lid && p.y > hoodLow - 0.01f && p.z < plane - 0.012f)
                {
                    // The hood: gathered above the lid, all of it, so it lies on the pack and not in it.
                    float out_ = Mathf.SmoothStep(0f, 1f, (plane - 0.012f - p.z) / 0.03f) * (1f - Mathf.SmoothStep(0f, 1f, (Mathf.Abs(p.x) - Wide) / 0.07f));
                    float up = lid + 0.012f + (p.y - hoodLow) / Mathf.Max(0.05f, hoodHigh - hoodLow) * (Mathf.Max(hoodHigh, lid + 0.05f) + 0.015f - lid - 0.012f);
                    held = 0.85f * out_;
                    p.y = Mathf.Lerp(p.y, Mathf.Max(p.y, up), out_);
                    side *= 1f - out_;
                }
                float rows = Mathf.SmoothStep(0f, 1f, (p.y - (middle - Low - 0.045f)) / 0.045f) * (1f - Mathf.SmoothStep(0f, 1f, (p.y - lid + 0.01f) / 0.03f));
                float f = side * rows;
                if (p.z < plane) p.z = Mathf.Lerp(p.z, plane - Mathf.Min(0.0015f, (plane - p.z) * 0.05f), f);
                held = Mathf.Max(held, f);
                return p;
            }
        }

        /// <summary>The space inside the skirt of a top, by direction and height: the waist of any trousers is kept within it.</summary>
        public class Room
        {
            const int Ways = 24, Rows = 12;
            const float Row = 0.035f, Gap = 0.016f;
            readonly float[] reach = new float[Ways * Rows];
            readonly float hem, midZ;

            public Room(ClothesPattern top, float build, float halfWidth, float midZ)
            {
                this.midZ = midZ;
                hem = float.MaxValue;
                bool Trunk(int v) => Bone(top.Bones[v * 4]) && (top.Weights[v].y < 0.2f || Bone(top.Bones[v * 4 + 1]));
                for (int t = 0; t < top.Parts.Length; t++)
                    if (top.Parts[t] == Part.Main && Trunk(top.Triangles[t * 3])) hem = Mathf.Min(hem, top.Vertices[top.Triangles[t * 3]].y);
                for (int i = 0; i < reach.Length; i++) reach[i] = float.MaxValue;
                for (int t = 0; t < top.Parts.Length; t++)
                {
                    if (top.Parts[t] != Part.Main) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int v = top.Triangles[t * 3 + k];
                        if (!Trunk(v)) continue;
                        var p = top.Vertices[v];
                        int row = Mathf.FloorToInt((p.y - hem) / Row);
                        if (row < 0 || row >= Rows) continue;
                        float w = 1f + (build - 1f) * 0.75f, x = Mathf.Abs(p.x);
                        p.x = Mathf.Sign(p.x) * (Mathf.Min(x, halfWidth) * w + Mathf.Max(0f, x - halfWidth));
                        p.z = midZ + (p.z - midZ) * (1f + (build - 1f) * 0.5f);
                        int at = row * Ways + Way(p.x, p.z - midZ);
                        reach[at] = Mathf.Min(reach[at], new Vector2(p.x, p.z - midZ).magnitude);
                    }
                }
            }

            /// <summary>Of the trunk and legs, not an arm.</summary>
            static bool Bone(byte b) => b <= (int)SkinBody.Bone.Neck || b >= (int)SkinBody.Bone.ThighL;

            static int Way(float x, float z) => Mathf.FloorToInt((Mathf.Atan2(z, x) / (Mathf.PI * 2f) + 1f) * Ways) % Ways;

            public Vector3 Inside(Vector3 p)
            {
                float up = p.y - hem;
                if (up < -0.03f) return p;
                float r = new Vector2(p.x, p.z - midZ).magnitude, least = float.MaxValue;
                if (r < 1e-4f) return p;
                int row = Mathf.Clamp(Mathf.FloorToInt(up / Row), 0, Rows - 1), way = Way(p.x, p.z - midZ);
                for (int y = Mathf.Max(0, row - 1); y <= Mathf.Min(Rows - 1, row + 1); y++)
                    for (int a = -1; a <= 1; a++) least = Mathf.Min(least, reach[y * Ways + (way + a + Ways) % Ways]);
                if (least >= r + Gap) return p;
                // Drawn in over the last centimetres below the hem, so the cloth does not step.
                float k = Mathf.Lerp(1f, Mathf.Max(0.3f, (least - Gap) / r), Mathf.SmoothStep(0f, 1f, (up + 0.03f) / 0.045f));
                return new Vector3(p.x * k, p.y, midZ + (p.z - midZ) * k);
            }
        }

        /// <summary>Where each bone of <see cref="SkinBody.Names"/> sits in a renderer's own list.</summary>
        public static int[] BoneMap(Transform[] bones)
        {
            var map = new int[SkinBody.Names.Length];
            for (int i = 0; i < map.Length; i++)
                map[i] = Mathf.Max(0, System.Array.FindIndex(bones, b => b && b.name == SkinBody.Names[i]));
            return map;
        }
    }
}
